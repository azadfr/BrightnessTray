using System;
using System.Drawing;
using System.Windows.Forms;

namespace BrightnessTray
{
    internal sealed class Flyout : Form
    {
        private readonly BrightnessSlider slider = new BrightnessSlider();
        private readonly Button retry = new Button();
        private Font retryFont;
        private Palette colors;
        private int dpi = 96;
        private string title = "屏幕亮度";
        private string heading = "屏幕亮度";
        private string message = "正在检测显示器…";
        private bool available;
        private bool busy = true;

        public event Action Rescan;
        public event Action<int, bool> Adjust;
        public event Action<int, bool> WheelInput;
        public bool Dragging { get { return slider.Dragging; } }

        public Flyout(Palette palette)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            Text = "屏幕亮度";
            TopMost = true;
            DoubleBuffered = true;
            MaximizeBox = MinimizeBox = false;
            SetStyle(ControlStyles.ResizeRedraw, true);
            slider.Visible = false;
            MouseWheel += ReceiveWheel;
            slider.MouseWheel += ReceiveWheel;
            slider.Adjust += delegate(int level, bool final)
            {
                ClearNotice();
                if (Adjust != null) Adjust(level, final);
            };
            retry.FlatStyle = FlatStyle.Flat;
            retry.Text = "重试";
            retry.AccessibleName = "重新检测显示器";
            retry.Visible = false;
            retry.Click += delegate { if (Rescan != null) Rescan(); };
            Controls.Add(slider);
            Controls.Add(retry);
            Apply(palette, 96);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW, hidden from Alt+Tab
                return parameters;
            }
        }

        private int S(int logical) { return Desktop.Scale(logical, dpi); }

        public void Apply(Palette palette, int newDpi)
        {
            colors = palette;
            dpi = newDpi;
            BackColor = colors.Background;
            ClientSize = new Size(S(360), S(96));
            slider.SetBounds(1, S(34), ClientSize.Width - 2, S(56));
            slider.Apply(colors, dpi);
            retry.SetBounds(ClientSize.Width - S(70), S(46), S(54), S(30));
            retry.BackColor = colors.Background;
            retry.ForeColor = colors.Text;
            retry.FlatAppearance.BorderColor = colors.Track;
            Font prior = retryFont;
            retryFont = new Font("Microsoft YaHei UI", S(13), FontStyle.Regular, GraphicsUnit.Pixel);
            retry.Font = retryFont;
            if (prior != null) prior.Dispose();
            Invalidate();
        }

        public void ThemeChanged(Palette palette) { Apply(palette, dpi); }

        private void ReceiveWheel(object sender, MouseEventArgs e)
        {
            if (!Visible || !available || slider.Dragging || WheelInput == null) return;
            // A focused control can receive WM_MOUSEWHEEL even when the pointer
            // is over a different app. Only respond inside this flyout.
            Point screenPoint = ((Control)sender).PointToScreen(e.Location);
            if (!ClientRectangle.Contains(PointToClient(screenPoint))) return;
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null)
            {
                if (handled.Handled) return;
                handled.Handled = true; // do not apply the same detent again on the parent
            }
            WheelInput(e.Delta, (ModifierKeys & Keys.Control) != 0);
        }

        private void ClearNotice()
        {
            if (title == heading) return;
            title = heading;
            AccessibleName = title;
            Invalidate();
        }

        public void PreviewWheel(int change)
        {
            if (!available || slider.Dragging) return;
            ClearNotice();
            slider.SetValue(slider.Percent + change);
        }

        public void Present(ViewState state)
        {
            busy = state == null;
            DisplayInfo target = busy ? null : state.Current;
            available = target != null && target.Percent.HasValue;
            if (!available) slider.CancelDrag();
            title = "屏幕亮度";
            if (target != null && state.Displays.Length > 1)
                title += "   ·   " + target.Name;
            heading = title;
            if (available)
            {
                if (!slider.Dragging) slider.SetValue(target.Percent.Value);
                if (!String.IsNullOrEmpty(state.Notice)) title = state.Notice;
            }
            else
            {
                if (busy) message = "正在检测显示器…";
                else if (target != null)
                    message = String.IsNullOrEmpty(state.Notice) ? target.Hint : state.Notice + "。" + target.Hint;
                else message = state.Notice ?? "未找到可以调节的显示器";
            }
            slider.Enabled = slider.Visible = available;
            retry.Visible = !busy && !available;
            AccessibleName = available ? title : message;
            if (Visible && available) slider.Focus();
            Invalidate();
        }

        public void Open(Point pointer)
        {
            int scale = Desktop.DpiAt(pointer);
            if (dpi != scale) Apply(colors, scale);
            Place(pointer);
            Show();
            // The first Show() may move a per-monitor window to a different DPI.
            if (ClientSize.Width != S(360) || ClientSize.Height != S(96)) Apply(colors, scale);
            Place(pointer);
            Desktop.SetForegroundWindow(Handle);
            Activate();
            if (available) slider.Focus();
            else if (retry.Visible) retry.Focus();
        }

        public void Place(Point pointer)
        {
            Screen screen = Screen.FromPoint(pointer);
            Location = Brightness.PopupPosition(screen.Bounds, screen.WorkingArea, pointer, Size);
        }

        public void Dismiss()
        {
            slider.FinishDrag();
            if (Visible) Hide();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == (Keys.Alt | Keys.F4))
            {
                Dismiss();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Dismiss();
            }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            using (Pen border = new Pen(colors.Border))
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            using (Font font = new Font("Microsoft YaHei UI", S(15), FontStyle.Regular, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, title, font, new Rectangle(S(16), S(7), S(328), S(27)), colors.Text, flags);
            if (!available)
            {
                using (Font font = new Font("Microsoft YaHei UI", S(13), FontStyle.Regular, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, message, font,
                        new Rectangle(S(16), S(38), S(busy ? 326 : 264), S(45)), colors.Muted,
                        TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && retryFont != null) { retryFont.Dispose(); retryFont = null; }
        }
    }
}
