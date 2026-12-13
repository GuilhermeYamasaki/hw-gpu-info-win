using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace HwGpuMonitor
{
    public sealed class MetricStats
    {
        private const int MaxPercentileSamples = 7200; // ~2h a 1 leitura/s

        public double? Current { get; private set; }
        public double? MinVal { get; private set; }
        public double? MaxVal { get; private set; }

        private double _mean;
        private double _m2;
        private int _count;
        private readonly Queue<double> _window = new Queue<double>();
        private readonly List<double> _sorted = new List<double>();

        public int SampleCount { get { return _count; } }

        public double? AvgVal
        {
            get { return _count == 0 ? (double?)null : _mean; }
        }

        public double? StdDev
        {
            get { return _count == 0 ? (double?)null : Math.Sqrt(Math.Max(0.0, _m2 / _count)); }
        }

        public double? Percentile(double p)
        {
            int n = _sorted.Count;
            if (n == 0) return null;
            int idx = Math.Min(n - 1, Math.Max(0, (int)Math.Ceiling(p * n) - 1));
            return _sorted[idx];
        }

        public double? P95Val { get { return Percentile(0.95); } }
        public double? P98Val { get { return Percentile(0.98); } }

        public void Update(double? value)
        {
            Current = value;
            if (!value.HasValue) return;

            double v = value.Value;
            _count++;
            double delta = v - _mean;
            _mean += delta / _count;
            double delta2 = v - _mean;
            _m2 += delta * delta2;

            if (!MinVal.HasValue || v < MinVal.Value) MinVal = v;
            if (!MaxVal.HasValue || v > MaxVal.Value) MaxVal = v;

            if (_window.Count == MaxPercentileSamples)
            {
                double oldest = _window.Dequeue();
                int pos = _sorted.BinarySearch(oldest);
                if (pos >= 0) _sorted.RemoveAt(pos);
            }

            _window.Enqueue(v);
            int insertIdx = _sorted.BinarySearch(v);
            if (insertIdx < 0) insertIdx = ~insertIdx;
            _sorted.Insert(insertIdx, v);
        }

        public void Reset()
        {
            MinVal = Current;
            MaxVal = Current;
            _window.Clear();
            _sorted.Clear();
            if (Current.HasValue)
            {
                _mean = Current.Value;
                _m2 = 0.0;
                _count = 1;
                _window.Enqueue(Current.Value);
                _sorted.Add(Current.Value);
            }
            else
            {
                _mean = 0.0;
                _m2 = 0.0;
                _count = 0;
            }
        }
    }

    public sealed class FanStatus
    {
        public string State { get; set; } // "ok", "zero_rpm", "alert", "unknown"
        public string Label { get; set; }
        public string Detail { get; set; }
    }

    public sealed class GpuSnapshot
    {
        public double? TempEdge { get; set; }
        public double? TempJunction { get; set; }
        public double? TempMem { get; set; }
        public double? ClockSclkMhz { get; set; }
        public double? ClockMclkMhz { get; set; }
        public double? FanRpm { get; set; }
        public double? FanMaxRpm { get; set; }
        public double? FanPwmPercent { get; set; }
        public double? PowerWatts { get; set; }
        public double? GpuBusyPercent { get; set; }
        public double? VramUsedMb { get; set; }
        public double? VramTotalMb { get; set; }

        public double? GetMetric(string key)
        {
            switch (key)
            {
                case "temp_edge": return TempEdge;
                case "temp_junction": return TempJunction;
                case "temp_mem": return TempMem;
                case "clock_sclk_mhz": return ClockSclkMhz;
                case "clock_mclk_mhz": return ClockMclkMhz;
                case "fan_rpm": return FanRpm;
                case "fan_pwm_percent": return FanPwmPercent;
                case "power_watts": return PowerWatts;
                case "gpu_busy_percent": return GpuBusyPercent;
                case "vram_used_mb": return VramUsedMb;
                default: return null;
            }
        }
    }

    internal sealed class PdhVramReader : IDisposable
    {
        private const uint PDH_FMT_LARGE = 0x00000400;

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE
        {
            public uint CStatus;
            public long LongValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            public IntPtr szName;
            public PDH_FMT_COUNTERVALUE FmtValue;
        }

        [DllImport("pdh.dll")]
        private static extern uint PdhOpenQuery(IntPtr dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr itemBuffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);

        private IntPtr _query = IntPtr.Zero;
        private IntPtr _counter = IntPtr.Zero;
        private readonly string _luidHexFilter;

        public PdhVramReader(long? adapterLuid)
        {
            if (adapterLuid.HasValue && adapterLuid.Value != 0)
            {
                uint low = (uint)(adapterLuid.Value & 0xFFFFFFFFL);
                uint high = (uint)((adapterLuid.Value >> 32) & 0xFFFFFFFFL);
                _luidHexFilter = string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", high, low);
            }

            try
            {
                if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _query) == 0)
                {
                    if (PdhAddEnglishCounterW(_query, "\\GPU Adapter Memory(*)\\Dedicated Usage", IntPtr.Zero, out _counter) != 0)
                    {
                        PdhCloseQuery(_query);
                        _query = IntPtr.Zero;
                        _counter = IntPtr.Zero;
                    }
                }
            }
            catch
            {
                _query = IntPtr.Zero;
                _counter = IntPtr.Zero;
            }
        }

        public double? ReadVramUsedMb()
        {
            if (_query == IntPtr.Zero || _counter == IntPtr.Zero)
                return null;

            try
            {
                if (PdhCollectQueryData(_query) != 0)
                    return null;

                uint bufSize = 0;
                uint itemCount = 0;
                PdhGetFormattedCounterArrayW(_counter, PDH_FMT_LARGE, ref bufSize, ref itemCount, IntPtr.Zero);
                if (bufSize == 0 || itemCount == 0)
                    return null;

                IntPtr buf = Marshal.AllocHGlobal((int)bufSize);
                try
                {
                    if (PdhGetFormattedCounterArrayW(_counter, PDH_FMT_LARGE, ref bufSize, ref itemCount, buf) != 0)
                        return null;

                    int itemSize = Marshal.SizeOf(typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
                    long matchedValue = -1;
                    long maxValue = -1;

                    for (int i = 0; i < itemCount; i++)
                    {
                        var item = (PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(
                            IntPtr.Add(buf, i * itemSize), typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
                        if (item.FmtValue.CStatus != 0) continue;

                        long val = item.FmtValue.LongValue;
                        if (val > maxValue) maxValue = val;

                        if (_luidHexFilter != null && item.szName != IntPtr.Zero)
                        {
                            string instName = Marshal.PtrToStringUni(item.szName);
                            if (instName != null && instName.IndexOf(_luidHexFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                                matchedValue = val;
                        }
                    }

                    long chosen = matchedValue >= 0 ? matchedValue : maxValue;
                    if (chosen < 0) return null;
                    return chosen / (1024.0 * 1024.0);
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (_query != IntPtr.Zero)
            {
                try { PdhCloseQuery(_query); } catch { }
                _query = IntPtr.Zero;
                _counter = IntPtr.Zero;
            }
        }
    }

    internal static class DxgiHelper
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1
        {
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            int GetParent(ref Guid riid, out IntPtr parent);
            int EnumAdapters(uint adapter, out IntPtr ppAdapter);
            int MakeWindowAssociation(IntPtr windowHandle, uint flags);
            int GetWindowAssociation(out IntPtr pWindowHandle);
            int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
            int CreateSoftwareAdapter(IntPtr module, out IntPtr ppAdapter);
            [PreserveSig] int EnumAdapters1(uint adapter, out IntPtr ppAdapter);
            [PreserveSig] bool IsCurrent();
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1
        {
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            int GetParent(ref Guid riid, out IntPtr parent);
            int EnumOutputs(uint output, out IntPtr ppOutput);
            int GetDesc(IntPtr pDesc);
            int CheckInterfaceSupport(ref Guid interfaceName, out long pUMDVersion);
            [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 ppFactory);

        public static long? FindAmdAdapterLuid()
        {
            try
            {
                Guid factoryGuid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                IDXGIFactory1 factory;
                if (CreateDXGIFactory1(ref factoryGuid, out factory) != 0 || factory == null)
                    return null;

                try
                {
                    for (uint i = 0; ; i++)
                    {
                        IntPtr pAdapter;
                        if (factory.EnumAdapters1(i, out pAdapter) != 0)
                            break;
                        try
                        {
                            var adapter1 = Marshal.GetObjectForIUnknown(pAdapter) as IDXGIAdapter1;
                            if (adapter1 != null)
                            {
                                try
                                {
                                    DXGI_ADAPTER_DESC1 desc;
                                    if (adapter1.GetDesc1(out desc) == 0 && desc.VendorId == 0x1002)
                                        return desc.AdapterLuid;
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(adapter1);
                                }
                            }
                        }
                        finally
                        {
                            Marshal.Release(pAdapter);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(factory);
                }
            }
            catch
            {
            }
            return null;
        }
    }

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
            "vram_used_mb"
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

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLOD8CurrentSetting
        {
            public int Count;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
            public int[] Od8SettingTable;
        }

        // Índices oficiais Overdrive8 (adl_defines.h) — somente leitura
        private const int OD8_FAN_CURVE_TEMPERATURE_1 = 19;
        private const int OD8_FAN_CURVE_SPEED_1 = 20;

        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Create(AdlMallocCallback callback, int enumConnectedAdapters, out IntPtr context);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int inputSize);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_DedicatedVRAMUsage_Get(IntPtr context, int adapterIndex, out int vramUsageMB);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_MemoryInfo_Get(IntPtr context, int adapterIndex, out ADLMemoryInfo memInfo);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Overdrive8_Current_Setting_Get(IntPtr context, int adapterIndex, ref ADLOD8CurrentSetting setting);

        private readonly AdlMallocCallback _mallocCallback;
        private IntPtr _adlContext = IntPtr.Zero;
        private int _adapterIndex = -1;
        private PdhVramReader _vramReader;

        public string GpuName { get; private set; }
        public string MemoryType { get; private set; }
        public string BackendInfo { get; private set; }
        public double? VramTotalMb { get; private set; }
        public double? FanMaxRpm { get; private set; }
        public Dictionary<string, MetricStats> Stats { get; private set; }

        public bool IsAvailable { get { return _adlContext != IntPtr.Zero && _adapterIndex >= 0; } }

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

        public FanCurve ReadCurrentFanCurve()
        {
            if (!IsAvailable) return null;
            try
            {
                var cur = new ADLOD8CurrentSetting
                {
                    Count = 32,
                    Od8SettingTable = new int[64]
                };
                if (ADL2_Overdrive8_Current_Setting_Get(_adlContext, _adapterIndex, ref cur) != 0)
                    return null;
                if (cur.Count < OD8_FAN_CURVE_SPEED_1 + 9 || cur.Od8SettingTable == null)
                    return null;

                var pts = new FanCurvePoint[5];
                for (int i = 0; i < 5; i++)
                {
                    int t = cur.Od8SettingTable[OD8_FAN_CURVE_TEMPERATURE_1 + i * 2];
                    int s = cur.Od8SettingTable[OD8_FAN_CURVE_SPEED_1 + i * 2];
                    if (t <= 0 || t > 115 || s < 0 || s > 100)
                        return null;
                    pts[i] = new FanCurvePoint(t, s);
                }
                return new FanCurve(pts, true);
            }
            catch
            {
                return null;
            }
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
