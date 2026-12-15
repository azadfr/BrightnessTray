using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BrightnessTray
{
    internal sealed class BrightnessSlider : Control
    {
        private int dpi = 96;
        private int value;
        private bool dragging, hovered;
        private Palette colors;
        private Icon sun;
        public event Action<int, bool> Adjust;
        public bool Dragging { get { return dragging; } }
        public int Percent { get { return value; } }
        private int S(int n) { return Desktop.Scale(n, dpi); }
        private int Start { get { return S(54); } }
        private int End { get { return Width - S(70); } }
        private Rectangle TouchArea { get { return new Rectangle(Start - S(9), 0, End - Start + S(18), Height); } }

        public BrightnessSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            AccessibleName = "屏幕亮度";
            AccessibleRole = AccessibleRole.Slider;
            AccessibleDescription = "滚轮每格调节五个百分点，按住 Ctrl 每格调节一个百分点，也可用方向键调节";
            TabStop = true;
        }

        public void Apply(Palette palette, int newDpi)
        {
            colors = palette;
            dpi = newDpi;
            BackColor = palette.Background;
            Icon old = sun;
            sun = colors.LoadIcon(S(24));
            if (old != null) old.Dispose();
            Invalidate();
        }

        public void SetValue(int amount)
        {
            value = Brightness.Clamp(amount);
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }

        public void CancelDrag()
        {
            dragging = false;
            if (Capture) Capture = false;
            hovered = false;
            Cursor = Cursors.Default;
        }

        public void FinishDrag()
        {
            if (!dragging) return;
            CancelDrag();
            Send(value, true);
        }

        private void Send(int amount, bool final)
        {
            if (!Enabled || (!final && value == amount)) return;
            SetValue(amount);
            if (Adjust != null) Adjust(value, final);
        }

        private int ValueAt(int x) { return Brightness.FromPointer(x, Start, End); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !TouchArea.Contains(e.Location)) return;
            Focus();
            dragging = true;
            Capture = true;
            Send(ValueAt(e.X), false);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hot = TouchArea.Contains(e.Location);
            if (hot != hovered)
            {
                hovered = hot;
                Cursor = hot ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            if (dragging) Send(ValueAt(e.X), false);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging && e.Button == MouseButtons.Left)
            {
                dragging = false;
                Capture = false;
                Send(ValueAt(e.X), true);
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) FinishDrag();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Left:
                case Keys.Down: Send(value - 1, true); return true;
                case Keys.Right:
                case Keys.Up: Send(value + 1, true); return true;
                case Keys.PageDown: Send(value - 10, true); return true;
                case Keys.PageUp: Send(value + 10, true); return true;
                case Keys.Home: Send(0, true); return true;
                case Keys.End: Send(100, true); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (colors == null || End <= Start) return;
            Graphics g = e.Graphics;
            int y = Height / 2;
            int center = Start + (int)Math.Round((End - Start) * value / 100.0);
            int thickness = S(2);
            int thumbWidth = S(8);
            int thumbHeight = S(24);
            g.DrawIcon(sun, new Rectangle(S(15), y - S(12), S(24), S(24)));
            using (SolidBrush rest = new SolidBrush(colors.Track))
            using (SolidBrush active = new SolidBrush(colors.Accent))
            using (SolidBrush thumb = new SolidBrush(dragging || hovered ? colors.Text : colors.Accent))
            {
                g.FillRectangle(rest, Start, y - thickness / 2, End - Start, thickness);
                g.FillRectangle(active, Start, y - thickness / 2, center - Start, thickness);
                int x = center - thumbWidth / 2, top = y - thumbHeight / 2;
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddArc(x, top, thumbWidth, thumbWidth, 180, 180);
                    path.AddArc(x, top + thumbHeight - thumbWidth, thumbWidth, thumbWidth, 0, 180);
                    path.CloseFigure();
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(thumb, path);
                    g.SmoothingMode = SmoothingMode.None;
                }
            }
            using (Font font = new Font("Segoe UI", S(18), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(g, value.ToString() + "%", font,
                    new Rectangle(End + S(4), 0, Width - End - S(17), Height), colors.Text,
                    TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(TouchArea, -1, -S(6)), colors.Text, colors.Background);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SliderAccessibility(this);
        }

        private sealed class SliderAccessibility : ControlAccessibleObject
        {
            private readonly BrightnessSlider slider;
            public SliderAccessibility(BrightnessSlider slider) : base(slider) { this.slider = slider; }
            public override string Value
            {
                get { return slider.value.ToString() + "%"; }
                set
                {
                    int requested;
                    if (Int32.TryParse((value ?? "").TrimEnd('%'), out requested))
                        slider.Send(requested, true);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && sun != null) { sun.Dispose(); sun = null; }
            base.Dispose(disposing);
        }
    }
}
