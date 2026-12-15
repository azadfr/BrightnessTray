using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrightnessTray
{
    // Own the Shell icon's (HWND, id) pair so we can ask Windows for its precise
    // hit rectangle without relying on private fields of WinForms.NotifyIcon.
    internal sealed class TrayIcon : NativeWindow, IDisposable
    {
        private const int Callback = 0x8001;
        private const uint Id = 1;
        private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
        private const uint MessageFlag = 1, IconFlag = 2, TipFlag = 4, ShowTip = 0x80;
        private readonly int taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        private readonly Timer retry = new Timer { Interval = 2000 };
        private bool added, disposed;
        private Icon icon;
        private string text = "屏幕亮度";

        public event Action LeftDown, LeftUp, Hover, Restarted;
        public event Action<Point> ContextRequested;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct IconData
        {
            public int Size;
            public IntPtr Window;
            public uint Id, Flags, Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct IconIdentifier
        {
            public int Size;
            public IntPtr Window;
            public uint Id;
            public Guid Guid;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int RegisterWindowMessageW(string name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool Shell_NotifyIconW(uint operation, ref IconData data);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int Shell_NotifyIconGetRect(ref IconIdentifier id, out NativeDisplays.Rect rect);

        public TrayIcon()
        {
            // A hidden top-level window receives TaskbarCreated after Explorer restarts.
            CreateHandle(new CreateParams { Caption = "BrightnessTray", ExStyle = 0x80 });
            retry.Tick += delegate { Update(); };
        }

        public string Text
        {
            set
            {
                if (text == value) return;
                text = value;
                Update();
            }
        }

        public Icon Icon
        {
            set { icon = value; Update(); }
        }

        private IconData Data()
        {
            return new IconData
            {
                Size = Marshal.SizeOf(typeof(IconData)), Window = Handle, Id = TrayIcon.Id,
                Flags = MessageFlag | IconFlag | TipFlag | ShowTip, Callback = TrayIcon.Callback,
                Icon = icon.Handle, Tip = text, Version = 4
            };
        }

        private void Update()
        {
            if (disposed || icon == null) return;
            IconData data = Data();
            if (added && Shell_NotifyIconW(Modify, ref data)) return;
            added = Shell_NotifyIconW(Add, ref data) || Shell_NotifyIconW(Modify, ref data);
            if (added) Shell_NotifyIconW(SetVersion, ref data);
            retry.Enabled = !added;
        }

        public bool TryGetBounds(out Rectangle area)
        {
            area = Rectangle.Empty;
            if (!added || disposed) return false;
            IconIdentifier key = new IconIdentifier
            {
                Size = Marshal.SizeOf(typeof(IconIdentifier)), Window = Handle, Id = TrayIcon.Id
            };
            NativeDisplays.Rect rect;
            if (Shell_NotifyIconGetRect(ref key, out rect) < 0) return false;
            area = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            return area.Width > 0 && area.Height > 0;
        }

        protected override void WndProc(ref Message message)
        {
            if (!disposed && taskbarCreated != 0 && message.Msg == taskbarCreated)
            {
                if (Restarted != null) Restarted();
                added = false;
                Update();
                return;
            }
            if (!disposed && message.Msg == Callback)
            {
                int code = (int)(message.LParam.ToInt64() & 0xffff);
                switch (code)
                {
                    case 0x0200: // WM_MOUSEMOVE (only raised over this icon)
                        if (Hover != null) Hover();
                        break;
                    case 0x0201: // WM_LBUTTONDOWN
                    case 0x0203: // WM_LBUTTONDBLCLK
                        if (LeftDown != null) LeftDown();
                        break;
                    case 0x0202: // WM_LBUTTONUP
                    case 0x0401: // NIN_KEYSELECT
                        if (LeftUp != null) LeftUp();
                        break;
                    case 0x0205: // WM_RBUTTONUP on older taskbars
                    case 0x007b: // WM_CONTEXTMENU on v4, including keyboard invocation
                        if (ContextRequested != null)
                        {
                            Point pointer = Cursor.Position;
                            Rectangle area;
                            if (TryGetBounds(out area) && !area.Contains(pointer))
                                pointer = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
                            ContextRequested(pointer);
                        }
                        break;
                }
                return;
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            retry.Dispose();
            if (added)
            {
                IconData data = Data();
                Shell_NotifyIconW(Delete, ref data);
            }
            DestroyHandle();
        }
    }
}
