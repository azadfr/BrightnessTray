using System;
using System.Collections.Generic;
using System.Drawing;

namespace BrightnessTray
{
    internal static class Brightness
    {
        public static int Clamp(int value)
        {
            return Math.Max(0, Math.Min(100, value));
        }

        public static int Nearest(int percent, byte[] levels)
        {
            percent = Clamp(percent);
            if (levels == null || levels.Length == 0) return percent;
            int best = -1;
            foreach (byte value in levels)
            {
                if (value > 100) continue;
                int distance = Math.Abs(value - percent);
                if (best < 0 || distance < Math.Abs(best - percent)
                    || (distance == Math.Abs(best - percent) && value > best))
                    best = value;
            }
            if (best < 0) throw new InvalidOperationException("屏幕未提供有效的亮度档位。");
            return best;
        }

        // Do not assume a DDC brightness range of 0..100. Widen before multiplying.
        public static uint ToRaw(int percent, uint min, uint max)
        {
            if (min >= max) throw new ArgumentOutOfRangeException("max");
            return min + (uint)(((long)Clamp(percent) * (max - min) + 50L) / 100L);
        }

        public static int ToPercent(uint value, uint min, uint max)
        {
            if (min >= max || value < min || value > max)
                throw new ArgumentOutOfRangeException("value");
            return (int)(((long)(value - min) * 100L + (max - min) / 2L) / (max - min));
        }

        public static int FromPointer(int x, int start, int end)
        {
            if (end <= start || x <= start) return 0;
            if (x >= end) return 100;
            return ToPercent((uint)(x - start), 0, (uint)(end - start));
        }

        public static Point PopupPosition(Rectangle bounds, Rectangle work, Point pointer, Size popup)
        {
            int x = pointer.X - popup.Width / 2;
            int y = pointer.Y - popup.Height / 2;
            // A working area can have several excluded edges (e.g. a dock and taskbar).
            if (pointer.X < work.Left) x = work.Left;
            else if (pointer.X >= work.Right) x = work.Right - popup.Width;
            else if (pointer.Y < work.Top) y = work.Top;
            else if (pointer.Y >= work.Bottom) y = work.Bottom - popup.Height;
            else
            {
                // Hidden icons flyout or auto-hidden taskbar. Pick the nearest screen edge.
                int vertical = Math.Min(pointer.Y - bounds.Top, bounds.Bottom - pointer.Y);
                int horizontal = Math.Min(pointer.X - bounds.Left, bounds.Right - pointer.X);
                if (horizontal < vertical)
                    x = pointer.X < bounds.Left + bounds.Width / 2 ? work.Left : work.Right - popup.Width;
                else
                    y = pointer.Y < bounds.Top + bounds.Height / 2 ? work.Top : work.Bottom - popup.Height;
            }
            return new Point(Math.Max(work.Left, Math.Min(x, work.Right - popup.Width)),
                             Math.Max(work.Top, Math.Min(y, work.Bottom - popup.Height)));
        }

        // Map \\?\DISPLAY#vendor#instance#{GUID} to DISPLAY\vendor\instance.
        public static string InterfaceKey(string devicePath)
        {
            if (String.IsNullOrWhiteSpace(devicePath)) return "";
            string[] parts = devicePath.Split('#');
            if (parts.Length < 3 || String.IsNullOrEmpty(parts[1]) || String.IsNullOrEmpty(parts[2])
                || !parts[0].EndsWith(@"\DISPLAY", StringComparison.OrdinalIgnoreCase)) return "";
            return (@"DISPLAY\" + parts[1] + @"\" + parts[2]).ToUpperInvariant();
        }

        public static string WmiKey(string instance)
        {
            if (String.IsNullOrWhiteSpace(instance)) return "";
            int index = instance.LastIndexOf('_');
            int suffix;
            if (index > instance.LastIndexOf('\\') && index > 0 &&
                Int32.TryParse(instance.Substring(index + 1), out suffix))
                instance = instance.Substring(0, index);
            return instance.ToUpperInvariant();
        }
    }

    // Only plain, immutable descriptions cross from the hardware thread to the UI.
    internal sealed class DisplayInfo
    {
        public readonly string Id, Name, Hint;
        public readonly bool Primary;
        public readonly int? Percent;
        public DisplayInfo(string id, string name, bool primary, int? percent, string hint)
        {
            Id = id; Name = name; Primary = primary; Percent = percent; Hint = hint;
        }
    }

    internal sealed class ViewState
    {
        public readonly DisplayInfo[] Displays;
        public readonly DisplayInfo Current;
        public readonly string Notice;
        public ViewState(DisplayInfo[] displays, DisplayInfo current, string notice)
        {
            Displays = displays; Current = current; Notice = notice;
        }

        public static int Choose(IList<DisplayInfo> displays, string desired)
        {
            int first = -1, main = -1;
            for (int i = 0; i < displays.Count; i++)
            {
                DisplayInfo item = displays[i];
                if (!item.Percent.HasValue) continue;
                if (item.Id == desired) return i;
                if (first < 0) first = i;
                if (item.Primary && main < 0) main = i;
            }
            if (main >= 0) return main;
            if (first >= 0) return first;
            return displays.Count == 0 ? -1 : 0;
        }
    }
}
