using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    public static class GameIds
    {
        public const string Genshin = "genshin";
        public const string Zzz = "zzz";
        public const string StarRail = "starrail";
        public const string WutheringWaves = "ww";
        public const string Arknights = "arknights";
        public const string Endfield = "endfield";
        public const string BlueArchive = "bluearchive";

        public static readonly string[] DefaultGames =
        {
            Genshin, Zzz, Arknights, Endfield, BlueArchive
        };

        public static readonly string[] BuiltIn = new[] {
            Genshin, Zzz, StarRail, WutheringWaves, Arknights, Endfield, BlueArchive
        }.Concat(GameEventExtensions.AdditionalGames).ToArray();

        public static string[] AllGames { get { return BuiltIn.Concat(GameEventExtensions.CustomGames).ToArray(); } }

        public static string GetDisplayName(string game)
        {
            if (game == Genshin) return "原神";
            if (game == Zzz) return "绝区零";
            if (game == StarRail) return "崩坏：星穹铁道";
            if (game == WutheringWaves) return "鸣潮";
            if (game == Arknights) return "明日方舟";
            if (game == Endfield) return "终末地";
            if (game == BlueArchive) return "蔚蓝档案";
            if (game == "silverpalace") return "白银之城";
            if (game == "azurpromilia") return "蓝色星原：旅谣";
            if (game == "epic7") return "第七史诗";
            return GameEventExtensions.CustomName(game) ?? SraActivityProvider.DisplayName(game) ?? (string.IsNullOrWhiteSpace(game) ? "游戏" : game);
        }
    }

    public static class GameServerOptions
    {
        public static readonly string[] AllServers = { "CN", "Global", "JP" };

        public static string[] ForGame(string game)
        {
            return GameEventExtensions.Servers(game);
        }

        public static string GetDisplayName(string server)
        {
            if (string.Equals(server, "CN", StringComparison.OrdinalIgnoreCase)) return "国服 CN";
            if (string.Equals(server, "JP", StringComparison.OrdinalIgnoreCase)) return "日服 JP";
            if (string.Equals(server, "Global", StringComparison.OrdinalIgnoreCase)) return "国际服 Global";
            return string.IsNullOrWhiteSpace(server) ? "国服 CN" : server;
        }
    }

    public static class GameEventSourceOptions
    {
        public static string[] ForGame(string game)
        {
            return BuiltIns(game, GameEventExtensions.Server(game)).Concat(GameEventExtensions.Subscriptions(game)).ToArray();
        }

        public static string[] BuiltIns(string game, string server)
        {
            if (game == "nikke" || game == "czn") return server == "CN" ? new[]{"week-gamekee"} : new[]{"sra-activity","week-gamekee"};
            if (game == "xtlr") return new[]{"sra-activity","week-gamekee"};
            if (game == "epic7") return new[]{"week-gamekee"};
            if (game == "silverpalace" || game == "azurpromilia") return new[]{"gamecal"};
            if (SraActivityProvider.AdditionalGames.Contains(game)) return new[]{"sra-activity"};
            if (game == GameIds.Genshin) return new[] { "gamecal", "genshin-official", "sra-activity" };
            if (game == GameIds.Zzz) return new[] { "gamecal", "zzz-official", "sra-activity" };
            if (game == GameIds.StarRail) return new[] { "gamecal", "starrail-official", "sra-activity" };
            if (game == GameIds.WutheringWaves) return new[] { "gamecal", "sra-activity" };
            if (game == GameIds.Arknights) return new[] { "arknights-prts", "arknights-official", "arknights-anything-ics", "sra-activity" };
            if (game == GameIds.Endfield) return new[] { "endfield-akedata", "gamecal", "endfield-official", "sra-activity" };
            if (game == GameIds.BlueArchive) return server == "CN" ? new[]{"bluearchive-gamekee","bluearchive-official","sra-activity"} : new[]{"bluearchive-gamekee","sra-activity"};
            return new string[0];
        }

        public static string DefaultForGame(string game)
        {
            if (game == GameIds.Arknights) return "arknights-prts,arknights-official";
            string[] options = BuiltIns(game, GameEventExtensions.Server(game));
            return string.Join(",", options);
        }

        internal static string ExpandLegacyDefault(string game,string selection)
        {
            // Only the old presets get the new complementary sources, once.
            if ((game==GameIds.Genshin && selection=="gamecal,genshin-official") ||
                (game==GameIds.Zzz && selection=="gamecal,zzz-official") ||
                (game==GameIds.StarRail && selection=="gamecal,sra-activity") ||
                (game==GameIds.Arknights && selection=="arknights-prts") ||
                (game==GameIds.Endfield && selection=="endfield-akedata,gamecal") ||
                (game==GameIds.BlueArchive && selection=="bluearchive-gamekee,bluearchive-official"))
                return DefaultForGame(game);
            return selection;
        }

        public static string NormalizeSelection(string game, string selection)
        {
            string raw = string.IsNullOrWhiteSpace(selection) || string.Equals(selection, "auto", StringComparison.OrdinalIgnoreCase)
                ? DefaultForGame(game)
                : selection;
            // Preserve explicit selections, including single-source configurations.
            HashSet<string> requested = new HashSet<string>((raw ?? string.Empty)
                .Split(new[] { ',', ';', '+' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string item) { return item.Trim(); }), StringComparer.OrdinalIgnoreCase);
            string[] selected = ForGame(game).Where(delegate(string option)
            {
                return requested.Contains(option);
            }).ToArray();
            if (selected.Length == 0) return DefaultForGame(game);
            return string.Join(",", selected);
        }

        public static string[] ParseSelection(string game, string selection)
        {
            return NormalizeSelection(game, selection).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static string GetDisplayName(string source)
        {
            if (string.Equals(source, "gamecal", StringComparison.OrdinalIgnoreCase)) return "GameCal";
            if (string.Equals(source, "sra-activity", StringComparison.OrdinalIgnoreCase)) return "SRA 活动日历";
            if (string.Equals(source, "endfield-akedata", StringComparison.OrdinalIgnoreCase)) return "AKEData 游戏配置";
            if (string.Equals(source, "genshin-official", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(source, "zzz-official", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(source, "endfield-official", StringComparison.OrdinalIgnoreCase)) return "游戏官网";
            if (string.Equals(source, "arknights-prts", StringComparison.OrdinalIgnoreCase)) return "PRTS";
            if (string.Equals(source, "arknights-official", StringComparison.OrdinalIgnoreCase)) return "明日方舟官网";
            if (string.Equals(source, "arknights-anything-ics", StringComparison.OrdinalIgnoreCase)) return "anything-ics";
            if (string.Equals(source, "bluearchive-gamekee", StringComparison.OrdinalIgnoreCase)) return "GameKee";
            if (string.Equals(source, "bluearchive-official", StringComparison.OrdinalIgnoreCase)) return "蔚蓝档案官网";
            if (string.Equals(source, "gamecal-summary", StringComparison.OrdinalIgnoreCase)) return "GameCal 首页";
            if (source == "starrail-official") return "崩铁官方公告";
            if (source == "week-gamekee") return "GameKee 周历";
            return GameEventExtensions.SourceName(source) ?? source;
        }
    }

    public static class GameEventCategories
    {
        public const string Event = "event";
        public const string Stage = "stage";
        public const string Shop = "shop";
        public const string Claim = "claim";
        public const string Banner = "banner";
        public const string Raid = "raid";
        public const string Maintenance = "maintenance";
        public const string Other = "other";
    }

    public static class GameEventTimeCertainty
    {
        public const string Explicit = "explicit";
        public const string Relative = "relative";
        public const string Inferred = "inferred";
        public const string Recurring = "recurring";
    }

    [DataContract]
    public sealed class GameEvent
    {
        [DataMember(Order = 1)] public string Id { get; set; }
        [DataMember(Order = 2)] public string Game { get; set; }
        [DataMember(Order = 3)] public string Server { get; set; }
        [DataMember(Order = 4)] public string Title { get; set; }
        [DataMember(Order = 5)] public string Category { get; set; }
        [DataMember(Order = 6)] public DateTime? StartAt { get; set; }
        [DataMember(Order = 7)] public DateTime? EndAt { get; set; }
        [DataMember(Order = 8)] public string EndKind { get; set; }
        [DataMember(Order = 9)] public string EndText { get; set; }
        [DataMember(Order = 10)] public string Source { get; set; }
        [DataMember(Order = 11)] public string SourceUrl { get; set; }
        [DataMember(Order = 12)] public DateTime FetchedAt { get; set; }
        [DataMember(Order = 13)] public bool IsStale { get; set; }
        [DataMember(Order = 14)] public string RecurrenceText { get; set; }
        [DataMember(Order = 15)] public bool IsCompleted { get; set; }
        [DataMember(Order = 16)] public string RecurrenceId { get; set; }
        [DataMember(Order = 17)] public string CycleKey { get; set; }
        [DataMember(Order = 18)] public bool IsGacha { get; set; }
        [DataMember(Order = 19)] public string GachaKind { get; set; }
        [DataMember(Order = 20)] public string BannerUrl { get; set; }
        [DataMember(Order = 21)] public string Description { get; set; }
        [DataMember(Order = 22)] public string ActivityName { get; set; }
        [DataMember(Order = 23)] public string DeadlineKind { get; set; }
        [DataMember(Order = 24)] public List<string> GachaMembers { get; set; }
        [DataMember(Order = 25)] public List<GameEventEvidence> Evidence { get; set; }
        [DataMember(Order = 26)] public bool HasTimeConflict { get; set; }
        [DataMember(Order = 27)] public DateTime? SourceUpdatedAt { get; set; }

        public GameEvent()
        {
            Id = string.Empty;
            Game = string.Empty;
            Server = "CN";
            Title = string.Empty;
            Category = GameEventCategories.Other;
            EndKind = GameEventTimeCertainty.Relative;
            EndText = string.Empty;
            Source = string.Empty;
            SourceUrl = string.Empty;
            FetchedAt = DateTime.Now;
            RecurrenceText = string.Empty;
            RecurrenceId = string.Empty;
            CycleKey = string.Empty;
            GachaKind = string.Empty;
            BannerUrl = string.Empty;
            Description = string.Empty;
        }

        public GameEvent Clone(bool stale)
        {
            return new GameEvent
            {
                Id = Id,
                Game = Game,
                Server = Server,
                Title = Title,
                Category = Category,
                StartAt = StartAt,
                EndAt = EndAt,
                EndKind = EndKind,
                EndText = EndText,
                Source = Source,
                SourceUrl = SourceUrl,
                FetchedAt = FetchedAt,
                IsStale = stale,
                RecurrenceText = RecurrenceText,
                IsCompleted = IsCompleted,
                RecurrenceId = RecurrenceId,
                CycleKey = CycleKey,
                IsGacha = IsGacha,
                GachaKind = GachaKind,
                BannerUrl = BannerUrl,
                Description = Description,
                ActivityName = ActivityName,
                DeadlineKind = DeadlineKind,
                GachaMembers = GachaMembers == null ? null : GachaMembers.ToList(),
                Evidence = Evidence == null ? null : Evidence.ToList(),
                HasTimeConflict = HasTimeConflict,
                SourceUpdatedAt = SourceUpdatedAt
            };
        }

        public bool IsRecurring
        {
            get { return !string.IsNullOrWhiteSpace(RecurrenceText); }
        }

        public string GetCountdownText(DateTime now)
        {
            if (EndKind == GameEventTimeCertainty.Relative && !string.IsNullOrWhiteSpace(EndText))
                return EndText;
            if (!EndAt.HasValue)
                return string.IsNullOrWhiteSpace(EndText) ? "未提供明确结束时间" : EndText;
            TimeSpan difference = EndAt.Value - now;
            if (Math.Abs(difference.TotalSeconds) < 60) return "现在";
            bool future = difference.TotalSeconds > 0;
            TimeSpan absolute = difference.Duration();
            int totalMinutes = Math.Max(1, (int)Math.Floor(absolute.TotalMinutes));
            int days = totalMinutes / (24 * 60);
            int hours = (totalMinutes % (24 * 60)) / 60;
            int minutes = totalMinutes % 60;
            string value = days > 0 ? days + "天 " + hours + "小时" :
                (hours > 0 ? hours + "小时 " + minutes + "分" : minutes + "分钟");
            return future ? "还有 " + value : "已过 " + value;
        }

        public string GetEndDisplay()
        {
            if (EndKind == GameEventTimeCertainty.Relative && !string.IsNullOrWhiteSpace(EndText))
                return EndText;
            if (!EndAt.HasValue)
                return string.IsNullOrWhiteSpace(EndText) ? "结束时间未明确" : EndText;
            return "截止 " + EndAt.Value.ToString("yyyy-MM-dd HH:mm");
        }

        public string GetRecurrenceDisplay()
        {
            return IsRecurring ? "↻ " + RecurrenceText : string.Empty;
        }

        public string GetGachaDisplay()
        {
            if (!IsGacha) return string.Empty;
            if (string.Equals(GachaKind, "character", StringComparison.OrdinalIgnoreCase)) return "卡池 · 角色";
            if (string.Equals(GachaKind, "weapon", StringComparison.OrdinalIgnoreCase)) return "卡池 · 武器";
            if (string.Equals(GachaKind, "mixed", StringComparison.OrdinalIgnoreCase)) return "卡池 · 角色/武器";
            return "卡池";
        }
    }

    public sealed class GameEventFetchOptions
    {
        public string Server { get; set; }
        public int TimeoutMilliseconds { get; set; }

        public GameEventFetchOptions()
        {
            Server = "CN";
            TimeoutMilliseconds = 9000;
        }
    }

    public interface GameEventProvider
    {
        string Id { get; }
        bool Supports(string game);
        List<GameEvent> FetchEvents(string game, GameEventFetchOptions options);
    }

    public enum GameProviderErrorKind
    {
        NetworkError,
        ParseError,
        SchemaError,
        ProviderUnavailable,
        NoData
    }

    public sealed class GameProviderException : Exception
    {
        public GameProviderErrorKind Kind { get; private set; }
        public string ProviderId { get; private set; }

        public GameProviderException(GameProviderErrorKind kind, string providerId, string message)
            : base(message)
        {
            Kind = kind;
            ProviderId = providerId;
        }

        public GameProviderException(GameProviderErrorKind kind, string providerId, string message, Exception inner)
            : base(message, inner)
        {
            Kind = kind;
            ProviderId = providerId;
        }
    }

    [DataContract]
    public sealed class GameEventSourceState
    {
        [DataMember(Order = 1)] public DateTime LastAttempt { get; set; }
        [DataMember(Order = 2)] public DateTime? LastSuccess { get; set; }
        [DataMember(Order = 3)] public bool Failed { get; set; }
        [DataMember(Order = 4)] public string Report { get; set; }
    }

    [DataContract]
    public sealed class GameEventCacheRecord
    {
        [DataMember(Order = 1)] public string Game { get; set; }
        [DataMember(Order = 2)] public List<GameEvent> Events { get; set; }
        [DataMember(Order = 3)] public DateTime FetchedAt { get; set; }
        [DataMember(Order = 4)] public string Source { get; set; }
        [DataMember(Order = 5)] public bool IsStale { get; set; }
        [DataMember(Order = 6)] public string Server { get; set; }
        [DataMember(Order = 7)] public string Selection { get; set; }
        [DataMember(Order = 8)] public int MergeVersion { get; set; }
        // Older caches have only the aggregate time and reports. Populate per-source
        // state on the next refresh instead of guessing the last successful sync.
        [DataMember(Order = 9, EmitDefaultValue = false)] public Dictionary<string,string> Reports { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public Dictionary<string,GameEventSourceState> SourceStates { get; set; }

        public GameEventCacheRecord()
        {
            Game = string.Empty;
            Events = new List<GameEvent>();
            Source = string.Empty;
            Server = "CN";
            Selection = string.Empty;
        }
    }

    [DataContract]
    public sealed class GameEventCacheData
    {
        [DataMember(Order = 1)] public int SchemaVersion { get; set; }
        [DataMember(Order = 2)] public List<GameEventCacheRecord> Records { get; set; }
        [DataMember(Order = 3)] public Dictionary<string, string> CompletedRecurring { get; set; }

        public GameEventCacheData()
        {
            SchemaVersion = 1;
            Records = new List<GameEventCacheRecord>();
            CompletedRecurring = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class GameEventSyncSnapshot
    {
        public List<GameEvent> Events { get; private set; }
        public Dictionary<string, string> Errors { get; private set; }
        public bool IsRefreshing { get; set; }

        public GameEventSyncSnapshot(IEnumerable<GameEvent> events)
        {
            Events = events == null ? new List<GameEvent>() : events.ToList();
            Errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string GetStatusText()
        {
            string warning;
            if (Errors.TryGetValue("cache", out warning)) return warning;
            int stale = Events.Count(delegate(GameEvent item) { return item.IsStale; });
            if (Errors.Count == 0 && stale == 0) return string.Empty;
            if (Events.Count == 0 && Errors.Count > 0) return "游戏活动暂时无法获取";
            return stale > 0 ? "部分游戏活动来自旧缓存" : GameEventExtensions.SyncError;
        }
    }

    internal static class GameEventIdentity
    {
        public static string Build(string game, string server, string title, string category, DateTime? startAt)
        {
            return Build(game, server, title, category, startAt, string.Empty);
        }

        public static string Build(string game, string server, string title, string category, DateTime? startAt, string recurrence)
        {
            string normalizedTitle = NormalizeTitle(title);
            string start = startAt.HasValue ? startAt.Value.ToUniversalTime().ToString("o") : string.Empty;
            string raw = (game ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                (server ?? string.Empty).Trim().ToLowerInvariant() + "|" + normalizedTitle + "|" +
                (category ?? string.Empty).Trim().ToLowerInvariant() + "|" + start + "|" +
                NormalizeTitle(recurrence);
            return StableHash(raw);
        }

        public static string NormalizeTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return string.Empty;
            StringBuilder builder = new StringBuilder();
            foreach (char c in title.Trim().ToLowerInvariant())
                if (!char.IsWhiteSpace(c) && !char.IsPunctuation(c)) builder.Append(c);
            return builder.ToString();
        }

        private static string StableHash(string value)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in value) hash = (hash ^ c) * 16777619;
                return hash.ToString("x8", CultureInfo.InvariantCulture);
            }
        }
    }

    internal static class GameEventNormalizer
    {
        public static List<GameEvent> Normalize(IEnumerable<GameEvent> input, string game, string source, string sourceUrl, DateTime fetchedAt)
        {
            List<GameEvent> valid = new List<GameEvent>();
            if (input == null) return new List<GameEvent>();
            foreach (GameEvent item in input)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Title)) continue;
                item.Game = string.IsNullOrWhiteSpace(item.Game) ? game : item.Game.ToLowerInvariant();
                item.Server = string.IsNullOrWhiteSpace(item.Server) ? "CN" : item.Server;
                item.Category = NormalizeCategory(item.Category, item.IsGacha);
                item.Source = string.IsNullOrWhiteSpace(item.Source) ? source : item.Source;
                item.SourceUrl = string.IsNullOrWhiteSpace(item.SourceUrl) ? sourceUrl : item.SourceUrl;
                if (item.FetchedAt == DateTime.MinValue) item.FetchedAt = fetchedAt;
                item.Title = GameEventText.Clean(item.Title, 120);
                item.EndText = GameEventText.Clean(item.EndText, 160);
                item.RecurrenceText = GameEventText.Clean(item.RecurrenceText, 120);
                item.GachaKind = GameEventText.Clean(item.GachaKind, 32);
                item.Description = GameEventText.Clean(item.Description, 320);
                if (string.IsNullOrWhiteSpace(item.Title)) continue;
                if (item.EndAt.HasValue)
                {
                    if (item.EndKind != GameEventTimeCertainty.Inferred && item.EndKind != GameEventTimeCertainty.Relative)
                        item.EndKind = GameEventTimeCertainty.Explicit;
                }
                else if (!string.IsNullOrWhiteSpace(item.EndText)) item.EndKind = GameEventTimeCertainty.Relative;
                else if (item.IsRecurring) item.EndKind = GameEventTimeCertainty.Recurring;
                else continue;
                if (item.EndAt.HasValue && item.StartAt.HasValue && item.EndAt.Value < item.StartAt.Value) continue;
                if (string.IsNullOrWhiteSpace(item.Id))
                    item.Id = GameEventIdentity.Build(item.Game, item.Server, item.Title, item.Category, item.StartAt, item.RecurrenceText);
                valid.Add(item);
            }
            return GameEventMerger.Merge(valid);
        }

        private static string NormalizeCategory(string category, bool isGacha)
        {
            string value = (category ?? string.Empty).Trim().ToLowerInvariant();
            if (isGacha) return GameEventCategories.Banner;
            if (value.Contains("shop") || value.Contains("商店")) return GameEventCategories.Shop;
            if (value.Contains("claim") || value.Contains("reward") || value.Contains("领取")) return GameEventCategories.Claim;
            if (value.Contains("banner") || value.Contains("卡池") || value.Contains("祈愿")) return GameEventCategories.Banner;
            if (value.Contains("stage") || value.Contains("关卡")) return GameEventCategories.Stage;
            if (value.Contains("raid") || value.Contains("团本")) return GameEventCategories.Raid;
            if (value.Contains("maint") || value.Contains("维护")) return GameEventCategories.Maintenance;
            if (value.Contains("event") || value.Contains("活动")) return GameEventCategories.Event;
            return GameEventCategories.Other;
        }
    }

    internal static class GameEventText
    {
        private static readonly Regex ScriptOrStyle = new Regex(
            @"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex Image = new Regex(@"<img\b[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex Tags = new Regex(@"<[^>]+>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Whitespace = new Regex(@"\s+", RegexOptions.Compiled);

        public static string Clean(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string text = ScriptOrStyle.Replace(value, " ");
            text = Image.Replace(text, " ");
            text = Tags.Replace(text, " ");
            text = WebUtility.HtmlDecode(text);
            text = Whitespace.Replace(text, " ").Trim();
            if (maxLength > 0 && text.Length > maxLength)
                text = text.Substring(0, Math.Max(1, maxLength - 1)).TrimEnd() + "…";
            return text;
        }
    }

    internal static class GameEventHttp
    {
        public static string Get(string url, int timeoutMilliseconds, string providerId)
        {
            return Get(url, timeoutMilliseconds, providerId, null);
        }

        public static string Get(string url, int timeoutMilliseconds, string providerId,
            IDictionary<string, string> headers)
        {
            try
            {
                // Some Windows installations negotiate TLS 1.0 by default;
                // the public game data hosts now require TLS 1.2.
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Accept = "application/json,text/plain,*/*";
                request.UserAgent = "LittleCountdown/1.7 (game-event-sync)";
                // Windows .NET Framework does not consistently import the
                // HTTP(S)_PROXY environment variables used by the desktop's
                // local proxy. Honor them explicitly so GameCal and the other
                // public providers work in the same network context as the
                // user's browser/tools.
                string proxyText = Environment.GetEnvironmentVariable("HTTPS_PROXY");
                if (string.IsNullOrWhiteSpace(proxyText)) proxyText = Environment.GetEnvironmentVariable("HTTP_PROXY");
                Uri proxyUri;
                if (!string.IsNullOrWhiteSpace(proxyText) && Uri.TryCreate(proxyText, UriKind.Absolute, out proxyUri))
                    request.Proxy = new WebProxy(proxyUri);
                if (headers != null)
                {
                    foreach (KeyValuePair<string, string> header in headers)
                    {
                        if (string.IsNullOrWhiteSpace(header.Key) || header.Value == null) continue;
                        request.Headers[header.Key] = header.Value;
                    }
                }
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                request.KeepAlive = false;
                request.Timeout = timeoutMilliseconds;
                request.ReadWriteTimeout = timeoutMilliseconds;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    using (System.IO.Stream stream = response.GetResponseStream())
                    using (System.IO.StreamReader reader = new System.IO.StreamReader(stream, Encoding.UTF8, true))
                    {
                        string body = reader.ReadToEnd();
                        if (status < 200 || status >= 300)
                            throw new GameProviderException(GameProviderErrorKind.ProviderUnavailable, providerId, "HTTP " + status);
                        return body;
                    }
                }
            }
            catch (GameProviderException) { throw; }
            catch (WebException ex)
            {
                throw new GameProviderException(GameProviderErrorKind.NetworkError, providerId, "网络请求失败", ex);
            }
            catch (Exception ex)
            {
                throw new GameProviderException(GameProviderErrorKind.NetworkError, providerId, "网络请求失败", ex);
            }
        }
    }

    internal static class GameEventJsonParser
    {
        private static readonly string[] TitleKeys = { "title", "name", "event_name", "eventName", "activity_name", "activityName", "subject" };
        private static readonly string[] StartKeys = { "start_time", "startTime", "start_at", "startAt", "start", "begin_time", "beginTime", "open_time", "openTime", "open", "EventOpenCn", "EventOpenJp", "EventOpenGlobal" };
        private static readonly string[] EndKeys = { "end_time", "endTime", "end_at", "endAt", "end", "close_time", "closeTime", "finish_time", "finishTime", "close", "EventCloseCn", "EventCloseJp", "EventCloseGlobal" };
        private static readonly string[] EndTextKeys = { "end_text", "endText", "end_time_text", "endTimeText", "end_desc", "endDescription", "deadline_text", "deadlineText", "deadline" };
        private static readonly string[] EndKindKeys = { "end_kind", "endKind", "end_time_kind", "endTimeKind", "time_certainty", "timeCertainty" };
        private static readonly string[] CategoryKeys = { "category", "type", "kind", "event_type", "eventType" };
        private static readonly string[] GachaKindKeys = { "gacha_kind", "gachaKind", "banner_kind", "bannerKind" };
        private static readonly string[] BannerKeys = { "banner", "banner_url", "bannerUrl", "image", "image_url", "imageUrl", "cover" };
        private static readonly string[] ServerKeys = { "server", "region", "locale", "zone" };
        private static readonly string[] IdKeys = { "id", "event_id", "eventId", "uid", "key" };
        private static readonly string[] UrlKeys = { "url", "link", "linkUrl", "source_url", "sourceUrl", "web_url" };
        private static readonly string[] RecurrenceKeys = { "recurrence", "repeat", "repeat_type", "repeatType", "cycle", "cycle_type", "cycleType", "schedule", "cron", "frequency", "interval", "repeat_interval", "repeatInterval", "recurring", "isRecurring", "is_recurring" };
        private static readonly string[] DescriptionKeys = { "description", "desc", "content" };

        public static List<GameEvent> Parse(string json, string game, string source, string sourceUrl)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new GameProviderException(GameProviderErrorKind.ParseError, source, "响应为空");
            string trimmed = json.TrimStart();
            if (trimmed.StartsWith("<", StringComparison.Ordinal))
                throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "响应是 HTML 而不是 JSON");
            object root;
            try { root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json); }
            catch (Exception ex) { throw new GameProviderException(GameProviderErrorKind.ParseError, source, "JSON 解析失败", ex); }
            if (root == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "JSON 根节点为空");
            List<Dictionary<string, object>> candidates = new List<Dictionary<string, object>>();
            CollectCandidates(root, candidates);
            bool rootIsCollection = root is IEnumerable && !(root is string) && !(root is IDictionary<string, object>);
            if (candidates.Count == 0 && !rootIsCollection)
            {
                IDictionary<string, object> rootMap = root as IDictionary<string, object>;
                if (rootMap == null || !ContainsCollectionKey(rootMap))
                    throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "响应缺少活动数据字段");
            }
            List<GameEvent> events = new List<GameEvent>();
            foreach (Dictionary<string, object> candidate in candidates)
            {
                GameEvent item = ParseCandidate(candidate, game, source, sourceUrl);
                if (item != null) events.Add(item);
            }
            return GameEventNormalizer.Normalize(events, game, source, sourceUrl, DateTime.Now);
        }

        private static void CollectCandidates(object value, List<Dictionary<string, object>> result)
        {
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map != null)
            {
                if (LooksLikeEvent(map)) result.Add(new Dictionary<string, object>(map, StringComparer.OrdinalIgnoreCase));
                foreach (object child in map.Values) CollectCandidates(child, result);
                return;
            }
            IEnumerable list = value as IEnumerable;
            if (list == null || value is string) return;
            foreach (object child in list) CollectCandidates(child, result);
        }

        private static bool LooksLikeEvent(IDictionary<string, object> map)
        {
            return HasAny(map, TitleKeys) && (HasAny(map, EndKeys) || HasAny(map, EndTextKeys) || HasAny(map, EndKindKeys) || HasAny(map, StartKeys) || HasAny(map, RecurrenceKeys) || HasAny(map, DescriptionKeys));
        }

        private static bool ContainsCollectionKey(IDictionary<string, object> map)
        {
            foreach (string key in new[] { "events", "event", "data", "items", "results", "list", "activities" })
                if (map.Keys.Any(delegate(string actual) { return string.Equals(actual, key, StringComparison.OrdinalIgnoreCase); })) return true;
            return false;
        }

        private static GameEvent ParseCandidate(Dictionary<string, object> map, string game, string source, string sourceUrl)
        {
            string title = FirstString(map, TitleKeys);
            if (string.IsNullOrWhiteSpace(title)) return null;
            DateTime? start = FirstDate(map, StartKeys);
            DateTime? end = FirstDate(map, EndKeys);
            string endText = FirstString(map, EndTextKeys);
            string endKind = FirstString(map, EndKindKeys);
            string recurrenceText = FirstRecurrenceText(map, RecurrenceKeys);
            string description = FirstString(map, DescriptionKeys);
            bool isGacha = FirstBool(map, new[] { "is_gacha", "isGacha", "gacha" });
            string gachaKind = FirstString(map, GachaKindKeys);
            string bannerUrl = FirstString(map, BannerKeys);
            if (!end.HasValue && string.IsNullOrWhiteSpace(endText))
            {
                if (LooksRelative(description)) endText = description.Trim();
            }
            if (!end.HasValue && string.Equals(endKind, "relative", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(endText)) endText = "以官方活动时间为准";
                // A version-relative deadline is text, never a guessed date.
            }
            if (!string.IsNullOrWhiteSpace(endText) && string.IsNullOrWhiteSpace(endKind))
                endKind = GameEventTimeCertainty.Relative;
            if (!end.HasValue && string.IsNullOrWhiteSpace(endText) && string.IsNullOrWhiteSpace(recurrenceText)) return null;
            string itemGame = FirstString(map, new[] { "game", "game_id", "gameId" });
            string id = FirstString(map, IdKeys);
            string server = FirstString(map, ServerKeys);
            return new GameEvent
            {
                Id = id,
                Game = string.IsNullOrWhiteSpace(itemGame) ? game : itemGame,
                Server = string.IsNullOrWhiteSpace(server) ? "CN" : server,
                Title = title,
                Category = FirstString(map, CategoryKeys),
                StartAt = start,
                EndAt = end,
                EndKind = endKind,
                EndText = endText,
                RecurrenceText = recurrenceText,
                IsGacha = isGacha,
                GachaKind = gachaKind,
                BannerUrl = bannerUrl,
                Description = description,
                Source = source,
                SourceUrl = string.IsNullOrWhiteSpace(FirstString(map, UrlKeys)) ? sourceUrl : FirstString(map, UrlKeys)
            };
        }

        private static bool HasAny(IDictionary<string, object> map, IEnumerable<string> keys)
        {
            return keys.Any(delegate(string key) { return map.Keys.Any(delegate(string actual) { return string.Equals(actual, key, StringComparison.OrdinalIgnoreCase); }); });
        }

        private static string FirstString(IDictionary<string, object> map, IEnumerable<string> keys)
        {
            foreach (string key in keys)
            {
                object value = map.FirstOrDefault(delegate(KeyValuePair<string, object> pair) { return string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase); }).Value;
                if (value == null) continue;
                if (!(value is string) && value is IEnumerable) continue;
                string text = Convert.ToString(value, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            return string.Empty;
        }

        private static bool FirstBool(IDictionary<string, object> map, IEnumerable<string> keys)
        {
            foreach (string key in keys)
            {
                KeyValuePair<string, object> pair = map.FirstOrDefault(delegate(KeyValuePair<string, object> value)
                {
                    return string.Equals(value.Key, key, StringComparison.OrdinalIgnoreCase);
                });
                if (pair.Value == null) continue;
                if (pair.Value is bool) return (bool)pair.Value;
                string text = Convert.ToString(pair.Value, CultureInfo.InvariantCulture);
                bool parsed;
                if (bool.TryParse(text, out parsed)) return parsed;
                if (text == "1" || string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase)) return true;
                if (text == "0" || string.Equals(text, "no", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return false;
        }

        private static string FirstRecurrenceText(IDictionary<string, object> map, IEnumerable<string> keys)
        {
            foreach (string key in keys)
            {
                KeyValuePair<string, object> pair = map.FirstOrDefault(delegate(KeyValuePair<string, object> candidate)
                {
                    return string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase);
                });
                if (pair.Value == null) continue;
                string text = FormatRecurrenceValue(pair.Value);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            return string.Empty;
        }

        private static string FormatRecurrenceValue(object value)
        {
            if (value is bool) return (bool)value ? "定期" : string.Empty;
            IDictionary<string, object> map = value as IDictionary<string, object>;
            if (map != null)
            {
                string direct = FirstString(map, new[] { "text", "label", "name", "rule", "description", "desc" });
                if (!string.IsNullOrWhiteSpace(direct)) return direct;
                string type = FirstString(map, new[] { "type", "frequency", "freq", "unit" });
                string valueText = FirstString(map, new[] { "value", "interval", "count", "every" });
                string day = FirstString(map, new[] { "day", "weekday", "weekdays", "date", "dates" });
                string[] parts = new[] { type, valueText, day }.Where(delegate(string part) { return !string.IsNullOrWhiteSpace(part); }).ToArray();
                return string.Join(" ", parts);
            }
            IEnumerable list = value as IEnumerable;
            if (list != null && !(value is string))
            {
                List<string> parts = new List<string>();
                foreach (object child in list)
                {
                    string part = FormatRecurrenceValue(child);
                    if (!string.IsNullOrWhiteSpace(part)) parts.Add(part);
                }
                return string.Join(", ", parts.ToArray());
            }
            string textValue = Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.IsNullOrWhiteSpace(textValue) ? string.Empty : textValue;
        }

        private static DateTime? FirstDate(IDictionary<string, object> map, IEnumerable<string> keys)
        {
            foreach (string key in keys)
            {
                KeyValuePair<string, object> pair = map.FirstOrDefault(delegate(KeyValuePair<string, object> candidate) { return string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase); });
                if (pair.Value == null) continue;
                DateTime? parsed = ParseDate(pair.Value);
                if (parsed.HasValue) return parsed;
            }
            return null;
        }

        private static DateTime? ParseDate(object value)
        {
            if (value is int || value is long || value is double || value is decimal)
            {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (number > 100000000000) number /= 1000.0;
                if (number > 1000000000) return DateTimeOffset.FromUnixTimeSeconds((long)number).LocalDateTime;
            }
            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text)) return null;
            DateTimeOffset offset;
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out offset)) return offset.LocalDateTime;
            DateTime date;
            if (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out date)) return date;
            return null;
        }

        private static bool LooksRelative(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return text.Contains("版本结束") || text.Contains("结束前") || text.Contains("结束后") || text.Contains("持续至") ||
                text.IndexOf("until", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
