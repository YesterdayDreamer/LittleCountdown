using System;
using System.IO;
using System.Linq;

namespace LittleCountdown
{
    internal static class AnniversaryTests
    {
        private static void Check(bool pass, string title)
        {
            if (!pass) throw new Exception("Anniversary: " + title);
        }

        public static void Run()
        {
            var origin = new DateTime(2020, 2, 29);
            var now = new DateTime(2026, 12, 28, 12, 0, 0);
            var item = new CountdownItem {
                Title = "相识", RecurrenceType = RecurrenceRules.Anniversary,
                RecurrenceValue = AnniversaryRules.DateKey(origin), ReminderEnabled = true,
                ReminderTime = "18:00", ReminderFired = true, TargetDate = origin
            };
            Check(AnniversaryRules.Advance(item, now), "catch up on startup");
            var due = new DateTime(2027, 2, 28);
            Check(item.TargetDate == due && RecurrenceRules.GetText(item) == "第 7 周年", "common year");
            Check(!item.ReminderFired && item.GetReminderDateTime() == due.AddHours(18), "re-arm reminder");
            Check(AnniversaryRules.ForEditor(item, origin, now.Date) == due, "reopen with origin");
            Check(!AnniversaryRules.Advance(item, due.AddHours(22)), "keep through the entire day");
            item.ReminderFired = true;
            Check(!AnniversaryRules.Advance(item, due.AddHours(23)) && item.ReminderFired, "no repeat reminder");
            DateTime leap = new DateTime(2028, 2, 29);
            Check(RecurrenceRules.GetNextDate(item, due) == leap, "complete on anniversary");
            Check(AnniversaryRules.Advance(item, due.AddDays(1)) && item.TargetDate == leap &&
                !item.ReminderFired && RecurrenceRules.GetText(item) == "第 8 周年", "automatic leap day return");
            Check(AnniversaryRules.ForEditor(item, origin, due) == leap, "preserve advanced year on edit");
            Check(AnniversaryRules.ForEditor(item, new DateTime(2021, 1, 1), now.Date)
                == new DateTime(2027, 1, 1), "changed origin across new year");
            Check(AnniversaryRules.ForEditor(null, due, now.Date) == due &&
                AnniversaryRules.Caption(due, due) == "纪念日", "upcoming first occurrence");
            Check(AnniversaryRules.ForEditor(null, now.Date.AddYears(-1), now.Date) == now.Date,
                "anniversary today");
            item.IsCompleted = true;
            Check(!AnniversaryRules.Advance(item, leap.AddDays(1)), "do not roll archived items");
            item.IsCompleted = false;
            Check(!AnniversaryRules.Advance(new CountdownItem { TargetDate = origin }, now), "ordinary items unchanged");

            string directory = Path.Combine(Path.GetTempPath(), "Anniversary-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var storage = new StorageService(directory);
                var data = storage.Load();
                data.Items.Add(item);
                storage.Save(data);
                item.Title = "updated";
                storage.Save(data);
                var restored = storage.ReadBackup(storage.Backups().Single()).Items.Single();
                Check(AnniversaryRules.Origin(restored) == origin && restored.TargetDate == leap &&
                    restored.Title == "相识" && restored.GetReminderDateTime() == leap.AddHours(18), "backup retains origin");
                Check(AnniversaryRules.Origin(storage.Load().Items.Single()) == origin, "save and reload");
            }
            finally { Directory.Delete(directory, true); }
            Console.WriteLine("ANNIVERSARY_TESTS_OK");
        }
    }
}
