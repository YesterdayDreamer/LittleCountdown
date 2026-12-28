using System;
using System.IO;
using System.Linq;
using System.Text;

namespace LittleCountdown
{
    internal static class IcsSubscriptionTests
    {
        private static void Check(bool ok, string issue)
        {
            if (!ok) throw new Exception("Calendar subscription: " + issue);
        }

        private static string Calendar(params string[] entries)
        {
            return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" +
                string.Concat(entries.Select(e => "BEGIN:VEVENT\r\n" + e + "\r\nEND:VEVENT\r\n")) + "END:VCALENDAR\r\n";
        }

        public static void Run()
        {
            var now = new DateTime(2030, 6, 1, 16, 0, 0, DateTimeKind.Local);
            const string allDay = "UID:one\r\nSUMMARY:到货\\,取快递\r\nDTSTART;VALUE=DATE:20300601\r\nDTEND;VALUE=DATE:20300602";
            const string repeated = "SUMMARY:例会\r\nDTSTART:20300602T120000\r\nRRULE:FREQ=WEEKLY";
            string content = Calendar(allDay, allDay, repeated,
                "SUMMARY:忽略\r\nSTATUS:CANCELLED\r\nDTSTART:20300602T100000",
                "SUMMARY:昨天\r\nDTSTART;VALUE=DATE:20300531",
                "SUMMARY:无效时区\r\nDTSTART;TZID=Invalid/Zone:20300601T180000",
                "SUMMARY:东京\r\n 徒步\r\nDTSTART;TZID=Asia/Tokyo:20300603T090000\r\nBEGIN:VALARM\r\nSUMMARY:忽略\r\nEND:VALARM",
                "SUMMARY:周末\r\nDTSTART:20300605T140000Z",
                "SUMMARY:以后\r\nDTSTART:20300705T120000");
            var preview = IcsCalendar.Parse(content, now);
            Check(preview.Events.Count == 4 && preview.Note.Contains("重复") && preview.Note.Contains("时区"), "skip unsupported and cancelled");
            Check(preview.Events[0].AllDay && preview.Events[0].Start == now.Date && preview.Events[0].Title == "到货,取快递", "all-day");
            Check(preview.Events[1].Title == "东京徒步" &&
                preview.Events[1].Start == new DateTime(2030, 6, 3, 0, 0, 0, DateTimeKind.Utc).ToLocalTime(), "TZID, unfolding, VALARM");
            Check(preview.Events[2].Start == new DateTime(2030, 6, 5, 14, 0, 0, DateTimeKind.Utc).ToLocalTime(), "UTC");
            var github = new Uri("https://github.com/example/events/releases/latest/download/test.ics");
            Check(IcsCalendar.Redirect(github, "/example/events/releases/download/v1/test.ics").StartsWith("https://github.com/"), "redirect on origin");
            Check(IcsCalendar.Redirect(github, "https://release-assets.githubusercontent.com/file.ics?signature=sample").EndsWith("=sample"), "release CDN");
            foreach (string url in new[] { "http://github.com/test", "https://github.com:8080/test",
                "https://other.example.org/test", "https://github.com.evil.example/test", "file:///C:/test.ics" })
            {
                try { IcsCalendar.Redirect(github, url); throw new Exception("unsafe redirect accepted"); }
                catch (InvalidDataException) { }
            }
            Check(IcsCalendar.Normalize("webcal://example.org/events.ics") == "https://example.org/events.ics", "webcal to https");
            foreach (var bad in new[] { "http://example.org/x", "file://example.org/events.ics", @"\\example.org\shared\a.ics", "https://localhost/calendar", "https://user@example.org/x" })
            {
                try { IcsCalendar.Normalize(bad); throw new Exception("unsafe feed accepted"); }
                catch (InvalidDataException) { }
            }
            foreach (var bad in new[] { "not a calendar", Calendar(repeated), Calendar(allDay).Replace("END:VCALENDAR", "") })
            {
                try { IcsCalendar.Parse(bad, now); throw new Exception("broken or unsupported calendar accepted"); }
                catch (InvalidDataException) { }
            }

            string path = Path.Combine(Path.GetTempPath(), "LittleCountdown-ics-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            try
            {
                string address = Path.Combine(path, "private-calendar.ics");
                File.WriteAllText(address, Calendar("SUMMARY:明天\r\nDTSTART:" + DateTime.Today.AddDays(1).ToString("yyyyMMdd")), Encoding.UTF8);
                Check(IcsCalendar.Fetch(address).Events.Count == 1, "local calendar");
                File.WriteAllBytes(address, new byte[IcsCalendar.MaxBytes + 1]);
                Check(IcsCalendar.Fetch(address).Note.Contains("4 MiB"), "bounded input");
                File.Delete(address);
                var missing = IcsCalendar.Fetch(address);
                Check(missing.Events == null && !missing.Note.Contains("private-calendar"), "no private path in error");

                var store = new IcsSubscriptions(path);
                Check(store.Add("生活", address, preview) == null && store.Add("重复", address, preview) != null, "duplicate entry");
                store = new IcsSubscriptions(path);
                Check(!store.ReadOnly && store.Upcoming("Day", now).Count == 1 && store.Upcoming("Week", now).Count == 3, "snapshot round trip and filtering");
                Check(!File.Exists(Path.Combine(path, "countdowns.json")), "not a personal countdown");
                var feed = store.Feeds.Single();
                Check(!feed.Due(feed.LastAttempt.AddMinutes(359)) && feed.Due(feed.LastAttempt.AddHours(6)), "background cadence");
                var failure = feed.Updated(missing, DateTime.UtcNow);
                store.Replace(feed, failure);
                Check(store.Upcoming("Week", now).Count == 3 && failure.Due(failure.LastAttempt.AddMinutes(30)) &&
                    !failure.Due(failure.LastAttempt.AddMinutes(29)), "retain cached results and retry");
                store.Replace(failure, failure.Toggle());
                store.Replace(failure, failure.Updated(preview, DateTime.UtcNow));
                Check(!store.Feeds.Single().Enabled && store.Upcoming("Week", now).Count == 0, "disable ignores late refresh");
                store.Replace(failure, null); // Final refresh completed while removal was being confirmed.
                store.Replace(failure, failure.Updated(preview, DateTime.UtcNow));
                Check(!new IcsSubscriptions(path).Feeds.Any(), "removal survives reload");
                string state = Path.Combine(path, "ics-subscriptions.json");
                File.WriteAllText(state, "broken");
                store = new IcsSubscriptions(path);
                Check(store.ReadOnly && store.Add("生活", address, preview) != null && File.ReadAllText(state) == "broken", "preserve unreadable storage");
            }
            finally { Directory.Delete(path, true); }
            Console.WriteLine("ICS_SUBSCRIPTION_TESTS_OK");
        }
    }
}
