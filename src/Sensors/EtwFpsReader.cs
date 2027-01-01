using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace HwGpuMonitor
{
    internal sealed class EtwFpsReader : IDisposable
    {
        private const string SessionName = "HwGpuMonitor_FpsEtw";
        private const uint ERROR_SUCCESS = 0;
        private const uint ERROR_ACCESS_DENIED = 5;
        private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
        private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
        private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint EVENT_TRACE_CONTROL_STOP = 1;
        private const ulong INVALID_PROCESSTRACE_HANDLE = unchecked((ulong)-1);

        private const ushort DXGI_PRESENT_START = 42;
        private const ushort DXGI_PRESENT_MPO_START = 55;
        private const ushort D3D9_PRESENT_START = 1;
        private const ushort DXGKRNL_BLIT_INFO = 166;
        private const ushort DXGKRNL_PRESENT_HISTORY_START = 171;
        private const ushort DXGKRNL_PRESENT_INFO = 184;
        private const ushort DXGKRNL_PRESENT_HISTORY_DETAILED_START = 215;

        // First 4 bytes (Data1) of each provider GUID for fast zero-allocation matching
        private const int DXGI_GUID_DATA1 = unchecked((int)0xCA11C036);
        private const int D3D9_GUID_DATA1 = unchecked((int)0x783ACA0A);
        private const int DXGKRNL_GUID_DATA1 = unchecked((int)0x802EC45A);

        private static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        private static readonly Guid D3d9Provider = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        private static readonly Guid DxgKrnlProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

        private static readonly HashSet<string> IgnoredProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Windows shell, terminais e utilitários
            "explorer", "dwm", "ShellExperienceHost", "StartMenuExperienceHost",
            "SearchHost", "SearchApp", "ApplicationFrameHost", "TextInputHost",
            "LockApp", "Taskmgr", "SystemSettings", "WindowsTerminal", "OpenConsole",
            "conhost", "cmd", "powershell", "pwsh", "SnippingTool", "ScreenClippingHost",
            "Notepad", "CalculatorApp", "Photos", "RadeonSoftware",
            // Navegadores
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc",
            // Chat, mídia, editores e launchers (fora da partida)
            "Discord", "DiscordPTB", "DiscordCanary", "Spotify", "WhatsApp", "Telegram",
            "Slack", "Teams", "ms-teams", "Code", "devenv", "Cursor", "Antigravity",
            "idea64", "rider64", "pycharm64", "sublime_text", "notepad++",
            "obs64", "obs32", "vlc", "mpv",
            "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper",
            "RiotClientUx", "RiotClientUxRender", "LeagueClientUx", "LeagueClientUxRender",
            "Battle.net", "XboxApp", "EADesktop", "upc"
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER
        {
            public uint BufferSize;
            public uint ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize;
            public uint MinimumBuffers;
            public uint MaximumBuffers;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint FlushTimer;
            public uint EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers;
            public uint FreeBuffers;
            public uint EventsLost;
            public uint BuffersWritten;
            public uint LogBuffersLost;
            public uint RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset;
            public uint LoggerNameOffset;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string LoggerName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_DESCRIPTOR
        {
            public ushort Id;
            public byte Version;
            public byte Channel;
            public byte Level;
            public byte Opcode;
            public ushort Task;
            public ulong Keyword;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_HEADER
        {
            public ushort Size;
            public ushort HeaderType;
            public ushort Flags;
            public ushort EventProperty;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp;
            public Guid ProviderId;
            public EVENT_DESCRIPTOR EventDescriptor;
            public ulong KernelUserTime;
            public Guid ActivityId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TIME_ZONE_INFORMATION
        {
            public int Bias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string StandardName;
            public SYSTEMTIME StandardDate;
            public int StandardBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DaylightName;
            public SYSTEMTIME DaylightDate;
            public int DaylightBias;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE_HEADER
        {
            public ushort Size;
            public ushort FieldTypeFlags;
            public uint Version;
            public uint ThreadId;
            public uint ProcessId;
            public long TimeStamp;
            public Guid Guid;
            public uint KernelTime;
            public uint UserTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE
        {
            public EVENT_TRACE_HEADER Header;
            public uint InstanceId;
            public uint ParentInstanceId;
            public Guid ParentGuid;
            public IntPtr MofData;
            public uint MofLength;
            public uint ClientContext;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize;
            public uint Version;
            public uint ProviderVersion;
            public uint NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution;
            public uint MaximumFileSize;
            public uint LogFileMode;
            public uint BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName;
            public IntPtr LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime;
            public long PerfFreq;
            public long StartTime;
            public uint ReservedFlags;
            public uint BuffersLost;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void EventRecordCallbackDelegate(IntPtr eventRecord);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct EVENT_TRACE_LOGFILEW
        {
            public string LogFileName;
            public string LoggerName;
            public long CurrentTime;
            public uint BuffersRead;
            public uint ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public uint BufferSize;
            public uint Filled;
            public uint EventsLost;
            public EventRecordCallbackDelegate EventRecordCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, ref EVENT_TRACE_PROPERTIES properties);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ControlTraceW(ulong sessionHandle, string sessionName, ref EVENT_TRACE_PROPERTIES properties, uint controlCode);

        [DllImport("advapi32.dll")]
        private static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte traceLevel, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

        [DllImport("advapi32.dll")]
        private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        private static extern uint CloseTrace(ulong traceHandle);

        [DllImport("kernel32.dll")]
        private static extern bool QueryPerformanceFrequency(out long lpFrequency);

        [DllImport("kernel32.dll")]
        private static extern bool QueryPerformanceCounter(out long lpPerformanceCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private readonly object _lock = new object();
        private readonly uint _selfPid;
        private readonly long _qpcFreq;
        private readonly Queue<long> _dxgiFrames = new Queue<long>(256);
        private readonly Queue<long> _d3d9Frames = new Queue<long>(256);
        private readonly Queue<long> _dxgkPresentFrames = new Queue<long>(256);
        private readonly Queue<long> _dxgkBlitFrames = new Queue<long>(256);
        private readonly Queue<long> _dxgkHistoryFrames = new Queue<long>(256);

        private ulong _sessionHandle;
        private ulong _traceHandle = INVALID_PROCESSTRACE_HANDLE;
        private Thread _traceThread;
        private EventRecordCallbackDelegate _callback;
        private volatile int _targetPid;
        private volatile bool _disposed;
        private uint _lastCheckedPid;
        private bool _lastCheckedIgnored;

        public bool IsAvailable { get; private set; }
        public bool AccessDenied { get; private set; }

        public EtwFpsReader()
        {
            _selfPid = (uint)Process.GetCurrentProcess().Id;
            long freq;
            QueryPerformanceFrequency(out freq);
            _qpcFreq = freq > 0 ? freq : 10000000L;

            StartSession();
        }

        private static EVENT_TRACE_PROPERTIES CreateProperties()
        {
            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            props.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
            props.Wnode.ClientContext = 1; // QPC timestamps
            props.BufferSize = 16; // 16 KB buffers for lower delivery latency
            props.LogFileMode = EVENT_TRACE_REAL_TIME_MODE;
            props.FlushTimer = 1;
            props.LoggerNameOffset = (uint)Marshal.OffsetOf(typeof(EVENT_TRACE_PROPERTIES), "LoggerName");
            return props;
        }

        private void StartSession()
        {
            try
            {
                var stopProps = CreateProperties();
                ControlTraceW(0, SessionName, ref stopProps, EVENT_TRACE_CONTROL_STOP);

                var props = CreateProperties();
                uint status = StartTraceW(out _sessionHandle, SessionName, ref props);
                if (status != ERROR_SUCCESS)
                {
                    AccessDenied = (status == ERROR_ACCESS_DENIED);
                    _sessionHandle = 0;
                    return;
                }

                Guid dxgi = DxgiProvider;
                EnableTraceEx2(_sessionHandle, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);

                Guid d3d9 = D3d9Provider;
                EnableTraceEx2(_sessionHandle, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);

                Guid dxgk = DxgKrnlProvider;
                // 0x41 = Performance/Present (0x40) | Base (0x01) para capturar OpenGL/Vulkan em janela (Blit/PresentHistory)
                EnableTraceEx2(_sessionHandle, ref dxgk, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0x41, 0, 0, IntPtr.Zero);

                _callback = new EventRecordCallbackDelegate(OnEventRecord);
                var logfile = new EVENT_TRACE_LOGFILEW
                {
                    LoggerName = SessionName,
                    ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                    EventRecordCallback = _callback
                };

                _traceHandle = OpenTraceW(ref logfile);
                if (_traceHandle == INVALID_PROCESSTRACE_HANDLE || _traceHandle == 0)
                {
                    StopSession();
                    return;
                }

                IsAvailable = true;
                _traceThread = new Thread(() =>
                {
                    try
                    {
                        ProcessTrace(new[] { _traceHandle }, 1, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch { }
                })
                {
                    IsBackground = true,
                    Name = "EtwFpsTrace"
                };
                _traceThread.Start();
            }
            catch
            {
                StopSession();
            }
        }

        private void OnEventRecord(IntPtr eventRecordPtr)
        {
            if (_disposed || eventRecordPtr == IntPtr.Zero) return;

            // Leitura direta dos offsets de EVENT_HEADER (zero alocação no GC)
            // offset 12: ProcessId (uint), offset 16: TimeStamp (long), offset 24: ProviderId.Data1 (int), offset 40: EventDescriptor.Id (ushort)
            int target = _targetPid;
            if (target <= 0) return;

            int pid = Marshal.ReadInt32(eventRecordPtr, 12);
            if (pid != target) return;

            int provData1 = Marshal.ReadInt32(eventRecordPtr, 24);
            ushort eventId = unchecked((ushort)Marshal.ReadInt16(eventRecordPtr, 40));

            Queue<long> q = null;
            if (provData1 == DXGI_GUID_DATA1)
            {
                if (eventId == DXGI_PRESENT_START || eventId == DXGI_PRESENT_MPO_START)
                    q = _dxgiFrames;
            }
            else if (provData1 == D3D9_GUID_DATA1)
            {
                if (eventId == D3D9_PRESENT_START)
                    q = _d3d9Frames;
            }
            else if (provData1 == DXGKRNL_GUID_DATA1)
            {
                if (eventId == DXGKRNL_PRESENT_INFO)
                    q = _dxgkPresentFrames;
                else if (eventId == DXGKRNL_BLIT_INFO)
                    q = _dxgkBlitFrames;
                else if (eventId == DXGKRNL_PRESENT_HISTORY_START || eventId == DXGKRNL_PRESENT_HISTORY_DETAILED_START)
                    q = _dxgkHistoryFrames;
            }

            if (q == null) return;

            long ts = Marshal.ReadInt64(eventRecordPtr, 16);
            long cutoff = ts - _qpcFreq * 3;
            lock (_lock)
            {
                q.Enqueue(ts);
                while (q.Count > 0 && q.Peek() < cutoff)
                    q.Dequeue();
            }
        }

        private bool IsIgnoredPid(uint pid)
        {
            if (pid == 0) return true;
            if (pid == _lastCheckedPid) return _lastCheckedIgnored;

            bool ignored = false;
            try
            {
                using (Process proc = Process.GetProcessById((int)pid))
                {
                    ignored = IgnoredProcessNames.Contains(proc.ProcessName);
                }
            }
            catch
            {
                // Se o processo for protegido (ex.: jogo com anti-cheat), não ignorar
                ignored = false;
            }

            _lastCheckedPid = pid;
            _lastCheckedIgnored = ignored;
            return ignored;
        }

        private uint GetForegroundPid(out bool isSelf)
        {
            isSelf = false;
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == _selfPid)
            {
                isSelf = true;
                return 0;
            }
            if (IsIgnoredPid(pid))
                return 0;
            return pid;
        }

        private double? ComputeFpsFromQueue(Queue<long> q, long nowQpc)
        {
            // Keep 2.5s of history so a 1s ETW FlushTimer boundary never empties the queue prematurely
            long staleCutoff = nowQpc - (long)(_qpcFreq * 2.5);
            while (q.Count > 0 && q.Peek() < staleCutoff)
                q.Dequeue();

            if (q.Count < 2) return null;

            long last = 0;
            foreach (long ts in q) last = ts;

            if (nowQpc - last > (long)(_qpcFreq * 2.2))
                return null;

            // Compute FPS over the trailing 1.0s anchored at the newest delivered frame
            long winStart = last - _qpcFreq;
            long first = 0;
            int count = 0;
            foreach (long ts in q)
            {
                if (ts < winStart) continue;
                if (count == 0) first = ts;
                count++;
            }

            if (count < 2) return null;

            double dtSec = (last - first) / (double)_qpcFreq;
            if (dtSec < 0.15)
                return null;

            double fps = (count - 1) / dtSec;
            if (fps < 1.0 || fps > 2000.0)
                return null;
            return fps;
        }

        public double? ReadFps()
        {
            if (!IsAvailable) return null;

            bool isSelf;
            uint fgPid = GetForegroundPid(out isSelf);
            if (!isSelf)
            {
                int prevPid = _targetPid;
                if ((int)fgPid != prevPid)
                {
                    _targetPid = (int)fgPid;
                    lock (_lock)
                    {
                        _dxgiFrames.Clear();
                        _d3d9Frames.Clear();
                        _dxgkPresentFrames.Clear();
                        _dxgkBlitFrames.Clear();
                        _dxgkHistoryFrames.Clear();
                    }
                    return null;
                }
            }

            if (_targetPid <= 0) return null;

            long nowQpc;
            QueryPerformanceCounter(out nowQpc);

            lock (_lock)
            {
                double? fps = ComputeFpsFromQueue(_dxgiFrames, nowQpc);
                if (fps.HasValue) return fps;

                fps = ComputeFpsFromQueue(_d3d9Frames, nowQpc);
                if (fps.HasValue) return fps;

                fps = ComputeFpsFromQueue(_dxgkPresentFrames, nowQpc);
                if (fps.HasValue) return fps;

                fps = ComputeFpsFromQueue(_dxgkBlitFrames, nowQpc);
                if (fps.HasValue) return fps;

                return ComputeFpsFromQueue(_dxgkHistoryFrames, nowQpc);
            }
        }

        private void StopSession()
        {
            IsAvailable = false;

            if (_traceHandle != INVALID_PROCESSTRACE_HANDLE && _traceHandle != 0)
            {
                try { CloseTrace(_traceHandle); } catch { }
                _traceHandle = INVALID_PROCESSTRACE_HANDLE;
            }

            if (_sessionHandle != 0)
            {
                try
                {
                    var props = CreateProperties();
                    ControlTraceW(_sessionHandle, SessionName, ref props, EVENT_TRACE_CONTROL_STOP);
                }
                catch { }
                _sessionHandle = 0;
            }

            if (_traceThread != null && _traceThread.IsAlive)
            {
                try { _traceThread.Join(500); } catch { }
                _traceThread = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopSession();
            GC.KeepAlive(_callback);
        }
    }
}
