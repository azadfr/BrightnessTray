using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using UiTimer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("BrightnessTray")]
[assembly: AssemblyDescription("Windows 托盘亮度调节器")]
[assembly: AssemblyProduct("BrightnessTray")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: ComVisible(false)]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("BrightnessTray.Tests")]

namespace BrightnessTray
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (Mutex instance = new Mutex(false, @"Local\BrightnessTray.951DD01B-5376-45F0-A032-D08BD56B5DAE", out first))
            {
                if (!first) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (TrayApp app = new TrayApp()) Application.Run(app);
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly TrayIcon tray = new TrayIcon();
        private readonly TrayWheel trayWheel;
        private readonly WheelAccumulator trayMotion = new WheelAccumulator();
        private readonly WheelAccumulator panelMotion = new WheelAccumulator();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly StartupRegistration startup =
            new StartupRegistration(StartupRegistration.RunKey, Application.ExecutablePath);
        private readonly Control dispatcher = new Control();
        private readonly UiTimer reconnect = new UiTimer { Interval = 550 };
        private readonly UiTimer restyle = new UiTimer { Interval = 300 };
        private readonly Flyout popup;
        private readonly DisplayWorker worker;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private ViewState state;
        private Icon trayIcon;
        private string preferred;
        private bool suppressOpen;
        private Point dismissedAt;
        private long dismissalTime = -1000;
        private volatile bool closing;

        public TrayApp()
        {
            // Create the dispatch handle on this STA before starting the hardware thread.
            dispatcher.CreateControl();
            Palette palette = Palette.Current();
            popup = new Flyout(palette);
            popup.Deactivate += PopupDeactivated;
            popup.Rescan += delegate { Scan(preferred); };
            popup.Adjust += Adjust;
            popup.WheelInput += delegate(int delta, bool fine) { Roll(panelMotion, delta, fine); };
            popup.VisibleChanged += delegate { panelMotion.Reset(); };
            worker = new DisplayWorker(Discovery.Scan, Post, Present);
            trayWheel = new TrayWheel(tray, QueueTrayWheel);
            tray.LeftDown += TrayDown;
            tray.LeftUp += TrayUp;
            tray.ContextRequested += ShowMenu;
            SetIcon(palette);
            reconnect.Tick += delegate { Scan(preferred); };
            restyle.Tick += delegate
            {
                restyle.Stop();
                Palette next = Palette.Current();
                SetIcon(next);
                popup.ThemeChanged(next);
            };
            SystemEvents.UserPreferenceChanged += PreferencesChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            SystemEvents.DisplaySettingsChanged += ScreensChanged;
            SystemEvents.SessionEnding += SessionEnding;
            Scan(null);
        }

        private void Post(Action action)
        {
            if (closing) return;
            try { dispatcher.BeginInvoke(action); }
            catch (InvalidOperationException) { if (!closing) throw; }
        }

        private void SetIcon(Palette palette)
        {
            Screen primary = Screen.PrimaryScreen;
            Point location = primary == null ? Point.Empty : primary.Bounds.Location;
            Icon next = palette.LoadIcon(Desktop.Scale(16, Desktop.DpiAt(location)));
            tray.Icon = next;
            if (trayIcon != null) trayIcon.Dispose();
            trayIcon = next;
        }

        private void PopupDeactivated(object sender, EventArgs args)
        {
            if (!popup.Visible || closing) return;
            // Shell activation can precede WM_LBUTTONDOWN on a second icon click.
            // Remember that single click so it cannot immediately reopen the window.
            dismissalTime = clock.ElapsedMilliseconds;
            dismissedAt = Cursor.Position;
            popup.Dismiss();
        }

        private void TrayDown()
        {
            Point here = Cursor.Position;
            suppressOpen = popup.Visible || (clock.ElapsedMilliseconds - dismissalTime < 220 &&
                Math.Abs(here.X - dismissedAt.X) <= 5 && Math.Abs(here.Y - dismissedAt.Y) <= 5);
        }

        private void TrayUp()
        {
            bool dismiss = suppressOpen || popup.Visible;
            suppressOpen = false;
            dismissalTime = -1000;
            if (dismiss) { popup.Dismiss(); return; }
            if (state != null)
            {
                if (state.Current == null || !state.Current.Percent.HasValue) Scan(preferred);
                else worker.Send(ActionKind.Read);
            }
            popup.Open(Cursor.Position);
        }

        private void Adjust(int percent, bool final)
        {
            if (state == null || state.Current == null || !state.Current.Percent.HasValue) return;
            trayMotion.Reset();
            panelMotion.Reset();
            worker.Send(final ? ActionKind.Commit : ActionKind.Preview, state.Current.Id, percent);
        }

        private bool CanRoll()
        {
            return !closing && state != null && state.Current != null && state.Current.Percent.HasValue &&
                   !popup.Dragging && !menu.Visible;
        }

        private bool QueueTrayWheel(int delta, bool fine)
        {
            if (!CanRoll()) return false;
            string id = state.Current.Id;
            Post(delegate
            {
                if (CanRoll() && state.Current.Id == id) Roll(trayMotion, delta, fine);
            });
            return true;
        }

        private void Roll(WheelAccumulator motion, int delta, bool fine)
        {
            if (!CanRoll()) return;
            if (motion == trayMotion) panelMotion.Reset();
            else trayMotion.Reset();
            int ticks = motion.Take(delta, fine, clock.ElapsedMilliseconds);
            if (ticks == 0) return;
            if (popup.Visible) popup.PreviewWheel(ticks * WheelBatch.Step(fine));
            worker.Scroll(state.Current.Id, ticks, fine);
        }

        private void Scan(string id)
        {
            reconnect.Stop();
            preferred = id;
            Present(null);
            worker.Send(ActionKind.Scan, id);
        }

        private void Present(ViewState next)
        {
            if (closing) return;
            if (next == null || next.Current == null || !next.Current.Percent.HasValue)
            {
                trayMotion.Reset();
                panelMotion.Reset();
            }
            state = next;
            if (state != null && state.Current != null && state.Current.Percent.HasValue)
                preferred = state.Current.Id;
            popup.Present(next);
            string tooltip = "屏幕亮度";
            if (next == null) tooltip += " · 正在检测…";
            else if (next.Current == null || !next.Current.Percent.HasValue) tooltip += " · 点击重新检测";
            else
            {
                tooltip += " " + next.Current.Percent.Value + "%";
                if (next.Displays.Length > 1) tooltip += " · " + next.Current.Name;
            }
            tray.Text = tooltip.Length > 63 ? tooltip.Substring(0, 62) + "…" : tooltip;
        }

        private void ShowMenu(Point anchor)
        {
            if (closing || menu.Visible) return;
            trayWheel.Stop();
            popup.Dismiss();
            while (menu.Items.Count != 0)
            {
                ToolStripItem prior = menu.Items[0];
                menu.Items.RemoveAt(0);
                prior.Dispose();
            }
            if (state != null && state.Displays.Length > 1)
            {
                ToolStripMenuItem choose = new ToolStripMenuItem("选择显示器");
                foreach (DisplayInfo display in state.Displays)
                {
                    DisplayInfo choice = display;
                    string label = display.Name.Replace("&", "&&");
                    if (display.Primary) label += "（主屏）";
                    if (!display.Percent.HasValue) label += "（不可调）";
                    ToolStripMenuItem item = new ToolStripMenuItem(label);
                    item.Enabled = display.Percent.HasValue;
                    item.Checked = state.Current == display;
                    item.ToolTipText = item.Enabled ? display.Percent.Value + "%" : display.Hint;
                    item.Click += delegate { Scan(choice.Id); };
                    choose.DropDownItems.Add(item);
                }
                menu.Items.Add(choose);
            }
            menu.Items.Add("重新检测显示器", null, delegate { Scan(preferred); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(StartupItem());
            menu.Items.Add("退出", null, delegate { ExitThread(); });
            Desktop.SetForegroundWindow(tray.Handle);
            menu.Show(anchor);
        }

        private ToolStripMenuItem StartupItem()
        {
            ToolStripMenuItem item = new ToolStripMenuItem("开机启动");
            try
            {
                StartupState status = startup.Read();
                item.Checked = status == StartupState.On;
                if (status == StartupState.DifferentPath) item.Text = "开机启动（改用当前路径）";
                item.ToolTipText = "当前用户登录 Windows 时启动 BrightnessTray";
                item.Click += delegate
                {
                    try { startup.Set(status != StartupState.On); }
                    catch (Exception error)
                    {
                        MessageBox.Show("无法更改开机启动设置。\r\n" + error.Message,
                            "BrightnessTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                };
            }
            catch (Exception error)
            {
                item.Text = "开机启动（无法读取）";
                item.Enabled = false;
                item.ToolTipText = error.Message;
            }
            return item;
        }

        private void PreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Post(delegate { restyle.Stop(); restyle.Start(); });
        }

        private void ScreensChanged(object sender, EventArgs e) { Post(InvalidateDisplays); }

        private void InvalidateDisplays()
        {
            if (closing) return;
            // Cancel the drag before hiding the form. Otherwise losing focus would send
            // its last value to a monitor which may just have been unplugged.
            Present(null);
            popup.Dismiss();
            trayWheel.Stop();
            worker.Send(ActionKind.Clear);
            reconnect.Stop();
            reconnect.Start();
            restyle.Stop();
            restyle.Start();
        }

        private void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Post(InvalidateDisplays);
            if (e.Mode == PowerModes.Suspend) Post(delegate
            {
                reconnect.Stop();
                Present(null);
                popup.Dismiss();
                trayWheel.Stop();
                worker.Send(ActionKind.Clear);
            });
        }

        private void SessionEnding(object sender, SessionEndingEventArgs e) { Post(ExitThread); }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !closing)
            {
                closing = true;
                SystemEvents.UserPreferenceChanged -= PreferencesChanged;
                SystemEvents.DisplaySettingsChanged -= ScreensChanged;
                SystemEvents.PowerModeChanged -= PowerChanged;
                SystemEvents.SessionEnding -= SessionEnding;
                reconnect.Dispose(); restyle.Dispose();
                trayWheel.Dispose();
                tray.Dispose(); menu.Dispose();
                if (trayIcon != null) trayIcon.Dispose();
                worker.Dispose();
                popup.Dispose();
                dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
