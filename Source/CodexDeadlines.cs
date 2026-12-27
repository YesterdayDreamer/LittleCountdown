using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Web.Script.Serialization;

namespace LittleCountdown
{
    [DataContract]
    internal sealed class CodexDeadlineSnapshot
    {
        [DataMember] public DateTime SyncedAt { get; set; }
        [DataMember] public List<CountdownItem> Items { get; set; }
    }

    internal static class CodexDeadlines
    {
        private static readonly DateTimeOffset UnixEpoch = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

        internal static CodexDeadlineSnapshot LoadCache(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var serializer = new DataContractJsonSerializer(typeof(CodexDeadlineSnapshot));
                using (var stream = File.OpenRead(path))
                {
                    var snapshot = (CodexDeadlineSnapshot)serializer.ReadObject(stream);
                    return snapshot != null && snapshot.SyncedAt != DateTime.MinValue &&
                        snapshot.Items != null && snapshot.Items.All(item => item != null) ? snapshot : null;
                }
            }
            catch (Exception)
            {
                AppDiagnostics.Log("Codex deadlines cache could not be read.");
                return null;
            }
        }

        internal static void SaveCache(string path, CodexDeadlineSnapshot snapshot)
        {
            string tempPath = path + ".tmp";
            var serializer = new DataContractJsonSerializer(typeof(CodexDeadlineSnapshot));
            using (var stream = File.Create(tempPath))
            {
                serializer.WriteObject(stream, snapshot);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tempPath, path, null);
            else File.Move(tempPath, path);
        }

        internal static List<CountdownItem> Read()
        {
            var start = new ProcessStartInfo(FindExecutable(), "app-server --listen stdio://")
            {
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = Process.Start(start))
            {
                process.ErrorDataReceived += delegate { };
                process.BeginErrorReadLine();
                try
                {
                    var timer = Stopwatch.StartNew();
                    process.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"little_countdown\",\"title\":\"LittleCountdown\",\"version\":\"1.0\"}}}");
                    ReadReply(process, timer, 1);
                    process.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                    process.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\"}");
                    return Parse(ReadReply(process, timer, 2));
                }
                finally
                {
                    try
                    {
                        process.StandardInput.Close();
                        if (!process.WaitForExit(500)) process.Kill();
                    }
                    catch (InvalidOperationException) { }
                }
            }
        }

        private static string FindExecutable()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"OpenAI\Codex\bin");
            if (Directory.Exists(root))
            {
                var installed = new DirectoryInfo(root).GetDirectories()
                    .OrderByDescending(directory => directory.LastWriteTimeUtc)
                    .Select(directory => Path.Combine(directory.FullName, "codex.exe"))
                    .FirstOrDefault(File.Exists);
                if (installed != null) return installed;
            }
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string path = directory.Trim().Trim('"');
                if (!Path.IsPathRooted(path)) continue;
                string executable = Path.Combine(path, "codex.exe");
                if (File.Exists(executable)) return executable;
            }
            throw new FileNotFoundException("Codex executable unavailable");
        }

        private static string ReadReply(Process process, Stopwatch timer, int id)
        {
            while (timer.ElapsedMilliseconds < 15000)
            {
                var pending = process.StandardOutput.ReadLineAsync();
                if (!pending.Wait(Math.Max(1, 15000 - (int)timer.ElapsedMilliseconds)) || pending.Result == null) break;
                var reply = Deserialize(pending.Result);
                if (!object.Equals(Get(reply, "id"), id)) continue;
                if (Get(reply, "error") != null) throw new IOException("Codex account request failed");
                return pending.Result;
            }
            throw new IOException("Codex account request timed out or closed");
        }

        internal static List<CountdownItem> Parse(string reply)
        {
            var result = Get(Deserialize(reply), "result") as Dictionary<string, object>;
            if (result == null) throw new InvalidDataException("Codex account result unavailable");
            var deadlines = new List<CountdownItem>();
            var limits = Get(Get(Get(result, "rateLimitsByLimitId"), "codex"), "limitId") != null
                ? Get(Get(result, "rateLimitsByLimitId"), "codex")
                : Get(result, "rateLimits");
            foreach (string window in new[] { "primary", "secondary" })
            {
                var value = Get(limits, window);
                if (object.Equals(Get(value, "windowDurationMins"), 10080))
                {
                    AddDeadline(deadlines, "Codex 周限额重置", Get(value, "resetsAt"));
                    break;
                }
            }
            var cards = Get(Get(result, "rateLimitResetCredits"), "credits") as object[];
            if (cards != null)
            {
                foreach (object card in cards)
                    if (string.Equals(Get(card, "status") as string, "available", StringComparison.OrdinalIgnoreCase))
                        AddDeadline(deadlines, "Codex 重置卡到期", Get(card, "expiresAt"));
            }
            return deadlines;
        }

        private static void AddDeadline(List<CountdownItem> deadlines, string title, object value)
        {
            long seconds;
            if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out seconds) &&
                seconds > 0 && seconds <= 253402300799L)
                deadlines.Add(new CountdownItem { Title = title, TargetDate = UnixEpoch.AddSeconds(seconds).LocalDateTime, HasTime = true });
        }

        private static Dictionary<string, object> Deserialize(string json)
        {
            return new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
        }

        private static object Get(object map, string key)
        {
            var fields = map as Dictionary<string, object>;
            object value;
            return fields != null && fields.TryGetValue(key, out value) ? value : null;
        }
    }
}
