using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HwGpuMonitor
{
    public sealed class DetectedGame
    {
        public string AppId { get; set; }
        public string Name { get; set; }
    }

    public sealed class SteamGameDetector
    {
        private static readonly HashSet<string> IgnoredAppIds = new HashSet<string>
        {
            "0",
            "228980",   // Steamworks Common Redistributables
            "1070560",  // Steam Linux Runtime 1.0
            "1391110",  // Steam Linux Runtime 2.0
            "1628350",  // Steam Linux Runtime 3.0
            "1493710",  // Proton Experimental
            "2805730",  // Proton 9.0
            "2348590",  // Proton 8.0
            "1887720",  // Proton 7.0
        };

        private static readonly Regex ReVdfPath = new Regex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex ReAcfName = new Regex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);

        private readonly Dictionary<string, string> _nameCache = new Dictionary<string, string>();

        private static List<string> GetSteamLibraryDirs()
        {
            var libs = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addDir = path =>
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                try
                {
                    string full = Path.GetFullPath(path);
                    if (seen.Add(full) && Directory.Exists(full))
                        libs.Add(full);
                }
                catch { }
            };

            var roots = new List<string>();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (key != null)
                    {
                        string steamPath = key.GetValue("SteamPath") as string;
                        if (!string.IsNullOrWhiteSpace(steamPath))
                            roots.Add(steamPath.Replace('/', '\\'));
                    }
                }
            }
            catch { }

            roots.Add(@"C:\Program Files (x86)\Steam");
            roots.Add(@"C:\Program Files\Steam");

            foreach (string root in roots)
            {
                string steamapps = Path.Combine(root, "steamapps");
                if (!Directory.Exists(steamapps)) continue;
                addDir(steamapps);

                string vdf = Path.Combine(steamapps, "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    string text = File.ReadAllText(vdf, Encoding.UTF8);
                    foreach (Match m in ReVdfPath.Matches(text))
                    {
                        string libRoot = m.Groups[1].Value.Replace("\\\\", "\\");
                        addDir(Path.Combine(libRoot, "steamapps"));
                    }
                }
                catch { }
            }

            return libs;
        }

        public string ResolveGameName(string appId)
        {
            string cached;
            if (_nameCache.TryGetValue(appId, out cached))
                return cached;

            foreach (string lib in GetSteamLibraryDirs())
            {
                string manifest = Path.Combine(lib, "appmanifest_" + appId + ".acf");
                if (!File.Exists(manifest)) continue;
                try
                {
                    string text = File.ReadAllText(manifest, Encoding.UTF8);
                    Match m = ReAcfName.Match(text);
                    if (m.Success)
                    {
                        string name = m.Groups[1].Value.Trim();
                        _nameCache[appId] = name;
                        return name;
                    }
                }
                catch { }
            }

            return "Steam App " + appId;
        }

        public DetectedGame Detect()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (key == null) return null;
                    object val = key.GetValue("RunningAppID");
                    if (val == null) return null;

                    int appIdInt = Convert.ToInt32(val, CultureInfo.InvariantCulture);
                    if (appIdInt <= 0) return null;

                    string appId = appIdInt.ToString(CultureInfo.InvariantCulture);
                    if (IgnoredAppIds.Contains(appId)) return null;

                    return new DetectedGame
                    {
                        AppId = appId,
                        Name = ResolveGameName(appId)
                    };
                }
            }
            catch
            {
                return null;
            }
        }
    }

    public sealed class ActiveSession
    {
        public string AppId { get; private set; }
        public string GameName { get; private set; }
        public DateTimeOffset StartedAt { get; private set; }
        private readonly Stopwatch _watch;
        public Dictionary<string, MetricStats> Stats { get; private set; }

        public ActiveSession(string appId, string gameName)
        {
            AppId = appId;
            GameName = gameName;
            StartedAt = DateTimeOffset.Now;
            _watch = Stopwatch.StartNew();
            Stats = new Dictionary<string, MetricStats>
            {
                { "temp_edge", new MetricStats() },
                { "temp_junction", new MetricStats() },
                { "temp_mem", new MetricStats() },
                { "clock_sclk_mhz", new MetricStats() },
                { "fan_rpm", new MetricStats() },
                { "fan_pwm_percent", new MetricStats() },
                { "power_watts", new MetricStats() },
                { "gpu_busy_percent", new MetricStats() },
                { "fps", new MetricStats() },
            };
        }

        public int DurationSeconds()
        {
            return Math.Max(0, (int)_watch.Elapsed.TotalSeconds);
        }

        public void RecordSnapshot(GpuSnapshot snap)
        {
            foreach (var kv in Stats)
                kv.Value.Update(snap.GetMetric(kv.Key));
        }

        private static object R(double? val, int digits)
        {
            return val.HasValue ? (object)Math.Round(val.Value, digits) : null;
        }

        public Dictionary<string, object> ToRecord(Dictionary<string, MetricStats> statsSource = null)
        {
            var src = statsSource ?? Stats;
            DateTimeOffset endedAt = DateTimeOffset.Now;
            var edge = src["temp_edge"];
            var junc = src["temp_junction"];
            var mem = src["temp_mem"];
            var clk = src["clock_sclk_mhz"];
            var fan = src["fan_rpm"];
            var fanPwm = src["fan_pwm_percent"];
            var pwr = src["power_watts"];
            var busy = src["gpu_busy_percent"];
            MetricStats fps;
            src.TryGetValue("fps", out fps);

            return new Dictionary<string, object>
            {
                { "app_id", AppId },
                { "game", GameName },
                { "started_at", StartedAt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) },
                { "ended_at", endedAt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) },
                { "duration_sec", DurationSeconds() },
                { "samples", edge.SampleCount },
                {
                    "temp_edge_c", new Dictionary<string, object>
                    {
                        { "min", R(edge.MinVal, 1) },
                        { "avg", R(edge.AvgVal, 1) },
                        { "p95", R(edge.P95Val, 1) },
                        { "p98", R(edge.P98Val, 1) },
                        { "std_dev", R(edge.StdDev, 1) },
                        { "max", R(edge.MaxVal, 1) }
                    }
                },
                {
                    "temp_junction_c", new Dictionary<string, object>
                    {
                        { "min", R(junc.MinVal, 1) },
                        { "avg", R(junc.AvgVal, 1) },
                        { "p95", R(junc.P95Val, 1) },
                        { "p98", R(junc.P98Val, 1) },
                        { "std_dev", R(junc.StdDev, 1) },
                        { "max", R(junc.MaxVal, 1) }
                    }
                },
                {
                    "temp_mem_c", new Dictionary<string, object>
                    {
                        { "avg", R(mem.AvgVal, 1) },
                        { "p95", R(mem.P95Val, 1) },
                        { "p98", R(mem.P98Val, 1) },
                        { "std_dev", R(mem.StdDev, 1) },
                        { "max", R(mem.MaxVal, 1) }
                    }
                },
                {
                    "clock_sclk_mhz", new Dictionary<string, object>
                    {
                        { "avg", R(clk.AvgVal, 0) },
                        { "p95", R(clk.P95Val, 0) },
                        { "p98", R(clk.P98Val, 0) },
                        { "std_dev", R(clk.StdDev, 1) },
                        { "max", R(clk.MaxVal, 0) }
                    }
                },
                {
                    "fan_rpm", new Dictionary<string, object>
                    {
                        { "avg", R(fan.AvgVal, 0) },
                        { "p95", R(fan.P95Val, 0) },
                        { "p98", R(fan.P98Val, 0) },
                        { "std_dev", R(fan.StdDev, 1) },
                        { "max", R(fan.MaxVal, 0) }
                    }
                },
                {
                    "fan_pwm_percent", new Dictionary<string, object>
                    {
                        { "avg", R(fanPwm.AvgVal, 1) },
                        { "p95", R(fanPwm.P95Val, 1) },
                        { "p98", R(fanPwm.P98Val, 1) },
                        { "std_dev", R(fanPwm.StdDev, 1) },
                        { "max", R(fanPwm.MaxVal, 1) }
                    }
                },
                {
                    "power_watts", new Dictionary<string, object>
                    {
                        { "avg", R(pwr.AvgVal, 1) },
                        { "p95", R(pwr.P95Val, 1) },
                        { "p98", R(pwr.P98Val, 1) },
                        { "std_dev", R(pwr.StdDev, 1) },
                        { "max", R(pwr.MaxVal, 1) }
                    }
                },
                {
                    "gpu_busy_percent", new Dictionary<string, object>
                    {
                        { "avg", R(busy.AvgVal, 1) }
                    }
                },
                {
                    "fps", new Dictionary<string, object>
                    {
                        { "min", fps != null ? R(fps.MinVal, 0) : null },
                        { "avg", fps != null ? R(fps.AvgVal, 0) : null },
                        { "p95", fps != null ? R(fps.P95Val, 0) : null },
                        { "p98", fps != null ? R(fps.P98Val, 0) : null },
                        { "std_dev", fps != null ? R(fps.StdDev, 1) : null },
                        { "max", fps != null ? R(fps.MaxVal, 0) : null }
                    }
                }
            };
        }
    }

    public sealed class GameSessionTracker
    {
        public string HistoryPath { get; private set; }
        public int MinDurationSec { get; private set; }
        public double ScanIntervalSec { get; private set; }
        public ActiveSession Active { get; private set; }

        private readonly SteamGameDetector _detector = new SteamGameDetector();
        private readonly Stopwatch _scanWatch = Stopwatch.StartNew();
        private double _lastScanSec = -999.0;

        public GameSessionTracker(string historyPath = null, int minDurationSec = 30, double scanIntervalSec = 2.0)
        {
            if (historyPath != null)
            {
                HistoryPath = historyPath;
            }
            else
            {
                string appDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "HwGpuMonitor");
                HistoryPath = Path.Combine(appDataDir, "historico_jogos.json");
                TryMigrateLegacyHistory();
            }
            MinDurationSec = minDurationSec;
            ScanIntervalSec = scanIntervalSec;
        }

        private void TryMigrateLegacyHistory()
        {
            try
            {
                if (File.Exists(HistoryPath)) return;
                string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "historico_jogos.json");
                if (File.Exists(legacy))
                {
                    string dir = Path.GetDirectoryName(HistoryPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.Copy(legacy, HistoryPath, false);
                }
            }
            catch { }
        }

        public Tuple<string, object> Update(GpuSnapshot snap, Dictionary<string, MetricStats> overrideStats = null)
        {
            double now = _scanWatch.Elapsed.TotalSeconds;
            Tuple<string, object> ev = null;

            if (now - _lastScanSec >= ScanIntervalSec)
            {
                _lastScanSec = now;
                DetectedGame detected = _detector.Detect();
                ev = HandleDetection(detected, overrideStats);
            }

            if (Active != null)
                Active.RecordSnapshot(snap);

            return ev;
        }

        private Tuple<string, object> HandleDetection(DetectedGame detected, Dictionary<string, MetricStats> overrideStats)
        {
            if (detected != null)
            {
                if (Active == null)
                {
                    Active = new ActiveSession(detected.AppId, detected.Name);
                    return Tuple.Create<string, object>("started", detected.Name);
                }

                if (Active.AppId != detected.AppId)
                {
                    var saved = FinishActive(overrideStats);
                    Active = new ActiveSession(detected.AppId, detected.Name);
                    return saved != null
                        ? Tuple.Create<string, object>("saved", saved)
                        : Tuple.Create<string, object>("started", detected.Name);
                }
                return null;
            }

            if (Active != null)
            {
                var saved = FinishActive(overrideStats);
                if (saved != null)
                    return Tuple.Create<string, object>("saved", saved);
            }
            return null;
        }

        public Dictionary<string, object> FinalizeIfActive(Dictionary<string, MetricStats> overrideStats = null)
        {
            return FinishActive(overrideStats);
        }

        private Dictionary<string, object> FinishActive(Dictionary<string, MetricStats> overrideStats = null)
        {
            if (Active == null) return null;
            var session = Active;
            Active = null;
            var src = overrideStats ?? session.Stats;
            if (session.DurationSeconds() < MinDurationSec || src["temp_edge"].SampleCount == 0)
                return null;

            var record = session.ToRecord(overrideStats);
            AppendRecord(record);
            return record;
        }

        private void AppendRecord(Dictionary<string, object> record)
        {
            string dir = Path.GetDirectoryName(HistoryPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var history = LoadHistory();
            history.Insert(0, record);
            string tmp = HistoryPath + ".tmp";
            File.WriteAllText(tmp, JsonHelper.SerializePretty(history), new UTF8Encoding(false));
            if (File.Exists(HistoryPath))
                File.Delete(HistoryPath);
            File.Move(tmp, HistoryPath);
        }

        public List<Dictionary<string, object>> LoadHistory()
        {
            if (!File.Exists(HistoryPath))
                return new List<Dictionary<string, object>>();
            try
            {
                string json = File.ReadAllText(HistoryPath, Encoding.UTF8);
                return JsonHelper.DeserializeList(json);
            }
            catch
            {
                return new List<Dictionary<string, object>>();
            }
        }

        public void ClearHistory()
        {
            if (File.Exists(HistoryPath))
                File.WriteAllText(HistoryPath, "[]\n", new UTF8Encoding(false));
        }
    }
}
