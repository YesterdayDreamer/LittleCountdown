using System;
using System.Text.RegularExpressions;

namespace LittleCountdown
{
    // Local, opt-in parsing. Only suggest an explicit clock at the start
    // of a new title. Never reinterpret saved titles or bare numbers.
    internal sealed class QuickCountdown
    {
        private static readonly Regex Prefix = new Regex(
            @"^(今天|明天|后天)\s*(凌晨|早上|上午|中午|下午|晚上)?\s*" +
            @"([0-9]{1,2}|二十[一二三]?|[一二]?十[一二三四五六七八九]?|[零一二两三四五六七八九])" +
            @"(?:[:：]([0-9]{2})|点(?:(半)|([0-9]{1,2}|[一二三四五]?十[一二三四五六七八九]?|[一二两三四五六七八九])分)?)" +
            @"(?![0-9零一二两三四五六七八九十:：])[\s,，、]*(.+)$",
            RegexOptions.CultureInvariant);

        internal DateTime Target { get; private set; }
        internal string Title { get; private set; }

        private static int Number(string value)
        {
            int n;
            if (int.TryParse(value, out n)) return n;
            if (value == "两") return 2;
            const string digits = "零一二三四五六七八九";
            int tens = value.IndexOf('十');
            if (tens < 0) return digits.IndexOf(value[0]);
            return (tens == 0 ? 1 : digits.IndexOf(value[0])) * 10 +
                (tens + 1 < value.Length ? digits.IndexOf(value[tens + 1]) : 0);
        }

        internal static QuickCountdown Parse(string input, DateTime today)
        {
            if (string.IsNullOrWhiteSpace(input) || input.Length > 120) return null;
            Match m = Prefix.Match(input.Trim());
            if (!m.Success) return null;
            int hour = Number(m.Groups[3].Value);
            int minute = m.Groups[4].Success ? Number(m.Groups[4].Value) : m.Groups[5].Success ? 30 :
                m.Groups[6].Success ? Number(m.Groups[6].Value) : 0;
            if (hour > 23 || minute > 59) return null;
            string period = m.Groups[2].Value;
            if (period.Length > 0)
            {
                if (hour > 12 || (hour == 0 && period != "凌晨")) return null;
                if (period == "中午" && (hour > 2 && hour < 11)) return null;
                if (period == "下午" || period == "晚上" || (period == "中午" && hour < 3))
                {
                    if (hour < 12) hour += 12;
                    else if (period == "晚上") return null;
                }
                else if (period == "凌晨" && hour == 12) hour = 0;
            }
            string title = m.Groups[7].Value.Trim();
            if (title.Length == 0 || "，,、".IndexOf(title[0]) >= 0) return null;
            int days = m.Groups[1].Value == "今天" ? 0 : m.Groups[1].Value == "明天" ? 1 : 2;
            return new QuickCountdown { Target = today.Date.AddDays(days).AddHours(hour).AddMinutes(minute), Title = title };
        }
    }
}
