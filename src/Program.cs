using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HwGpuMonitor
{
    internal static class Program
    {
        internal const string MutexName = @"Local\HwGpuMonitor_SingleInstance_Mutex";
        internal const string ShowEventName = @"Local\HwGpuMonitor_SingleInstance_ShowEvent";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--test" || args[0] == "--json"))
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                using (var mon = new AmdGpuMonitor())
                {
                    var snap = mon.Poll();
                    Console.WriteLine(JsonHelper.SerializePretty(mon.ToDict(snap)));
                    return mon.IsAvailable ? 0 : 1;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (var showEvent = EventWaitHandle.OpenExisting(ShowEventName))
                            showEvent.Set();
                    }
                    catch { }
                    return 0;
                }

                bool startMinimized = false;
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }

                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new GpuMonitorForm(startMinimized));
                GC.KeepAlive(mutex);
                return 0;
            }
        }
    }
}
