using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace LittleCountdown
{
    public sealed class StorageService
    {
        private readonly string _dataDirectory;
        private readonly string _dataFile;

        public string DataFilePath { get { return _dataFile; } }
        public string DataDirectoryPath { get { return _dataDirectory; } }

        private byte[] _lastRead;
        private bool _loadFailed;
        private const int BackupLimit = 12;

        public StorageService() : this(ResolveDirectory()) { }

        internal StorageService(string directory)
        {
            _dataDirectory = directory;
            _dataFile = Path.Combine(directory, "countdowns.json");
        }

        private static string ResolveDirectory()
        {
            string preferred = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            try
            {
                Directory.CreateDirectory(preferred);
                string probe = Path.Combine(preferred, Guid.NewGuid().ToString("N") + ".tmp");
                using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
                return preferred;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LittleCountdown");
                Directory.CreateDirectory(local);
                return local;
            }
        }

        private static CountdownData Read(byte[] bytes)
        {
            try
            {
                using (var stream = new MemoryStream(bytes))
                {
                    var serializer = new DataContractJsonSerializer(typeof(CountdownData));
                    var data = (CountdownData)serializer.ReadObject(stream);
                    if (data == null || data.Items == null || data.Items.Any(item => item == null))
                        throw new InvalidDataException("倒数列表缺失或不完整。");
                    return Normalize(data);
                }
            }
            catch (System.Runtime.Serialization.SerializationException ex)
            {
                throw new InvalidDataException("无法识别倒数文件。", ex);
            }
            catch (System.Xml.XmlException ex)
            {
                throw new InvalidDataException("倒数文件格式不完整。", ex);
            }
        }

        public CountdownData Load()
        {
            // An inaccessible file and a first run are different states. Never
            // permit saving after a failed read, even if the file unlocks later.
            _loadFailed = true;
            _lastRead = null;
            Directory.CreateDirectory(_dataDirectory);
            try { _lastRead = File.ReadAllBytes(_dataFile); }
            catch (FileNotFoundException)
            {
                if (Backups().Length != 0)
                    throw new InvalidDataException("主文件缺失，但仍有历史备份。");
            }
            CountdownData data = _lastRead == null ? new CountdownData() : Read(_lastRead);
            _loadFailed = false;
            return data;
        }

        internal string[] Backups()
        {
            return Directory.GetFiles(_dataDirectory, "countdowns-*.json")
                .Where(path => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),
                    @"^countdowns-[0-9]{21}-[a-f0-9]{32}\.json$"))
                .OrderByDescending(path => path, StringComparer.Ordinal).ToArray();
        }

        internal CountdownData ReadBackup(string path)
        {
            if (!Backups().Contains(path, StringComparer.OrdinalIgnoreCase))
                throw new FileNotFoundException("备份已不在历史记录中。");
            return Read(File.ReadAllBytes(path));
        }

        // Called only after the user explicitly chooses a recovery point.
        // Keep the unreadable original separate from known-good snapshots.
        internal CountdownData Recover(string path)
        {
            if (!_loadFailed) throw new InvalidOperationException("当前数据已经可用。");
            var data = ReadBackup(path);
            Write(data, true);
            _loadFailed = false;
            return data;
        }

        public void Save(CountdownData data)
        {
            if (_loadFailed)
                throw new InvalidOperationException("上次未能读取数据，已暂停写入以保护原文件。");
            Write(data, false);
        }

        private void Write(CountdownData data, bool recovery)
        {
            if (data == null || data.Items == null || data.Settings == null)
                throw new ArgumentException("缺少倒数数据或设置。");
            Directory.CreateDirectory(_dataDirectory);
            if (data.Settings.BackgroundOpacity.HasValue)
                data.Settings.Opacity = data.Settings.BackgroundOpacity.Value;
            byte[] payload;
            using (var memory = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(CountdownData)).WriteObject(memory, data);
                payload = memory.ToArray();
            }
            Read(payload);
            if (!recovery && _lastRead != null && _lastRead.SequenceEqual(payload)) return;

            string suffix = DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff", System.Globalization.CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N");
            string temporary = _dataFile + "." + suffix + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush(true);
                }
                if (_lastRead == null)
                {
                    // Move refuses to overwrite a file that appeared after startup.
                    File.Move(temporary, _dataFile);
                }
                else
                {
                    if (!File.ReadAllBytes(_dataFile).SequenceEqual(_lastRead))
                        throw new IOException("倒数文件已被其他程序更改，已保留磁盘上的文件。");
                    string previous = recovery ? _dataFile + ".corrupt-" + suffix :
                        Path.Combine(_dataDirectory, "countdowns-" + suffix + ".json");
                    File.Replace(temporary, _dataFile, previous);
                }
                _lastRead = payload;
            }
            finally
            {
                try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            try
            {
                foreach (string old in Backups().Skip(BackupLimit)) File.Delete(old);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static CountdownData Normalize(CountdownData data)
        {
            if (data == null) data = new CountdownData();
            if (data.Items == null) data.Items = new System.Collections.Generic.List<CountdownItem>();
            if (data.Settings == null) data.Settings = new TileSettings();
            if (string.IsNullOrWhiteSpace(data.Settings.BackgroundColor)) data.Settings.BackgroundColor = "#1B2332";
            // Migrate the original default yellow to the GameCalendar-style
            // navy surface, while leaving deliberately selected colors untouched.
            if (string.Equals(data.Settings.BackgroundColor, "#F4D35E", StringComparison.OrdinalIgnoreCase))
                data.Settings.BackgroundColor = "#1B2332";
            if (string.IsNullOrWhiteSpace(data.Settings.FontColor)) data.Settings.FontColor = "#2D2A20";
            if (data.Settings.Width < 320) data.Settings.Width = 430;
            if (data.Settings.Height < 260) data.Settings.Height = 500;
            if (data.Settings.Opacity < 0 || data.Settings.Opacity > 1) data.Settings.Opacity = 0.94;
            double legacyOpacity = Math.Max(0, Math.Min(1, data.Settings.Opacity));
            if (!data.Settings.BackgroundOpacity.HasValue || data.Settings.BackgroundOpacity.Value < 0 || data.Settings.BackgroundOpacity.Value > 1)
                data.Settings.BackgroundOpacity = legacyOpacity;
            if (!data.Settings.CardOpacity.HasValue || data.Settings.CardOpacity.Value < 0 || data.Settings.CardOpacity.Value > 1)
                data.Settings.CardOpacity = 0.72;
            if (data.Settings.FontSize < 11 || data.Settings.FontSize > 30) data.Settings.FontSize = 16;
            if (data.Settings.DisplayMode != "Day" && data.Settings.DisplayMode != "Week" && data.Settings.DisplayMode != "Month") data.Settings.DisplayMode = "Day";
            if (data.Settings.GameEventsRefreshHours < 1 || data.Settings.GameEventsRefreshHours > 168)
                data.Settings.GameEventsRefreshHours = GameEventService.DefaultRefreshHours;
            if (data.Settings.EnabledGames == null)
                data.Settings.EnabledGames = new System.Collections.Generic.List<string>(GameIds.DefaultGames);
            data.Settings.EnabledGames = data.Settings.EnabledGames
                .Where(delegate(string game) { return GameIds.AllGames.Any(delegate(string known) { return string.Equals(known, game, StringComparison.OrdinalIgnoreCase); }); })
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (data.Settings.GameServers == null)
                data.Settings.GameServers = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string game in GameIds.AllGames)
            {
                string server;
                if (!data.Settings.GameServers.TryGetValue(game, out server) ||
                    !GameServerOptions.ForGame(game).Any(delegate(string option) { return string.Equals(option, server, StringComparison.OrdinalIgnoreCase); }))
                    data.Settings.GameServers[game] = "CN";
            }
            if (data.Settings.GameEventSources == null)
                data.Settings.GameEventSources = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string game in GameIds.AllGames)
            {
                string source;
                data.Settings.GameEventSources.TryGetValue(game, out source);
                data.Settings.GameEventSources[game] = GameEventSourceOptions.NormalizeSelection(game, source);
            }
            foreach (CountdownItem item in data.Items)
            {
                if (string.IsNullOrWhiteSpace(item.Id)) item.Id = Guid.NewGuid().ToString("N");
                if (item.Title == null) item.Title = string.Empty;
                if (string.IsNullOrWhiteSpace(item.ReminderTime)) item.ReminderTime = "09:00";
                if (string.IsNullOrWhiteSpace(item.RecurrenceType)) item.RecurrenceType = RecurrenceRules.None;
                if (string.IsNullOrWhiteSpace(item.RecurrenceUnit)) item.RecurrenceUnit = RecurrenceRules.UnitDay;
            }
            return data;
        }
    }
}
