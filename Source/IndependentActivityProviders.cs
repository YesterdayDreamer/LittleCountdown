using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    /// <summary>
    /// Public SRA calendar. The API's per-game names and server distinctions
    /// are documented at https://starrailassistant.top/reference/public-api/.
    /// </summary>
    public sealed class SraActivityProvider : GameEventProvider
    {
        private const string EndpointTemplate = "https://starrailassistant.top/api/v1/activity/{0}.json";
        private const string SourceId = "sra-activity";

        // The IDs of these games also match the SRA feed names.  Keep the
        // region in the same table so a Global feed is never labelled CN.
        private sealed class GameInfo
        {
            internal readonly string Id, Title, Server;
            internal GameInfo(string id, string title, string server)
            {
                Id = id;
                Title = title;
                Server = server;
            }
        }

        private static readonly GameInfo[] Games =
        {
            new GameInfo("bh3", "崩坏3", "CN"),
            new GameInfo("nte", "异环", "CN"),
            new GameInfo("xtlr", "星塔旅人", "CN"),
            new GameInfo("infinitynikki", "无限暖暖", "CN"),
            new GameInfo("gf2", "少女前线2：追放", "CN"),
            new GameInfo("pgr", "战双帕弥什", "CN"),
            new GameInfo("hyrz", "火影忍者", "CN"),
            new GameInfo("czn", "卡厄思梦境", "Global"),
            new GameInfo("bd2", "棕色尘埃2", "Global"),
            new GameInfo("nikke", "胜利女神：妮姬", "Global")
        };
        public static readonly string[] AdditionalGames = Games.Select(x => x.Id).ToArray();

        public static string DisplayName(string game)
        {
            GameInfo info = Games.FirstOrDefault(x => x.Id == game);
            return info == null ? null : info.Title;
        }

        public static string[] Servers(string game)
        {
            GameInfo info = Games.FirstOrDefault(x => x.Id == game);
            return info == null ? null : new[] { info.Server };
        }

        public string Id { get { return SourceId; } }

        public bool Supports(string game)
        {
            return !string.IsNullOrEmpty(GameCode(game, DefaultServer(game)));
        }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            string server = options == null || string.IsNullOrWhiteSpace(options.Server)
                ? DefaultServer(game) : options.Server;
            string code = GameCode(game, server);
            if (string.IsNullOrWhiteSpace(code))
                throw new GameProviderException(GameProviderErrorKind.NoData, Id,
                    "SRA 暂无" + GameIds.GetDisplayName(game) + "的" + GameServerOptions.GetDisplayName(server) + "数据");
            string url = string.Format(CultureInfo.InvariantCulture, EndpointTemplate, code);
            string json = GameEventHttp.Get(url, options == null ? 9000 : options.TimeoutMilliseconds, Id);
            List<GameEvent> events = ParsePayload(json, game, url, server);
            if (events.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, Id, "SRA 没有可显示的" + GameIds.GetDisplayName(game) + "活动");
            return events;
        }

        // SRA publishes bare ISO local dates in Beijing time. Parse just the
        // activity list, not the surrounding version window. Assign the right
        // server before computing occurrence IDs and source evidence.
        private sealed class CalendarPayload
        {
            public Activity[] activities { get; set; }
        }

        private sealed class Activity
        {
            public string name { get; set; }
            public string kind { get; set; }
            public string description { get; set; }
            public string startTime { get; set; }
            public string endTime { get; set; }
            public string cover { get; set; }
        }

        internal static List<GameEvent> ParsePayload(string json, string game, string sourceUrl, string server = null)
        {
            server = GameServerOptions.AllServers.FirstOrDefault(s => string.Equals(s, server,
                StringComparison.OrdinalIgnoreCase)) ?? DefaultServer(game);
            CalendarPayload payload;
            try { payload = new JavaScriptSerializer().Deserialize<CalendarPayload>(json); }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.ParseError, SourceId, "SRA 活动 JSON 解析失败", ex);
            }
            if (payload == null || payload.activities == null)
                throw new GameProviderException(GameProviderErrorKind.SchemaError, SourceId, "SRA 响应缺少 activities");
            List<GameEvent> rows = new List<GameEvent>();
            foreach (Activity entry in payload.activities)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.name)) continue;
                DateTime? end = ParseTime(entry.endTime);
                if (!end.HasValue) continue;
                rows.Add(new GameEvent
                {
                    Game = game, Server = server, Title = entry.name,
                    StartAt = ParseTime(entry.startTime), EndAt = end, EndKind = GameEventTimeCertainty.Explicit,
                    Category = Category(entry.kind), Description = entry.description, BannerUrl = entry.cover,
                    Source = SourceId, SourceUrl = sourceUrl
                });
            }
            return GameEventNormalizer.Normalize(rows, game, SourceId, sourceUrl, DateTime.Now);
        }

        private static DateTime? ParseTime(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            DateTime date;
            if (DateTime.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date))
                return new DateTimeOffset(date, TimeSpan.FromHours(8)).LocalDateTime;
            DateTimeOffset stamp;
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp))
                return stamp.LocalDateTime;
            return null;
        }

        private static string Category(string kind)
        {
            if (string.IsNullOrWhiteSpace(kind)) return GameEventCategories.Event;
            if (kind.Contains("签到") || kind.Contains("登录")) return GameEventCategories.Claim;
            if (kind.Contains("挑战") || kind.Contains("多倍") || kind.Contains("双倍")) return GameEventCategories.Stage;
            if (kind.Contains("总力") || kind.Contains("联合") || kind.Contains("战术测试")) return GameEventCategories.Raid;
            return GameEventCategories.Event;
        }

        private static string DefaultServer(string game)
        {
            GameInfo info = Games.FirstOrDefault(x => x.Id == game);
            return info == null ? "CN" : info.Server;
        }

        private static string GameCode(string game, string server)
        {
            if (game == GameIds.BlueArchive)
            {
                if (string.Equals(server, "CN", StringComparison.OrdinalIgnoreCase)) return "ba-cn";
                if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return "ba-jp";
                if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return "ba-global";
                return string.Empty;
            }
            if (!string.Equals(server, DefaultServer(game), StringComparison.OrdinalIgnoreCase)) return string.Empty;
            if (game == GameIds.Genshin) return "ys";
            if (game == GameIds.Zzz) return "zzz";
            if (game == GameIds.StarRail) return "sr";
            if (game == GameIds.WutheringWaves) return "ww";
            if (game == GameIds.Arknights) return "ak";
            if (game == GameIds.Endfield) return "end";
            return AdditionalGames.Contains(game) ? game : string.Empty;
        }
    }

    /// <summary>
    /// Independent AKEData adapter for Endfield.  It reads the public manifest
    /// and exported client configuration tables directly, then resolves
    /// activity/pool names and absolute time ranges locally.
    /// </summary>
    public sealed class EndfieldAkeDataProvider : GameEventProvider
    {
        private const string BaseUrl = "https://data.akedata.wiki";
        private const string ManifestUrl = BaseUrl + "/manifest.json";
        private const string SourceUrl = "https://www.akedata.wiki";
        private const string ActivityImageRoot = BaseUrl + "/public/images/assets/beyond/dynamicassets/gameplay/ui/sprites/activity/";
        private const string CharacterImageRoot = BaseUrl + "/public/images/assets/beyond/dynamicassets/gameplay/ui/sprites/charremoteicon/";

        public string Id { get { return "endfield-akedata"; } }

        public bool Supports(string game)
        {
            return string.Equals(game, GameIds.Endfield, StringComparison.OrdinalIgnoreCase);
        }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            string server = options == null ? "CN" : options.Server;
            if (!string.Equals(server, "CN", StringComparison.OrdinalIgnoreCase))
                throw new GameProviderException(GameProviderErrorKind.NoData, Id, "AKEData 当前解析的是终末地国服客户端配置");
            int timeout = options == null ? 9000 : Math.Max(9000, options.TimeoutMilliseconds);
            IDictionary<string, object> manifest = ParseMap(GameEventHttp.Get(ManifestUrl, timeout, Id), "manifest");
            string tablePath = ResolveLatestTablePath(manifest);
            string root = BaseUrl + "/" + tablePath.Trim('/') + "/";
            string activities = GameEventHttp.Get(root + "ActivityTable.json", timeout, Id);
            string timeRanges = GameEventHttp.Get(root + "TimeRangeTable.json", timeout, Id);
            string activityTags = GameEventHttp.Get(root + "ActivityTagTable.json", timeout, Id);
            string textTable = GameEventHttp.Get(root + "I18nTextTable_CN.json", timeout, Id);
            string pools = GameEventHttp.Get(root + "GachaCharPoolTable.json", timeout, Id);
            // CharacterTable is large and only needed for an active or
            // upcoming pool. An unavailable portrait/name must not discard
            // every otherwise valid activity.
            List<GameEvent> events = ParseTablesCore(activities, timeRanges, activityTags, textTable, pools,
                delegate { return GameEventHttp.Get(root + "CharacterTable.json", timeout, Id); }, SourceUrl);
            if (events.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.NoData, Id, "AKEData 没有带明确截止时间的当前或未来活动");
            return events;
        }

        internal static List<GameEvent> ParseTables(string activityJson, string timeRangeJson,
            string tagJson, string textJson, string poolJson, string characterJson, string sourceUrl)
        {
            return ParseTablesCore(activityJson, timeRangeJson, tagJson, textJson, poolJson,
                delegate { return characterJson; }, sourceUrl);
        }

        private static List<GameEvent> ParseTablesCore(string activityJson, string timeRangeJson,
            string tagJson, string textJson, string poolJson, Func<string> loadCharacters, string sourceUrl)
        {
            IDictionary<string, object> activities = ParseMap(activityJson, "ActivityTable");
            IDictionary<string, object> timeRanges = ParseMap(timeRangeJson, "TimeRangeTable");
            IDictionary<string, object> tags = ParseMap(tagJson, "ActivityTagTable");
            IDictionary<string, object> texts = ParseMap(textJson, "I18nTextTable_CN");
            IDictionary<string, object> pools = ParseMap(poolJson, "GachaCharPoolTable");
            IDictionary<string, object> characters = null;
            List<GameEvent> result = new List<GameEvent>();
            DateTime now = DateTime.Now;

            foreach (KeyValuePair<string, object> pair in activities)
            {
                IDictionary<string, object> activity = pair.Value as IDictionary<string, object>;
                if (activity == null) continue;
                string timeId = Text(activity, "timeId");
                DateTime? startAt;
                DateTime end;
                if (!TryCurrentWindow(timeRanges, timeId, now, out startAt, out end)) continue;
                string title = ResolveText(Value(activity, "name"), texts, pair.Key);
                string tabImage = Text(activity, "tabImg");
                List<string> tagNames = ResolveTagNames(Value(activity, "tagIds"), tags, texts);
                result.Add(new GameEvent
                {
                    Id = "akedata:activity:" + pair.Key,
                    Game = GameIds.Endfield,
                    Server = "CN",
                    Title = title,
                    Category = ActivityCategory(title, tagNames),
                    StartAt = startAt,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    BannerUrl = string.IsNullOrWhiteSpace(tabImage) ? string.Empty : ActivityImageRoot + Uri.EscapeDataString(tabImage) + ".png",
                    Description = BuildActivityDescription(tagNames),
                    Source = "endfield-akedata",
                    SourceUrl = sourceUrl
                });
            }

            foreach (KeyValuePair<string, object> pair in pools)
            {
                IDictionary<string, object> pool = pair.Value as IDictionary<string, object>;
                if (pool == null) continue;
                string timeId = Text(pool, "clientTopTimeId");
                if (string.IsNullOrWhiteSpace(timeId)) timeId = "time_" + pair.Key;
                DateTime? startAt;
                DateTime end;
                if (!TryCurrentWindow(timeRanges, timeId, now, out startAt, out end)) continue;
                string title = ResolveText(Value(pool, "name"), texts, pair.Key);
                List<string> characterIds = StringList(Value(pool, "upCharIds"));
                if (characters == null && characterIds.Count > 0)
                {
                    try { characters = ParseMap(loadCharacters(), "CharacterTable"); }
                    catch (GameProviderException ex)
                    {
                        AppDiagnostics.Log("AKEData CharacterTable unavailable: " + ex.Message);
                        characters = new Dictionary<string, object>();
                    }
                }
                List<string> characterNames = new List<string>();
                foreach (string characterId in characterIds)
                {
                    IDictionary<string, object> character = MapValue(characters, characterId);
                    if (character == null) continue;
                    string name = ResolveText(Value(character, "name"), texts, string.Empty);
                    if (!string.IsNullOrWhiteSpace(name)) characterNames.Add(name);
                }
                string banner = characterIds.Count == 0 ? string.Empty : CharacterImageRoot + "icon_" + Uri.EscapeDataString(characterIds[0]) + ".png";
                result.Add(new GameEvent
                {
                    Id = "akedata:pool:" + pair.Key,
                    Game = GameIds.Endfield,
                    Server = "CN",
                    Title = title,
                    Category = GameEventCategories.Banner,
                    StartAt = startAt,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    IsGacha = true,
                    GachaKind = "character",
                    GachaMembers = characterNames,
                    BannerUrl = banner,
                    Description = BuildPoolDescription(PoolTypeName(Value(pool, "type")), characterNames),
                    Source = "endfield-akedata",
                    SourceUrl = sourceUrl
                });
            }

            return GameEventNormalizer.Normalize(result, GameIds.Endfield, "endfield-akedata", sourceUrl, DateTime.Now);
        }

        private static string ResolveLatestTablePath(IDictionary<string, object> manifest)
        {
            string latest = Text(manifest, "latest");
            foreach (object value in Sequence(Value(manifest, "versions")))
            {
                IDictionary<string, object> version = value as IDictionary<string, object>;
                if (version == null || !string.Equals(Text(version, "id"), latest, StringComparison.OrdinalIgnoreCase)) continue;
                string path = Text(version, "tableCfgPath");
                if (!string.IsNullOrWhiteSpace(path)) return path;
            }
            throw new GameProviderException(GameProviderErrorKind.SchemaError, "endfield-akedata", "AKEData manifest 缺少最新表路径");
        }

        private static IDictionary<string, object> ParseMap(string json, string tableName)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new GameProviderException(GameProviderErrorKind.ParseError, "endfield-akedata", tableName + " 响应为空");
            try
            {
                object value = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 }.DeserializeObject(json);
                IDictionary<string, object> map = value as IDictionary<string, object>;
                if (map == null) throw new InvalidOperationException("root is not an object");
                return map;
            }
            catch (GameProviderException) { throw; }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.ParseError, "endfield-akedata", tableName + " JSON 解析失败", ex);
            }
        }

        private static bool TryCurrentWindow(IDictionary<string, object> timeRanges, string timeId,
            DateTime now, out DateTime? startAt, out DateTime end)
        {
            // These are parallel regional windows, not separate runs. The
            // CN slot is first. Other slots may end hours earlier on patch day.
            IDictionary<string, object> record = MapValue(timeRanges, timeId);
            IDictionary<string, object> range = Sequence(Value(record, "timeRangeList"))
                .FirstOrDefault() as IDictionary<string, object>;
            startAt = null;
            if (!TryParseClientTime(Text(range, "closeTime"), out end) || end <= now) return false;
            DateTime start;
            if (TryParseClientTime(Text(range, "openTime"), out start)) startAt = start;
            return !startAt.HasValue || startAt.Value <= end;
        }

        private static List<string> ResolveTagNames(object tagIds, IDictionary<string, object> tags,
            IDictionary<string, object> texts)
        {
            List<string> result = new List<string>();
            foreach (string tagId in StringList(tagIds))
            {
                IDictionary<string, object> tag = MapValue(tags, tagId);
                string name = tag == null ? tagId : ResolveText(Value(tag, "name"), texts, tagId);
                if (!string.IsNullOrWhiteSpace(name)) result.Add(name);
            }
            return result;
        }

        private static string ResolveText(object reference, IDictionary<string, object> texts, string fallback)
        {
            IDictionary<string, object> map = reference as IDictionary<string, object>;
            string id = map == null ? Convert.ToString(reference, CultureInfo.InvariantCulture) : Text(map, "id");
            object value = Value(texts, id);
            string text = value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        private static bool TryParseClientTime(string value, out DateTime localTime)
        {
            localTime = DateTime.MinValue;
            DateTime unspecified;
            // Client exports have both padded and unpadded components, e.g.
            // 2027/1/7 6:00:00. Using MM/dd HH silently discarded those rows.
            if (!DateTime.TryParseExact(value, "yyyy/M/d H:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out unspecified)) return false;
            unspecified = DateTime.SpecifyKind(unspecified, DateTimeKind.Unspecified);
            try
            {
                TimeZoneInfo china = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
                localTime = TimeZoneInfo.ConvertTimeFromUtc(TimeZoneInfo.ConvertTimeToUtc(unspecified, china), TimeZoneInfo.Local);
            }
            catch (TimeZoneNotFoundException) { localTime = unspecified; }
            catch (InvalidTimeZoneException) { localTime = unspecified; }
            return true;
        }

        private static string ActivityCategory(string title, IEnumerable<string> tags)
        {
            string text = (title ?? string.Empty) + " " + string.Join(" ", tags.ToArray());
            if (text.Contains("签到") || text.Contains("赠礼") || text.Contains("回归") || text.Contains("庆祝"))
                return GameEventCategories.Claim;
            if (text.Contains("挑战") || text.Contains("试炼")) return GameEventCategories.Stage;
            return GameEventCategories.Event;
        }

        private static string BuildActivityDescription(IEnumerable<string> tags)
        {
            string names = string.Join(" · ", tags.ToArray());
            return string.IsNullOrWhiteSpace(names) ? "AKEData 游戏客户端配置时间" : names + "；AKEData 游戏客户端配置时间";
        }

        private static string BuildPoolDescription(string poolType, IEnumerable<string> characters)
        {
            string names = string.Join("、", characters.ToArray());
            return string.IsNullOrWhiteSpace(names) ? poolType + "；AKEData 游戏客户端配置时间" : poolType + "；UP：" + names + "；AKEData 游戏客户端配置时间";
        }

        private static string PoolTypeName(object value)
        {
            int type;
            if (!int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out type)) return "角色寻访";
            if (type == 0) return "特许寻访";
            if (type == 1) return "新手寻访";
            if (type == 2) return "常驻寻访";
            if (type == 3) return "联合寻访";
            return "角色寻访";
        }

        private static IDictionary<string, object> MapValue(IDictionary<string, object> map, string key)
        {
            return Value(map, key) as IDictionary<string, object>;
        }

        private static object Value(IDictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrWhiteSpace(key)) return null;
            object value;
            if (map.TryGetValue(key, out value)) return value;
            foreach (KeyValuePair<string, object> pair in map)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        private static string Text(IDictionary<string, object> map, string key)
        {
            object value = Value(map, key);
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static IEnumerable<object> Sequence(object value)
        {
            IEnumerable sequence = value as IEnumerable;
            if (sequence == null || value is string || value is IDictionary<string, object>) yield break;
            foreach (object item in sequence) yield return item;
        }

        private static List<string> StringList(object value)
        {
            List<string> result = new List<string>();
            foreach (object item in Sequence(value))
            {
                string text = Convert.ToString(item, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(text)) result.Add(text);
            }
            return result;
        }
    }
}
