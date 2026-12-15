using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BrightnessTray
{
    internal sealed class Palette
    {
        public readonly Color Background, Text, Track, Accent, Border, Muted;
        public readonly bool WhiteIcon;

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetColorizationColor(out uint color, out bool opaque);

        public static Palette Current()
        {
            bool light = false;
            Color accent = Color.FromArgb(0, 120, 215);
            try
            {
                const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                bool colored = Convert.ToInt32(Registry.GetValue(key, "ColorPrevalence", 0)) == 1;
                light = !colored && Convert.ToInt32(Registry.GetValue(key, "SystemUsesLightTheme", 0)) == 1;
                uint argb;
                bool opaque;
                if (DwmGetColorizationColor(out argb, out opaque) == 0)
                    accent = Color.FromArgb(255, Color.FromArgb(unchecked((int)argb)));
            }
            catch (Exception) { /* The default Windows colors still work in locked-down profiles. */ }
            return new Palette(light, accent, SystemInformation.HighContrast);
        }

        public Palette(bool light, Color accent, bool highContrast)
        {
            if (highContrast)
            {
                Background = SystemColors.Window; Text = SystemColors.WindowText;
                Track = SystemColors.GrayText; Accent = SystemColors.Highlight;
                Border = Text; Muted = Text;
                WhiteIcon = Background.GetBrightness() < .5f;
                return;
            }
            WhiteIcon = !light;
            Background = light ? Color.FromArgb(245,245,245) : Color.FromArgb(42,42,42);
            Text = light ? Color.FromArgb(24,24,24) : Color.White;
            Track = light ? Color.FromArgb(148,148,148) : Color.FromArgb(144,144,144);
            Border = light ? Color.FromArgb(199,199,199) : Color.FromArgb(76,76,76);
            Muted = light ? Color.FromArgb(70,70,70) : Color.FromArgb(218,218,218);
            float luma = (.2126f * accent.R + .7152f * accent.G + .0722f * accent.B) / 255;
            Color tint = light ? Color.Black : Color.White;
            float blend = light ? Math.Max(0, (luma - .48f) / Math.Max(.01f, luma))
                                : Math.Max(.12f, (.58f - luma) / Math.Max(.01f, 1f - luma));
            Accent = Color.FromArgb((int)(accent.R + (tint.R - accent.R) * blend),
                                    (int)(accent.G + (tint.G - accent.G) * blend),
                                    (int)(accent.B + (tint.B - accent.B) * blend));
        }

        public Icon LoadIcon(int pixels)
        {
            string resource = WhiteIcon ? "Sun.White.ico" : "Sun.Black.ico";
            using (Stream input = typeof(Palette).Assembly.GetManifestResourceStream(resource))
            {
                if (input == null) throw new InvalidDataException(resource);
                using (Icon icon = new Icon(input, pixels, pixels))
                    return (Icon)icon.Clone();
            }
        }
    }

    internal static class Desktop
    {
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint fallback);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int mode, out uint dx, out uint dy);

        public static int DpiAt(Point point)
        {
            uint dx, dy;
            if (GetDpiForMonitor(MonitorFromPoint(point, 2), 0, out dx, out dy) == 0 && dx >= 96 && dx <= 768)
                return (int)dx;
            return 96;
        }

        public static int Scale(int logical, int dpi) { return (int)Math.Round(logical * dpi / 96.0); }
    }
}
