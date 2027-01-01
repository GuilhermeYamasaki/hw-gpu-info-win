using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace HwGpuMonitor
{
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
}
