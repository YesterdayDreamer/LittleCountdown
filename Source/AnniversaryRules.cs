using System;
using System.Globalization;

namespace LittleCountdown
{
    internal static class AnniversaryRules
    {
        // Preserve a civil date (yyyyMMdd) in the existing recurrence value.
        // This keeps backups compatible and the origin independent of time zones.
        internal static int DateKey(DateTime date)
        {
            return date.Year * 10000 + date.Month * 100 + date.Day;
        }

        private static DateTime FromKey(int key, DateTime fallback)
        {
            int year = key / 10000, month = key / 100 % 100, day = key % 100;
            if (year < 1 || year > 9999 || month < 1 || month > 12 ||
                day < 1 || day > DateTime.DaysInMonth(year, month)) return fallback.Date;
            return new DateTime(year, month, day);
        }

        internal static DateTime Origin(CountdownItem item)
        {
            return item.RecurrenceType == RecurrenceRules.Anniversary
                ? FromKey(item.RecurrenceValue, item.TargetDate) : item.TargetDate.Date;
        }

        // Always calculate from the original date. AddYears maps Feb 29 to
        // Feb 28 in common years and restores the 29th on the next leap year.
        internal static DateTime OnOrAfter(DateTime earliest, int key)
        {
            DateTime origin = FromKey(key, earliest);
            int years = Math.Max(0, earliest.Year - origin.Year);
            DateTime candidate = origin.AddYears(years);
            return candidate < earliest.Date && candidate.Year < 9999 ? origin.AddYears(years + 1) : candidate;
        }

        internal static DateTime ForEditor(CountdownItem current, DateTime origin, DateTime today)
        {
            // A previous completion can intentionally move the event to next year.
            if (current != null && current.RecurrenceType == RecurrenceRules.Anniversary &&
                Origin(current) == origin.Date && current.TargetDate.Date > today.Date)
                today = current.TargetDate.Date;
            return OnOrAfter(today, DateKey(origin));
        }

        internal static string Caption(DateTime origin, DateTime target)
        {
            int years = target.Year - origin.Year;
            return years <= 0 ? "纪念日" : "第 " + years.ToString(CultureInfo.InvariantCulture) + " 周年";
        }

        internal static bool Advance(CountdownItem item, DateTime now)
        {
            if (item.IsCompleted || item.RecurrenceType != RecurrenceRules.Anniversary ||
                item.TargetDate.Date >= now.Date) return false;
            item.RecurrenceValue = DateKey(Origin(item));
            item.TargetDate = OnOrAfter(now, item.RecurrenceValue);
            item.ReminderFired = false;
            item.UpdatedAt = now;
            return true;
        }
    }
}
