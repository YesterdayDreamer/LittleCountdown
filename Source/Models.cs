using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace LittleCountdown
{
    [DataContract]
    public sealed class CountdownItem
    {
        [DataMember(Order = 1)] public string Id { get; set; }
        [DataMember(Order = 2)] public string Title { get; set; }
        [DataMember(Order = 3)] public DateTime TargetDate { get; set; }
        [DataMember(Order = 4)] public bool IsCompleted { get; set; }
        [DataMember(Order = 5)] public bool IsPinned { get; set; }
        [DataMember(Order = 6)] public DateTime CreatedAt { get; set; }
        [DataMember(Order = 7)] public DateTime UpdatedAt { get; set; }
        [DataMember(Order = 8)] public DateTime? CompletedAt { get; set; }
        [DataMember(Order = 9)] public bool ReminderEnabled { get; set; }
        [DataMember(Order = 10)] public string ReminderTime { get; set; }
        [DataMember(Order = 11)] public bool ReminderFired { get; set; }
        [DataMember(Order = 12)] public string RecurrenceType { get; set; }
        [DataMember(Order = 13)] public int RecurrenceValue { get; set; }
        [DataMember(Order = 14)] public bool HasTime { get; set; }
        [DataMember(Order = 15)] public string RecurrenceUnit { get; set; }

        public CountdownItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = string.Empty;
            TargetDate = DateTime.Today;
            CreatedAt = DateTime.Now;
            UpdatedAt = DateTime.Now;
            ReminderTime = "09:00";
            RecurrenceType = RecurrenceRules.None;
            RecurrenceUnit = RecurrenceRules.UnitDay;
        }

        public string GetCountdownText(DateTime now)
        {
            if (!HasTime)
            {
                int days = (TargetDate.Date - now.Date).Days;
                if (days > 0) return "还有 " + days + " 天";
                if (days == 0) return "今天";
                return "已经 " + Math.Abs(days) + " 天";
            }

            TimeSpan difference = TargetDate - now;
            if (Math.Abs(difference.TotalSeconds) < 60) return "现在";
            bool future = difference.TotalSeconds > 0;
            TimeSpan absolute = difference.Duration();
            int totalMinutes = Math.Max(1, (int)Math.Floor(absolute.TotalMinutes));
            int daysPart = totalMinutes / (24 * 60);
            int hoursPart = (totalMinutes % (24 * 60)) / 60;
            int minutesPart = totalMinutes % 60;
            string value;
            if (daysPart > 0) value = daysPart + "天 " + hoursPart + "小时";
            else if (hoursPart > 0) value = hoursPart + "小时 " + minutesPart + "分";
            else value = minutesPart + "分钟";
            return future ? "还有 " + value : "已过 " + value;
        }

        public DateTime? GetReminderDateTime()
        {
            if (!ReminderEnabled) return null;
            if (HasTime) return TargetDate;
            if (string.IsNullOrWhiteSpace(ReminderTime)) return null;
            TimeSpan time;
            if (!TimeSpan.TryParse(ReminderTime, out time) || time < TimeSpan.Zero || time >= TimeSpan.FromDays(1)) return null;
            return TargetDate.Date.Add(time);
        }
    }

    /// <summary>
    /// Shared deadline urgency rules used by ordinary countdowns and game events.
    /// Red is reserved for the next 24 hours; yellow covers overdue items and
    /// items due within the following three days.
    /// </summary>
    internal static class CountdownVisualRules
    {
        public const int Normal = 0;
        public const int Soon = 1;
        public const int Urgent = 2;

        public static DateTime? GetDeadline(CountdownItem item)
        {
            if (item == null) return null;
            // A date-only item represents the whole local calendar day. Treat
            // 23:59:59.9999999 as its visual deadline so it remains urgent
            // throughout today without becoming overdue at midnight.
            return item.HasTime ? item.TargetDate : item.TargetDate.Date.AddDays(1).AddTicks(-1);
        }

        public static int GetUrgency(DateTime? deadline, DateTime now)
        {
            if (!deadline.HasValue) return Normal;
            if (deadline.Value < now) return Soon;
            TimeSpan remaining = deadline.Value - now;
            if (remaining <= TimeSpan.FromHours(24)) return Urgent;
            if (remaining <= TimeSpan.FromDays(3)) return Soon;
            return Normal;
        }

        internal static DeadlineBand GetBand(DateTime? deadline, DateTime now)
        {
            int urgency = GetUrgency(deadline, now);
            if (urgency == Urgent) return DeadlineBand.WithinOneDay;
            if (urgency == Soon) return DeadlineBand.WithinThreeDays;
            return deadline.HasValue && deadline.Value <= now.AddDays(7)
                ? DeadlineBand.WithinSevenDays
                : DeadlineBand.Later;
        }
    }

    internal enum DeadlineBand
    {
        WithinOneDay,
        WithinThreeDays,
        WithinSevenDays,
        Later
    }

    [DataContract]
    public sealed class TileSettings
    {
        [DataMember(Order = 1)] public double Left { get; set; }
        [DataMember(Order = 2)] public double Top { get; set; }
        [DataMember(Order = 3)] public double Width { get; set; }
        [DataMember(Order = 4)] public double Height { get; set; }
        [DataMember(Order = 5)] public double Opacity { get; set; }
        [DataMember(Order = 6)] public string BackgroundColor { get; set; }
        [DataMember(Order = 7)] public string FontColor { get; set; }
        [DataMember(Order = 8)] public double FontSize { get; set; }
        [DataMember(Order = 9)] public bool IsLocked { get; set; }
        [DataMember(Order = 10)] public bool IsEmbedded { get; set; }
        [DataMember(Order = 11)] public bool AlwaysOnTop { get; set; }
        [DataMember(Order = 12)] public bool AutoStart { get; set; }
        [DataMember(Order = 13)] public string DisplayMode { get; set; }
        [DataMember(Order = 14)] public bool GameEventsEnabled { get; set; }
        [DataMember(Order = 15)] public int GameEventsRefreshHours { get; set; }
        [DataMember(Order = 16)] public List<string> EnabledGames { get; set; }
        [DataMember(Order = 17)] public Dictionary<string, string> GameServers { get; set; }
        [DataMember(Order = 18)] public Dictionary<string, string> GameEventSources { get; set; }
        [DataMember(Order = 18)] public double? BackgroundOpacity { get; set; }
        [DataMember(Order = 19)] public double? CardOpacity { get; set; }
        [DataMember(Order = 20, EmitDefaultValue = false)] public bool? CodexDeadlinesEnabled { get; set; }
        [DataMember(Order = 21, EmitDefaultValue = false)] public bool SortByDeadline { get; set; }

        public bool ShowCodexDeadlines { get { return CodexDeadlinesEnabled ?? true; } }

        public TileSettings()
        {
            Left = 80;
            Top = 80;
            Width = 430;
            Height = 500;
            Opacity = 0.94;
            // Deep translucent navy used by the GameCalendar card surface.
            // Individual color choices remain available in Settings.
            BackgroundColor = "#1B2332";
            FontColor = "#2D2A20";
            FontSize = 16;
            IsLocked = false;
            IsEmbedded = false;
            AlwaysOnTop = false;
            AutoStart = false;
            DisplayMode = "Day";
            // Existing files without a Codex preference still use the legacy null default.
            GameEventsEnabled = false;
            CodexDeadlinesEnabled = false;
            GameEventsRefreshHours = GameEventService.DefaultRefreshHours;
            EnabledGames = new List<string>(GameIds.DefaultGames);
            GameServers = GameIds.AllGames.ToDictionary(delegate(string game) { return game; }, delegate(string game) { return "CN"; }, StringComparer.OrdinalIgnoreCase);
            GameEventSources = GameIds.AllGames.ToDictionary(delegate(string game) { return game; }, delegate(string game)
            {
                return GameEventSourceOptions.DefaultForGame(game);
            }, StringComparer.OrdinalIgnoreCase);
            BackgroundOpacity = 0.94;
            CardOpacity = 0.72;
        }
    }

    [DataContract]
    public sealed class CountdownData
    {
        [DataMember(Order = 1)] public List<CountdownItem> Items { get; set; }
        [DataMember(Order = 2)] public TileSettings Settings { get; set; }

        public CountdownData()
        {
            Items = new List<CountdownItem>();
            Settings = new TileSettings();
        }
    }

    public static class CountdownRules
    {
        public static List<CountdownItem> SortActive(IEnumerable<CountdownItem> items)
        {
            return items.Where(delegate(CountdownItem item) { return !item.IsCompleted; })
                .OrderByDescending(delegate(CountdownItem item) { return item.IsPinned; })
                .ThenBy(delegate(CountdownItem item) { return item.TargetDate; })
                .ThenBy(delegate(CountdownItem item) { return item.CreatedAt; })
                .ToList();
        }

        public static List<CountdownItem> SortCompleted(IEnumerable<CountdownItem> items)
        {
            return items.Where(delegate(CountdownItem item) { return item.IsCompleted; })
                .OrderByDescending(delegate(CountdownItem item) { return item.CompletedAt ?? item.UpdatedAt; })
                .ToList();
        }

        public static List<CountdownItem> FilterActive(IEnumerable<CountdownItem> items, string mode, DateTime reference)
        {
            List<CountdownItem> active = SortActive(items);
            DateTime rangeEnd = reference.AddDays(1);
            if (string.Equals(mode, "Week", StringComparison.OrdinalIgnoreCase)) rangeEnd = reference.AddDays(7);
            else if (string.Equals(mode, "Month", StringComparison.OrdinalIgnoreCase)) rangeEnd = reference.AddMonths(1);
            return active.Where(delegate(CountdownItem item)
            {
                DateTime? due = CountdownVisualRules.GetDeadline(item);
                return due.HasValue && due.Value >= reference && due.Value <= rangeEnd;
            }).ToList();
        }
    }

    public static class RecurrenceRules
    {
        public const string None = "None";
        public const string Weekly = "Weekly";
        public const string Anniversary = "Anniversary";
        public const string MonthlyDay = "MonthlyDay";
        public const string MonthlyEnd = "MonthlyEnd";
        public const string Interval = "Interval";
        public const string UnitDay = "Day";
        public const string UnitHour = "Hour";
        public const string UnitMinute = "Minute";

        public static bool IsRecurring(CountdownItem item)
        {
            return item != null && !string.IsNullOrWhiteSpace(item.RecurrenceType) && item.RecurrenceType != None;
        }

        public static DateTime AlignOnOrAfter(DateTime date, string recurrenceType, int value)
        {
            date = date.Date;
            if (recurrenceType == Anniversary) return AnniversaryRules.OnOrAfter(date, value);
            if (recurrenceType == Weekly)
            {
                int weekday = Math.Max(0, Math.Min(6, value));
                int delta = (weekday - (int)date.DayOfWeek + 7) % 7;
                return date.AddDays(delta);
            }
            if (recurrenceType == MonthlyDay)
            {
                int day = Math.Max(1, Math.Min(31, value));
                DateTime candidate = DateForMonth(date.Year, date.Month, day, false);
                if (candidate < date)
                {
                    DateTime next = new DateTime(date.Year, date.Month, 1).AddMonths(1);
                    candidate = DateForMonth(next.Year, next.Month, day, false);
                }
                return candidate;
            }
            if (recurrenceType == MonthlyEnd)
            {
                DateTime candidate = DateForMonth(date.Year, date.Month, 1, true);
                if (candidate < date)
                {
                    DateTime next = new DateTime(date.Year, date.Month, 1).AddMonths(1);
                    candidate = DateForMonth(next.Year, next.Month, 1, true);
                }
                return candidate;
            }
            return date;
        }

        public static DateTime GetNextDate(CountdownItem item, DateTime today)
        {
            if (item.RecurrenceType == Interval)
            {
                int amount = Math.Max(1, item.RecurrenceValue);
                double intervalMinutes = GetIntervalMinutes(item.RecurrenceUnit, amount);
                DateTime reference = item.HasTime ? today : today.Date;
                DateTime next = item.TargetDate.AddMinutes(intervalMinutes);
                if (next <= reference)
                {
                    double elapsedMinutes = (reference - item.TargetDate).TotalMinutes;
                    long steps = (long)Math.Floor(elapsedMinutes / intervalMinutes) + 1;
                    next = item.TargetDate.AddMinutes(intervalMinutes * steps);
                }
                return item.HasTime ? next : next.Date;
            }
            // Completing an overdue occurrence must not skip a later occurrence today.
            DateTime earliest = item.TargetDate.Date.AddDays(1);
            if (earliest < today.Date) earliest = today.Date;
            if (item.HasTime && earliest == today.Date && item.TargetDate.TimeOfDay <= today.TimeOfDay)
                earliest = earliest.AddDays(1);
            DateTime nextDate = AlignOnOrAfter(earliest, item.RecurrenceType, item.RecurrenceValue);
            return item.HasTime ? nextDate.Add(item.TargetDate.TimeOfDay) : nextDate;
        }

        public static string GetText(CountdownItem item)
        {
            if (!IsRecurring(item)) return string.Empty;
            if (item.RecurrenceType == Anniversary) return AnniversaryRules.Caption(AnniversaryRules.Origin(item), item.TargetDate);
            if (item.RecurrenceType == Weekly)
            {
                string[] days = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                int index = Math.Max(0, Math.Min(6, item.RecurrenceValue));
                return "每周" + days[index].Substring(1);
            }
            if (item.RecurrenceType == MonthlyDay) return "每月 " + Math.Max(1, Math.Min(31, item.RecurrenceValue)) + " 日";
            if (item.RecurrenceType == MonthlyEnd) return "每月最后一天";
            if (item.RecurrenceType == Interval)
            {
                string unit = item.RecurrenceUnit == UnitMinute ? "分钟" :
                    (item.RecurrenceUnit == UnitHour ? "小时" : "天");
                return "每隔 " + Math.Max(1, item.RecurrenceValue) + " " + unit;
            }
            return string.Empty;
        }

        private static double GetIntervalMinutes(string unit, int amount)
        {
            if (unit == UnitMinute) return amount;
            if (unit == UnitHour) return amount * 60.0;
            return amount * 24.0 * 60.0;
        }

        private static DateTime DateForMonth(int year, int month, int day, bool monthEnd)
        {
            int days = DateTime.DaysInMonth(year, month);
            return new DateTime(year, month, monthEnd ? days : Math.Min(day, days));
        }
    }
}
