using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace HwGpuMonitor
{
    public sealed class AmdGpuMonitor : IDisposable
    {
        public static readonly string[] MetricKeys = new[]
        {
            "temp_edge",
            "temp_junction",
            "temp_mem",
            "clock_sclk_mhz",
            "clock_mclk_mhz",
            "fan_rpm",
            "fan_pwm_percent",
            "power_watts",
            "gpu_busy_percent",
            "vram_used_mb",
            "fps"
        };

        // Índices oficiais ADL_PMLOG_SENSORS (adl_defines.h) validados na RX 7600
        private const int ADL_PMLOG_CLK_GFXCLK = 1;
        private const int ADL_PMLOG_CLK_MEMCLK = 2;
        private const int ADL_PMLOG_TEMPERATURE_EDGE = 8;
        private const int ADL_PMLOG_TEMPERATURE_MEM = 9;
        private const int ADL_PMLOG_FAN_RPM = 14;
        private const int ADL_PMLOG_FAN_PERCENTAGE = 15;
        private const int ADL_PMLOG_INFO_ACTIVITY_GFX = 19;
        private const int ADL_PMLOG_ASIC_POWER = 23;
        private const int ADL_PMLOG_TEMPERATURE_HOTSPOT = 27;
        private const int ADL_PMLOG_BOARD_POWER = 73;

        private delegate IntPtr AdlMallocCallback(int size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int Size;
            public int AdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string UDID;
            public int BusNumber;
            public int DeviceNumber;
            public int FunctionNumber;
            public int VendorID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DisplayName;
            public int Present;
            public int Exist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string PNPString;
            public int OSDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLSingleSensorData
        {
            public int Supported;
            public int Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ADLSingleSensorData[] Sensors;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct ADLMemoryInfo
        {
            public long MemorySize;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string MemoryType;
            public long MemoryBandwidth;
        }

        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Create(AdlMallocCallback callback, int enumConnectedAdapters, out IntPtr context);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int inputSize);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_DedicatedVRAMUsage_Get(IntPtr context, int adapterIndex, out int vramUsageMB);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_MemoryInfo_Get(IntPtr context, int adapterIndex, out ADLMemoryInfo memInfo);

        private readonly AdlMallocCallback _mallocCallback;
        private IntPtr _adlContext = IntPtr.Zero;
        private int _adapterIndex = -1;
        private PdhVramReader _vramReader;
        private EtwFpsReader _fpsReader;

        public string GpuName { get; private set; }
        public string MemoryType { get; private set; }
        public string BackendInfo { get; private set; }
        public double? VramTotalMb { get; private set; }
        public double? FanMaxRpm { get; private set; }
        public Dictionary<string, MetricStats> Stats { get; private set; }

        public bool IsAvailable { get { return _adlContext != IntPtr.Zero && _adapterIndex >= 0; } }
        public bool FpsAccessDenied { get { return _fpsReader != null && _fpsReader.AccessDenied; } }

        public AmdGpuMonitor()
        {
            GpuName = "GPU AMD não detectada";
            MemoryType = "";
            BackendInfo = "sem sensor";
            Stats = new Dictionary<string, MetricStats>();
            foreach (string key in MetricKeys)
                Stats[key] = new MetricStats();

            _mallocCallback = new AdlMallocCallback(AdlMalloc);
            Discover();
        }

        private static IntPtr AdlMalloc(int size)
        {
            return Marshal.AllocHGlobal(size);
        }

        private void Discover()
        {
            try
            {
                if (ADL2_Main_Control_Create(_mallocCallback, 1, out _adlContext) != 0)
                {
                    _adlContext = IntPtr.Zero;
                    return;
                }

                int numAdapters;
                if (ADL2_Adapter_NumberOfAdapters_Get(_adlContext, out numAdapters) != 0 || numAdapters <= 0)
                    return;

                int structSize = Marshal.SizeOf(typeof(AdapterInfo));
                int bufSize = structSize * numAdapters;
                IntPtr buf = Marshal.AllocHGlobal(bufSize);
                try
                {
                    if (ADL2_Adapter_AdapterInfo_Get(_adlContext, buf, bufSize) != 0)
                        return;

                    for (int i = 0; i < numAdapters; i++)
                    {
                        var info = (AdapterInfo)Marshal.PtrToStructure(IntPtr.Add(buf, i * structSize), typeof(AdapterInfo));
                        bool isAmd = info.VendorID == 1002 || info.VendorID == 0x1002;
                        if (isAmd && info.Exist != 0)
                        {
                            _adapterIndex = info.AdapterIndex;
                            GpuName = string.IsNullOrWhiteSpace(info.AdapterName) ? "AMD Radeon GPU" : info.AdapterName.Trim();
                            BackendInfo = "ADL2 · PCI Bus " + info.BusNumber;
                            break;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }

                if (_adapterIndex >= 0)
                {
                    ADLMemoryInfo mem;
                    if (ADL2_Adapter_MemoryInfo_Get(_adlContext, _adapterIndex, out mem) == 0 && mem.MemorySize > 0)
                    {
                        VramTotalMb = mem.MemorySize / (1024.0 * 1024.0);
                        MemoryType = (mem.MemoryType ?? "").Trim();
                    }

                    long? luid = DxgiHelper.FindAmdAdapterLuid();
                    _vramReader = new PdhVramReader(luid);
                    _fpsReader = new EtwFpsReader();
                }
            }
            catch
            {
                _adapterIndex = -1;
            }
        }

        private static double? ReadSensor(ADLPMLogDataOutput pmlog, int index)
        {
            if (pmlog.Sensors == null || index < 0 || index >= pmlog.Sensors.Length)
                return null;
            return pmlog.Sensors[index].Supported != 0 ? (double?)pmlog.Sensors[index].Value : null;
        }

        public GpuSnapshot Poll()
        {
            var snap = new GpuSnapshot
            {
                VramTotalMb = VramTotalMb,
                FanMaxRpm = FanMaxRpm
            };

            if (IsAvailable)
            {
                try
                {
                    var pmlog = new ADLPMLogDataOutput
                    {
                        Sensors = new ADLSingleSensorData[256],
                        Size = Marshal.SizeOf(typeof(ADLPMLogDataOutput))
                    };

                    if (ADL2_New_QueryPMLogData_Get(_adlContext, _adapterIndex, ref pmlog) == 0)
                    {
                        snap.TempEdge = ReadSensor(pmlog, ADL_PMLOG_TEMPERATURE_EDGE);
                        snap.TempJunction = ReadSensor(pmlog, ADL_PMLOG_TEMPERATURE_HOTSPOT);
                        snap.TempMem = ReadSensor(pmlog, ADL_PMLOG_TEMPERATURE_MEM);
                        snap.ClockSclkMhz = ReadSensor(pmlog, ADL_PMLOG_CLK_GFXCLK);
                        snap.ClockMclkMhz = ReadSensor(pmlog, ADL_PMLOG_CLK_MEMCLK);
                        snap.FanRpm = ReadSensor(pmlog, ADL_PMLOG_FAN_RPM);
                        snap.FanPwmPercent = ReadSensor(pmlog, ADL_PMLOG_FAN_PERCENTAGE);
                        snap.GpuBusyPercent = ReadSensor(pmlog, ADL_PMLOG_INFO_ACTIVITY_GFX);
                        snap.PowerWatts = ReadSensor(pmlog, ADL_PMLOG_BOARD_POWER)
                            ?? ReadSensor(pmlog, ADL_PMLOG_ASIC_POWER);
                    }

                    int adlVramMb;
                    if (ADL2_Adapter_DedicatedVRAMUsage_Get(_adlContext, _adapterIndex, out adlVramMb) == 0 && adlVramMb >= 0)
                    {
                        snap.VramUsedMb = adlVramMb;
                    }
                    else if (_vramReader != null)
                    {
                        snap.VramUsedMb = _vramReader.ReadVramUsedMb();
                    }

                    if (_fpsReader != null)
                    {
                        snap.Fps = _fpsReader.ReadFps();
                    }
                }
                catch
                {
                }
            }

            foreach (string key in MetricKeys)
                Stats[key].Update(snap.GetMetric(key));

            return snap;
        }

        public FanStatus EvaluateFanStatus(GpuSnapshot snap)
        {
            if (!snap.FanRpm.HasValue)
            {
                return new FanStatus
                {
                    State = "unknown",
                    Label = "FAN INDISPONÍVEL",
                    Detail = "Sensor de rotação não encontrado"
                };
            }

            int rpm = (int)Math.Round(snap.FanRpm.Value);
            string pwmTxt = snap.FanPwmPercent.HasValue
                ? string.Format(CultureInfo.InvariantCulture, " ({0:0}%)", snap.FanPwmPercent.Value)
                : "";

            if (rpm > 0)
            {
                return new FanStatus
                {
                    State = "ok",
                    Label = "FAN OK · GIRANDO",
                    Detail = rpm + " RPM" + pwmTxt
                };
            }

            double edge = snap.TempEdge ?? 0.0;
            double junction = snap.TempJunction ?? 0.0;
            if (edge >= 60.0 || junction >= 65.0)
            {
                return new FanStatus
                {
                    State = "alert",
                    Label = "ALERTA · FAN PARADA!",
                    Detail = string.Format(CultureInfo.InvariantCulture, "0 RPM com GPU a {0:0} °C", edge)
                };
            }

            return new FanStatus
            {
                State = "zero_rpm",
                Label = "ZERO RPM · MODO SILENCIOSO",
                Detail = string.Format(CultureInfo.InvariantCulture, "0 RPM · GPU fria ({0:0} °C)", edge)
            };
        }

        public void ResetMinMax()
        {
            foreach (var stat in Stats.Values)
                stat.Reset();
        }

        private static object RoundOrNull(double? val, int digits)
        {
            return val.HasValue ? (object)Math.Round(val.Value, digits) : null;
        }

        public Dictionary<string, object> ToDict(GpuSnapshot snap = null)
        {
            if (snap == null) snap = Poll();
            var fanStatus = EvaluateFanStatus(snap);

            var specs = new[]
            {
                Tuple.Create("temp_edge", "temp_edge_c", 1),
                Tuple.Create("temp_junction", "temp_junction_c", 1),
                Tuple.Create("temp_mem", "temp_mem_c", 1),
                Tuple.Create("clock_sclk_mhz", "clock_sclk_mhz", 0),
                Tuple.Create("clock_mclk_mhz", "clock_mclk_mhz", 0),
                Tuple.Create("fan_rpm", "fan_rpm", 0),
                Tuple.Create("fan_pwm_percent", "fan_pwm_percent", 1),
                Tuple.Create("gpu_busy_percent", "gpu_busy_percent", 1),
                Tuple.Create("vram_used_mb", "vram_used_mb", 1),
                Tuple.Create("power_watts", "power_watts", 1),
                Tuple.Create("fps", "fps", 0),
            };

            var metrics = new Dictionary<string, object>();
            foreach (var spec in specs)
            {
                MetricStats st = Stats[spec.Item1];
                int d = spec.Item3;
                metrics[spec.Item2] = new Dictionary<string, object>
                {
                    { "current", RoundOrNull(st.Current, d) },
                    { "min", RoundOrNull(st.MinVal, d) },
                    { "avg", RoundOrNull(st.AvgVal, d) },
                    { "p95", RoundOrNull(st.P95Val, d) },
                    { "p98", RoundOrNull(st.P98Val, d) },
                    { "std_dev", RoundOrNull(st.StdDev, d == 0 ? 1 : d) },
                    { "max", RoundOrNull(st.MaxVal, d) },
                    { "samples", st.SampleCount }
                };
            }

            return new Dictionary<string, object>
            {
                { "timestamp", DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) },
                {
                    "gpu", new Dictionary<string, object>
                    {
                        { "name", GpuName },
                        { "driver", "AMD Adrenalin (ADL2)" },
                        { "backend", BackendInfo },
                        { "vram_total_mb", RoundOrNull(VramTotalMb, 1) },
                        { "fan_max_rpm", RoundOrNull(FanMaxRpm, 0) }
                    }
                },
                {
                    "fan_status", new Dictionary<string, object>
                    {
                        { "state", fanStatus.State },
                        { "label", fanStatus.Label },
                        { "detail", fanStatus.Detail }
                    }
                },
                { "metrics", metrics }
            };
        }

        public void Dispose()
        {
            if (_fpsReader != null)
            {
                _fpsReader.Dispose();
                _fpsReader = null;
            }
            if (_vramReader != null)
            {
                _vramReader.Dispose();
                _vramReader = null;
            }
            if (_adlContext != IntPtr.Zero)
            {
                try { ADL2_Main_Control_Destroy(_adlContext); } catch { }
                _adlContext = IntPtr.Zero;
            }
            GC.KeepAlive(_mallocCallback);
        }
    }
}
