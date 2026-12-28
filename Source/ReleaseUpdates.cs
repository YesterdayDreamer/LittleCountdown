using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LittleCountdown
{
    // No background polling, downloads or execution. Open only this project's GitHub page.
    internal static class ReleaseUpdates
    {
        private static readonly AssemblyName Application = typeof(ReleaseUpdates).Assembly.GetName();
        private static bool checking;

        internal static readonly string Owner = LoadOwner();

        internal static string ValidateOwner(string value)
        {
            string owner = (value ?? "").Trim();
            return owner.Length <= 39 && Regex.IsMatch(owner, @"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]*[a-zA-Z0-9])?\z")
                && !owner.Contains("--") ? owner : string.Empty;
        }

        private static string LoadOwner()
        {
            using (var embedded = typeof(ReleaseUpdates).Assembly.GetManifestResourceStream("GitHubOwner"))
                if (embedded != null)
                    using (var reader = new StreamReader(embedded)) return ValidateOwner(reader.ReadToEnd());

            // A local, pre-publication build can be pointed at the future repository
            // without replacing the installed program. Official builds pin the owner above.
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GitHubOwner.txt");
                if (File.Exists(file) && new FileInfo(file).Length <= 128)
                    return ValidateOwner(File.ReadAllText(file));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return string.Empty;
        }

        private static string Repository { get { return Owner + "/" + Application.Name; } }

        internal static Forms.ToolStripMenuItem TrayItem(Dispatcher dispatcher)
        {
            var item = new Forms.ToolStripMenuItem("检查更新…");
            item.Click += delegate { dispatcher.BeginInvoke(new Action(Check)); };
            return item;
        }

        private static Version ParseTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag) ||
                !Regex.IsMatch(tag, @"\A[vV]?[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?\z")) return null;
            Version candidate;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out candidate)) return null;
            return new Version(candidate.Major, candidate.Minor, candidate.Build, Math.Max(0, candidate.Revision));
        }

        internal static bool IsNewer(string tag, Version installed)
        {
            var candidate = ParseTag(tag);
            return candidate != null && candidate.CompareTo(installed) > 0;
        }

        internal static string ParseRelease(string json)
        {
            var data = new JavaScriptSerializer { MaxJsonLength = 1048576 }.Deserialize<Release>(json);
            if (data == null || data.draft || data.prerelease || ParseTag(data.tag_name) == null) throw new InvalidDataException();
            return data.tag_name;
        }

        private sealed class Release
        {
            public string tag_name { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
        }

        private static string FetchLatest()
        {
            var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repository + "/releases/latest");
            request.UserAgent = Application.Name + "/" + Application.Version.ToString(3);
            request.Accept = "application/vnd.github+json";
            request.Timeout = request.ReadWriteTimeout = 12000;
            request.AllowAutoRedirect = false;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > 1048576)
                        throw new InvalidDataException();
                    var buffer = new char[1048577];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length == buffer.Length) throw new InvalidDataException();
                    return ParseRelease(new string(buffer, 0, length));
                }
            }
            catch (WebException ex)
            {
                using (var response = ex.Response as HttpWebResponse)
                    if (response != null && response.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        internal static async void Check()
        {
            string current = "当前版本 " + Application.Name + " v" + Application.Version.ToString(3);
            const string title = "检查更新";
            if (checking) return;
            if (string.IsNullOrEmpty(Owner))
            {
                MessageBox.Show(current + "\n当前构建尚未绑定 GitHub 仓库。\n仓库公开后，可在程序旁创建 GitHubOwner.txt，填写仓库所有者的公开用户名并重启程序。", title);
                return;
            }
            checking = true;
            try
            {
                string latest = await Task.Run(new Func<string>(FetchLatest));
                if (latest == null)
                    MessageBox.Show(current + "\n暂时找不到公开的正式版本。", title);
                else if (!IsNewer(latest, Application.Version))
                    MessageBox.Show(current + "\n目前没有更新的正式版本。", title);
                else if (MessageBox.Show(current + "\n发现新版本 " + latest +
                    "。要打开 GitHub 发布页吗？\n更新前请退出程序并备份 Data 目录。",
                    title, MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    Process.Start("https://github.com/" + Repository + "/releases/latest");
            }
            catch (Exception)
            {
                MessageBox.Show(current + "\n无法访问 GitHub 发布页，请稍后重试。", title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { checking = false; }
        }
    }

    internal static class ReleaseUpdateTests
    {
        internal static void Run()
        {
            if (ReleaseUpdates.ValidateOwner("owner-test\n") != "owner-test" ||
                ReleaseUpdates.ValidateOwner("someone/else") != "" || ReleaseUpdates.ValidateOwner("abc..def") != "" ||
                ReleaseUpdates.ValidateOwner("-bad") != "" || ReleaseUpdates.ValidateOwner(new string('a', 40)) != "")
                throw new Exception("Repository owner validation failed");
            var installed = new Version(1, 9, 1, 0);
            const string json = "{\"tag_name\":\"v1.10.0\",\"draft\":false,\"prerelease\":false}";
            if (!ReleaseUpdates.IsNewer(ReleaseUpdates.ParseRelease(json), installed) ||
                ReleaseUpdates.IsNewer("v1.9.1", installed) || ReleaseUpdates.IsNewer("1.9.0", installed) ||
                ReleaseUpdates.IsNewer("v1.10.0-rc.1", installed) || ReleaseUpdates.IsNewer("https://example.org", installed))
                throw new Exception("Version comparison failed");
            foreach (var bad in new[] { json.Replace("false","true"), "{}", "{\"tag_name\":\"main\"}" })
            {
                try { ReleaseUpdates.ParseRelease(bad); }
                catch (InvalidDataException) { continue; }
                throw new Exception("Unexpected release accepted");
            }
            Console.WriteLine("RELEASE_UPDATE_TESTS_OK");
        }
    }
}
