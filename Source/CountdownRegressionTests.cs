using System;
using System.IO;
using System.Linq;

namespace LittleCountdown
{
    internal static class CountdownRegressionTests
    {
        private static void Check(bool pass, string title)
        {
            if (!pass) throw new Exception("Countdown regression: " + title);
        }

        public static void Run()
        {
            var initial = new TileSettings();
            Check(!initial.GameEventsEnabled && !initial.ShowCodexDeadlines, "local first run");
            var monday = new DateTime(2026, 12, 28, 9, 0, 0);
            var item = new CountdownItem { TargetDate = monday.Date.AddDays(-7).AddHours(18),
                RecurrenceType = RecurrenceRules.Weekly, RecurrenceValue = 1, HasTime = true };
            DateTime evening = monday.Date.AddHours(18);
            Check(RecurrenceRules.GetNextDate(item, monday) == evening, "overdue weekly");
            Check(RecurrenceRules.GetNextDate(item, evening) == evening.AddDays(7), "weekly exact time");
            item.RecurrenceType = RecurrenceRules.MonthlyDay;
            item.RecurrenceValue = 28;
            item.TargetDate = evening.AddMonths(-1);
            Check(RecurrenceRules.GetNextDate(item, monday) == evening, "overdue monthly");
            item.RecurrenceType = RecurrenceRules.MonthlyEnd;
            item.TargetDate = new DateTime(2026, 11, 30, 18, 0, 0);
            Check(RecurrenceRules.GetNextDate(item, monday.AddDays(3)) == evening.AddDays(3), "overdue month end");

            var parsed = QuickCountdown.Parse("明天下午三点交材料", monday);
            Check(parsed != null && parsed.Target == monday.Date.AddDays(1).AddHours(15) &&
                parsed.Title == "交材料", "Chinese quick input");
            Check(QuickCountdown.Parse("今天 14:37 整理", monday).Target == monday.Date.AddHours(14).AddMinutes(37), "clock input");
            Check(QuickCountdown.Parse("后天晚上九点半读书", monday).Target == monday.Date.AddDays(2).AddHours(21.5), "half hour");
            Check(QuickCountdown.Parse("今天上午十点四十五分 开会", monday).Target == monday.Date.AddHours(10).AddMinutes(45), "Chinese minutes");
            Check(QuickCountdown.Parse("明天25:99 开会", monday) == null &&
                QuickCountdown.Parse("明天开会", monday) == null &&
                QuickCountdown.Parse("明天下午三点", monday) == null, "avoid accidental conversion");
            TestStorage();
            Console.WriteLine("COUNTDOWN_REGRESSION_OK");
        }

        private static void TestStorage()
        {
            string directory = Path.Combine(Path.GetTempPath(), "LittleCountdown-Test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var storage = new StorageService(directory);
                var data = storage.Load();
                data.Items.Add(new CountdownItem { Title = "test" });
                data.Settings.GameEventsEnabled = true;
                data.Settings.GameServers[GameIds.Genshin] = "JP";
                data.Settings.CodexDeadlinesEnabled = null;
                storage.Save(data);
                string path = storage.DataFilePath;
                byte[] original = File.ReadAllBytes(path);
                bool failed = false;
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    try { storage.Load(); }
                    catch (IOException) { failed = true; }
                }
                Check(failed, "locked read must fail");
                failed = false;
                try { storage.Save(new CountdownData()); }
                catch (InvalidOperationException) { failed = true; }
                Check(failed && File.ReadAllBytes(path).SequenceEqual(original), "never save after failed load");
                data = storage.Load();
                Check(data.Items.Count == 1 && data.Settings.ShowCodexDeadlines && data.Settings.GameEventsEnabled, "legacy preferences");
                Check(data.Settings.GameServers[GameIds.Genshin] == "JP", "preserve paused region on load");
                data.Items[0].Title = "modified";
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    failed = false;
                    try { storage.Save(data); }
                    catch (IOException) { failed = true; }
                }
                Check(failed && File.ReadAllBytes(path).SequenceEqual(original) && Directory.GetFiles(directory, "*.tmp").Length == 0,
                    "locked write");
                storage.Save(data);
                storage.Save(data);
                Check(storage.Backups().Length == 1 && storage.ReadBackup(storage.Backups()[0]).Items[0].Title == "test", "snapshot history");
                File.WriteAllText(path, "{");
                failed = false;
                try { storage.Load(); }
                catch (InvalidDataException) { failed = true; }
                Check(failed, "truncated file");
                data = storage.Recover(storage.Backups()[0]);
                Check(data.Items[0].Title == "test" && File.ReadAllText(Directory.GetFiles(directory, "*.corrupt-*").Single()) == "{",
                    "retain damaged file");
                for (int i = 0; i < 14; ++i)
                {
                    data.Items[0].Title = "v" + i;
                    storage.Save(data);
                }
                Check(storage.Backups().Length == 12 && storage.Load().Items[0].Title == "v13", "bounded backups");
                File.Delete(path);
                failed = false;
                try { storage.Load(); }
                catch (InvalidDataException) { failed = true; }
                Check(failed, "missing primary with backups");
                Check(storage.Recover(storage.Backups()[0]).Items.Count == 1, "restore missing primary");
            }
            finally { Directory.Delete(directory, true); }
        }
    }
}
