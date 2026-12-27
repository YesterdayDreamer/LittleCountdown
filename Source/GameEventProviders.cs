using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    public sealed class GameCalProvider : GameEventProvider
    {
        private const string SummaryUrl = "https://gamecal.nv5.me/api/summary";
        private static readonly object SummaryGate = new object();
        private static string _summaryBody = string.Empty;
        private static DateTime _summaryFetchedAt = DateTime.MinValue;

        public string Id { get { return "gamecal"; } }

        public bool Supports(string game)
        {
            return game == GameIds.Genshin || game == GameIds.Zzz || game == GameIds.StarRail ||
                game == GameIds.WutheringWaves || game == GameIds.Endfield || game == "silverpalace" || game == "azurpromilia";
        }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            string url = "https://gamecal.nv5.me/api/events/" + Uri.EscapeDataString(game);
            List<GameEvent> merged = new List<GameEvent>();
            GameProviderException firstError = null;

            // The per-game endpoint is the authoritative detail page source.
            // Keep it first so richer fields win when both endpoints contain the
            // same id.
            try
            {
                string body = GameEventHttp.Get(url, timeout, Id);
                merged.AddRange(GameEventJsonParser.Parse(body, game, Id, url));
            }
            catch (GameProviderException ex)
            {
                firstError = ex;
                AppDiagnostics.Log("GameCal per-game endpoint failed game=" + game + " error=" + ex.Message);
            }

            // The home page consumes /api/summary. It has the same upstream rows
            // today, but can differ in freshness or auxiliary fields; merge it as
            // a second view instead of assuming the two pages are interchangeable.
            try
            {
                string summary = GetSummary(timeout);
                merged.AddRange(ParseSummaryGame(summary, game));
            }
            catch (GameProviderException ex)
            {
                if (firstError == null) firstError = ex;
                AppDiagnostics.Log("GameCal summary endpoint failed game=" + game + " error=" + ex.Message);
            }

            if (merged.Count == 0 && firstError != null) throw firstError;
            List<GameEvent> result = MergeGameCalEvents(merged, game);
            if (result.Count == 0) throw new GameProviderException(GameProviderErrorKind.NoData, Id, "GameCal 没有可显示的" + GameIds.GetDisplayName(game) + "活动");
            AppDiagnostics.Log("GameCal merged game=" + game + " events=" + result.Count);
            return result;
        }

        private static string GetSummary(int timeout)
        {
            lock (SummaryGate)
            {
                if (!string.IsNullOrWhiteSpace(_summaryBody) && DateTime.Now - _summaryFetchedAt < TimeSpan.FromMinutes(1))
                    return _summaryBody;
            }
            string body = GameEventHttp.Get(SummaryUrl, timeout, "gamecal-summary");
            lock (SummaryGate)
            {
                _summaryBody = body;
                _summaryFetchedAt = DateTime.Now;
            }
            return body;
        }

        internal static List<GameEvent> ParseSummaryGame(string json, string game)
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                object root = serializer.DeserializeObject(json);
                IDictionary<string, object> rootMap = root as IDictionary<string, object>;
                IDictionary<string, object> dataMap = rootMap == null ? null : ValueMap(rootMap, "data");
                IEnumerable games = dataMap == null ? null : ValueValue(dataMap, "games") as IEnumerable;
                if (games == null) throw new InvalidDataException("summary 缺少 games");
                foreach (object gameValue in games)
                {
                    IDictionary<string, object> gameMap = gameValue as IDictionary<string, object>;
                    if (gameMap == null) continue;
                    string id = ValueString(gameMap, "game");
                    if (!string.Equals(id, game, StringComparison.OrdinalIgnoreCase)) continue;
                    object events = ValueValue(gameMap, "events");
                    if (events == null) return new List<GameEvent>();
                    string eventsJson = serializer.Serialize(events);
                    return GameEventJsonParser.Parse(eventsJson, game, "gamecal-summary", SummaryUrl);
                }
                throw new GameProviderException(GameProviderErrorKind.NoData, "gamecal-summary", "summary 没有" + game + "活动");
            }
            catch (GameProviderException) { throw; }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.ParseError, "gamecal-summary", "summary 解析失败", ex);
            }
        }

        private static List<GameEvent> MergeGameCalEvents(IEnumerable<GameEvent> input, string game)
        {
            return GameEventNormalizer.Normalize(input, game, "gamecal", SummaryUrl, DateTime.Now);
        }

        private static IDictionary<string, object> ValueMap(IDictionary<string, object> map, string key)
        {
            object value = ValueValue(map, key);
            return value as IDictionary<string, object>;
        }

        private static object ValueValue(IDictionary<string, object> map, string key)
        {
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        private static string ValueString(IDictionary<string, object> map, string key)
        {
            object value = ValueValue(map, key);
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Independent GameKee adapter for Blue Archive.  The public GameKee web
    /// client still loads the activity calendar through indexV2 and the
    /// recruitment list through cardPool/query-list.  This class only uses
    /// that JSON contract; it does not copy the HoshinoBot implementation.
    /// </summary>
    public sealed class BlueArchiveGameKeeProvider : GameEventProvider
    {
        private const string IndexUrl = "https://www.gamekee.com/v1/wiki/indexV2";
        private const string PoolUrlTemplate = "https://www.gamekee.com/v1/cardPool/query-list?order_by=-1&card_tag_id=&keyword=&kind_id=6&status=0&serverId=";

        public string Id { get { return "bluearchive-gamekee"; } }

        public bool Supports(string game) { return string.Equals(game, GameIds.BlueArchive, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            string server = NormalizeServer(options == null ? "CN" : options.Server);
            int serverId = ServerId(server);
            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Game-Alias", "ba" }
            };
            string indexJson = GameEventHttp.Get(IndexUrl, timeout, Id, headers);
            string poolUrl = PoolUrlTemplate + serverId.ToString(CultureInfo.InvariantCulture);
            string poolJson = string.Empty;
            try
            {
                poolJson = GameEventHttp.Get(poolUrl, timeout, Id, headers);
            }
            catch (GameProviderException ex)
            {
                // The calendar is still useful when the recruitment endpoint
                // is temporarily blocked.  Keep the partial result and let
                // the service retain it as a valid GameKee snapshot.
                AppDiagnostics.Log("BlueArchive GameKee card-pool endpoint unavailable: " + ex.Message);
            }

            List<GameEvent> events = BlueArchiveGameKeeParser.Parse(indexJson, poolJson, game, server,
                IndexUrl, poolUrl);
            if (events.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, Id, "GameKee 没有可显示的蔚蓝档案活动");
            AppDiagnostics.Log("BlueArchive GameKee returned server=" + server + " events=" + events.Count);
            return events;
        }

        private static string NormalizeServer(string server)
        {
            if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return "JP";
            if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return "Global";
            return "CN";
        }

        private static int ServerId(string server)
        {
            if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return 15;
            if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return 17;
            return 16;
        }
    }

    internal static class BlueArchiveGameKeeParser
    {
        private static readonly Regex RaidTitle = new Regex(
            "总力|大决战|无限制决战|联合火力演习|制约解除|演习|Perorodzilla|Hovercraft|Gregorius",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<GameEvent> Parse(string indexJson, string poolJson, string game, string server,
            string indexUrl, string poolUrl)
        {
            List<GameEvent> events = new List<GameEvent>();
            object indexRoot = Deserialize(indexJson, "GameKee 活动周历");
            ParseActivities(indexRoot, events, game, server, indexUrl);
            if (!string.IsNullOrWhiteSpace(poolJson))
            {
                object poolRoot = Deserialize(poolJson, "GameKee 卡池");
                ParsePools(poolRoot, events, game, server, poolUrl);
            }
            return GameEventNormalizer.Normalize(events, game, "bluearchive-gamekee", indexUrl, DateTime.Now);
        }

        private static object Deserialize(string json, string label)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new GameProviderException(GameProviderErrorKind.ParseError, "bluearchive-gamekee", label + "响应为空");
            try
            {
                object root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
                IDictionary<string, object> map = root as IDictionary<string, object>;
                if (map == null) throw new InvalidDataException(label + "根节点不是对象");
                object code = Value(map, "code");
                if (code != null && ToLong(code) != 0) throw new InvalidDataException(label + "返回 code=" + Convert.ToString(code, CultureInfo.InvariantCulture));
                return root;
            }
            catch (GameProviderException) { throw; }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.ParseError, "bluearchive-gamekee", label + "解析失败", ex);
            }
        }

        private static void ParseActivities(object root, List<GameEvent> events, string game, string server, string indexUrl)
        {
            IDictionary<string, object> rootMap = root as IDictionary<string, object>;
            IEnumerable modules = Value(rootMap, "data") as IEnumerable;
            if (modules == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, "bluearchive-gamekee", "GameKee indexV2 缺少 data");
            int serverId = ServerId(server);
            int count = 0;
            foreach (object moduleValue in modules)
            {
                IDictionary<string, object> moduleMap = moduleValue as IDictionary<string, object>;
                IDictionary<string, object> moduleInfo = Value(moduleMap, "module") as IDictionary<string, object>;
                if (!string.Equals(ToText(Value(moduleInfo, "name")), "活动周历", StringComparison.OrdinalIgnoreCase)) continue;
                IDictionary<string, object> lists = Value(moduleMap, "list") as IDictionary<string, object>;
                if (lists == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, "bluearchive-gamekee", "活动周历缺少 list");
                IEnumerable rows = Value(lists, serverId.ToString(CultureInfo.InvariantCulture)) as IEnumerable;
                if (rows == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, "bluearchive-gamekee", "活动周历缺少服务器 " + serverId);
                foreach (object rowValue in rows)
                {
                    IDictionary<string, object> row = rowValue as IDictionary<string, object>;
                    if (row == null) continue;
                    DateTime? start = FromUnix(Value(row, "begin_at"));
                    DateTime? end = FromUnix(Value(row, "end_at"));
                    string title = ToText(Value(row, "title"));
                    if (string.IsNullOrWhiteSpace(title) || !end.HasValue) continue;
                    string pubArea = ToText(Value(row, "pub_area"));
                    if (!string.IsNullOrWhiteSpace(pubArea) && !MatchesServer(pubArea, server)) continue;
                    string rawId = ToText(Value(row, "id"));
                    string link = ToText(Value(row, "link_url"));
                    events.Add(new GameEvent
                    {
                        Id = string.IsNullOrWhiteSpace(rawId) ? string.Empty : "ba-gamekee-activity:" + rawId,
                        Game = game,
                        Server = server,
                        Title = title,
                        Category = GuessCategory(title),
                        StartAt = start,
                        EndAt = end,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = "bluearchive-gamekee",
                        SourceUrl = string.IsNullOrWhiteSpace(link) ? indexUrl : link
                    });
                    count++;
                }
                break;
            }
            AppDiagnostics.Log("BlueArchive GameKee activity calendar server=" + server + " rows=" + count);
        }

        private static void ParsePools(object root, List<GameEvent> events, string game, string server, string poolUrl)
        {
            IDictionary<string, object> rootMap = root as IDictionary<string, object>;
            IEnumerable rows = Value(rootMap, "data") as IEnumerable;
            if (rows == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, "bluearchive-gamekee", "GameKee 卡池响应缺少 data");
            int serverId = ServerId(server);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Dictionary<string, List<BlueArchivePoolRow>> groups = new Dictionary<string, List<BlueArchivePoolRow>>();
            foreach (object rowValue in rows)
            {
                IDictionary<string, object> row = rowValue as IDictionary<string, object>;
                if (row == null) continue;
                long endUnix = ToLong(Value(row, "end_at"));
                long startUnix = ToLong(Value(row, "start_at"));
                if (endUnix <= now) continue;
                long rowServerId = ToLong(Value(row, "server_id"));
                if (rowServerId > 0 && rowServerId != serverId) continue;
                string name = ToText(Value(row, "name"));
                if (string.IsNullOrWhiteSpace(name)) continue;
                List<BlueArchivePoolRow> group;
                if (!groups.TryGetValue(ToLong(Value(row, "start_at")) + ":" + endUnix, out group))
                {
                    group = new List<BlueArchivePoolRow>();
                    groups.Add(ToLong(Value(row, "start_at")) + ":" + endUnix, group);
                }
                group.Add(new BlueArchivePoolRow
                {
                    Name = name,
                    StartAt = FromUnix(startUnix),
                    Link = ToText(Value(row, "link_url"))
                });
            }
            foreach (KeyValuePair<string, List<BlueArchivePoolRow>> pair in groups.OrderBy(delegate(KeyValuePair<string, List<BlueArchivePoolRow>> item) { return item.Key; }))
            {
                List<BlueArchivePoolRow> rowsForEnd = pair.Value;
                List<string> names = rowsForEnd.Select(delegate(BlueArchivePoolRow row) { return row.Name; })
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (names.Count == 0) continue;
                DateTime? end = FromUnix(pair.Key.Split(':')[1]);
                DateTime? start = rowsForEnd.Where(delegate(BlueArchivePoolRow row) { return row.StartAt.HasValue; })
                    .Select(delegate(BlueArchivePoolRow row) { return row.StartAt.Value; }).DefaultIfEmpty().Min();
                if (start.HasValue && start.Value == default(DateTime)) start = null;
                string title = "卡池：" + string.Join("、", names.ToArray());
                string link = rowsForEnd.Select(delegate(BlueArchivePoolRow row) { return row.Link; })
                    .FirstOrDefault(delegate(string value) { return !string.IsNullOrWhiteSpace(value); });
                events.Add(new GameEvent
                {
                    Id = "ba-gamekee-pool:" + server + ":" + pair.Key,
                    Game = game,
                    Server = server,
                    Title = title,
                    IsGacha = true,
                    GachaKind = "character",
                    GachaMembers = names,
                    Category = GameEventCategories.Banner,
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = "bluearchive-gamekee",
                    SourceUrl = string.IsNullOrWhiteSpace(link) ? poolUrl : link
                });
            }
            AppDiagnostics.Log("BlueArchive GameKee card pools server=" + server + " groups=" + groups.Count);
        }

        private sealed class BlueArchivePoolRow
        {
            public string Name;
            public DateTime? StartAt;
            public string Link;
        }

        private static string GuessCategory(string title)
        {
            string value = title ?? string.Empty;
            if (value.IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0)
                return GameEventCategories.Banner;
            if (RaidTitle.IsMatch(value)) return GameEventCategories.Raid;
            if (value.IndexOf("维护", StringComparison.OrdinalIgnoreCase) >= 0) return GameEventCategories.Maintenance;
            if (value.IndexOf("倍", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("掉落", StringComparison.OrdinalIgnoreCase) >= 0)
                return GameEventCategories.Stage;
            return GameEventCategories.Event;
        }

        private static bool MatchesServer(string area, string server)
        {
            if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return area.IndexOf("日服", StringComparison.OrdinalIgnoreCase) >= 0;
            if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return area.IndexOf("国际服", StringComparison.OrdinalIgnoreCase) >= 0;
            return area.IndexOf("国服", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int ServerId(string server)
        {
            if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return 15;
            if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return 17;
            return 16;
        }

        private static DateTime? FromUnix(object value)
        {
            long seconds = ToLong(value);
            if (seconds <= 0) return null;
            try { return DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime; }
            catch { return null; }
        }

        private static long ToLong(object value)
        {
            if (value == null) return 0;
            try
            {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (number > 100000000000) number /= 1000.0;
                return (long)Math.Round(number);
            }
            catch { return 0; }
        }

        private static string ToText(object value)
        {
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        private static object Value(IDictionary<string, object> map, string key)
        {
            if (map == null) return null;
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }
    }

    public abstract class OfficialJsonProvider : GameEventProvider
    {
        private readonly string _id;
        private readonly string _game;
        private readonly string[] _urls;

        protected OfficialJsonProvider(string id, string game, params string[] urls)
        {
            _id = id;
            _game = game;
            _urls = urls ?? new string[0];
        }

        public string Id { get { return _id; } }

        public bool Supports(string game) { return string.Equals(game, _game, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            GameProviderException last = null;
            foreach (string url in _urls)
            {
                try
                {
                    string body = GameEventHttp.Get(url, options == null ? 9000 : options.TimeoutMilliseconds, Id);
                    List<GameEvent> events = GameEventJsonParser.Parse(body, game, Id, url);
                    if (events.Count > 0) return events;
                    // An explicitly valid empty list is still a valid source. It is
                    // preferable to show no current events than to invent deadlines.
                    return events;
                }
                catch (GameProviderException ex)
                {
                    last = ex;
                }
            }
            throw last ?? new GameProviderException(GameProviderErrorKind.ProviderUnavailable, Id, "没有可用的官方接口");
        }
    }

    public sealed class ArknightsProvider : GameEventProvider
    {
        public string Id { get { return "arknights-prts"; } }

        public bool Supports(string game) { return string.Equals(game, GameIds.Arknights, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            GameProviderException last = null;

            ArknightsPrtsCapabilities capabilities = ArknightsPrtsApi.Probe(Math.Min(timeout, 3500), Id);
            AppDiagnostics.Log("Arknights PRTS capabilities: " + capabilities.ToDisplayString());

            // Core MediaWiki API is sufficient.  ASK/Cargo are deliberately
            // not required: they are optional accelerators only.
            if (capabilities.CoreApiAvailable)
            {
                try
                {
                    List<GameEvent> events = ArknightsPrtsApi.FetchCoreEvents(game, timeout, Id, capabilities);
                    if (events.Count > 0)
                    {
                        ArknightsPrtsScheduleHints.Add(events, game, Id);
                        AppDiagnostics.Log("Arknights PRTS core API returned " + events.Count + " activities.");
                        return events;
                    }
                }
                catch (GameProviderException ex)
                {
                    last = ex;
                    AppDiagnostics.Log("Arknights PRTS core API unavailable: " + ex.Message);
                }
            }

            // Keep the read-only mirrors as a separate non-Cargo route. The
            // activity list alone does not contain the current banner table,
            // so also read the dedicated 卡池一览 and 保全派驻 pages. Rows
            // without explicit end times are ignored rather than fabricated.
            string[] mirrorUrls =
            {
                "https://r.jina.ai/http://prts.wiki/w/%E6%B4%BB%E5%8A%A8%E4%B8%80%E8%A7%88",
                "https://r.jina.ai/http://prts.wiki/w/%E5%8D%A1%E6%B1%A0%E4%B8%80%E8%A7%88",
                "https://r.jina.ai/http://prts.wiki/w/%E4%BF%9D%E5%85%A8%E6%B4%BE%E9%A9%BB"
            };
            try
            {
                List<GameEvent> mirrorEvents = new List<GameEvent>();
                foreach (string mirrorUrl in mirrorUrls)
                {
                    try
                    {
                        string markdown = GameEventHttp.Get(mirrorUrl, timeout, Id);
                        mirrorEvents.AddRange(ArknightsPrtsMarkdownParser.Parse(markdown, game, Id, mirrorUrl));
                    }
                    catch (GameProviderException ex)
                    {
                        last = ex;
                        AppDiagnostics.Log("Arknights PRTS text mirror unavailable: " + mirrorUrl + " " + ex.Message);
                    }
                }
                mirrorEvents = GameEventNormalizer.Normalize(mirrorEvents, game, Id, string.Empty, DateTime.Now);
                if (mirrorEvents.Count > 0)
                {
                    ArknightsPrtsScheduleHints.Add(mirrorEvents, game, Id);
                    return mirrorEvents;
                }
            }
            catch (Exception ex)
            {
                AppDiagnostics.Log("Arknights PRTS text mirror unavailable: " + ex.Message);
            }

            throw last ?? new GameProviderException(GameProviderErrorKind.ProviderUnavailable, Id, "明日方舟没有可用的数据源");
        }
    }

    /// <summary>
    /// Independent third-party fallback. It intentionally does not share the
    /// PRTS capability state or the official merger. A downloaded
    /// Data\ark-event.json (or a URL in Data\anything-ics-url.txt) is enough.
    /// </summary>
    public sealed class AnythingIcsArknightsProvider : GameEventProvider
    {
        private const string DefaultReleaseUrl = "https://avgt.ink/ics/ark-event.json";
        private const string ProxyReleaseUrl = "https://proxy.avgt.ink/ics/ark-event.json";

        public string Id { get { return "arknights-anything-ics"; } }

        public bool Supports(string game) { return string.Equals(game, GameIds.Arknights, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string[] localFiles =
            {
                Path.Combine(baseDirectory, "Data", "ark-event.json"),
                Path.Combine(baseDirectory, "ark-event.json"),
                Path.Combine(baseDirectory, "Source", "ark-event.json")
            };
            foreach (string file in localFiles)
            {
                if (!File.Exists(file)) continue;
                string json = File.ReadAllText(file, Encoding.UTF8);
                return GameEventJsonParser.Parse(json, game, Id, new Uri(file).AbsoluteUri);
            }

            string urlFile = Path.Combine(baseDirectory, "Data", "anything-ics-url.txt");
            if (File.Exists(urlFile))
            {
                string url = File.ReadAllText(urlFile, Encoding.UTF8).Trim();
                if (!string.IsNullOrWhiteSpace(url))
                {
                    string json = GameEventHttp.Get(url, timeout, Id);
                    return GameEventJsonParser.Parse(json, game, Id, url);
                }
            }

            // anything-ics publishes the generated JSON alongside the ICS
            // subscription. Keep this as a genuine independent fallback: it
            // does not depend on PRTS, gamecal, or the official announcement
            // merger. The proxy endpoint is tried only when the primary
            // release host is unavailable (useful on networks that cannot
            // reach github.io-backed services).
            GameProviderException last = null;
            foreach (string url in new[] { DefaultReleaseUrl, ProxyReleaseUrl })
            {
                try
                {
                    string json = GameEventHttp.Get(url, timeout, Id);
                    List<GameEvent> events = GameEventJsonParser.Parse(json, game, Id, url);
                    if (events.Count > 0) return events;
                    return events;
                }
                catch (GameProviderException ex)
                {
                    last = ex;
                    AppDiagnostics.Log("anything-ics endpoint unavailable: " + url + " " + ex.Message);
                }
            }
            throw last ?? new GameProviderException(GameProviderErrorKind.NoData, Id, "未找到 anything-ics 的 ark-event.json");
        }
    }

    public sealed class BlueArchiveProvider : GameEventProvider
    {
        public string Id { get { return "bluearchive-schaledb"; } }

        public bool Supports(string game) { return string.Equals(game, GameIds.BlueArchive, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            string eventsUrl = "https://schaledb.com/data/cn/events.json";
            string namesUrl = "https://schaledb.com/data/cn/localization.json";
            string eventsJson = GameEventHttp.Get(eventsUrl, options == null ? 9000 : options.TimeoutMilliseconds, Id);
            string namesJson = GameEventHttp.Get(namesUrl, options == null ? 9000 : options.TimeoutMilliseconds, Id);
            return BlueArchiveScheduleParser.Parse(eventsJson, namesJson, game,
                options == null ? "CN" : options.Server, Id, eventsUrl);
        }
    }

    public sealed class BlueArchiveOfficialProvider : GameEventProvider
    {
        public string Id { get { return "bluearchive-official"; } }

        public bool Supports(string game) { return string.Equals(game, GameIds.BlueArchive, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            if (options != null && !string.Equals(options.Server, "CN", StringComparison.OrdinalIgnoreCase)) return new List<GameEvent>();
            string url = "https://bluearchive-cn.com/api/news/list?pageIndex=1&pageNum=30&type=4";
            string body = GameEventHttp.Get(url, options == null ? 9000 : options.TimeoutMilliseconds, Id);
            return BlueArchiveOfficialParser.Parse(body, game, Id, url);
        }
    }

    internal static class BlueArchiveScheduleParser
    {
        public static List<GameEvent> Parse(string eventsJson, string namesJson, string game, string server, string source, string sourceUrl)
        {
            object root;
            object namesRoot;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                root = serializer.DeserializeObject(eventsJson);
                namesRoot = serializer.DeserializeObject(namesJson);
            }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.ParseError, source, "蔚蓝档案数据解析失败", ex);
            }
            IDictionary<string, object> rootMap = root as IDictionary<string, object>;
            if (rootMap == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "蔚蓝档案响应缺少 Events");
            IDictionary<string, object> names = FindMap(namesRoot, "EventName");
            object listValue;
            if (!rootMap.TryGetValue("Events", out listValue))
                rootMap.TryGetValue("events", out listValue);
            System.Collections.IEnumerable list = listValue as System.Collections.IEnumerable;
            if (list == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "蔚蓝档案响应缺少 Events");

            List<GameEvent> events = new List<GameEvent>();
            foreach (object value in list)
            {
                IDictionary<string, object> item = value as IDictionary<string, object>;
                if (item == null) continue;
                int id = ToInt(itemValue(item, "Id"));
                string title = LookupName(names, id);
                if (string.IsNullOrWhiteSpace(title)) title = "活动 #" + id;
                foreach (KeyValuePair<string, object> variant in item)
                {
                    IDictionary<string, object> dates = variant.Value as IDictionary<string, object>;
                    if (dates == null) continue;
                    DateTime? start = UnixDate(FindServerValue(dates, "EventOpen", server));
                    DateTime? end = UnixDate(FindServerValue(dates, "EventClose", server));
                    if (!start.HasValue || !end.HasValue || end.Value < start.Value) continue;
                    string suffix = string.Equals(variant.Key, "Original", StringComparison.OrdinalIgnoreCase) ? string.Empty : " · " + variant.Key;
                    events.Add(new GameEvent
                    {
                        Id = "ba:" + id + ":" + variant.Key,
                        Game = game,
                        Server = string.IsNullOrWhiteSpace(server) ? "CN" : server,
                        Title = title + suffix,
                        Category = GameEventCategories.Event,
                        StartAt = start,
                        EndAt = end,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = source,
                        SourceUrl = sourceUrl
                    });
                }
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
            if (normalized.Count == 0) throw new GameProviderException(GameProviderErrorKind.NoData, source, "蔚蓝档案没有可显示的活动");
            return normalized;
        }

        private static object itemValue(IDictionary<string, object> map, string key)
        {
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        private static IDictionary<string, object> FindMap(object value, string key)
        {
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map == null) return null;
            object found;
            if (map.TryGetValue(key, out found)) return found as IDictionary<string, object>;
            foreach (object child in map.Values)
            {
                IDictionary<string, object> result = FindMap(child, key);
                if (result != null) return result;
            }
            return null;
        }

        private static string LookupName(IDictionary<string, object> names, int id)
        {
            if (names == null) return string.Empty;
            object value;
            if (names.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out value))
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.Empty;
        }

        private static object FindServerValue(IDictionary<string, object> map, string prefix, string server)
        {
            string suffix = string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase) ? "Jp" :
                (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase) ? "Global" : "Cn");
            object value = itemValue(map, prefix + suffix);
            if (value != null) return value;
            // CN is the only complete schedule in some older records.
            return itemValue(map, prefix + "Cn");
        }

        private static int ToInt(object value)
        {
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static DateTime? UnixDate(object value)
        {
            if (value == null) return null;
            long seconds;
            try { seconds = Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return null; }
            if (seconds <= 0) return null;
            return DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
        }
    }

    internal sealed class ArknightsPrtsCapabilities
    {
        public bool SiteInfo { get; set; }
        public bool Parse { get; set; }
        public bool Revisions { get; set; }
        public bool Ask { get; set; }
        public bool CargoQuery { get; set; }

        public bool CoreApiAvailable
        {
            get { return SiteInfo && (Parse || Revisions); }
        }

        public string ToDisplayString()
        {
            return "siteinfo=" + OnOff(SiteInfo) +
                ", parse=" + OnOff(Parse) +
                ", revisions=" + OnOff(Revisions) +
                ", ask=" + OnOff(Ask) +
                ", cargoquery=" + OnOff(CargoQuery) +
                ", core=" + OnOff(CoreApiAvailable);
        }

        private static string OnOff(bool value) { return value ? "yes" : "no"; }
    }

    internal static class ArknightsPrtsApi
    {
        private const string ApiBase = "https://prts.wiki/api.php";
        private const string ActivityPage = "活动一览";

        public static ArknightsPrtsCapabilities Probe(int timeout, string providerId)
        {
            ArknightsPrtsCapabilities result = new ArknightsPrtsCapabilities();
            string ignored;
            result.SiteInfo = TryEndpoint(BuildUrl("action=query&meta=siteinfo&format=json&origin=*"), timeout, providerId, out ignored);
            result.Parse = TryEndpoint(BuildUrl("action=parse&page=" + Encode(ActivityPage) + "&prop=wikitext&format=json&origin=*"), timeout, providerId, out ignored);
            result.Revisions = TryEndpoint(BuildUrl("action=query&prop=revisions&titles=" + Encode(ActivityPage) + "&rvprop=content&rvslots=main&format=json&origin=*"), timeout, providerId, out ignored);
            result.Ask = TryEndpoint(BuildUrl("action=ask&query=" + Encode("[[Category:活动]]|limit=1") + "&format=json&origin=*"), timeout, providerId, out ignored);
            result.CargoQuery = TryEndpoint(BuildUrl("action=cargoquery&tables=" + Encode("活动") + "&fields=_pageName&limit=1&format=json&origin=*"), timeout, providerId, out ignored);
            return result;
        }

        public static List<GameEvent> FetchCoreEvents(string game, int timeout, string source, ArknightsPrtsCapabilities capabilities)
        {
            List<GameEvent> events = new List<GameEvent>();
            string activityWikitext = string.Empty;
            if (capabilities.Parse)
            {
                string url = BuildUrl("action=parse&page=" + Encode(ActivityPage) + "&prop=wikitext&format=json&origin=*");
                string body = GameEventHttp.Get(url, timeout, source);
                string wikitext = ArknightsPrtsJson.FindWikitext(body);
                activityWikitext = wikitext;
                AddFromWikitext(events, wikitext, game, source, url);
            }
            if (capabilities.Revisions)
            {
                // Use search/query as a capability-checked discovery step, but
                // only parse the three schedule pages whose table semantics we
                // understand. Fetching arbitrary announcement pages produces
                // rows such as “开放时间：” without an activity title.
                if (!capabilities.Ask)
                {
                    try { QueryActivityTitles(timeout, source); }
                    catch (GameProviderException ex) { AppDiagnostics.Log("Arknights PRTS search query unavailable: " + ex.Message); }
                }
                foreach (string title in new[] { ActivityPage, "卡池一览", "保全派驻" })
                {
                    string url = BuildUrl("action=query&prop=revisions&titles=" + Encode(title) + "&rvprop=content&rvslots=main&format=json&origin=*");
                    try
                    {
                        string body = GameEventHttp.Get(url, timeout, source);
                        string wikitext = ArknightsPrtsJson.FindWikitext(body);
                        if (string.Equals(title, ActivityPage, StringComparison.OrdinalIgnoreCase)) activityWikitext = wikitext;
                        AddFromWikitext(events, wikitext, game, source, url);
                    }
                    catch (GameProviderException ex)
                    {
                        AppDiagnostics.Log("Arknights PRTS revision page failed title=" + title + " error=" + ex.Message);
                    }
                }
            }
            if (capabilities.Ask)
            {
                try
                {
                    List<GameEvent> askEvents = FetchAskEvents(game, timeout, source);
                    events.AddRange(askEvents);
                    AppDiagnostics.Log("Arknights PRTS ASK returned " + askEvents.Count + " explicit deadlines.");
                }
                catch (GameProviderException ex)
                {
                    AppDiagnostics.Log("Arknights PRTS ASK unavailable: " + ex.Message);
                }
            }
            if (!string.IsNullOrWhiteSpace(activityWikitext))
            {
                try
                {
                    List<GameEvent> deepEvents = FetchDeepActivityEvents(
                        activityWikitext, game, timeout, source, capabilities.Revisions, capabilities.Parse);
                    events.AddRange(deepEvents);
                    AppDiagnostics.Log("Arknights PRTS deep activity pages returned " + deepEvents.Count + " deadlines.");
                }
                catch (GameProviderException ex)
                {
                    // Detail-page crawling is an enhancement. A failure here
                    // must not discard the reliable card-pool data already
                    // collected from the core pages.
                    AppDiagnostics.Log("Arknights PRTS deep activity crawl unavailable: " + ex.Message);
                }
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, source, ApiBase, DateTime.Now);
            if (normalized.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, source, "PRTS 核心 API 没有解析出带时间活动");
            return normalized;
        }

        private static List<GameEvent> FetchAskEvents(string game, int timeout, string source)
        {
            string since = DateTime.Now.AddYears(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string query = "[[分类:有活动信息的页面]][[活动开始时间cn::>>" + since + "]]" +
                "|?名称|?分类|?活动开始时间#ISO|?活动结束时间#ISO|?兑换结束时间#ISO|?官网链接" +
                "|sort=活动开始时间|order=desc|limit=200";
            string url = BuildUrl("action=ask&query=" + Encode(query) + "&format=json&origin=*");
            string body = GameEventHttp.Get(url, timeout, source);
            if (ArknightsPrtsJson.HasApiError(body))
                throw new GameProviderException(GameProviderErrorKind.ProviderUnavailable, source, "PRTS ASK 返回错误");
            List<GameEvent> events = ArknightsPrtsAskParser.Parse(body, game, source, "https://prts.wiki/w/");
            return GameEventNormalizer.Normalize(events, game, source, "https://prts.wiki/w/", DateTime.Now);
        }

        private static List<GameEvent> FetchDeepActivityEvents(string activityWikitext, string game, int timeout,
            string source, bool canUseRevisions, bool canUseParse)
        {
            DateTime now = DateTime.Now;
            List<ArknightsActivityLinkCandidate> candidates = ArknightsPrtsActivityLinkParser.Parse(
                activityWikitext, now, now.AddDays(-180), now.AddDays(120));
            // The overview contains a long historical list. Current rows are
            // crawled first, then the nearest recent rows. This keeps a refresh
            // bounded while still following the pages that can provide dates.
            candidates = candidates
                .OrderByDescending(delegate(ArknightsActivityLinkCandidate item) { return item.IsOngoing; })
                .ThenBy(delegate(ArknightsActivityLinkCandidate item) { return Math.Abs((item.StartAt - now).TotalDays); })
                .Take(8)
                .ToList();
            if (candidates.Count > 0)
                AppDiagnostics.Log("Arknights PRTS activity link candidates=" + candidates.Count +
                    " titles=" + string.Join(",", candidates.Select(delegate(ArknightsActivityLinkCandidate item)
                    { return item.Title; }).ToArray()));

            List<GameEvent> events = new List<GameEvent>();
            int detailTimeout = Math.Max(1800, Math.Min(timeout, 3500));
            foreach (ArknightsActivityLinkCandidate candidate in candidates)
            {
                string pageUrl;
                try
                {
                    string detailWikitext = FetchPageWikitext(candidate.Title, detailTimeout, source,
                        canUseRevisions, canUseParse, out pageUrl);
                    List<GameEvent> parsed = ArknightsPrtsActivityDetailParser.Parse(
                        detailWikitext, candidate.Title, game, source, pageUrl, candidate.StartAt.Year);
                    AppDiagnostics.Log("Arknights PRTS activity detail parsed title=" + candidate.Title +
                        " chars=" + detailWikitext.Length + " events=" + parsed.Count);
                    events.AddRange(parsed);

                }
                catch (GameProviderException ex)
                {
                    AppDiagnostics.Log("Arknights PRTS activity detail failed title=" + candidate.Title +
                        " error=" + ex.Message);
                }
            }
            return GameEventNormalizer.Normalize(events, game, source, ApiBase, DateTime.Now);
        }

        private static IEnumerable<string> ExtractOfficialUrls(string wikitext)
        {
            MatchCollection matches = Regex.Matches(wikitext ?? string.Empty,
                @"https?://(?:www\.)?ak\.hypergryph\.com/[^\s\]|<>]+", RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                string value = match.Value.TrimEnd('.', ',', ';', '，', '。', ')', '）');
                if (value.IndexOf("/news/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("/is/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf("/ra/", StringComparison.OrdinalIgnoreCase) >= 0)
                    yield return value;
            }
        }

        private static string FetchPageWikitext(string title, int timeout, string source,
            bool canUseRevisions, bool canUseParse, out string sourceUrl)
        {
            List<string> urls = new List<string>();
            if (canUseRevisions)
                urls.Add(BuildUrl("action=query&prop=revisions&titles=" + Encode(title) +
                    "&rvprop=content&rvslots=main&format=json&origin=*"));
            if (canUseParse)
                urls.Add(BuildUrl("action=parse&page=" + Encode(title) +
                    "&prop=wikitext&format=json&origin=*"));
            GameProviderException last = null;
            foreach (string url in urls)
            {
                try
                {
                    string wikitext = ArknightsPrtsJson.FindWikitext(GameEventHttp.Get(url, timeout, source));
                    if (!string.IsNullOrWhiteSpace(wikitext))
                    {
                        sourceUrl = "https://prts.wiki/w/" + Uri.EscapeDataString(title ?? string.Empty);
                        return wikitext;
                    }
                    last = new GameProviderException(GameProviderErrorKind.NoData, source,
                        "PRTS 活动详情页没有 wikitext");
                }
                catch (GameProviderException ex) { last = ex; }
            }
            sourceUrl = "https://prts.wiki/w/" + Uri.EscapeDataString(title ?? string.Empty);
            throw last ?? new GameProviderException(GameProviderErrorKind.ProviderUnavailable, source,
                "PRTS 活动详情页不可用");
        }

        private static List<string> QueryActivityTitles(int timeout, string source)
        {
            string url = BuildUrl("action=query&list=search&srsearch=" + Encode("活动") + "&srnamespace=0&srlimit=10&format=json&origin=*");
            string body = GameEventHttp.Get(url, timeout, source);
            List<string> titles = new List<string>();
            IDictionary<string, object> root = DeserializeMap(body);
            IDictionary<string, object> query = GetMap(root, "query");
            System.Collections.IEnumerable rows = GetValue(query, "search") as System.Collections.IEnumerable;
            if (rows != null)
                foreach (object value in rows)
                {
                    string title = GetString(value as IDictionary<string, object>, "title");
                    if (!string.IsNullOrWhiteSpace(title) && !titles.Contains(title, StringComparer.OrdinalIgnoreCase)) titles.Add(title);
                }
            return titles;
        }

        private static void AddFromWikitext(List<GameEvent> target, string wikitext, string game, string source, string sourceUrl)
        {
            if (string.IsNullOrWhiteSpace(wikitext)) return;
            List<GameEvent> parsed = ArknightsWikitextEventParser.Parse(wikitext, game, source, sourceUrl);
            AppDiagnostics.Log("Arknights PRTS page parsed source=" + sourceUrl + " chars=" + wikitext.Length + " events=" + parsed.Count);
            target.AddRange(parsed);
        }

        private static bool TryEndpoint(string url, int timeout, string providerId, out string body)
        {
            body = string.Empty;
            try
            {
                body = GameEventHttp.Get(url, timeout, providerId);
                if (ArknightsPrtsJson.HasApiError(body))
                {
                    AppDiagnostics.Log("Arknights PRTS capability rejected " + ActionName(url));
                    return false;
                }
                return true;
            }
            catch (GameProviderException ex)
            {
                AppDiagnostics.Log("Arknights PRTS capability failed " + ActionName(url) + ": " + ex.Message);
                return false;
            }
        }

        private static string ActionName(string url)
        {
            Match match = Regex.Match(url ?? string.Empty, @"(?:^|&)action=([^&]+)", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : url;
        }

        private static string BuildUrl(string query) { return ApiBase + "?" + query; }
        private static string Encode(string value) { return Uri.EscapeDataString(value ?? string.Empty); }

        private static IDictionary<string, object> DeserializeMap(string json)
        {
            try { return new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch { return null; }
        }

        private static IDictionary<string, object> GetMap(IDictionary<string, object> map, string key)
        {
            return GetValue(map, key) as IDictionary<string, object>;
        }

        private static object GetValue(IDictionary<string, object> map, string key)
        {
            if (map == null) return null;
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        private static string GetString(IDictionary<string, object> map, string key)
        {
            object value = GetValue(map, key);
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }

    internal static class ArknightsPrtsJson
    {
        public static bool HasApiError(string json)
        {
            try
            {
                IDictionary<string, object> map = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>;
                return map != null && map.ContainsKey("error");
            }
            catch { return false; }
        }

        public static string FindWikitext(string json)
        {
            object root;
            try { root = new JavaScriptSerializer().DeserializeObject(json); }
            catch { return string.Empty; }
            return FindString(root, new[] { "wikitext", "content", "*" });
        }

        private static string FindString(object value, IEnumerable<string> preferredKeys)
        {
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map != null)
            {
                foreach (string key in preferredKeys)
                    foreach (KeyValuePair<string, object> pair in map)
                        if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && pair.Value is string)
                            return Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                foreach (object child in map.Values)
                {
                    string found = FindString(child, preferredKeys);
                    if (!string.IsNullOrWhiteSpace(found)) return found;
                }
            }
            else
            {
                System.Collections.IEnumerable list = value as System.Collections.IEnumerable;
                if (list != null && !(value is string))
                    foreach (object child in list)
                    {
                        string found = FindString(child, preferredKeys);
                        if (!string.IsNullOrWhiteSpace(found)) return found;
                    }
            }
            return string.Empty;
        }
    }

    internal static class ArknightsPrtsAskParser
    {
        public static List<GameEvent> Parse(string json, string game, string source, string sourceUrlBase)
        {
            IDictionary<string, object> root = DeserializeMap(json);
            IDictionary<string, object> query = GetMap(root, "query");
            IDictionary<string, object> results = GetMap(query, "results");
            if (results == null)
                throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "PRTS ASK 响应缺少 results");

            List<GameEvent> events = new List<GameEvent>();
            foreach (KeyValuePair<string, object> result in results)
            {
                IDictionary<string, object> row = result.Value as IDictionary<string, object>;
                if (row == null) continue;
                IDictionary<string, object> printouts = GetMap(row, "printouts");
                string title = FirstProperty(printouts, "名称") ?? result.Key;
                title = CleanTitle(title);
                if (string.IsNullOrWhiteSpace(title)) continue;
                DateTime? start = ParseDate(FirstProperty(printouts, "活动开始时间cn", "活动开始时间"), false);
                DateTime? end = ParseDate(FirstProperty(printouts, "活动结束时间cn", "活动结束时间"), true);
                DateTime? exchangeEnd = ParseDate(FirstProperty(printouts, "兑换结束时间cn", "兑换结束时间"), true);
                string category = CategoryForTitle(title);
                string pageUrl = sourceUrlBase + Uri.EscapeDataString(result.Key ?? title);
                if (end.HasValue)
                {
                    events.Add(new GameEvent
                    {
                        Game = game,
                        Server = "CN",
                        Title = title,
                        Category = category,
                        StartAt = start,
                        EndAt = end,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = source,
                        SourceUrl = pageUrl
                    });
                }
                if (exchangeEnd.HasValue && (!end.HasValue || exchangeEnd.Value != end.Value))
                {
                    events.Add(new GameEvent
                    {
                        Game = game,
                        Server = "CN",
                        Title = title + "（活动商店）",
                        Category = GameEventCategories.Shop,
                        StartAt = start,
                        EndAt = exchangeEnd,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = source,
                        SourceUrl = pageUrl
                    });
                }
            }
            return GameEventNormalizer.Normalize(events, game, source, sourceUrlBase, DateTime.Now);
        }

        public static Dictionary<string, string> ExtractOfficialUrls(string json)
        {
            Dictionary<string, string> urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            IDictionary<string, object> root = DeserializeMap(json);
            IDictionary<string, object> query = GetMap(root, "query");
            IDictionary<string, object> results = GetMap(query, "results");
            if (results == null) return urls;
            foreach (KeyValuePair<string, object> result in results)
            {
                IDictionary<string, object> row = result.Value as IDictionary<string, object>;
                IDictionary<string, object> printouts = GetMap(row, "printouts");
                string title = CleanTitle(FirstProperty(printouts, "名称"));
                if (string.IsNullOrWhiteSpace(title)) title = CleanTitle(result.Key);
                string raw = FirstProperty(printouts, "官网链接");
                string url = NormalizeOfficialUrl(raw);
                if (!string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(url))
                    urls[GameEventIdentity.NormalizeTitle(title)] = url;
            }
            return urls;
        }

        private static IDictionary<string, object> DeserializeMap(string json)
        {
            try { return new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch (Exception ex) { throw new GameProviderException(GameProviderErrorKind.ParseError, "arknights-prts", "PRTS ASK JSON 解析失败", ex); }
        }

        private static IDictionary<string, object> GetMap(IDictionary<string, object> map, string key)
        {
            if (map == null) return null;
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                    return pair.Value as IDictionary<string, object>;
            return null;
        }

        private static string FirstProperty(IDictionary<string, object> printouts, params string[] names)
        {
            if (printouts == null) return string.Empty;
            foreach (KeyValuePair<string, object> property in printouts)
            {
                bool matches = names.Any(delegate(string name)
                {
                    return string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase) ||
                        property.Key.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
                });
                if (!matches) continue;
                string value = FirstValue(property.Value);
                if (!string.IsNullOrWhiteSpace(value)) return value;
            }
            return string.Empty;
        }

        private static string FirstValue(object value)
        {
            if (value == null) return string.Empty;
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map != null)
            {
                foreach (string key in new[] { "timestamp", "value", "fulltext", "text", "title" })
                {
                    foreach (KeyValuePair<string, object> pair in map)
                        if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && pair.Value != null)
                        {
                            string text = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrWhiteSpace(text)) return text;
                        }
                }
                return string.Empty;
            }
            System.Collections.IEnumerable list = value as System.Collections.IEnumerable;
            if (list != null && !(value is string))
                foreach (object item in list)
                {
                    string text = FirstValue(item);
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static string CleanTitle(string title)
        {
            string value = WebUtility.HtmlDecode(title ?? string.Empty);
            return GameEventText.Clean(value, 120).Trim('*', '#', ':', ';', '-', '—', ' ');
        }

        private static DateTime? ParseDate(string value, bool endOfDay)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            long unix;
            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out unix) && unix > 1000000000)
                return DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
            DateTimeOffset offset;
            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out offset)) return offset.LocalDateTime;
            DateTime date;
            if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("zh-CN"),
                DateTimeStyles.AssumeLocal, out date))
                return !value.Contains(":") && endOfDay ? date.Date.AddDays(1).AddTicks(-1) : date;
            return null;
        }

        private static string NormalizeOfficialUrl(string value)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return text;
            long id;
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id > 0)
                return "https://ak.hypergryph.com/news/" + id.ToString(CultureInfo.InvariantCulture) + ".html";
            return string.Empty;
        }

        private static string CategoryForTitle(string title)
        {
            if ((title ?? string.Empty).IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (title ?? string.Empty).IndexOf("寻访", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (title ?? string.Empty).IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0)
                return GameEventCategories.Banner;
            return GameEventCategories.Event;
        }
    }

    internal sealed class ArknightsActivityLinkCandidate
    {
        public string Title { get; set; }
        public DateTime StartAt { get; set; }
        public bool IsOngoing { get; set; }
    }

    /// <summary>
    /// The overview table has a start date and a link to the activity page,
    /// but usually no end date. This parser extracts only recent/current
    /// linked pages so the detail crawler can look for a real deadline.
    /// </summary>
    internal static class ArknightsPrtsActivityLinkParser
    {
        private static readonly Regex StartDate = new Regex(
            @"(?<date>\d{4}[./-]\d{1,2}[./-]\d{1,2}\s+\d{1,2}:\d{2}|\d{4}年\d{1,2}月\d{1,2}日\s*\d{1,2}:\d{2})",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex WikiLink = new Regex(
            @"\[\[(?<target>[^\]|]+)(?:\|(?<label>[^\]]+))?\]\]",
            RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex PageTemplate = new Regex(
            @"\{\{[^{}]*(?:活动页面|活动链接|页面)[^{}|]*\|\s*(?<title>[^}|]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<ArknightsActivityLinkCandidate> Parse(string wikitext, DateTime now,
            DateTime lowerBound, DateTime upperBound)
        {
            string[] lines = (wikitext ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            Dictionary<string, ArknightsActivityLinkCandidate> unique =
                new Dictionary<string, ArknightsActivityLinkCandidate>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < lines.Length; index++)
            {
                Match dateMatch = StartDate.Match(lines[index]);
                if (!dateMatch.Success) continue;
                DateTime start;
                if (!TryParseStart(dateMatch.Groups["date"].Value, out start) ||
                    start < lowerBound || start > upperBound) continue;

                string context = JoinContext(lines, index, 4);
                string title = ExtractTitle(lines, index, dateMatch.Groups["date"].Value);
                if (string.IsNullOrWhiteSpace(title)) continue;
                string key = GameEventIdentity.NormalizeTitle(title);
                if (string.IsNullOrWhiteSpace(key)) continue;
                ArknightsActivityLinkCandidate candidate;
                if (!unique.TryGetValue(key, out candidate))
                {
                    candidate = new ArknightsActivityLinkCandidate
                    {
                        Title = title,
                        StartAt = start,
                        IsOngoing = context.IndexOf("进行中", StringComparison.OrdinalIgnoreCase) >= 0
                    };
                    unique.Add(key, candidate);
                }
                else if (context.IndexOf("进行中", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    candidate.IsOngoing = true;
                }
            }
            return unique.Values.ToList();
        }

        private static string ExtractTitle(string[] lines, int dateIndex, string dateText)
        {
            // Prefer links on/after the date cell; the first one is the
            // activity page, while later links are usually its category.
            for (int offset = 0; offset <= 4; offset++)
            {
                int lineIndex = dateIndex + offset;
                if (lineIndex >= lines.Length) break;
                string line = lines[lineIndex];
                if (offset == 0) line = line.Replace(dateText, string.Empty);
                string title = FirstCandidate(WikiLink.Matches(line));
                if (!string.IsNullOrWhiteSpace(title)) return title;
                Match template = PageTemplate.Match(line);
                if (template.Success)
                {
                    title = CleanTitle(template.Groups["title"].Value);
                    if (!string.IsNullOrWhiteSpace(title)) return title;
                }
            }
            for (int offset = 1; offset <= 3; offset++)
            {
                int lineIndex = dateIndex - offset;
                if (lineIndex < 0) break;
                string title = FirstCandidate(WikiLink.Matches(lines[lineIndex]));
                if (!string.IsNullOrWhiteSpace(title)) return title;
            }
            return string.Empty;
        }

        private static string FirstCandidate(MatchCollection matches)
        {
            foreach (Match match in matches)
            {
                string target = match.Groups["target"].Value.Trim();
                string label = match.Groups["label"].Success ? match.Groups["label"].Value : target;
                if (target.IndexOf(':') == 0 || target.StartsWith("分类:", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("文件:", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("File:", StringComparison.OrdinalIgnoreCase)) continue;
                string title = CleanTitle(label);
                if (IsExcluded(title, target)) continue;
                return title;
            }
            return string.Empty;
        }

        private static string CleanTitle(string value)
        {
            string title = GameEventText.Clean(value, 120).Trim('*', '#', ':', ';', '-', '—', ' ');
            int hash = title.IndexOf('#');
            if (hash >= 0) title = title.Substring(0, hash).Trim();
            return title;
        }

        private static bool IsExcluded(string title, string target)
        {
            if (string.IsNullOrWhiteSpace(title)) return true;
            string value = (title + " " + target).Trim();
            string[] excluded =
            {
                "活动一览", "活动页面", "活动分类", "官网公告", "进行中", "其他活动", "支线故事",
                "故事集", "登录活动", "网页活动", "主线", "集成战略", "合作活动", "危机合约",
                "纪念活动", "生息演算", "活动公告"
            };
            foreach (string item in excluded)
                if (string.Equals(title, item, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(target, item, StringComparison.OrdinalIgnoreCase)) return true;
            return value.IndexOf("活动名称", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string JoinContext(string[] lines, int index, int radius)
        {
            StringBuilder builder = new StringBuilder();
            int start = Math.Max(0, index - 1);
            int end = Math.Min(lines.Length - 1, index + radius);
            for (int i = start; i <= end; i++) builder.Append(' ').Append(lines[i]);
            return builder.ToString();
        }

        private static bool TryParseStart(string value, out DateTime date)
        {
            string normalized = (value ?? string.Empty).Replace('年', '-').Replace('月', '-').Replace('日', ' ')
                .Replace('.', '-').Replace('/', '-').Trim();
            return DateTime.TryParse(normalized, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date) ||
                DateTime.TryParse(normalized, CultureInfo.GetCultureInfo("zh-CN"),
                    DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date);
        }
    }

    /// <summary>
    /// Activity detail pages and their announcement sections often contain
    /// explicit ranges such as “活动时间” or “活动商店开放时间”. Parse those
    /// ranges with the activity page title as the stable task name.
    /// </summary>
    internal static class ArknightsPrtsActivityDetailParser
    {
        private const string DateTokenPattern =
            @"(?:(?:\d{4}[./-])?\d{1,2}[./-]\d{1,2}|(?:\d{4}年)?\d{1,2}月\d{1,2}日)\s*(?:\d{1,2}\s*:\s*\d{2})?";
        private static readonly Regex Range = new Regex(
            @"(?<start>" + DateTokenPattern + @")\s*(?:<br\s*/?>\s*)?(?:至|~|～|—|–|-)\s*(?:<br\s*/?>\s*)?(?<end>" + DateTokenPattern + @")",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SingleDeadline = new Regex(
            @"(?<label>活动结束时间|结束时间|截止时间|奖励领取结束时间|领取结束时间|兑换结束时间|商店结束时间)\s*[:：]?\s*(?<date>" + DateTokenPattern + @")",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<GameEvent> Parse(string wikitext, string pageTitle, string game, string source,
            string sourceUrl, int referenceYear)
        {
            List<GameEvent> events = new List<GameEvent>();
            string[] lines = (wikitext ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            for (int index = 0; index < lines.Length; index++)
            {
                string context = Context(lines, index);
                if (!HasScheduleLabel(context)) continue;
                string classificationContext = HasScheduleLabel(lines[index]) ? lines[index] : context;
                foreach (Match range in Range.Matches(lines[index]))
                {
                    DateTime start;
                    DateTime end;
                    if (!TryParseDate(range.Groups["start"].Value, referenceYear, false, out start) ||
                        !TryParseDate(range.Groups["end"].Value, referenceYear, true, out end)) continue;
                    if (end < start) end = end.AddYears(1);
                    string category;
                    string title = BuildTitle(pageTitle, classificationContext, out category);
                    events.Add(new GameEvent
                    {
                        Game = game,
                        Server = "CN",
                        Title = title,
                        Category = category,
                        StartAt = start,
                        EndAt = end,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = source,
                        SourceUrl = sourceUrl
                    });
                }
                foreach (Match deadline in SingleDeadline.Matches(lines[index]))
                {
                    DateTime end;
                    if (!TryParseDate(deadline.Groups["date"].Value, referenceYear, true, out end)) continue;
                    string category;
                    string title = BuildTitle(pageTitle, classificationContext, out category);
                    events.Add(new GameEvent
                    {
                        Game = game,
                        Server = "CN",
                        Title = title,
                        Category = category,
                        EndAt = end,
                        EndKind = GameEventTimeCertainty.Explicit,
                        Source = source,
                        SourceUrl = sourceUrl
                    });
                }
            }
            return GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
        }

        private static bool HasScheduleLabel(string context)
        {
            string[] labels =
            {
                "活动时间", "活动期间", "开放时间", "开启时间", "关卡开放", "商店开放",
                "兑换所开放", "领取结束", "奖励结束", "结束时间", "截止时间"
            };
            foreach (string label in labels)
                if (context.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string BuildTitle(string pageTitle, string context, out string category)
        {
            category = GameEventCategories.Event;
            if (context.IndexOf("商店", StringComparison.OrdinalIgnoreCase) >= 0 ||
                context.IndexOf("兑换所", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                category = GameEventCategories.Shop;
                return pageTitle + "（活动商店）";
            }
            if (context.IndexOf("领取", StringComparison.OrdinalIgnoreCase) >= 0 ||
                context.IndexOf("奖励", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                category = GameEventCategories.Claim;
                return pageTitle + "（奖励领取）";
            }
            if (context.IndexOf("关卡", StringComparison.OrdinalIgnoreCase) >= 0 ||
                context.IndexOf("作战", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                category = GameEventCategories.Stage;
                return pageTitle + "（关卡）";
            }
            return pageTitle;
        }

        private static string Context(string[] lines, int index)
        {
            StringBuilder builder = new StringBuilder();
            // Keep the next row out of the context: adjacent rows may contain
            // a shop or reward deadline and would otherwise relabel the main
            // activity range as a sub-deadline.
            for (int i = Math.Max(0, index - 1); i <= index; i++)
                builder.Append(' ').Append(lines[i]);
            return builder.ToString();
        }

        private static bool TryParseDate(string value, int referenceYear, bool endOfDay, out DateTime date)
        {
            Match match = Regex.Match(value ?? string.Empty,
                @"(?:(?<year>\d{4})\s*(?:年|[-/.]))?(?<month>\d{1,2})\s*(?:月|[-/.])(?<day>\d{1,2})\s*(?:日)?\s*(?:(?<hour>\d{1,2})\s*:\s*(?<minute>\d{2}))?",
                RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                date = DateTime.MinValue;
                return false;
            }
            try
            {
                int year = match.Groups["year"].Success ? int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture) : referenceYear;
                int month = int.Parse(match.Groups["month"].Value, CultureInfo.InvariantCulture);
                int day = int.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture);
                int hour = match.Groups["hour"].Success ? int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture) : (endOfDay ? 23 : 0);
                int minute = match.Groups["minute"].Success ? int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture) : (endOfDay ? 59 : 0);
                date = new DateTime(year, month, day, hour, minute, endOfDay && !match.Groups["hour"].Success ? 59 : 0);
                if (endOfDay && !match.Groups["hour"].Success) date = date.Date.AddDays(1).AddTicks(-1);
                return true;
            }
            catch
            {
                date = DateTime.MinValue;
                return false;
            }
        }
    }

    internal static class ArknightsOfficialArticleParser
    {
        public static List<GameEvent> Parse(string html, string pageTitle, string game, string source,
            string sourceUrl, int referenceYear)
        {
            string text = WebUtility.HtmlDecode(html ?? string.Empty);
            text = Regex.Replace(text, @"<(script|style)\b[^>]*>.*?</\1>", " ",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, @"<\s*(br|/p|/div|/li|/h[1-6])\s*/?>", "\n",
                RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<[^>]+>", " ", RegexOptions.Singleline);
            text = text.Replace("\\n", "\n").Replace("\\r", " ");
            return ArknightsPrtsActivityDetailParser.Parse(text, pageTitle, game, source, sourceUrl, referenceYear);
        }
    }

    internal static class ArknightsWikitextEventParser
    {
        private static readonly Regex Template = new Regex(@"\{\{(?<body>[^{}]{0,5000})\}\}", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Field = new Regex(@"(?:^|\|)\s*(?<key>[^=|\r\n]+?)\s*=\s*(?<value>.*?)(?=\||$)", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Range = new Regex(@"(?<start>(?:\d{4}[./-]\d{1,2}[./-]\d{1,2}|\d{4}年\d{1,2}月\d{1,2}日|\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)\s*(?:至|~|～|—|–|-)\s*(?:<br\s*/?>\s*)*(?<end>(?:\d{4}[./-]\d{1,2}[./-]\d{1,2}|\d{4}年\d{1,2}月\d{1,2}日|\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<GameEvent> Parse(string wikitext, string game, string source, string sourceUrl)
        {
            List<GameEvent> events = new List<GameEvent>();
            foreach (Match match in Template.Matches(wikitext ?? string.Empty))
            {
                Dictionary<string, string> fields = ReadFields(match.Groups["body"].Value);
                string title = First(fields, "活动名称", "名称", "标题", "寻访名称", "卡池名称", "卡池", "title", "name");
                string startText = First(fields, "开始时间", "开始日期", "开始", "开放时间", "起始时间", "open_time", "start", "starttime", "open");
                string endText = First(fields, "结束时间", "结束日期", "结束", "截止时间", "到期时间", "关闭时间", "end", "endtime", "close");
                DateTime start;
                DateTime end;
                if (string.IsNullOrWhiteSpace(title) || !TryDate(startText, false, out start) || !TryDate(endText, true, out end) || end < start) continue;
                events.Add(new GameEvent
                {
                    Game = game,
                    Server = "CN",
                    Title = title,
                    Category = CategoryForTitle(title),
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = source,
                    SourceUrl = sourceUrl
                });
            }
            // Some pages are plain tables rather than event templates. Parse
            // complete ranges there as a conservative secondary route.
            string[] lines = (wikitext ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index];
                Match range = Range.Match(line);
                if (!range.Success) continue;
                DateTime start;
                DateTime end;
                if (!TryDate(range.Groups["start"].Value, false, out start) || !TryDate(range.Groups["end"].Value, true, out end) || end < start) continue;
                // PRTS table markup puts the activity link on the row above
                // the date cell (the date itself may span a `<br/>`). Include
                // that preceding cell when extracting the title.
                string context = (index > 0 ? lines[index - 1] + " | " : string.Empty) + line;
                string title = ExtractTitle(context, range.Value);
                if (string.IsNullOrWhiteSpace(title)) continue;
                events.Add(new GameEvent
                {
                    Game = game,
                    Server = "CN",
                    Title = title,
                    Category = CategoryForTitle(title),
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = source,
                    SourceUrl = sourceUrl
                });
            }
            return GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
        }

        private static Dictionary<string, string> ReadFields(string body)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Field.Matches(body ?? string.Empty))
            {
                string key = GameEventText.Clean(match.Groups["key"].Value, 80).Trim();
                string value = GameEventText.Clean(match.Groups["value"].Value, 240).Trim();
                if (!string.IsNullOrWhiteSpace(key) && !fields.ContainsKey(key)) fields.Add(key, value);
            }
            return fields;
        }

        private static string First(Dictionary<string, string> fields, params string[] keys)
        {
            foreach (string key in keys)
            {
                string value;
                if (fields.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value)) return value;
            }
            return string.Empty;
        }

        private static bool TryDate(string value, bool endOfDay, out DateTime date)
        {
            string text = GameEventText.Clean(value, 120).Replace("年", "-").Replace("月", "-").Replace("日", " ").Replace("/", "-").Trim();
            text = Regex.Replace(text, @"\{\{[^{}]*\}\}", string.Empty).Trim();
            string[] formats = { "yyyy-M-d H:mm", "yyyy-M-d", "M-d H:mm", "M-d", "yyyy-MM-ddTHH:mm:sszzz", "yyyy-MM-ddTHH:mm:ss" };
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date))
            {
                if (text.Length <= 5 && endOfDay) date = date.Date.AddDays(1).AddTicks(-1);
                return true;
            }
            if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("zh-CN"), DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date))
            {
                if (!text.Contains(":") && endOfDay) date = date.Date.AddDays(1).AddTicks(-1);
                return true;
            }
            date = DateTime.MinValue;
            return false;
        }

        private static string ExtractTitle(string line, string range)
        {
            string text = (line ?? string.Empty).Replace(range, string.Empty);
            MatchCollection wikiLinks = Regex.Matches(text, @"\[\[(?<target>[^\]|]+)(?:\|(?<label>[^\]]+))?\]\]");
            string fileLinkFallback = string.Empty;
            foreach (Match link in wikiLinks)
            {
                string target = link.Groups["target"].Value;
                string rawLabel = link.Groups["label"].Success ? link.Groups["label"].Value : target;
                bool isFile = target.StartsWith("文件:", StringComparison.OrdinalIgnoreCase) || target.StartsWith("File:", StringComparison.OrdinalIgnoreCase);
                if (isFile)
                {
                    Match linkTarget = Regex.Match(rawLabel, @"(?:^|\|)link=(?<name>[^|]+)", RegexOptions.IgnoreCase);
                    if (!linkTarget.Success) continue;
                    rawLabel = linkTarget.Groups["name"].Value;
                }
                string linked = GameEventText.Clean(rawLabel, 120).Trim('*', '#', ':', ';', '-', '—', ' ');
                int slash = linked.LastIndexOf('/');
                if (slash >= 0 && slash + 1 < linked.Length) linked = linked.Substring(slash + 1);
                if (linked.Length < 2 || linked.Length > 80) continue;
                if (isFile)
                {
                    if (string.IsNullOrWhiteSpace(fileLinkFallback)) fileLinkFallback = linked;
                    continue;
                }
                if (target.StartsWith("分类:", StringComparison.OrdinalIgnoreCase) ||
                    linked.IndexOf("活动名称", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    linked.IndexOf("开始", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    linked.IndexOf("结束", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    IsMetadataLabel(linked))
                    continue;
                return linked;
            }
            if (!string.IsNullOrWhiteSpace(fileLinkFallback)) return fileLinkFallback;
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
            text = Regex.Replace(text, @"\[\[(?:[^\]|]+\|)?([^\]]+)\]\]", "$1");
            text = Regex.Replace(text, @"<[^>]+>", string.Empty);
            foreach (string part in text.Split('|'))
            {
                string candidate = GameEventText.Clean(part, 120).Trim('*', '#', ':', ';', '-', '—', ' ');
                if (candidate.Length >= 2 && candidate.Length <= 80 &&
                    !Regex.IsMatch(candidate, @"^\d+(?:px)?$", RegexOptions.IgnoreCase) &&
                    candidate.IndexOf("活动名称", StringComparison.OrdinalIgnoreCase) < 0 && !IsMetadataLabel(candidate)) return candidate;
            }
            return string.Empty;
        }

        private static bool IsMetadataLabel(string value)
        {
            string text = value ?? string.Empty;
            return text.IndexOf("活动时间：", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("开放时间：", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("开启时间：", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("售卖时间：", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("贩售时间：", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("兑换所开放", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("关卡开放", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("赛季开启", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string CategoryForTitle(string title)
        {
            string value = title ?? string.Empty;
            if (value.IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("寻访", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0)
                return GameEventCategories.Banner;
            return GameEventCategories.Event;
        }
    }

    internal static class ArknightsPrtsScheduleHints
    {
        // PRTS documents the current 保全派驻 reward-cycle rule as a monthly
        // refresh at the 16th, 04:00. It is a real, documented deadline rather
        // than an arbitrary event duration, so expose the next refresh as a
        // single actionable reminder. The next cycle is computed at refresh
        // time and never duplicated for the same cycle.
        public static void Add(List<GameEvent> events, string game, string source)
        {
            if (events == null) return;
            DateTime now = DateTime.Now;
            DateTime next = new DateTime(now.Year, now.Month, 16, 4, 0, 0);
            if (next <= now) next = next.AddMonths(1);
            events.Add(new GameEvent
            {
                Id = "arknights:保全派驻:reward-cycle:" + next.ToString("yyyyMM", CultureInfo.InvariantCulture),
                Game = game,
                Server = "CN",
                Title = "保全派驻奖励周期刷新（未结算酬劳将失效）",
                Category = GameEventCategories.Event,
                EndAt = next,
                EndKind = GameEventTimeCertainty.Inferred,
                Source = source,
                SourceUrl = "https://prts.wiki/w/保全派驻"
            });
        }
    }

    internal static class ArknightsDeadlineMerger
    {
        public static List<GameEvent> Merge(List<GameEvent> prts, List<GameEvent> official, string game, string source)
        {
            List<GameEvent> rows = (prts ?? new List<GameEvent>()).Select(x => x.Clone(x.IsStale)).ToList();
            foreach (GameEvent item in official ?? new List<GameEvent>())
            {
                GameEvent copy = item.Clone(item.IsStale);
                copy.Source = "arknights-official";
                rows.Add(copy);
            }
            return GameEventNormalizer.Normalize(rows, game, source, string.Empty, DateTime.Now);
        }
    }

    internal static class ArknightsOfficialParser
    {
        private static readonly Regex ActivityBlock = new Regex(
            @"ACTIVITY"":\[(?<items>.*?)\],""NEWS""", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Item = new Regex(
            @"""cid"":""(?<id>[^""]+)"".*?""title"":""(?<title>.*?)"".*?""displayTime"":(?<time>\d+).*?""brief"":""(?<brief>.*?)""",
            RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Range = new Regex(
            @"(?<sm>\d{1,2})月(?<sd>\d{1,2})日\s*(?<sh>\d{1,2}):(?<smin>\d{2})\s*[-~～至]+\s*(?<em>\d{1,2})月(?<ed>\d{1,2})日\s*(?<eh>\d{1,2}):(?<emin>\d{2})",
            RegexOptions.Compiled);

        public static List<GameEvent> Parse(string html, string game, string source, string sourceUrl)
        {
            // Next.js embeds the payload in a quoted script string, so JSON
            // quotes arrive as \" in the HTML response.
            html = (html ?? string.Empty).Replace("\\\"", "\"");
            Match block = ActivityBlock.Match(html ?? string.Empty);
            if (!block.Success) throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "官方页面缺少活动公告");
            List<GameEvent> events = new List<GameEvent>();
            foreach (Match match in Item.Matches(block.Groups["items"].Value))
            {
                string title = WebUtility.HtmlDecode(Unescape(match.Groups["title"].Value));
                string brief = WebUtility.HtmlDecode(Unescape(match.Groups["brief"].Value));
                long unix;
                if (!long.TryParse(match.Groups["time"].Value, out unix)) continue;
                DateTime published = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
                DateTime start;
                DateTime end;
                Match range = Range.Match(brief);
                // An announcement without a confirmed range is not a
                // countdown.  Keep it out of this provider instead of
                // inventing a fourteen-day deadline from its publish time.
                if (!range.Success || !TryRange(range, published.Year, out start, out end)) continue;
                events.Add(new GameEvent
                {
                    Id = "arknights:" + match.Groups["id"].Value,
                    Game = game,
                    Server = "CN",
                    Title = title,
                    Category = title.IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("寻访", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0
                        ? GameEventCategories.Banner : GameEventCategories.Event,
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = source,
                    SourceUrl = sourceUrl
                });
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
            if (normalized.Count == 0) throw new GameProviderException(GameProviderErrorKind.NoData, source, "官方活动公告没有可显示内容");
            return normalized;
        }

        private static bool TryRange(Match match, int year, out DateTime start, out DateTime end)
        {
            try
            {
                start = new DateTime(year, int.Parse(match.Groups["sm"].Value), int.Parse(match.Groups["sd"].Value), int.Parse(match.Groups["sh"].Value), int.Parse(match.Groups["smin"].Value), 0);
                end = new DateTime(year, int.Parse(match.Groups["em"].Value), int.Parse(match.Groups["ed"].Value), int.Parse(match.Groups["eh"].Value), int.Parse(match.Groups["emin"].Value), 0);
                if (end < start) end = end.AddYears(1);
                return true;
            }
            catch { start = DateTime.MinValue; end = DateTime.MinValue; return false; }
        }

        private static string Unescape(string value)
        {
            return (value ?? string.Empty).Replace("\\\"", "\"").Replace("\\n", " ").Replace("\\r", " ").Replace("\\\\", "\\");
        }
    }

    internal static class ArknightsScheduleParser
    {
        private static readonly Regex DateRange = new Regex(
            @"(?<start>(?:\d{4}[./-]\d{1,2}[./-]\d{1,2}|\d{4}年\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)\s*(?:至|~|～|—|–|-)\s*(?<end>(?:\d{4}[./-]\d{1,2}[./-]\d{1,2}|\d{4}年\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<GameEvent> Parse(string json, string game, string source, string sourceUrl)
        {
            string wikitext = FindWikitext(json);
            if (string.IsNullOrWhiteSpace(wikitext))
                throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "PRTS 响应缺少活动表格");

            string[] lines = wikitext.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            List<GameEvent> events = new List<GameEvent>();
            for (int index = 0; index < lines.Length; index++)
            {
                Match match = DateRange.Match(lines[index]);
                if (!match.Success) continue;
                DateTime start;
                DateTime end;
                if (!TryParseExplicit(match.Groups["start"].Value, out start) || !TryParseExplicit(match.Groups["end"].Value, out end)) continue;
                string title = ExtractTitle(lines, index, match.Value);
                if (string.IsNullOrWhiteSpace(title)) continue;
                events.Add(new GameEvent
                {
                    Game = game,
                    Server = "CN",
                    Title = title,
                    Category = title.IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("寻访", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0
                        ? GameEventCategories.Banner : GameEventCategories.Event,
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = source,
                    SourceUrl = sourceUrl
                });
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
            if (normalized.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, source, "PRTS 活动表中没有可确认的带时间活动");
            return normalized;
        }

        private static string FindWikitext(string json)
        {
            object root;
            try { root = new JavaScriptSerializer().DeserializeObject(json); }
            catch (Exception ex) { throw new GameProviderException(GameProviderErrorKind.ParseError, "arknights-prts", "PRTS JSON 解析失败", ex); }
            return FindString(root, new[] { "wikitext", "content", "*" });
        }

        private static string FindString(object value, IEnumerable<string> preferredKeys)
        {
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map != null)
            {
                foreach (string key in preferredKeys)
                    foreach (KeyValuePair<string, object> pair in map)
                        if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) && pair.Value is string)
                            return Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                foreach (object child in map.Values)
                {
                    string found = FindString(child, preferredKeys);
                    if (!string.IsNullOrWhiteSpace(found)) return found;
                }
            }
            else
            {
                System.Collections.IEnumerable list = value as System.Collections.IEnumerable;
                if (list != null && !(value is string))
                    foreach (object child in list)
                    {
                        string found = FindString(child, preferredKeys);
                        if (!string.IsNullOrWhiteSpace(found)) return found;
                    }
            }
            return string.Empty;
        }

        private static bool TryParseExplicit(string value, out DateTime date)
        {
            string normalized = value.Replace('.', '-').Replace('/', '-')
                .Replace('年', '-').Replace('月', '-').Replace('日', ' ');
            if (!normalized.Contains(":") || !DateTime.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out date))
            {
                date = DateTime.MinValue;
                return false;
            }
            return true;
        }

        private static string ExtractTitle(string[] lines, int index, string dateText)
        {
            for (int offset = 0; offset <= 2; offset++)
            {
                int lineIndex = index - offset;
                if (lineIndex < 0) break;
                string line = lines[lineIndex];
                string cleaned = line.Replace(dateText, string.Empty);
                cleaned = Regex.Replace(cleaned, @"<[^>]+>", string.Empty);
                cleaned = cleaned.Replace("[[", string.Empty).Replace("]]", string.Empty).Replace("'''", string.Empty);
                string[] parts = cleaned.Split(new[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    string candidate = part.Trim().Trim('|', '!', '*', ' ', '\t', ';', ':');
                    int pipe = candidate.LastIndexOf('|');
                    if (pipe >= 0) candidate = candidate.Substring(pipe + 1).Trim();
                    if (candidate.Length >= 2 && candidate.Length <= 80 &&
                        !candidate.Contains("日期") && !candidate.Contains("开始") && !candidate.Contains("结束")) return candidate;
                }
            }
            return string.Empty;
        }
    }

    /// <summary>
    /// Parser for the read-only Markdown representation of PRTS.  PRTS often
    /// publishes only a start time and a live status; those rows are ignored
    /// here because a countdown needs a confirmed end time.  When the page
    /// includes a complete range, it is accepted just like the API response.
    /// </summary>
    internal static class ArknightsPrtsMarkdownParser
    {
        private static readonly Regex DateRange = new Regex(
            @"(?<start>\d{4}(?:[-/.]\d{1,2}[-/.]\d{1,2}|年\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)\s*(?:至|~|～|—|–|-)\s*(?<end>\d{4}(?:[-/.]\d{1,2}[-/.]\d{1,2}|年\d{1,2}月\d{1,2}日)(?:[ T]\d{1,2}:\d{2})?)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<GameEvent> Parse(string markdown, string game, string source, string sourceUrl)
        {
            List<GameEvent> events = new List<GameEvent>();
            string[] lines = (markdown ?? string.Empty).Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            foreach (string line in lines)
            {
                Match range = DateRange.Match(line);
                if (!range.Success) continue;
                DateTime start;
                DateTime end;
                if (!TryParseDate(range.Groups["start"].Value, out start) ||
                    !TryParseDate(range.Groups["end"].Value, out end) || end < start) continue;
                string title = ExtractTitle(line, range.Value);
                if (string.IsNullOrWhiteSpace(title)) continue;
                events.Add(new GameEvent
                {
                    Id = "arknights-prts-md:" + title,
                    Game = game,
                    Server = "CN",
                    Title = title,
                    Category = title.IndexOf("卡池", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("寻访", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        title.IndexOf("招募", StringComparison.OrdinalIgnoreCase) >= 0
                        ? GameEventCategories.Banner : GameEventCategories.Event,
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    Source = source,
                    SourceUrl = sourceUrl
                });
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
            if (normalized.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, source, "PRTS 文本页没有带明确结束时刻的活动");
            return normalized;
        }

        private static bool TryParseDate(string value, out DateTime date)
        {
            string normalized = (value ?? string.Empty).Replace('年', '-').Replace('月', '-').Replace('日', ' ')
                .Replace('.', '-').Replace('/', '-').Trim();
            return DateTime.TryParse(normalized, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date) ||
                DateTime.TryParse(normalized, CultureInfo.GetCultureInfo("zh-CN"),
                    DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out date);
        }

        private static string ExtractTitle(string line, string range)
        {
            string text = (line ?? string.Empty).Replace(range, string.Empty);
            // Card-pool rows wrap one or many thumbnail links inside a
            // second link. Remove the complete image-link group first; doing
            // this after the generic markdown replacement leaves image
            // counters such as “72” as false activity titles.
            text = Regex.Replace(text, @"\[(?:\s*!\[[^\]]*\]\([^)]*\)\s*)+\]\([^)]*\)", string.Empty);
            text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)", string.Empty);
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
            text = Regex.Replace(text, @"<[^>]+>", string.Empty);
            foreach (string part in text.Split('|'))
            {
                string candidate = GameEventText.Clean(part, 120).Trim('*', '#', ':', ';', '-', '—', ' ');
                if (candidate.Length >= 2 && candidate.Length <= 80 &&
                    candidate.IndexOf("Image", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("活动名称", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("开始", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("结束", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("时间：", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("兑换所", StringComparison.OrdinalIgnoreCase) < 0 &&
                    candidate.IndexOf("进行中", StringComparison.OrdinalIgnoreCase) < 0)
                    return candidate;
            }
            return string.Empty;
        }
    }
}
