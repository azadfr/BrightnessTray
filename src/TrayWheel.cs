using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrightnessTray
{
    // Explorer owns the taskbar and doesn't pass wheel deltas through its icon
    // callback. Listen only during a confirmed hover. No keyboard hook or polling
    // while idle. Only a vertical wheel over this exact icon can be consumed.
    internal sealed class TrayWheel : IDisposable
    {
        private const int MouseLowLevel = 14, MouseWheel = 0x020A;
        private readonly TrayIcon tray;
        private readonly Timer check = new Timer { Interval = 120 };
        private readonly MouseProc callback;
        private readonly Func<int, bool, bool> enqueue;
        private IntPtr hook, surface;
        private Rectangle bounds;
        private bool disposed;

        private delegate IntPtr MouseProc(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr SetWindowsHookExW(int type, MouseProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern short GetAsyncKeyState(int virtualKey);

        public TrayWheel(TrayIcon tray, Func<int, bool, bool> enqueue)
        {
            this.tray = tray;
            this.enqueue = enqueue;
            callback = Filter;
            tray.Hover += BeginHover;
            tray.Restarted += Stop;
            check.Tick += CheckHover;
        }

        private void BeginHover()
        {
            if (disposed || hook != IntPtr.Zero) return;
            Point pointer = Cursor.Position;
            if (!tray.TryGetBounds(out bounds) || !bounds.Contains(pointer)) return;
            surface = WindowFromPoint(pointer);
            if (surface == IntPtr.Zero) return;
            hook = SetWindowsHookExW(MouseLowLevel, callback, GetModuleHandleW(null), 0);
            if (hook != IntPtr.Zero) check.Start();
            else Trace.WriteLine("Tray wheel unavailable: " + Marshal.GetLastWin32Error());
        }

        private void CheckHover(object sender, EventArgs e)
        {
            Rectangle current;
            Point point = Cursor.Position;
            if (!bounds.Contains(point) || WindowFromPoint(point) != surface ||
                !tray.TryGetBounds(out current) || current != bounds) Stop();
        }

        internal static int DecodeDelta(int mouseData) { return mouseData >> 16; }

        private IntPtr Filter(int code, IntPtr message, IntPtr data)
        {
            // This callback runs on the installing UI thread. Do no shell queries,
            // painting or brightness I/O here. The receiver only posts a UI action.
            if (!disposed && code == 0 && message == (IntPtr)MouseWheel && data != IntPtr.Zero)
            {
                try
                {
                    // MSLLHOOKSTRUCT starts with POINT (two signed LONGs) then mouseData.
                    Point point = new Point(Marshal.ReadInt32(data, 0), Marshal.ReadInt32(data, 4));
                    if (bounds.Contains(point) && WindowFromPoint(point) == surface)
                    {
                        int delta = DecodeDelta(Marshal.ReadInt32(data, 8));
                        // Explorer, not the app, has keyboard focus at the taskbar.
                        const int controlKey = 0x11;
                        if (delta != 0 && enqueue(delta, GetAsyncKeyState(controlKey) < 0)) return (IntPtr)1;
                    }
                }
                catch (Exception error) { Trace.WriteLine(error); }
            }
            return CallNextHookEx(hook, code, message, data);
        }

        public void Stop()
        {
            check.Stop();
            bounds = Rectangle.Empty;
            if (hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            tray.Hover -= BeginHover;
            tray.Restarted -= Stop;
            Stop();
            check.Dispose();
        }
    }
}
