using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LittleCountdown
{
    internal static class CodexDeadlineTests
    {
        internal static void Run()
        {
            var serializer = new DataContractJsonSerializer(typeof(TileSettings));
            using (var legacy = new MemoryStream(Encoding.UTF8.GetBytes("{}")))
            using (var saved = new MemoryStream())
            {
                var settings = (TileSettings)serializer.ReadObject(legacy);
                if (!settings.ShowCodexDeadlines) throw new Exception("Legacy settings must show Codex deadlines by default.");
                settings.CodexDeadlinesEnabled = false;
                serializer.WriteObject(saved, settings);
                saved.Position = 0;
                if (((TileSettings)serializer.ReadObject(saved)).ShowCodexDeadlines)
                    throw new Exception("Codex visibility preference must survive saving and reopening.");
            }
            const string reply = @"{""result"":{""rateLimits"":{""limitId"":""codex"",""primary"":{""windowDurationMins"":300,""resetsAt"":1800000000},""secondary"":{""windowDurationMins"":10080,""resetsAt"":1800003600}},""rateLimitResetCredits"":{""availableCount"":3,""credits"":[{""status"":""available"",""expiresAt"":1800007200},{""status"":""available"",""expiresAt"":1800007200},{""status"":""available"",""expiresAt"":null},{""status"":""consumed"",""expiresAt"":1800010800}]}}}";
            var items = CodexDeadlines.Parse(reply);
            if (items.Count != 3 || items[0].TargetDate.ToUniversalTime() != new DateTime(2027, 1, 15, 9, 0, 0, DateTimeKind.Utc) ||
                items.Skip(1).Any(item => item.TargetDate.ToUniversalTime() != new DateTime(2027, 1, 15, 10, 0, 0, DateTimeKind.Utc)))
                throw new Exception("Codex deadlines must use the weekly window and show each available dated card.");
            CheckCache(items);
        }

        private static void CheckCache(List<CountdownItem> items)
        {
            string directory = Path.Combine(Path.GetTempPath(), "LittleCountdown-CodexTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "codex-deadlines.json");
            try
            {
                var synced = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
                CodexDeadlines.SaveCache(path, new CodexDeadlineSnapshot { SyncedAt = synced, Items = items });
                var restored = CodexDeadlines.LoadCache(path);
                if (restored == null || restored.SyncedAt.ToUniversalTime() != synced || restored.Items.Count != 3 ||
                    restored.Items[0].TargetDate.ToUniversalTime() != new DateTime(2027, 1, 15, 9, 0, 0, DateTimeKind.Utc))
                    throw new Exception("Codex deadlines must remain available after restarting without Codex.");

                CodexDeadlines.SaveCache(path, new CodexDeadlineSnapshot { SyncedAt = synced, Items = new List<CountdownItem>() });
                restored = CodexDeadlines.LoadCache(path);
                if (restored == null || restored.Items.Count != 0)
                    throw new Exception("A successful empty Codex result must replace outdated deadlines.");

                File.WriteAllText(path, "{");
                if (CodexDeadlines.LoadCache(path) != null)
                    throw new Exception("A damaged Codex cache must be ignored.");
            }
            finally
            {
                foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }
    }
}
