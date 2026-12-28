using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;

namespace LittleCountdown
{
    [DataContract]
    internal sealed class IcsEntry
    {
        [DataMember] public string Title;
        [DataMember] public DateTime Start;
        [DataMember] public bool AllDay;

        public CountdownItem Countdown()
        {
            return new CountdownItem { Title = Title, TargetDate = Start, HasTime = !AllDay };
        }
    }

    internal sealed class IcsPreview
    {
        public List<IcsEntry> Events;
        public string Note;
    }

    internal static class IcsCalendar
    {
        internal const int MaxBytes = 4 * 1024 * 1024;
        internal const int MaxItems = 1000;

        // Read only user-selected files on a fixed drive, or a public HTTPS URL.
        // In particular, never hand file:// or a UNC share to the HTTP client.
        public static string Normalize(string address)
        {
            string value = (address ?? "").Trim();
            if (value.Length > 4096 || value.Any(char.IsControl))
                throw new InvalidDataException("地址过长或包含换行。");
            if (Regex.IsMatch(value, @"^[A-Za-z]:[\\/]") && value.IndexOf(':', 2) < 0 &&
                value.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) &&
                new DriveInfo(value.Substring(0, 1)).DriveType == DriveType.Fixed)
                return Path.GetFullPath(value);
            if (value.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
                value = "https://" + value.Substring(9);
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.IsLoopback || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                uri.HostNameType != UriHostNameType.Dns || !uri.Host.TrimEnd('.').Contains(".") ||
                uri.Host.TrimEnd('.').EndsWith(".local", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请使用公开的 HTTPS 或 webcal 日历地址，或选择本机磁盘上的 .ics 文件。");
            return uri.AbsoluteUri;
        }

        private static string Read(Stream stream)
        {
            using (var output = new MemoryStream())
            {
                byte[] block = new byte[16384];
                int count;
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while ((count = stream.Read(block, 0, block.Length)) > 0)
                {
                    if (elapsed.Elapsed.TotalSeconds > 18) throw new TimeoutException();
                    if (output.Length + count > MaxBytes) throw new InvalidDataException("日历文件超过 4 MiB。");
                    output.Write(block, 0, count);
                }
                return new UTF8Encoding(false, true).GetString(output.ToArray());
            }
        }

        private static string Load(string location)
        {
            if (!location.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                using (var stream = new FileStream(location, FileMode.Open, FileAccess.Read, FileShare.Read))
                    return Read(stream);
            }
            // Resolve release downloads manually. Only the original public URL is saved.
            for (int redirects = 0; redirects <= 4; redirects++)
            {
                var request = (HttpWebRequest)WebRequest.Create(location);
                request.Timeout = request.ReadWriteTimeout = 12000;
                request.AllowAutoRedirect = false;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                request.UserAgent = "LittleCountdown/ICS";
                request.Accept = "text/calendar, text/plain;q=0.9, */*;q=0.5";
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int code = (int)response.StatusCode;
                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        location = Redirect(request.RequestUri, response.Headers["Location"]);
                        continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK) throw new WebException();
                    if (response.ContentLength > MaxBytes) throw new InvalidDataException("日历文件超过 4 MiB。");
                    using (Stream stream = response.GetResponseStream()) return Read(stream);
                }
            }
            throw new InvalidDataException("日历地址跳转次数过多。");
        }

        internal static string Redirect(Uri current, string target)
        {
            Uri next;
            if (string.IsNullOrWhiteSpace(target) || !Uri.TryCreate(current, target, out next) ||
                next.Scheme != Uri.UriSchemeHttps ||
                (next.Host != current.Host && !(current.Host == "github.com" &&
                    (next.Host == "release-assets.githubusercontent.com" || next.Host == "objects.githubusercontent.com"))))
                throw new InvalidDataException("日历跳转到其他站点，请使用最终的 HTTPS 订阅地址。");
            return Normalize(next.AbsoluteUri);
        }

        // Return only fixed messages. Network and filesystem exceptions may contain
        // private query parameters, local usernames or entire subscription URLs.
        public static IcsPreview Fetch(string address)
        {
            try { return Parse(Load(Normalize(address)), DateTime.Now); }
            catch (InvalidDataException e) { return new IcsPreview { Note = e.Message }; }
            catch (DecoderFallbackException) { return new IcsPreview { Note = "请使用 UTF-8 编码的日历。" }; }
            catch (Exception) { return new IcsPreview { Note = "读取失败，请检查网络、日历地址或文件权限。" }; }
        }

        private static readonly Dictionary<string, string> Zones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Asia/Shanghai", "China Standard Time" }, { "Asia/Chongqing", "China Standard Time" },
            { "Asia/Hong_Kong", "China Standard Time" }, { "Asia/Taipei", "Taipei Standard Time" },
            { "Asia/Singapore", "Singapore Standard Time" }, { "Asia/Seoul", "Korea Standard Time" },
            { "Asia/Tokyo", "Tokyo Standard Time" }, { "Asia/Bangkok", "SE Asia Standard Time" },
            { "Asia/Kolkata", "India Standard Time" }, { "Europe/London", "GMT Standard Time" },
            { "Europe/Berlin", "W. Europe Standard Time" }, { "Europe/Paris", "Romance Standard Time" },
            { "America/Los_Angeles", "Pacific Standard Time" }, { "America/Chicago", "Central Standard Time" },
            { "America/Denver", "Mountain Standard Time" }, { "America/New_York", "Eastern Standard Time" },
            { "Australia/Sydney", "AUS Eastern Standard Time" }, { "Etc/UTC", "UTC" }, { "GMT", "UTC" }
        };

        private static DateTime? ParseStart(string value, string zone)
        {
            DateTime date;
            if (value.Length == 8 && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return date.Year == 9999 ? (DateTime?)null : DateTime.SpecifyKind(date, DateTimeKind.Local);
            if (value.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            {
                zone = "UTC";
                value = value.Substring(0, value.Length - 1);
            }
            if (!DateTime.TryParseExact(value, new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return null;
            if (string.IsNullOrEmpty(zone)) return DateTime.SpecifyKind(date, DateTimeKind.Local);
            string id;
            if (!Zones.TryGetValue(zone, out id)) id = zone;
            if (id.Length > 128 || id.IndexOfAny(new[] { '/', '\\', '\0' }) != -1) return null;
            try { return TimeZoneInfo.ConvertTimeToUtc(date, TimeZoneInfo.FindSystemTimeZoneById(id)).ToLocalTime(); }
            catch (TimeZoneNotFoundException) { return null; }
            catch (InvalidTimeZoneException) { return null; }
            catch (ArgumentException) { return null; }
        }

        // A countdown follows DTSTART, not the exclusive DTEND. A date-only
        // event remains visible until the end of its local start day.
        public static IcsPreview Parse(string content, DateTime now)
        {
            var entries = new List<IcsEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            bool closed = false, cancelAll = false, cancelled = false, repeated = false;
            int recurring = 0, rejected = 0, valid = 0;
            string title = "", start = "", zone = "", defaultZone = "", uid = "";
            string unfolded = Regex.Replace(content.TrimStart('\ufeff'), @"(?:\r\n|\n|\r)[ \t]", "");
            using (var reader = new StringReader(unfolded))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    int colon = line.IndexOf(':');
                    if (closed || colon < 1 || colon > 2048) throw new InvalidDataException("文件不是有效的 ICS 日历。");
                    string[] parts = line.Substring(0, colon).Split(';');
                    string key = parts[0].ToUpperInvariant(), value = line.Substring(colon + 1).Trim();
                    if (key == "BEGIN")
                    {
                        string component = value.ToUpperInvariant();
                        if ((stack.Count == 0) != (component == "VCALENDAR") || stack.Count >= 8 ||
                            (component == "VEVENT" && stack.Count != 1))
                            throw new InvalidDataException("日历组件位置有误。");
                        if (component == "VEVENT")
                        {
                            title = start = zone = uid = "";
                            cancelled = repeated = false;
                        }
                        stack.Push(component);
                        continue;
                    }

                    if (stack.Count == 0) throw new InvalidDataException("缺少 ICS 日历标记。");
                    if (key == "END")
                    {
                        string component = stack.Pop();
                        if (!value.Equals(component, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("日历组件不完整。");
                        if (component == "VCALENDAR") closed = true;
                        if (component != "VEVENT" || cancelled) continue;
                        if (repeated) { recurring++; continue; }
                        DateTime? date = ParseStart(start, zone == "" ? defaultZone : zone);
                        if (title == "" || !date.HasValue) { rejected++; continue; }
                        valid++;
                        bool allDay = start.Length == 8;
                        if (date.Value < (allDay ? now.Date : now)) continue;
                        if (uid != "" && !seen.Add(uid + "\n" + date.Value.Ticks)) continue;
                        if (entries.Count == MaxItems) throw new InvalidDataException("每份订阅最多包含 1000 条未开始或当天全天日程。");
                        entries.Add(new IcsEntry { Title = title, Start = date.Value, AllDay = allDay });
                        continue;
                    }

                    if (stack.Peek() == "VCALENDAR")
                    {
                        if (key == "METHOD" && value.Equals("CANCEL", StringComparison.OrdinalIgnoreCase)) cancelAll = true;
                        if (key == "X-WR-TIMEZONE") defaultZone = value;
                    }
                    if (stack.Peek() != "VEVENT") continue; // Ignore alarms, attachments and time zone definitions.
                    switch (key)
                    {
                        case "DTSTART":
                            start = value;
                            foreach (string part in parts)
                                if (part.StartsWith("TZID=", StringComparison.OrdinalIgnoreCase)) zone = part.Substring(5).Trim('"');
                            break;
                        case "SUMMARY":
                            title = Regex.Replace(value, @"\\([nN,;\\])", m =>
                                m.Groups[1].Value.Equals("n", StringComparison.OrdinalIgnoreCase) ? " " : m.Groups[1].Value);
                            title = Regex.Replace(title, @"\s+", " ").Trim();
                            if (title.Length > 180) title = title.Substring(0, char.IsHighSurrogate(title[179]) ? 179 : 180) + "…";
                            break;
                        case "UID": uid = value; break;
                        case "STATUS": cancelled = value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                        case "RRULE": case "RDATE": repeated = true; break;
                    }
                }
            }
            if (!closed || stack.Count != 0) throw new InvalidDataException("日历内容不完整。");
            if (cancelAll) return new IcsPreview { Events = new List<IcsEntry>(), Note = "" };
            var warnings = new List<string>();
            if (recurring != 0) warnings.Add("跳过 " + recurring + " 条重复日程，请提供已展开的单次日程");
            if (rejected != 0) warnings.Add("跳过 " + rejected + " 条缺少标题、开始时间或无法识别时区的日程");
            string note = string.Join("。", warnings);
            if (valid == 0 && warnings.Count != 0) throw new InvalidDataException(note);
            return new IcsPreview { Events = entries.OrderBy(x => x.Start).ToList(), Note = note };
        }
    }
}
