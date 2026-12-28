using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Windows;

namespace LittleCountdown
{
    internal static class AppDiagnostics
    {
        internal static void Log(string message)
        {
            try
            {
                string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "runtime.log");
                if (File.Exists(path) && new FileInfo(path).Length > 524288)
                    File.WriteAllText(path, string.Empty);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
            }
            catch { }
        }
    }

    internal static class Program
    {
        private const string MutexName = "Local\\LittleCountdown.SingleInstance";
        private const string ActivateEventName = "Local\\LittleCountdown.Activate";

        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
                return RunSelfTest();
            if (args != null && args.Length > 0 && string.Equals(args[0], "--storage-test", StringComparison.OrdinalIgnoreCase))
                return RunStorageTest();
            if (args != null && args.Length > 0 && string.Equals(args[0], "--prts-probe", StringComparison.OrdinalIgnoreCase))
                return RunPrtsProbe();
            if (args != null && args.Length > 0 && string.Equals(args[0], "--refresh-arknights", StringComparison.OrdinalIgnoreCase))
                return RunArknightsRefresh();
            if (args != null && args.Length > 0 && string.Equals(args[0], "--refresh-bluearchive", StringComparison.OrdinalIgnoreCase))
                return RunBlueArchiveRefresh();
            if (args != null && args.Length > 0 && string.Equals(args[0], "--activity-source-probe", StringComparison.OrdinalIgnoreCase))
                return RunActivitySourceProbe();

            if (args != null && args.Length == 2 && args[0] == "--merge-probe") return GameEventMergeTests.Probe(args[1]);
            bool created;
            using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName))
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    AppDiagnostics.Log("Second launch: requesting window recovery.");
                    try { activateEvent.Set(); }
                    catch { }
                    return 0;
                }

                Application app = new Application();
                AppDiagnostics.Log("Primary process started.");
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs eventArgs)
                {
                    AppDiagnostics.Log("Dispatcher error: " + eventArgs.Exception);
                    MessageBox.Show("小倒数遇到错误：\n" + eventArgs.Exception.Message,
                        "小倒数", MessageBoxButton.OK, MessageBoxImage.Error);
                    eventArgs.Handled = true;
                };

                try
                {
                    MainWindow window = new MainWindow();
                    RegisteredWaitHandle activationRegistration = ThreadPool.RegisterWaitForSingleObject(
                        activateEvent,
                        delegate
                        {
                            try { window.Dispatcher.BeginInvoke(new Action(window.RecoverFromExternalLaunch)); }
                            catch { }
                        },
                        null,
                        Timeout.Infinite,
                        false);
                    app.MainWindow = window;
                    window.Show();
                    AppDiagnostics.Log("Initial Show returned. IsVisible=" + window.IsVisible + ", State=" + window.WindowState);
                    try { app.Run(); }
                    finally { activationRegistration.Unregister(null); }
                    return 0;
                }
                catch (OperationCanceledException)
                {
                    // User declined to retry or recover. No window was created.
                    return 0;
                }
                catch (Exception ex)
                {
                    AppDiagnostics.Log("Startup failure: " + ex);
                    string details = ex.ToString();
                    try
                    {
                        string log = Path.Combine(Path.GetTempPath(), "LittleCountdown-crash.log");
                        File.WriteAllText(log, DateTime.Now.ToString("s") + Environment.NewLine + details);
                    }
                    catch { }
                    MessageBox.Show("小倒数启动失败：\n" + ex.Message + "\n\n诊断信息已写入临时目录。",
                        "小倒数", MessageBoxButton.OK, MessageBoxImage.Error);
                    return 2;
                }
            }
        }

        private static int RunSelfTest()
        {
            try
            {
                DateTime today = new DateTime(2026, 8, 9);
                CountdownItem future = new CountdownItem { Title = "future", TargetDate = today.AddDays(3) };
                CountdownItem current = new CountdownItem { Title = "today", TargetDate = today };
                CountdownItem past = new CountdownItem { Title = "past", TargetDate = today.AddDays(-2) };
                if (future.GetCountdownText(today) != "还有 3 天") throw new Exception("future countdown failed");
                if (current.GetCountdownText(today) != "今天") throw new Exception("today countdown failed");
                if (past.GetCountdownText(today) != "已经 2 天") throw new Exception("past countdown failed");

                DateTime clockNow = new DateTime(2026, 8, 9, 10, 30, 0);
                CountdownItem timedFuture = new CountdownItem { Title = "timed future", TargetDate = new DateTime(2026, 8, 9, 12, 0, 0), HasTime = true };
                CountdownItem timedPast = new CountdownItem { Title = "timed past", TargetDate = new DateTime(2026, 8, 9, 9, 0, 0), HasTime = true };
                if (timedFuture.GetCountdownText(clockNow) != "还有 1小时 30分") throw new Exception("timed future countdown failed");
                if (timedPast.GetCountdownText(clockNow) != "已过 1小时 30分") throw new Exception("timed past countdown failed");
                timedFuture.ReminderEnabled = true;
                if (timedFuture.GetReminderDateTime() != timedFuture.TargetDate) throw new Exception("timed reminder failed");

                past.IsPinned = true;
                List<CountdownItem> sorted = CountdownRules.SortActive(new[] { future, current, past });
                if (sorted.Count != 3 || sorted[0] != past || sorted[1] != current) throw new Exception("sorting failed");
                List<CountdownItem> dayView = CountdownRules.FilterActive(new[] { future, current, past }, "Day", today);
                if (dayView.Count != 1 || !dayView.Contains(current) || dayView.Contains(future) || dayView.Contains(past))
                    throw new Exception("day filter failed");

                CountdownItem weekly = new CountdownItem { TargetDate = today, RecurrenceType = RecurrenceRules.Weekly, RecurrenceValue = 0 };
                if (RecurrenceRules.GetNextDate(weekly, today) != new DateTime(2026, 8, 16)) throw new Exception("weekly recurrence failed");
                CountdownItem timedWeekly = new CountdownItem { TargetDate = new DateTime(2026, 8, 9, 18, 30, 0), HasTime = true, RecurrenceType = RecurrenceRules.Weekly, RecurrenceValue = 0 };
                if (RecurrenceRules.GetNextDate(timedWeekly, today) != new DateTime(2026, 8, 16, 18, 30, 0)) throw new Exception("timed weekly recurrence failed");
                CountdownItem monthly = new CountdownItem { TargetDate = new DateTime(2026, 8, 15), RecurrenceType = RecurrenceRules.MonthlyDay, RecurrenceValue = 15 };
                if (RecurrenceRules.GetNextDate(monthly, today) != new DateTime(2026, 9, 15)) throw new Exception("monthly recurrence failed");
                CountdownItem monthEnd = new CountdownItem { TargetDate = new DateTime(2026, 8, 31), RecurrenceType = RecurrenceRules.MonthlyEnd };
                if (RecurrenceRules.GetNextDate(monthEnd, today) != new DateTime(2026, 9, 30)) throw new Exception("month-end recurrence failed");
                CountdownItem everyThirtyMinutes = new CountdownItem { TargetDate = new DateTime(2026, 8, 9, 9, 0, 0), HasTime = true, RecurrenceType = RecurrenceRules.Interval, RecurrenceValue = 30, RecurrenceUnit = RecurrenceRules.UnitMinute };
                if (RecurrenceRules.GetNextDate(everyThirtyMinutes, new DateTime(2026, 8, 9, 10, 10, 0)) != new DateTime(2026, 8, 9, 10, 30, 0)) throw new Exception("minute interval recurrence failed");
                CountdownItem everyThreeDays = new CountdownItem { TargetDate = new DateTime(2026, 8, 1), RecurrenceType = RecurrenceRules.Interval, RecurrenceValue = 3, RecurrenceUnit = RecurrenceRules.UnitDay };
                if (RecurrenceRules.GetNextDate(everyThreeDays, new DateTime(2026, 8, 9, 18, 0, 0)) != new DateTime(2026, 8, 10)) throw new Exception("day interval recurrence failed");

                CountdownData data = new CountdownData();
                data.Items.Add(future);
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(CountdownData));
                using (MemoryStream stream = new MemoryStream())
                {
                    serializer.WriteObject(stream, data);
                    stream.Position = 0;
                    CountdownData restored = (CountdownData)serializer.ReadObject(stream);
                    if (restored.Items.Count != 1 || restored.Items[0].Title != "future")
                        throw new Exception("serialization failed");
                }

                GameEventTestSuite.Run();
                CodexDeadlineTests.Run();
                CountdownRegressionTests.Run();
                AnniversaryTests.Run();
                IcsSubscriptionTests.Run();
                ReleaseUpdateTests.Run();

                Console.WriteLine("SELF_TEST_OK");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELF_TEST_FAILED: " + ex.Message);
                return 1;
            }
        }

        private static int RunStorageTest()
        {
            try
            {
                StorageService storage = new StorageService();
                CountdownData data = storage.Load();
                if (data == null || data.Items == null || data.Settings == null) throw new Exception("storage normalization failed");
                if (data.Settings.DisplayMode != "Day" && data.Settings.DisplayMode != "Week" && data.Settings.DisplayMode != "Month")
                    throw new Exception("display mode migration failed");
                if (data.Settings.EnabledGames == null || data.Settings.GameServers == null)
                    throw new Exception("game settings migration failed");
                foreach (CountdownItem item in data.Items)
                    if (string.IsNullOrWhiteSpace(item.RecurrenceType)) throw new Exception("recurrence migration failed");
                foreach (CountdownItem item in data.Items)
                    if (string.IsNullOrWhiteSpace(item.RecurrenceUnit)) throw new Exception("recurrence unit migration failed");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("STORAGE_TEST_FAILED: " + ex.Message);
                return 1;
            }
        }

        private static int RunPrtsProbe()
        {
            try
            {
                ArknightsPrtsCapabilities capabilities = ArknightsPrtsApi.Probe(3500, "arknights-prts-probe");
                AppDiagnostics.Log("Manual PRTS probe: " + capabilities.ToDisplayString());
                Console.WriteLine(capabilities.ToDisplayString());
                if (capabilities.CoreApiAvailable)
                {
                    List<GameEvent> events = ArknightsPrtsApi.FetchCoreEvents(GameIds.Arknights, 9000, "arknights-prts-probe", capabilities);
                    AppDiagnostics.Log("Manual PRTS probe core events=" + events.Count);
                    Console.WriteLine("CORE_EVENTS=" + events.Count);
                    foreach (GameEvent item in events.OrderBy(delegate(GameEvent value) { return value.EndAt ?? DateTime.MaxValue; }))
                    {
                        string line = "PRTS_EVENT|" + item.Title + "|" +
                            (item.StartAt.HasValue ? item.StartAt.Value.ToString("yyyy-MM-dd HH:mm") : "") + "|" +
                            (item.EndAt.HasValue ? item.EndAt.Value.ToString("yyyy-MM-dd HH:mm") : item.EndText);
                        AppDiagnostics.Log(line);
                        Console.WriteLine(line);
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("PRTS_PROBE_FAILED: " + ex.Message);
                return 1;
            }
        }

        private static int RunArknightsRefresh()
        {
            try
            {
                StorageService storage = new StorageService();
                GameEventService service = new GameEventService(storage);
                List<GameEvent> events = service.RefreshUsingProvider(GameIds.Arknights, "CN", new ArknightsProvider());
                Console.WriteLine("ARKNIGHTS_REFRESHED=" + events.Count);
                foreach (GameEvent item in events.OrderBy(delegate(GameEvent value) { return value.EndAt ?? DateTime.MaxValue; }))
                    Console.WriteLine(item.Title + " | " + (item.StartAt.HasValue ? item.StartAt.Value.ToString("yyyy-MM-dd HH:mm") : "") +
                        " -> " + (item.EndAt.HasValue ? item.EndAt.Value.ToString("yyyy-MM-dd HH:mm") : item.EndText));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ARKNIGHTS_REFRESH_FAILED: " + ex.Message);
                return 1;
            }
        }

        private static int RunBlueArchiveRefresh()
        {
            try
            {
                StorageService storage = new StorageService();
                GameEventService service = new GameEventService(storage);
                List<GameEvent> events = service.RefreshUsingProvider(GameIds.BlueArchive, "CN", new BlueArchiveGameKeeProvider());
                Console.WriteLine("BLUEARCHIVE_GAMEKEE_REFRESHED=" + events.Count);
                foreach (GameEvent item in events.OrderBy(delegate(GameEvent value) { return value.EndAt ?? DateTime.MaxValue; }))
                    Console.WriteLine(item.Title + " | " + (item.StartAt.HasValue ? item.StartAt.Value.ToString("yyyy-MM-dd HH:mm") : "") +
                        " -> " + (item.EndAt.HasValue ? item.EndAt.Value.ToString("yyyy-MM-dd HH:mm") : item.EndText) +
                        " | " + item.Category + " | " + item.SourceUrl);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("BLUEARCHIVE_GAMEKEE_REFRESH_FAILED: " + ex.Message);
                return 1;
            }
        }

        private static int RunActivitySourceProbe()
        {
            try
            {
                List<GameEvent> endfield = new EndfieldAkeDataProvider().FetchEvents(GameIds.Endfield,
                    new GameEventFetchOptions { Server = "CN", TimeoutMilliseconds = 20000 });
                Console.WriteLine("AKEDATA_ENDFIELD=" + endfield.Count);
                SraActivityProvider sra = new SraActivityProvider();
                foreach (string game in new[] { GameIds.Genshin, GameIds.Zzz, GameIds.StarRail, GameIds.WutheringWaves })
                {
                    List<GameEvent> events = sra.FetchEvents(game,
                        new GameEventFetchOptions { Server = "CN", TimeoutMilliseconds = 20000 });
                    Console.WriteLine("SRA_" + game.ToUpperInvariant() + "=" + events.Count);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ACTIVITY_SOURCE_PROBE_FAILED: " + ex.Message);
                return 1;
            }
        }
    }
}
