using System;
using System.Collections.Generic;

namespace BrightnessTray
{
    // Win32 WHEEL_DELTA = 120. Preserve fractional input from high-resolution
    // wheels, but never carry it across screens, surfaces or precision modes.
    internal sealed class WheelAccumulator
    {
        private int remainder;
        private bool fine;
        private long previous;

        public int Take(int delta, bool precision, long now)
        {
            if (precision != fine || now - previous > 850) Reset();
            previous = now;
            fine = precision;
            int total = remainder + delta;
            remainder = total % 120;
            return total / 120;
        }

        public void Reset() { remainder = 0; }
    }

    // Keep detents in order while a slow display finishes I/O. For example, from
    // 98%, one notch up and one down must land at 95%, not 98%.
    internal sealed class WheelBatch
    {
        private readonly List<int> increments = new List<int>();
        public readonly int? InitialTarget;

        public WheelBatch(int? initialTarget) { InitialTarget = initialTarget; }

        public static int Step(bool fine) { return fine ? 1 : 5; }

        public void Add(int ticks, bool fine)
        {
            int step = Math.Sign(ticks) * Step(fine);
            // At most 100 detents of a single direction have any effect.
            int count = Math.Abs(Math.Max(-100, Math.Min(100, ticks)));
            for (int i = 0; i < count; i++) increments.Add(step);
            if (increments.Count > 256) increments.RemoveRange(0, increments.Count - 256);
        }

        public int Apply(int current, Func<int, int> project)
        {
            int value = InitialTarget.HasValue ? project(InitialTarget.Value) : current;
            foreach (int delta in increments)
            {
                int direction = Math.Sign(delta);
                int raw = Brightness.Clamp(value + delta);
                // Coarse panels can round a 1% or 5% request back to the same
                // level. Walk to the next actual step instead of getting stuck.
                while (raw >= 0 && raw <= 100)
                {
                    int candidate = project(raw);
                    if ((candidate - value) * direction > 0)
                    {
                        value = candidate;
                        break;
                    }
                    raw += direction;
                }
            }
            return value;
        }
    }
}
