using System;
using System.Collections.Generic;
using System.Linq;

namespace LittleCountdown
{
    internal sealed class GameEventRecurringRule
    {
        public string Id { get; private set; }
        public string Game { get; private set; }
        public string Title { get; private set; }
        public string Kind { get; private set; }
        public int Weekday { get; private set; }
        public int Day { get; private set; }
        public DateTime StartDate { get; private set; }
        public int EveryDays { get; private set; }
        public int Hour { get; private set; }
        public int Minute { get; private set; }
        public int DurationDays { get; private set; }

        private GameEventRecurringRule(string id, string game, string title, string kind,
            int weekday, int day, DateTime startDate, int everyDays, int hour, int minute, int durationDays)
        {
            Id = id;
            Game = game;
            Title = title;
            Kind = kind;
            Weekday = weekday;
            Day = day;
            StartDate = startDate;
            EveryDays = everyDays;
            Hour = hour;
            Minute = minute;
            DurationDays = durationDays;
        }

        public static GameEventRecurringRule Weekly(string id, string game, string title, int weekday, int hour, int minute)
        {
            return new GameEventRecurringRule(id, game, title, "weekly", weekday, 0, DateTime.MinValue, 0, hour, minute, 0);
        }

        public static GameEventRecurringRule Monthly(string id, string game, string title, int day, int hour, int minute)
        {
            return new GameEventRecurringRule(id, game, title, "monthly", 0, day, DateTime.MinValue, 0, hour, minute, 0);
        }

        public static GameEventRecurringRule Interval(string id, string game, string title, DateTime startDate, int everyDays, int hour, int minute)
        {
            return new GameEventRecurringRule(id, game, title, "interval", 0, 0, startDate.Date, Math.Max(1, everyDays), hour, minute, 0);
        }
    }

    internal static class GameEventRecurringCatalog
    {
        private const string Source = "gamecal-recurring";
        private const string SourceUrl = "https://gamecal.nv5.me/";

        public static List<GameEvent> Build(string game, string server, DateTime from, DateTime to)
        {
            return Build(game, server, from, to, DateTime.Now);
        }

        internal static List<GameEvent> Build(string game, string server, DateTime from, DateTime to, DateTime now)
        {
            List<GameEvent> events = new List<GameEvent>();
            foreach (GameEventRecurringRule rule in GetRules(game))
            {
                // GameCal displays the current cycle for each rule.  Generating a
                // window of historical/future cycles made the same recurring task
                // appear several times in the week/month views.
                DateTime start = GetClosestStart(rule, now);
                DateTime end = GetNextBoundary(rule, start);
                if (rule.DurationDays > 0) end = start.AddDays(rule.DurationDays);
                if (end <= from || start >= to) continue;
                events.Add(new GameEvent
                {
                    Id = "recurring:" + rule.Id + ":" + start.ToString("yyyyMMddHHmm"),
                    RecurrenceId = rule.Id,
                    CycleKey = start.ToString("yyyy-MM-ddTHH:mm:ss"),
                    Game = rule.Game,
                    Server = string.IsNullOrWhiteSpace(server) ? "CN" : server,
                    Title = rule.Title,
                    Category = GameEventCategories.Event,
                    StartAt = start,
                    EndAt = end,
                    EndKind = GameEventTimeCertainty.Explicit,
                    RecurrenceText = GetRuleText(rule),
                    Source = Source,
                    SourceUrl = SourceUrl,
                    FetchedAt = now
                });
            }
            return GameEventNormalizer.Normalize(events, game, Source, SourceUrl, now);
        }

        private static IEnumerable<GameEventRecurringRule> GetRules(string game)
        {
            if (string.Equals(game, GameIds.Genshin, StringComparison.OrdinalIgnoreCase))
            {
                return new[]
                {
                    GameEventRecurringRule.Weekly("gamecal-genshin-weekly", game, "周本", 1, 4, 0),
                    GameEventRecurringRule.Monthly("gamecal-genshin-spiral", game, "深境螺旋", 16, 4, 0),
                    GameEventRecurringRule.Monthly("gamecal-genshin-imaginarium", game, "幻想真境剧诗", 1, 4, 0)
                };
            }
            if (string.Equals(game, GameIds.Zzz, StringComparison.OrdinalIgnoreCase))
            {
                return new[]
                {
                    GameEventRecurringRule.Interval("gamecal-zzz-deadly-assault", game, "危局强袭战", new DateTime(2026, 1, 30), 14, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-zzz-defense", game, "式舆防卫战", new DateTime(2026, 2, 6), 14, 4, 0),
                    GameEventRecurringRule.Weekly("gamecal-zzz-zero-cavern", game, "零号空洞", 1, 4, 0),
                    GameEventRecurringRule.Weekly("gamecal-zzz-weekly", game, "周本", 1, 4, 0)
                };
            }
            if (string.Equals(game, GameIds.StarRail, StringComparison.OrdinalIgnoreCase))
            {
                return new[]
                {
                    GameEventRecurringRule.Weekly("gamecal-starrail-weekly", game, "周本", 1, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-starrail-currency", game, "货币战争", new DateTime(2026, 2, 2), 14, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-starrail-apocalyptic-shadow", game, "末日幻影", new DateTime(2025, 12, 22), 42, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-starrail-divergent-universe", game, "差分宇宙", new DateTime(2026, 2, 9), 14, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-starrail-simulated-universe", game, "虚构叙事", new DateTime(2026, 1, 5), 42, 4, 0),
                    GameEventRecurringRule.Interval("gamecal-starrail-memory-of-chaos", game, "混沌回忆", new DateTime(2026, 1, 19), 42, 4, 0)
                };
            }
            if (string.Equals(game, GameIds.WutheringWaves, StringComparison.OrdinalIgnoreCase))
            {
                return new[]
                {
                    GameEventRecurringRule.Monthly("gamecal-ww-mingge", game, "冥歌海墟", 16, 4, 0),
                    GameEventRecurringRule.Weekly("gamecal-ww-thousand-gates", game, "千道门扉的异想", 1, 4, 0),
                    GameEventRecurringRule.Monthly("gamecal-ww-tower", game, "逆境深塔", 1, 4, 0),
                    GameEventRecurringRule.Weekly("gamecal-ww-weekly", game, "周本", 1, 4, 0)
                };
            }
            if (string.Equals(game, GameIds.Endfield, StringComparison.OrdinalIgnoreCase))
                return new[] { GameEventRecurringRule.Weekly("gamecal-endfield-weekly", game, "周常", 1, 4, 0) };
            return new GameEventRecurringRule[0];
        }

        private static IEnumerable<DateTime> EnumerateStarts(GameEventRecurringRule rule, DateTime from, DateTime to)
        {
            DateTime cursor;
            DateTime limit = to.AddDays(8);
            if (rule.Kind == "weekly")
            {
                cursor = AlignWeekly(from.AddDays(-7), rule.Weekday, rule.Hour, rule.Minute);
                while (cursor <= limit)
                {
                    yield return cursor;
                    cursor = cursor.AddDays(7);
                }
                yield break;
            }
            if (rule.Kind == "monthly")
            {
                DateTime month = new DateTime(from.Year, from.Month, 1).AddMonths(-1);
                DateTime lastMonth = new DateTime(limit.Year, limit.Month, 1).AddMonths(1);
                while (month <= lastMonth)
                {
                    int day = Math.Min(Math.Max(1, rule.Day), DateTime.DaysInMonth(month.Year, month.Month));
                    yield return new DateTime(month.Year, month.Month, day, rule.Hour, rule.Minute, 0);
                    month = month.AddMonths(1);
                }
                yield break;
            }
            DateTime baseDate = rule.StartDate.Date.AddHours(rule.Hour).AddMinutes(rule.Minute);
            int every = Math.Max(1, rule.EveryDays);
            if (baseDate < from.AddDays(-every))
            {
                long steps = (long)Math.Floor((from.AddDays(-every) - baseDate).TotalDays / every);
                baseDate = baseDate.AddDays(Math.Max(0, steps) * every);
                while (baseDate > from.AddDays(-every)) baseDate = baseDate.AddDays(-every);
            }
            cursor = baseDate;
            while (cursor <= limit)
            {
                if (cursor >= from.AddDays(-every)) yield return cursor;
                cursor = cursor.AddDays(every);
            }
        }

        private static DateTime GetClosestStart(GameEventRecurringRule rule, DateTime now)
        {
            if (rule.Kind == "weekly")
            {
                DateTime candidate = AlignWeekly(now, rule.Weekday, rule.Hour, rule.Minute);
                return candidate > now ? candidate.AddDays(-7) : candidate;
            }
            if (rule.Kind == "monthly")
            {
                DateTime month = new DateTime(now.Year, now.Month, 1);
                int day = Math.Min(Math.Max(1, rule.Day), DateTime.DaysInMonth(month.Year, month.Month));
                DateTime candidate = new DateTime(month.Year, month.Month, day, rule.Hour, rule.Minute, 0);
                if (candidate > now)
                {
                    month = month.AddMonths(-1);
                    day = Math.Min(Math.Max(1, rule.Day), DateTime.DaysInMonth(month.Year, month.Month));
                    candidate = new DateTime(month.Year, month.Month, day, rule.Hour, rule.Minute, 0);
                }
                return candidate;
            }
            DateTime baseDate = rule.StartDate.Date.AddHours(rule.Hour).AddMinutes(rule.Minute);
            int every = Math.Max(1, rule.EveryDays);
            if (now <= baseDate) return baseDate;
            long steps = (long)Math.Floor((now - baseDate).TotalDays / every);
            return baseDate.AddDays(steps * every);
        }

        private static DateTime AlignWeekly(DateTime date, int weekday, int hour, int minute)
        {
            date = date.Date;
            int delta = (Math.Max(0, Math.Min(6, weekday)) - (int)date.DayOfWeek + 7) % 7;
            return date.AddDays(delta).AddHours(hour).AddMinutes(minute);
        }

        private static DateTime GetNextBoundary(GameEventRecurringRule rule, DateTime start)
        {
            if (rule.Kind == "weekly") return start.AddDays(7);
            if (rule.Kind == "monthly")
            {
                DateTime nextMonth = start.AddMonths(1);
                int day = Math.Min(Math.Max(1, rule.Day), DateTime.DaysInMonth(nextMonth.Year, nextMonth.Month));
                return new DateTime(nextMonth.Year, nextMonth.Month, day, rule.Hour, rule.Minute, 0);
            }
            return start.AddDays(Math.Max(1, rule.EveryDays));
        }

        private static string GetRuleText(GameEventRecurringRule rule)
        {
            string time = rule.Hour.ToString("00") + ":" + rule.Minute.ToString("00");
            if (rule.Kind == "weekly")
            {
                string[] days = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                return "每" + days[Math.Max(0, Math.Min(6, rule.Weekday))] + " " + time + " 刷新";
            }
            if (rule.Kind == "monthly") return "每月" + rule.Day + "日 " + time + " 刷新";
            return "每隔" + rule.EveryDays + "天 " + time + " 刷新";
        }
    }
}
