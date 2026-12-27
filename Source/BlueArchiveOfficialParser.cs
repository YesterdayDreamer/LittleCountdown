using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    internal static class BlueArchiveOfficialParser
    {
        private static readonly Regex Date = new Regex(@"(?:(?<y>\d{4})年)?(?<m>\d{1,2})月(?<d>\d{1,2})日\s*(?:(?<h>\d{1,2}):(?<min>\d{2}))?");

        public static List<GameEvent> Parse(string json, string game, string source, string sourceUrl)
        {
            IDictionary<string, object> root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as IDictionary<string, object>;
            IDictionary<string, object> data = Value(root, "data") as IDictionary<string, object>;
            IEnumerable rows = Value(data, "rows") as IEnumerable;
            if (rows == null) throw new GameProviderException(GameProviderErrorKind.SchemaError, source, "官网公告缺少 rows");
            List<GameEvent> result = new List<GameEvent>();
            foreach (object raw in rows)
            {
                IDictionary<string, object> row = raw as IDictionary<string, object>;
                if (row == null) continue;
                string title = GameEventText.Clean(Convert.ToString(Value(row, "title")), 120);
                string content = Convert.ToString(Value(row, "content"));
                string plain = WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(content, @"</(?:p|div|li|h\d)>|<br\s*/?>", "\n", RegexOptions.IgnoreCase), "<[^>]+>", " "));
                string id = Convert.ToString(Value(row, "id"));
                long publishedUnix;
                DateTime? published = long.TryParse(Convert.ToString(Value(row, "publishTime")), out publishedUnix) && publishedUnix > 0
                    ? (DateTime?)DateTimeOffset.FromUnixTimeMilliseconds(publishedUnix).ToOffset(TimeSpan.FromHours(8)).DateTime : null;
                string activityName = title;
                Match terrain = Regex.Match(plain, @"地形[:：]\s*(野外战|街区战|室内战)");
                if (Regex.IsMatch(title, "大决战|总力战") && terrain.Success && !title.Contains(terrain.Groups[1].Value))
                    activityName += " • " + terrain.Groups[1].Value;
                DateTime? activityStart = null;
                bool primaryAdded = false;
                bool primaryHeading = false;
                foreach (string text in plain.Split('\n'))
                {
                    string line = text.Trim();
                    if (Regex.IsMatch(line, @"[■]?(?:活动|招募)时间\s*$")) primaryHeading = true;
                    MatchCollection dates = Date.Matches(line);
                    if (dates.Count == 0) continue;
                    string node = "activity", suffix = "", category = GameEventCategories.Event;
                    bool primary = Regex.IsMatch(line, "活动持续时间|赛季持续时间|活动时间[:：]|招募时间[:：]") || primaryHeading;
                    if (line.Contains("商店") && Regex.IsMatch(line, "兑换|开放|关闭"))
                    { node = "shop"; category = GameEventCategories.Shop; suffix = "（商店和奖励兑换结束）"; }
                    else if (Regex.IsMatch(line, "排名奖励.*领取时间"))
                    { node = "rank-claim"; category = GameEventCategories.Claim; suffix = "（排名奖励领取截止）"; }
                    else if (Regex.IsMatch(line, "任务奖励.*领取时间"))
                    { node = "task-claim"; category = GameEventCategories.Claim; suffix = "（任务奖励领取截止）"; }
                    else if (!primary || primaryAdded) continue;
                    Match endMatch = dates[dates.Count - 1];
                    // An end without a clock time is not a confirmed deadline.
                    if (!endMatch.Groups["h"].Success || (node == "activity" && dates.Count < 2)) continue;
                    DateTime end, start;
                    DateTime reference = published ?? DateTime.Now;
                    int year = reference.Year;
                    if (dates[0].Groups["y"].Success) year = int.Parse(dates[0].Groups["y"].Value);
                    if (!dates[0].Groups["y"].Success)
                    {
                        int month = int.Parse(dates[0].Groups["m"].Value, CultureInfo.InvariantCulture);
                        if (reference.Month == 1 && month == 12) year--;
                        if (reference.Month == 12 && month == 1) year++;
                    }
                    if (!TryDate(endMatch, year, out end)) continue;
                    DateTime? starts = null;
                    if (dates.Count > 1 && dates[0].Groups["h"].Success && TryDate(dates[0], year, out start)) starts = start;
                    // The month/day of a maintenance opening helps with year rollover, but its hour is unknown.
                    if (dates.Count > 1 && !endMatch.Groups["y"].Success &&
                        int.Parse(endMatch.Groups["m"].Value) < int.Parse(dates[0].Groups["m"].Value)) end = end.AddYears(1);
                    if (node == "activity") { activityStart = starts; primaryAdded = true; primaryHeading = false; }
                    if (node == "shop" && !starts.HasValue) starts = activityStart;
                    bool banner = node == "activity" && title.Contains("招募") && !title.Contains("免费") && !title.Contains("必得") && !title.Contains("自选");
                    List<string> members = null;
                    if (banner)
                    {
                        string names = Regex.Replace(title, @"^(?:【预告】)?\s*限时(?:限定)?招募[:：]\s*", "");
                        if (names != title) members = names.Split(new[] { '、' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                        node = "banner:character"; category = GameEventCategories.Banner;
                    }
                    result.Add(new GameEvent {
                        Id = "ba-official:" + id + ":" + node, Game = game, Server = "CN",
                        Title = title + suffix, ActivityName = activityName, DeadlineKind = node, Category = category,
                        StartAt = starts, EndAt = end, EndKind = GameEventTimeCertainty.Explicit,
                        IsGacha = banner, GachaKind = banner ? "character" : "", GachaMembers = members,
                        Source = source, SourceUrl = sourceUrl, SourceUpdatedAt = published,
                        Description = line, BannerUrl = Convert.ToString(Value(row, "banner"))
                    });
                }
            }
            List<GameEvent> normalized = GameEventNormalizer.Normalize(result, game, source, sourceUrl, DateTime.Now);
            if (normalized.Count == 0) throw new GameProviderException(GameProviderErrorKind.NoData, source, "官网没有明确活动截止时间");
            return normalized;
        }

        private static object Value(IDictionary<string, object> map, string key)
        {
            object value; return map != null && map.TryGetValue(key, out value) ? value : null;
        }
        private static bool TryDate(Match m, int year, out DateTime date)
        {
            date = default(DateTime);
            try {
                date = new DateTime(m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : year,
                    int.Parse(m.Groups["m"].Value), int.Parse(m.Groups["d"].Value), int.Parse(m.Groups["h"].Value), int.Parse(m.Groups["min"].Value), 0);
                return true;
            } catch (ArgumentOutOfRangeException) { return false; }
        }
    }
}
