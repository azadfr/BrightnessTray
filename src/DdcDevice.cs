using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BrightnessTray
{
    internal sealed class DdcDevice : Device
    {
        private const string Help = "请在显示器菜单中开启 DDC/CI 后重新检测";
        private const uint BrightnessCapability = 0x00000002;
        private readonly PhysicalHandle monitor;
        private uint min, max;

        private DdcDevice(string id, string name, bool primary, PhysicalHandle monitor)
            : base(id, name, primary, Help) { this.monitor = monitor; }

        public static Device Open(IntPtr logical, string key, string label, bool primary)
        {
            string id = "ddc:" + key;
            uint count;
            if (!NativeDisplays.GetNumberOfPhysicalMonitorsFromHMONITOR(logical, out count) || count == 0)
                return new UnavailableDevice(id, label, primary, Help);
            if (count != 1)
                return new UnavailableDevice(id, label, primary, "无法区分复制的屏幕，请切换到扩展模式");
            NativeDisplays.PhysicalMonitor[] physical = new NativeDisplays.PhysicalMonitor[1];
            if (!NativeDisplays.GetPhysicalMonitorsFromHMONITOR(logical, count, physical))
                return new UnavailableDevice(id, label, primary, Help);
            PhysicalHandle handle = new PhysicalHandle(physical[0].Handle);
            try
            {
                string description = physical[0].Description;
                if (!String.IsNullOrWhiteSpace(description)) label += " · " + description.Trim();
                uint caps, colors;
                if (handle.IsInvalid ||
                    !NativeDisplays.GetMonitorCapabilities(handle, out caps, out colors) ||
                    (caps & BrightnessCapability) == 0)
                    return new UnavailableDevice(id, label, primary, Help);
                Device device = new DdcDevice(id, label, primary, handle);
                handle = null; // ownership transferred
                return device;
            }
            finally { if (handle != null) handle.Dispose(); }
        }

        public override int Read()
        {
            uint value, low, high;
            if (!NativeDisplays.GetMonitorBrightness(monitor, out low, out value, out high))
                throw new InvalidOperationException(Hint);
            int percent = Brightness.ToPercent(value, low, high);
            min = low; max = high;
            return percent;
        }

        public override int Expected(int percent)
        {
            return Brightness.ToPercent(Brightness.ToRaw(percent, min, max), min, max);
        }

        public override void Write(int percent)
        {
            uint value = Brightness.ToRaw(percent, min, max);
            if (!NativeDisplays.SetMonitorBrightness(monitor, value)) throw new InvalidOperationException(Hint);
        }

        public override void Dispose() { monitor.Dispose(); }
    }

    internal static class Discovery
    {
        private sealed class LogicalScreen
        {
            public IntPtr Handle;
            public string Name;
            public bool Primary;
            public readonly List<string> Keys = new List<string>();
        }

        public static List<Device> Scan()
        {
            List<Device> devices = new List<Device>();
            List<WmiDevice.Entry> panels = WmiDevice.Find();
            List<LogicalScreen> screens = Screens();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < screens.Count; index++)
            {
                LogicalScreen screen = screens[index];
                string suffix = (screen.Name ?? "").Replace(@"\\.\DISPLAY", "");
                string label = "显示器 " + (suffix.Length > 0 ? suffix : (index + 1).ToString());
                try
                {
                    if (screen.Keys.Count > 1)
                    {
                        // With cloning enabled, physical and GDI order are not guaranteed to match.
                        devices.Add(new UnavailableDevice("clone:" + screen.Name, label, screen.Primary,
                            "无法区分复制的屏幕，请切换到扩展模式"));
                        continue;
                    }
                    string key = screen.Keys.Count == 1 ? screen.Keys[0] : "";
                    WmiDevice.Entry panel = panels.Find(item => Brightness.WmiKey(item.Instance) == key);
                    if (panel == null && screens.Count == 1 && panels.Count == 1 && key.Length == 0)
                        panel = panels[0];
                    if (panel != null)
                    {
                        if (seen.Add(panel.Instance))
                            devices.Add(new WmiDevice(panel, label + " · 内置屏幕", screen.Primary));
                        continue;
                    }
                    if (key.Length == 0 && panels.Count > 0)
                    {
                        devices.Add(new UnavailableDevice("unknown:" + screen.Name, label,
                            screen.Primary, "未能确认屏幕身份，请重新检测"));
                        continue;
                    }
                    // A single physical handle still identifies the display when its driver
                    // does not expose a PnP path (e.g. some external adapters).
                    if (key.Length == 0) key = screen.Name;
                    if (seen.Add("ddc:" + key))
                        devices.Add(DdcDevice.Open(screen.Handle, key, label, screen.Primary));
                }
                catch (Exception error)
                {
                    Trace.WriteLine(error);
                    devices.Add(new UnavailableDevice("error:" + screen.Name, label, screen.Primary,
                        "暂时无法读取亮度，请重新检测"));
                }
            }
            // An exact, active WMI read/write pair is addressable even without a GDI match.
            foreach (WmiDevice.Entry panel in panels)
            {
                if (seen.Add(panel.Instance))
                    devices.Add(new WmiDevice(panel, "内置屏幕 " + (devices.Count + 1), false));
            }
            return devices;
        }

        private static List<LogicalScreen> Screens()
        {
            List<IntPtr> handles = new List<IntPtr>();
            NativeDisplays.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data)
                {
                    handles.Add(monitor);
                    return true;
                }, IntPtr.Zero);
            List<LogicalScreen> found = new List<LogicalScreen>();
            foreach (IntPtr handle in handles)
            {
                NativeDisplays.MonitorInfo info = new NativeDisplays.MonitorInfo();
                info.Size = Marshal.SizeOf(typeof(NativeDisplays.MonitorInfo));
                if (!NativeDisplays.GetMonitorInfoW(handle, ref info)) continue;
                LogicalScreen screen = new LogicalScreen
                {
                    Handle = handle, Name = info.Name, Primary = (info.Flags & 1U) != 0
                };
                for (uint index = 0; ; index++)
                {
                    NativeDisplays.DisplayDevice device = new NativeDisplays.DisplayDevice();
                    device.Size = Marshal.SizeOf(typeof(NativeDisplays.DisplayDevice));
                    const uint getInterfaceName = 1U;
                    const uint active = 1U;
                    if (!NativeDisplays.EnumDisplayDevicesW(info.Name, index, ref device, getInterfaceName)) break;
                    if ((device.StateFlags & active) == 0) continue;
                    string key = Brightness.InterfaceKey(device.DeviceId);
                    if (key.Length > 0 && !screen.Keys.Contains(key)) screen.Keys.Add(key);
                }
                found.Add(screen);
            }
            return found;
        }
    }
}
