using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;

namespace LittleCountdown
{
    [DataContract]
    public sealed class GameEventEvidence
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Source { get; set; }
        [DataMember] public string Url { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public DateTime? StartAt { get; set; }
        [DataMember] public DateTime? EndAt { get; set; }
        [DataMember] public DateTime FetchedAt { get; set; }
        [DataMember] public string EndKind { get; set; }
        [DataMember] public DateTime? SourceUpdatedAt { get; set; }
    }

    // Shared by both desktop applications. No fuzzy/substring-only matching.
    internal static class GameEventMerger
    {
        public const int Version = 3;
        private static bool Eq(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }
        private static string Text(string value)
        {
            return GameEventIdentity.NormalizeTitle((value ?? "").Normalize(NormalizationForm.FormKC));
        }

        public static string Node(GameEvent item)
        {
            if (!string.IsNullOrWhiteSpace(item.DeadlineKind)) return item.DeadlineKind;
            string title = item.Title ?? "";
            if (item.Category == GameEventCategories.Shop || Regex.IsMatch(title, "商店.*(结束|关闭|兑换)|[（(]活动商店[）)]")) return "shop";
            if (Regex.IsMatch(title, "排名奖励.*(领取|截止)|排名领奖")) return "rank-claim";
            if (Regex.IsMatch(title, "任务奖励.*(领取|截止)")) return "task-claim";
            if (item.Category == GameEventCategories.Claim && !Regex.IsMatch(title, "签到|登录|登陆")) return "claim";
            if (item.IsGacha || item.Category == GameEventCategories.Banner)
                return "banner:" + (string.IsNullOrWhiteSpace(item.GachaKind) && item.Game == GameIds.BlueArchive ? "character" : item.GachaKind ?? "");
            if (item.Category == GameEventCategories.Maintenance) return "maintenance";
            return "activity";
        }

        public static string Name(GameEvent item)
        {
            string name = string.IsNullOrWhiteSpace(item.ActivityName) ? item.Title ?? "" : item.ActivityName;
            name = name.Normalize(NormalizationForm.FormKC).Trim();
            name = Regex.Replace(name, @"^(?:【预告】|\[预告\]|活动预告[:：]?|预告[:：])\s*", "");
            // Preserve rerun/phase/version and character costume qualifiers.
            name = Regex.Replace(name, @"^(?:限时活动|限时网页活动|限时签到|限时招募|活动)(?:[:：]|(?=[【「]))\s*", "");
            name = Regex.Replace(name, @"[（(](?:活动商店|商店关闭|商店和奖励兑换结束|任务奖励领取截止|排名奖励领取截止|奖励领取截止)[）)]$", "");
            // Use only known provider wording. Never strip a phase or a reward checkpoint.
            if (item.Game == GameIds.Genshin)
            {
                name = Regex.Replace(name, @"^「([^」]+)」(?:活动说明|.+挑战|区域探索限时奖励|时限内完成(?:探索|魔神)任务.*)$", delegate(Match m)
                {
                    if (Regex.IsMatch(m.Value, @"上半|下半|阶段|复刻|第.{1,3}期")) return m.Value;
                    return m.Groups[1].Value;
                });
                name = Regex.Replace(name, @"^魔神任务「([^」]+)」限时奖励$", "$1");
            }
            if (item.Game == GameIds.BlueArchive)
                name = Regex.Replace(name, @"^(综合战术测试[:：]【?)(防御|射击|突破|护卫)测试(?=\s*[·•])","$1$2");
            if (item.Game == GameIds.Arknights)
                name = Regex.Replace(name, @"^(?:集成战略|生息演算)「([^」]+)」$", "$1");
            // Only an unambiguous quoted activity headline may shed its descriptive suffix.
            Match quoted = Regex.Match(name, @"^[「【](?<name>[^」】]+)[」】](?:活动[:：].*|活动|)$");
            if (quoted.Success) name = quoted.Groups["name"].Value;
            return Text(name);
        }

        private static HashSet<string> Members(GameEvent item)
        {
            IEnumerable<string> members = item.GachaMembers ?? new List<string>();
            if (!members.Any() && item.Game == GameIds.BlueArchive && (item.Title ?? "").StartsWith("卡池：", StringComparison.Ordinal))
                members = item.Title.Substring(3).Split('、');
            return new HashSet<string>(members.Select(Text), StringComparer.OrdinalIgnoreCase);
        }

        public static bool CanRestoreCompleted(GameEvent old, GameEvent current)
        {
            if (!SameEvent(old, current)) return false;
            if (!SamePeriod(old, current)) return false;
            HashSet<string> members = Members(current);
            return members.Count == 0 || members.IsSubsetOf(Members(old));
        }

        private static bool SamePeriod(GameEvent a, GameEvent b)
        {
            if (a.IsRecurring != b.IsRecurring) return false;
            if (!Eq(a.CycleKey, b.CycleKey)) return false;
            if (a.IsRecurring && (!Eq(a.RecurrenceText, b.RecurrenceText) || !Eq(a.RecurrenceId, b.RecurrenceId))) return false;
            if (a.StartAt.HasValue && b.StartAt.HasValue)
            {
                // A maintenance opening may be reported as midnight, 14:00 or 18:00.
                // Requiring close starts AND overlapping windows prevents adjacent cycles merging.
                double startDelta = Math.Abs((a.StartAt.Value - b.StartAt.Value).TotalHours);
                if (startDelta > 18)
                {
                    // Version maintenance can shift a month-long event's nominal start by a day.
                    // The two feeds must agree on the title and the exact end of that long event.
                    if (startDelta > 30 || Eq(a.Source,b.Source) || !a.EndAt.HasValue || !b.EndAt.HasValue ||
                        (a.EndAt.Value-a.StartAt.Value).TotalDays < 7 || (b.EndAt.Value-b.StartAt.Value).TotalDays < 7 ||
                        Math.Abs((a.EndAt.Value-b.EndAt.Value).TotalSeconds) > 90 || !Eq(Name(a),Name(b))) return false;
                }
                if (a.EndAt.HasValue && b.StartAt.Value >= a.EndAt.Value) return false;
                if (b.EndAt.HasValue && a.StartAt.Value >= b.EndAt.Value) return false;
                return true;
            }
            // Missing starts need practically identical explicit deadlines; never guess a period.
            return a.EndAt.HasValue && b.EndAt.HasValue && Math.Abs((a.EndAt.Value - b.EndAt.Value).TotalSeconds) <= 90;
        }

        public static bool SameEvent(GameEvent a, GameEvent b)
        {
            if (a == null || b == null || !Eq(a.Game, b.Game) || !Eq(a.Server, b.Server) || !Eq(Node(a), Node(b))) return false;
            if (!SamePeriod(a, b)) return SameObservation(a, b);
            if (Node(a).StartsWith("banner:", StringComparison.Ordinal))
            {
                HashSet<string> am = Members(a), bm = Members(b);
                if (am.Count > 0 && bm.Count > 0)
                    return am.IsSubsetOf(bm) || bm.IsSubsetOf(am);
            }
            string first=Name(a), second=Name(b);
            if (first.Length==0 || second.Length==0) return false;
            if (Eq(first,second)) return true;
            // The BA news API occasionally truncates a title at the first subtitle marker.
            if (a.Game==GameIds.BlueArchive && a.EndAt.HasValue && b.EndAt.HasValue &&
                Math.Abs((a.EndAt.Value-b.EndAt.Value).TotalSeconds)<=90)
            {
                GameEvent official = Official(a) ? a : Official(b) ? b : null;
                if (official==null || !(official.Title??"").EndsWith("～")) return false;
                var calendar = official==a ? b : a;
                string headline = (official.Title??"").TrimEnd('～');
                return headline.Length >= 8 && (calendar.Title??"").Replace(" ","").StartsWith("活动【"+headline.Replace(" ","")+"～",StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        private static bool SameObservation(GameEvent a, GameEvent b)
        {
            // Repeated copies of a relative row in the same feed can be deduplicated;
            // a different feed or completion from a prior refresh still needs period evidence.
            return !a.StartAt.HasValue && !b.StartAt.HasValue && !a.EndAt.HasValue && !b.EndAt.HasValue &&
                !string.IsNullOrWhiteSpace(a.Id) && Eq(a.Id, b.Id) && Eq(a.Source, b.Source) &&
                Eq(a.Title, b.Title) && Eq(a.EndText, b.EndText) && Eq(a.RecurrenceText, b.RecurrenceText) && Eq(a.CycleKey, b.CycleKey);
        }

        private static bool Official(GameEvent item)
        {
            return (item.Source ?? "").EndsWith("-official", StringComparison.OrdinalIgnoreCase);
        }

        private static int Priority(GameEvent item)
        {
            int score = item.IsStale ? 0 : 1000;
            if (Official(item)) score += 100;
            if (item.EndKind == GameEventTimeCertainty.Explicit) score += 200;
            return score;
        }

        private static List<GameEventEvidence> Evidence(GameEvent item)
        {
            if (item.Evidence != null && item.Evidence.Count > 0) return item.Evidence.ToList();
            return new List<GameEventEvidence> { new GameEventEvidence {
                Id = item.Id, Source = item.Source, Url = item.SourceUrl, Title = item.Title,
                StartAt = item.StartAt, EndAt = item.EndAt, EndKind = item.EndKind, FetchedAt = item.FetchedAt, SourceUpdatedAt = item.SourceUpdatedAt
            }};
        }

        public static List<GameEvent> Merge(IEnumerable<GameEvent> input)
        {
            // Complete groups first, then single-character announcements. Deterministic ordering
            // avoids provider selection order deciding whose date wins.
            List<GameEvent> ordered = (input ?? new List<GameEvent>()).Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title))
                .OrderByDescending(x => Members(x).Count).ThenByDescending(Priority)
                .ThenByDescending(x => x.SourceUpdatedAt)
                .ThenByDescending(x => x.FetchedAt).ThenBy(x => x.Source, StringComparer.Ordinal)
                .ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
            List<List<GameEvent>> groups = new List<List<GameEvent>>();
            foreach (GameEvent item in ordered)
            {
                // A member of an explicit banner group may match the group but not its other members.
                // All period checks still have to pass: no transitive time-window chains.
                List<List<GameEvent>> candidates = groups.Where(g => SameEvent(g[0], item) && g.All(x => SamePeriod(x, item) || SameObservation(x, item))).ToList();
                if (candidates.Count == 1) candidates[0].Add(item);
                else groups.Add(new List<GameEvent> { item });
            }
            List<GameEvent> output = new List<GameEvent>();
            foreach (List<GameEvent> group in groups)
            {
                GameEvent winner = group.OrderByDescending(Priority).ThenByDescending(x => x.SourceUpdatedAt).ThenByDescending(x => x.FetchedAt)
                    .ThenBy(x => x.Source, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).First();
                GameEvent result = winner.Clone(winner.IsStale);
                result.Evidence = group.SelectMany(Evidence).GroupBy(e => (e.Source ?? "") + "|" + e.Id + "|" + e.Url + "|" + e.Title + "|" + e.StartAt + "|" + e.EndAt)
                    .Select(g => g.OrderByDescending(e => e.FetchedAt).First()).OrderBy(e => e.Source).ThenBy(e => e.Id).ToList();
                result.DeadlineKind = Node(winner);
                result.ActivityName = string.IsNullOrWhiteSpace(winner.ActivityName) ? winner.Title : winner.ActivityName;
                result.GachaMembers = group.SelectMany(x => x.GachaMembers ?? new List<string>()).Distinct().ToList();
                if (Members(group[0]).Count > 1) result.Title = group[0].Title;
                result.IsCompleted = group.Any(x => x.IsCompleted && (CanRestoreCompleted(x, result) || SameObservation(x, result)));
                if (!result.StartAt.HasValue) result.StartAt = group.Select(x => x.StartAt).FirstOrDefault(x => x.HasValue);
                if (string.IsNullOrWhiteSpace(result.BannerUrl)) result.BannerUrl = group.Select(x => x.BannerUrl).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                if (string.IsNullOrWhiteSpace(result.Description)) result.Description = group.Select(x => x.Description).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                List<DateTime> ends = result.Evidence.Where(e => e.EndAt.HasValue).Select(e => e.EndAt.Value).ToList();
                result.HasTimeConflict = ends.Count > 1 && (ends.Max() - ends.Min()).TotalSeconds > 90;
                output.Add(result);
            }
            return output.OrderBy(x => x.EndAt ?? DateTime.MaxValue).ThenBy(x => x.Game).ThenBy(x => x.Title).ToList();
        }

        // Source IDs are local to a feed. Include node and occurrence even when a provider reuses IDs.
        public static string DisplayKey(GameEvent item)
        {
            return item.Game + "|" + item.Server + "|" + Node(item) + "|" + item.Source + "|" + item.Id + "|" +
                Name(item) + "|" + item.StartAt + "|" + item.EndAt + "|" + item.CycleKey;
        }

        public static string Tooltip(GameEvent item)
        {
            StringBuilder text = new StringBuilder(item.Title);
            if (item.HasTimeConflict) text.Append("\n来源时间存在差异；当前采用：" + GameEventSourceOptions.GetDisplayName(item.Source));
            foreach (GameEventEvidence e in Evidence(item))
            {
                if (e.Source=="gamecal-summary" && item.Evidence!=null && item.Evidence.Any(v=>v.Source=="gamecal" && v.Id==e.Id && v.EndAt==e.EndAt)) continue;
                text.Append("\n" + GameEventSourceOptions.GetDisplayName(e.Source) + "：" + e.Title);
                if (e.EndAt.HasValue) text.Append(" · " + e.EndAt.Value.ToString("yyyy-MM-dd HH:mm"));
                if (!string.IsNullOrWhiteSpace(e.Url)) text.Append("\n" + e.Url);
            }
            return text.ToString();
        }
    }
}
