using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;

namespace BrightnessTray
{
    internal sealed class WmiDevice : Device
    {
        internal sealed class Entry
        {
            public string Instance, ReadPath, WritePath;
        }

        private readonly Entry entry;
        private byte[] levels;

        public WmiDevice(Entry entry, string name, bool primary)
            : base("wmi:" + entry.Instance, name, primary, "内屏亮度不可用，请检查显示驱动后重新检测")
        {
            this.entry = entry;
        }

        // Join WMI classes on the complete instance name. Do not broadcast writes to
        // every methods object, even if multiple devices report the same model name.
        public static List<Entry> Find()
        {
            List<Entry> entries = new List<Entry>();
            try
            {
                Dictionary<string, string> methods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Query("WmiMonitorBrightnessMethods", delegate(string instance, string path)
                {
                    methods[instance] = path;
                });
                Query("WmiMonitorBrightness", delegate(string instance, string path)
                {
                    string methodPath;
                    if (methods.TryGetValue(instance, out methodPath))
                        entries.Add(new Entry { Instance = instance, ReadPath = path, WritePath = methodPath });
                });
            }
            catch (Exception error)
            {
                // No brightness provider is normal on desktops. DDC discovery is independent.
                Trace.WriteLine(error);
            }
            return entries;
        }

        private static void Query(string className, Action<string, string> found)
        {
            using (ManagementObjectSearcher search = new ManagementObjectSearcher(
                @"root\WMI", "SELECT * FROM " + className + " WHERE Active = TRUE"))
            {
                search.Options.Timeout = TimeSpan.FromSeconds(3);
                using (ManagementObjectCollection rows = search.Get())
                {
                    foreach (ManagementObject row in rows)
                    {
                        using (row)
                        {
                            string instance = row["InstanceName"] as string;
                            if (!String.IsNullOrEmpty(instance)) found(instance, row.Path.Path);
                        }
                    }
                }
            }
        }

        public override int Read()
        {
            using (ManagementObject row = new ManagementObject(entry.ReadPath))
            {
                row.Get();
                if (!Convert.ToBoolean(row["Active"]) || row["CurrentBrightness"] == null)
                    throw new InvalidOperationException(Hint);
                levels = row["Level"] as byte[];
                if (levels != null && levels.Length == 1) throw new InvalidOperationException(Hint);
                return Convert.ToInt32(row["CurrentBrightness"]);
            }
        }

        public override int Expected(int percent) { return Brightness.Nearest(percent, levels); }

        public override void Write(int percent)
        {
            using (ManagementObject methods = new ManagementObject(entry.WritePath))
            using (ManagementBaseObject args = methods.GetMethodParameters("WmiSetBrightness"))
            {
                args["Timeout"] = 0U;
                args["Brightness"] = (byte)Expected(percent);
                using (ManagementBaseObject result = methods.InvokeMethod("WmiSetBrightness", args, null))
                {
                    // Some firmware providers supply no out parameters, or a Boolean
                    // rather than a Win32 status. Indexing a missing property throws.
                    // Preserve diagnostic information, but verify CurrentBrightness
                    // on the selected monitor before reporting an outcome to the UI.
                    if (result == null) return;
                    foreach (PropertyData property in result.Properties)
                        if (String.Equals(property.Name, "ReturnValue", StringComparison.OrdinalIgnoreCase))
                            Trace.WriteLine("WmiSetBrightness status: " + property.Value);
                }
            }
        }
    }
}
