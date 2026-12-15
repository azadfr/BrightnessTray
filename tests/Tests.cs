using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BrightnessTray.Tests
{
    internal static class Tests
    {
        private static int count;

        [STAThread]
        private static int Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Run("percent boundaries and rounding", Range);
                Run("nearest WMI levels", Levels);
                Run("negative coordinates and DPI placement", Layout);
                Run("WMI / GDI instance identity", Identity);
                Run("selection and read-only startup", Selection);
                Run("latest target and throttle", Throttle);
                Run("identity guard and final readback", Readback);
                Run("driver failures", Failures);
                Run("stale callback and shutdown", Worker);
                Run("native structure layouts", NativeLayout);
                Run("embedded icons and flyout", Controls);
                Console.WriteLine("PASS: {0} test groups. No physical monitors accessed.", count);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }

        private static void Run(string name, Action test)
        {
            test();
            count++;
            Console.WriteLine("ok  {0}", name);
        }

        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new Exception(reason);
        }

        private static void Reject(Action call)
        {
            try { call(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Invalid brightness range accepted.");
        }

        private static void Range()
        {
            Check(Brightness.ToRaw(-9, 10, 20) == 10, "clamp min");
            Check(Brightness.ToRaw(101, 10, 20) == 20, "clamp max");
            Check(Brightness.ToRaw(50, 10, 255) == 133, "round half up");
            Check(Brightness.ToRaw(100, 0, UInt32.MaxValue) == UInt32.MaxValue, "overflow");
            Check(Brightness.ToPercent(UInt32.MaxValue, 0, UInt32.MaxValue) == 100, "overflow reverse");
            for (int percent = 0; percent <= 100; percent++)
            {
                uint raw = Brightness.ToRaw(percent, 25, 233);
                Check(Brightness.ToPercent(raw, 25, 233) == percent, "range round trip");
            }
            Reject(delegate { Brightness.ToRaw(90, 20, 20); });
            Reject(delegate { Brightness.ToPercent(7, 10, 100); });
            Reject(delegate { Brightness.ToPercent(132, 10, 100); });
            Check(Brightness.FromPointer(-2, 3, 103) == 0, "pointer left");
            Check(Brightness.FromPointer(53, 3, 103) == 50, "pointer middle");
            Check(Brightness.FromPointer(250, 3, 103) == 100, "pointer right");
        }

        private static void Levels()
        {
            byte[] discrete = { 100, 70, 45, 20, 5 };
            Check(Brightness.Nearest(0, discrete) == 5, "minimum panel step");
            Check(Brightness.Nearest(41, discrete) == 45, "nearest step");
            Check(Brightness.Nearest(85, discrete) == 100, "tie chooses brighter step");
            Check(Brightness.Nearest(115, null) == 100, "fallback clamp");
            Check(Brightness.Nearest(25, new byte[] { 0, 50, 255 }) == 50, "bad entry");
        }

        private static void Layout()
        {
            Rectangle monitor = new Rectangle(-1920, -150, 1920, 1080);
            Size popup = new Size(360, 96);
            Rectangle work = new Rectangle(-1920, -150, 1920, 1040);
            Point p = Brightness.PopupPosition(monitor, work, new Point(-4, 915), popup);
            Check(p == new Point(-360, 794), "bottom right");
            work = new Rectangle(-1880, -150, 1880, 1080);
            p = Brightness.PopupPosition(monitor, work, new Point(-1901, -135), popup);
            Check(p == new Point(-1880, -150), "left edge");
            work = new Rectangle(-1920, -150, 1880, 1080);
            p = Brightness.PopupPosition(monitor, work, new Point(-16, 200), popup);
            Check(p.X == -400 && p.Y == 152, "right edge");
            work = new Rectangle(-1920, -110, 1920, 1040);
            p = Brightness.PopupPosition(monitor, work, new Point(-50, -138), popup);
            Check(p.Y == -110 && p.X == -360, "top edge");
            Check(Desktop.Scale(16, 120) == 20 && Desktop.Scale(360, 192) == 720, "DPI");
        }

        private static void Identity()
        {
            const string path = @"\\?\DISPLAY#ABC1234#5&MiXeD&0&UID123#{00000000}";
            const string instance = @"DISPLAY\ABC1234\5&mixed&0&UID123_0";
            Check(Brightness.InterfaceKey(path) == Brightness.WmiKey(instance), "normalization");
            Check(Brightness.WmiKey(instance) != Brightness.WmiKey(instance.Replace("123_", "124_")),
                "must not match a second display of the same model");
            Check(Brightness.InterfaceKey(null) == "" && Brightness.InterfaceKey("broken") == "", "bad path");
        }

        private sealed class Fake : Device
        {
            public int Value = 33, Writes, Reads;
            public bool FailRead, FailWrite, Ignore, Released;

            public Fake(string id, bool primary) : base(id, id, primary, "Unavailable") { }
            public override int Read()
            {
                Reads++;
                if (FailRead) throw new IOException("synthetic read error");
                return Value;
            }
            public override void Write(int percent)
            {
                Writes++;
                if (FailWrite) throw new IOException("synthetic write error");
                if (!Ignore) Value = percent;
            }
            public override void Dispose() { Released = true; }
        }

        private static void Selection()
        {
            Fake secondary = new Fake("a", false), primary = new Fake("b", true);
            using (DeviceSet devices = new DeviceSet(new List<Device> { secondary, primary }, null))
            {
                Check(devices.Snapshot(null).Current.Id == "b", "primary");
                Check(primary.Writes == 0 && secondary.Writes == 0, "scan wrote to device");
                primary.Value = 51;
                Check(devices.Read().Current.Percent == 51 && primary.Writes == 0, "hardware key");
                Check(ViewState.Choose(devices.Snapshot(null).Displays, "a") == 0, "manual selection");
            }
            Check(primary.Released && secondary.Released, "release handles");
            Fake unusable = new Fake("bad", true) { FailRead = true };
            using (DeviceSet devices = new DeviceSet(new List<Device> { unusable, new Fake("ok", false) }, "bad"))
                Check(devices.Snapshot(null).Current.Id == "ok", "unavailable primary");
            using (DeviceSet devices = new DeviceSet(new List<Device>(), null))
                Check(devices.Read().Current == null, "empty list");
        }

        private static void Throttle()
        {
            Mailbox pending = new Mailbox();
            int wait;
            pending.Offer(new Request(ActionKind.Preview, "a", 30));
            Check(pending.Take(0, out wait).Percent == 30, "first preview");
            pending.Offer(new Request(ActionKind.Preview, "a", 80));
            Check(pending.Take(15, out wait) == null && wait == 65, "coalescing interval");
            pending.Offer(new Request(ActionKind.Commit, "a", 45));
            pending.Offer(new Request(ActionKind.Read, null, 0));
            Request final = pending.Take(22, out wait);
            Check(final.Kind == ActionKind.Commit && final.Percent == 45, "release supersedes 80");
            Check(pending.Take(900, out wait) == null && wait == Timeout.Infinite, "no delayed 80");
            pending.Offer(new Request(ActionKind.Preview, "a", 98));
            pending.Offer(new Request(ActionKind.Scan, "b", 0));
            pending.Offer(new Request(ActionKind.Commit, "a", 82));
            Check(pending.Take(930, out wait).Id == "b", "switch invalidates old request");
            pending.Offer(new Request(ActionKind.Commit, "b", 50));
            pending.Offer(new Request(ActionKind.Clear, null, 0));
            Check(pending.Take(955, out wait).Kind == ActionKind.Clear, "unplug wins");
        }

        private static void Readback()
        {
            Fake first = new Fake("a", true), second = new Fake("b", false);
            using (DeviceSet devices = new DeviceSet(new List<Device> { first, second }, "b"))
            {
                devices.Set("a", 80, true);
                Check(first.Writes == 0 && second.Writes == 0, "stale target");
                devices.Set("b", 45, false);
                ViewState done = devices.Set("b", 45, true);
                Check(done.Current.Percent == 45 && second.Writes == 1 && second.Reads == 2,
                    "duplicate final write or missing verification");
                Check(first.Value == 33, "unintended screen changed");
            }
        }

        private static void Failures()
        {
            Fake screen = new Fake("a", true) { FailWrite = true };
            using (DeviceSet devices = new DeviceSet(new List<Device> { screen }, null))
            {
                ViewState failed = devices.Set("a", 70, true);
                Check(failed.Current.Percent == 33 && failed.Notice != null, "read back after failed write");
                screen.FailWrite = false;
                screen.Ignore = true;
                ViewState ignored = devices.Set("a", 60, true);
                Check(ignored.Current.Percent == 33 && ignored.Notice != null, "silent driver rejection");
                screen.FailRead = true;
                Check(!devices.Read().Current.Percent.HasValue, "read error must disable slider");
                int writes = screen.Writes;
                devices.Set("a", 15, true);
                Check(screen.Writes == writes, "disabled screen must never be written");
            }
        }

        private static void Worker()
        {
            Fake old = new Fake("old", true), next = new Fake("new", true);
            int scans = 0, delivered = 0;
            ViewState latest = null;
            using (BlockingCollection<Action> ui = new BlockingCollection<Action>())
            using (DisplayWorker worker = new DisplayWorker(
                delegate { return new List<Device> { ++scans == 1 ? old : next }; },
                action => ui.Add(action),
                snapshot => { delivered++; latest = snapshot; }))
            {
                Action stale, current;
                worker.Send(ActionKind.Scan);
                Check(ui.TryTake(out stale, 5000), "missing first scan");
                worker.Send(ActionKind.Scan, "new");
                stale();
                Check(delivered == 0, "obsolete callback changed selection");
                Check(ui.TryTake(out current, 5000), "missing second scan");
                current();
                Check(old.Released && latest.Current.Id == "new", "rescan did not release old handle");
                worker.Send(ActionKind.Preview, "new", 30);
                worker.Send(ActionKind.Preview, "new", 80);
                worker.Send(ActionKind.Commit, "new", 45);
                Check(ui.TryTake(out current, 5000), "missing final value");
                current();
                Check(latest.Current.Percent == 45 && next.Value == 45 && old.Writes == 0, "wrong final value");
            }
            Check(next.Released, "remaining handle leaked");
        }

        private static void NativeLayout()
        {
            Check(IntPtr.Size == 8, "x64 required");
            Check(Marshal.SizeOf(typeof(NativeDisplays.MonitorInfo)) == 104, "MONITORINFOEXW");
            Check(Marshal.SizeOf(typeof(NativeDisplays.DisplayDevice)) == 840, "DISPLAY_DEVICEW");
            Check(Marshal.SizeOf(typeof(NativeDisplays.PhysicalMonitor)) == 264, "PHYSICAL_MONITOR");
        }

        private static void Controls()
        {
            foreach (bool light in new[] { false, true })
            {
                Palette colors = new Palette(light, Color.FromArgb(0, 120, 215), false);
                Check(colors.WhiteIcon != light, "icon contrast");
                foreach (int size in new[] { 16, 20, 24, 32 })
                {
                    using (Icon icon = colors.LoadIcon(size))
                        Check(icon.Width == size && icon.Height == size, "missing embedded icon size " + size);
                }
                using (Flyout window = new Flyout(colors))
                {
                    DisplayInfo item = new DisplayInfo("test", "test", true, 65, "");
                    window.Present(new ViewState(new[] { item }, item, null));
                    Check(window.ClientSize == new Size(360, 96) && !window.ShowInTaskbar, "flyout layout");
                    window.Apply(colors, 144);
                    Check(window.ClientSize == new Size(540, 144), "scaled flyout layout");
                    window.Present(null);
                    window.Present(new ViewState(new DisplayInfo[0], null, null));
                }
            }
        }
    }
}
