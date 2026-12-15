using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace BrightnessTray
{
    // Devices, including their native handles, belong exclusively to the worker thread.
    internal abstract class Device : IDisposable
    {
        public readonly string Id, Name, Hint;
        public readonly bool Primary;
        protected Device(string id, string name, bool primary, string hint)
        {
            Id = id; Name = name; Primary = primary; Hint = hint;
        }

        public abstract int Read();
        public abstract void Write(int percent);
        public virtual int Expected(int percent) { return Brightness.Clamp(percent); }
        public virtual void Dispose() { }

        public DisplayInfo Describe()
        {
            int? level = null;
            try
            {
                int value = Read();
                if (value >= 0 && value <= 100) level = value;
            }
            catch (Exception error) { Trace.WriteLine(error); }
            return new DisplayInfo(Id, Name, Primary, level, Hint);
        }
    }

    internal sealed class UnavailableDevice : Device
    {
        public UnavailableDevice(string id, string name, bool primary, string reason)
            : base(id, name, primary, reason) { }
        public override int Read() { return -1; }
        public override void Write(int percent) { throw new InvalidOperationException(Hint); }
    }

    internal sealed class DeviceSet : IDisposable
    {
        private readonly List<Device> devices;
        private readonly DisplayInfo[] info;
        private readonly int selected;
        private int? lastPreview;

        public DeviceSet(List<Device> devices, string desired)
        {
            this.devices = devices;
            info = devices.ConvertAll(d => d.Describe()).ToArray();
            selected = ViewState.Choose(info, desired);
        }

        public ViewState Snapshot(string notice)
        {
            return new ViewState((DisplayInfo[])info.Clone(), selected < 0 ? null : info[selected], notice);
        }

        public ViewState Read()
        {
            if (selected >= 0) info[selected] = devices[selected].Describe();
            lastPreview = null;
            return Snapshot(null);
        }

        public ViewState Scroll(string id, WheelBatch wheel)
        {
            if (selected < 0 || id != devices[selected].Id) return Snapshot(null);
            // The tray may have been idle while the user changed brightness with
            // laptop keys. Never add relative movement to an old tooltip value.
            Device target = devices[selected];
            DisplayInfo actual = target.Describe();
            info[selected] = actual;
            lastPreview = null;
            if (!actual.Percent.HasValue) return Snapshot("暂时无法读取亮度");
            int next = wheel.Apply(actual.Percent.Value, target.Expected);
            if (next == actual.Percent.Value) return Snapshot(null);
            return Set(id, next, true);
        }

        // Neither a transport error nor a successful call proves the hardware state.
        // Always verify a commit, including a commit of the last drag preview.
        public ViewState Set(string id, int percent, bool final)
        {
            if (selected < 0 || id != devices[selected].Id || !info[selected].Percent.HasValue)
                return Snapshot(null);
            Device target = devices[selected];
            int before = info[selected].Percent.Value;
            int expected = Brightness.Clamp(percent);
            try
            {
                expected = target.Expected(percent);
                if (lastPreview != expected)
                {
                    target.Write(percent);
                    lastPreview = expected;
                }
            }
            catch (Exception error)
            {
                Trace.WriteLine(error);
                lastPreview = null;
            }
            // A transient preview error must not interrupt a drag or replace its title.
            if (!final) return null;

            lastPreview = null;
            DisplayInfo result = Verify(target, expected);
            info[selected] = result;
            return Snapshot(Notice(before, expected, result.Percent));
        }

        private static readonly int[] ReadDelays = { 45, 110, 200 };

        private static DisplayInfo Verify(Device target, int expected)
        {
            DisplayInfo latest = null;
            foreach (int delay in ReadDelays)
            {
                Thread.Sleep(delay); // worker thread only
                DisplayInfo sample = target.Describe();
                if (sample.Percent == expected) return sample;
                if (latest == null || sample.Percent.HasValue) latest = sample;
            }
            return latest;
        }

        internal static string Notice(int before, int expected, int? actual)
        {
            if (!actual.HasValue) return "暂时无法读取亮度";
            if (actual.Value == expected) return null;
            if (actual.Value == before) return "亮度未改变，请重试";
            // A device may round to a neighboring percentage. A real change by
            // one step is different from a rejected one-point fine adjustment.
            if (Math.Abs(actual.Value - expected) <= 1) return null;
            return "已显示屏幕实际亮度";
        }

        public void Dispose()
        {
            foreach (Device device in devices) device.Dispose();
            devices.Clear();
        }
    }
}
