using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace BrightnessTray
{
    internal sealed class PhysicalHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public PhysicalHandle(IntPtr physical) : base(true) { SetHandle(physical); }
        [DllImport("dxva2.dll", ExactSpelling = true)]
        private static extern bool DestroyPhysicalMonitor(IntPtr physical);
        protected override bool ReleaseHandle() { return DestroyPhysicalMonitor(handle); }
    }

    internal static class NativeDisplays
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct MonitorInfo
        {
            public int Size;
            public Rect Monitor, Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        internal struct PhysicalMonitor
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        }

        public delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll", ExactSpelling = true)]
        public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern bool EnumDisplayDevicesW(string display, uint index, ref DisplayDevice info, uint flags);

        [DllImport("dxva2.dll", ExactSpelling = true)]
        public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll", ExactSpelling = true)]
        public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] PhysicalMonitor[] physical);
        [DllImport("dxva2.dll", ExactSpelling = true)]
        public static extern bool GetMonitorCapabilities(PhysicalHandle handle, out uint caps, out uint colorTemps);
        [DllImport("dxva2.dll", ExactSpelling = true)]
        public static extern bool GetMonitorBrightness(PhysicalHandle handle, out uint min, out uint current, out uint max);
        [DllImport("dxva2.dll", ExactSpelling = true)]
        public static extern bool SetMonitorBrightness(PhysicalHandle handle, uint value);
    }
}
