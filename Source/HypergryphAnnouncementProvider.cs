using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LittleCountdown
{
    public sealed class ArknightsOfficialProvider : HypergryphAnnouncementProvider
    {
        public ArknightsOfficialProvider() : base(GameIds.Arknights, "ak") { }
    }

    public sealed class EndfieldOfficialProvider : HypergryphAnnouncementProvider
    {
        public EndfieldOfficialProvider() : base(GameIds.Endfield, "endfield") { }
    }

    // Both official news pages expose a public index in their rendered HTML.
    // An index brief is truncated; dates and section names come from the article.
    public abstract class HypergryphAnnouncementProvider : GameEventProvider
    {
        private readonly string _game, _news;
        private bool Endfield { get { return _game == GameIds.Endfield; } }
        private static readonly Regex Article = new Regex(
            @"""cid"":""(?<id>\d{1,12})"",""tab"":""(?<tab>1|notices|events)"",""sticky"":(?:true|false),""title"":""(?<title>[^""]{1,180})"",""author"":""[^""]*"",""displayTime"":(?<unix>\d{10})");
        private const string Timestamp = @"(?:(?:20\d\d年)?\d{1,2}月\d{1,2}日|20\d\d[/.-]\d{1,2}[/.-]\d{1,2})\s*\d{1,2}:\d\d(?::\d\d)?";
        private static readonly Regex Range = new Regex(
            @"(?:(?<start>" + Timestamp + @")|(?:「[^」]+」)?版本更新后)\s*(?:[（(](?:服务器时间|UTC\+8)[）)])?\s*[-~～—–至]\s*(?:(?<end>" +
            Timestamp + @")|(?<relative>版本更新维护前|版本结束前))");
        private static readonly Regex Single = new Regex(
            @"(?:活动结束时间|截止时间|使用期限截止至|领取结束时间)[：:\s]*(?<end>" + Timestamp + ")");
        private static readonly Regex Schedule = new Regex(
            @"(?:活动时间|开放时间|发放时间|赛季更新|售卖时间|开启时间|关卡开放时间)[：:\s]*$");
        private static readonly Regex Paragraph = new Regex(@"<(?:p|h[1-6])\b[^>]*>(.*?)</(?:p|h[1-6])>", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        protected HypergryphAnnouncementProvider(string game, string host)
        {
            _game = game;
            _news = "https://" + host + ".hypergryph.com/news";
        }

        public string Id { get { return _game + "-official"; } }
        public bool Supports(string game) { return string.Equals(game, _game, StringComparison.OrdinalIgnoreCase); }

        public List<GameEvent> FetchEvents(string game, GameEventFetchOptions options)
        {
            if (!Supports(game) || (options != null && !string.Equals(options.Server, "CN", StringComparison.OrdinalIgnoreCase)))
                throw new GameProviderException(GameProviderErrorKind.ProviderUnavailable, Id, "鹰角官网仅提供对应游戏的国服公告");
            int timeout = options == null ? 9000 : options.TimeoutMilliseconds;
            return Load(GameEventHttp.Get(_news, timeout, Id),
                url => GameEventHttp.Get(url, Math.Min(6000, timeout), Id), DateTime.Now);
        }

        internal List<GameEvent> Load(string index, Func<string, string> read, DateTime now)
        {
            var posts = Article.Matches(index.Replace("\\\"", "\"")).Cast<Match>()
                .Where(m => Endfield ? m.Groups["tab"].Value != "1" : m.Groups["tab"].Value == "1")
                .Select(m => new {
                    Url = _news + "/" + m.Groups["id"].Value,
                    Title = WebUtility.HtmlDecode(m.Groups["title"].Value),
                    Issued = DateTimeOffset.FromUnixTimeSeconds(long.Parse(m.Groups["unix"].Value, CultureInfo.InvariantCulture)).ToOffset(TimeSpan.FromHours(8)).DateTime
                }).Where(x => x.Issued >= now.AddDays(-90))
                .GroupBy(x => x.Url).Select(g => g.First()).OrderByDescending(x => x.Issued).ToList();
            if (posts.Count == 0)
                throw new GameProviderException(GameProviderErrorKind.SchemaError, Id, "官网没有可识别的近期公告");
            var version = posts.FirstOrDefault(x => x.Title.Contains("版本更新说明"));
            var selected = posts.Where(x => version == null || x.Issued >= version.Issued)
                .OrderByDescending(x => x == version).Take(8).ToList();
            // Keep a bounded number of outstanding requests even on a long news page.
            var results = new List<GameEvent>[selected.Count];
            var errors = new GameProviderException[selected.Count];
            Parallel.For(0, selected.Count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                var post = selected[i];
                try
                {
                    results[i] = ParseArticle(post.Title, read(post.Url), post.Url, post.Issued, now, version != null);
                }
                catch (GameProviderException ex) { errors[i] = ex; }
            });
            var rows = results.Where(r => r != null).SelectMany(r => r)
                .OrderBy(r => r.Description.Contains("版本更新说明")).ToList();
            // The version article lists these banners separately. Keep both
            // unless the detailed article covers the same pair and period.
            foreach (var pair in rows.Where(r => r.ActivityName == "重构寻访 重构申领").ToArray())
            {
                rows.RemoveAll(r => r.Description.Contains("版本更新说明") && r.IsGacha &&
                    r.StartAt == pair.StartAt && r.EndAt == pair.EndAt &&
                    pair.Title.Contains(r.Title));
            }
            if (rows.Count == 0)
                throw errors.FirstOrDefault(e => e != null) ?? new GameProviderException(GameProviderErrorKind.NoData, Id, "官网暂未发布可识别的当前或未来活动");
            return GameEventNormalizer.Normalize(rows, _game, Id, _news, now);
        }

        private static DateTime? ReadTime(string raw, DateTime reference, bool end)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string text = raw.Replace('年', '/').Replace('月', '/').Replace("日", " ").Replace('-', '/').Replace('.', '/');
            bool hasYear = text.Count(c => c == '/') == 2;
            if (!hasYear) text = reference.Year.ToString(CultureInfo.InvariantCulture) + "/" + text;
            DateTime parsed;
            if (!DateTime.TryParseExact(text, new[] { "yyyy/M/d H:mm", "yyyy/M/d H:mm:ss" }, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out parsed)) return null;
            if (!hasYear)
            {
                if (reference.Month >= 10 && parsed.Month <= 3) parsed = parsed.AddYears(1);
                else if (!end && reference.Month <= 3 && parsed.Month >= 10) parsed = parsed.AddYears(-1);
            }
            return parsed;
        }

        private static DateTime? Local(DateTime? china)
        {
            if (!china.HasValue) return null;
            return new DateTimeOffset(DateTime.SpecifyKind(china.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(8)).LocalDateTime;
        }

        private static string ShortTitle(string title)
        {
            return Regex.Replace(Regex.Replace(title, @"^\[[^\]]+\]", ""), @"(?:即将开启|开启|说明|开放)$", "").Trim();
        }

        internal List<GameEvent> ParseArticle(string title, string html, string url, DateTime published, DateTime now, bool currentVersion)
        {
            string content = Regex.Replace(html, @"<(?:script|style)\b[^>]*>.*?</(?:script|style)>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            string[] lines = Paragraph.Matches(content).Cast<Match>()
                .Select(m => WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, "<[^>]*>", "")).Trim())
                .Where(s => s.Length > 0).ToArray();
            var rows = new List<GameEvent>();
            string section = ShortTitle(title);
            string lastLabel = "", parent = "";
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                Match heading = Regex.Match(line, Endfield ? @"^(?:\d{1,2}[.、]|○)\s*(.{1,75})$" : @"^[一二三四五六七八九十]+、(.{1,75})$");
                if (heading.Success)
                {
                    section = ShortTitle(heading.Groups[1].Value);
                    if (Endfield && !line.StartsWith("○", StringComparison.Ordinal))
                        parent = Regex.Match(section, "^「([^」]+)」").Groups[1].Value;
                    lastLabel = "";
                    continue;
                }
                Match range = Range.Match(line);
                bool single = !range.Success;
                if (single)
                {
                    if (Schedule.IsMatch(line)) { lastLabel = line; continue; }
                    range = Single.Match(line);
                    if (!range.Success) { lastLabel = ""; continue; }
                }
                string prefix = line.Substring(0, range.Index).Trim();
                string label = Schedule.IsMatch(prefix) ? prefix : lastLabel;
                if (!single && string.IsNullOrEmpty(label)) continue;
                lastLabel = !single && prefix.Length == 0 ? label : "";
                DateTime? start = ReadTime(range.Groups["start"].Value, published, false);
                DateTime? end = ReadTime(range.Groups["end"].Value, start ?? published, true);
                string relative = range.Groups["relative"].Value;
                if (range.Groups["start"].Success && !start.HasValue) continue;
                if (relative.Length > 0)
                {
                    if (!Endfield || !currentVersion || !start.HasValue) continue;
                }
                else if (!end.HasValue || Local(end) <= now || start >= end) continue;

                var item = new GameEvent { Game = _game, Server = "CN", Source = Id, SourceUrl = url,
                    Title = section, Description = title, Category = GameEventCategories.Event, FetchedAt = now,
                    StartAt = Local(start), EndAt = Local(end), EndText = relative,
                    EndKind = end.HasValue ? GameEventTimeCertainty.Explicit : GameEventTimeCertainty.Relative };
                if (Endfield) FormatEndfield(item, parent, label);
                else FormatArknights(item, title, label, line, lines, i);
                if (!string.IsNullOrWhiteSpace(item.Title)) rows.Add(item);
            }
            return rows;
        }

        private static void FormatEndfield(GameEvent item, string parent, string label)
        {
            string text = item.Title;
            Match name = Regex.Match(text, "^「([^」]+)」");
            if (text.Contains("寻访") || text.Contains("申领"))
            {
                item.IsGacha = true;
                item.GachaKind = text.Contains("寻访") ? "character" : "weapon";
                if (text.Contains("重构寻访") && text.Contains("重构申领"))
                {
                    item.ActivityName = "重构寻访 重构申领";
                    item.GachaKind = "mixed";
                    // GameCal places the combined announcement on the weapon node.
                    item.DeadlineKind = "banner:weapon";
                }
                return;
            }
            if (name.Success) item.Title = name.Groups[1].Value;
            if (label.Contains("赛季更新") && parent.Length > 0 && parent != item.Title) item.Title = parent + " · " + item.Title;
            if (text.EndsWith("的谢礼", StringComparison.Ordinal)) item.ActivityName = text.Substring(0, text.Length - 3).Replace("|", "");
        }

        private static void FormatArknights(GameEvent item, string title, string label, string line, string[] lines, int index)
        {
            string text = item.Title;
            if (line.Contains("使用期限截止至"))
            {
                item.Category = GameEventCategories.Claim;
                item.Title = line.Substring(0, line.IndexOf("使用期限截止至", StringComparison.Ordinal)).Trim('◆', ' ') + " · 使用截止";
            }
            else if (label.Contains("售卖时间") && index > 0)
            {
                item.Category = GameEventCategories.Shop;
                Match bundle = Regex.Match(lines[index - 1], @"^\[([^\]]+)\]");
                item.Title = bundle.Success ? bundle.Groups[1].Value : text;
            }
            else if (text.Contains("SideStory"))
            {
                item.Title = text.Replace("限时复刻", "复刻");
                if (label.Contains("关卡")) item.Category = GameEventCategories.Stage;
                else if (label.Contains("开放时间") && index + 1 < lines.Length && lines[index + 1].Contains("兑换说明"))
                {
                    item.Category = GameEventCategories.Shop;
                    item.Title += "（活动商店）";
                }
                // A SideStory often includes a later exchange period in its headline range.
                // Use the dedicated stage and shop windows when both are listed.
                else if (label.Contains("活动时间") && lines.Any(x => x.Contains("活动关卡开启时间"))) item.Title = "";
            }
            else if (text.Contains("寻访") && Regex.IsMatch(text, @"【[^】]+】"))
            {
                item.Title = Regex.Match(text, @"【([^】]+)】").Groups[1].Value + (text.Contains("复刻") ? "·复刻" : "");
                item.IsGacha = true;
                item.GachaKind = "character";
                // PRTS uses the activity node for these named recruitment pages.
                item.DeadlineKind = "activity";
            }
            else if (text.Contains("上架")) item.Category = GameEventCategories.Shop;
            else if (text.Contains("签到") && title.Contains("纪念限时活动")) item.Title = ShortTitle(title);
            else item.Title = Regex.Replace(text, "^「([^」]+)」纪念活动$", "$1");
        }
    }
}
