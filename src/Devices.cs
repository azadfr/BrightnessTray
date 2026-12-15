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

        // A preview never updates the displayed thumb. On release, verify the actual
        // value even when the same target has already been sent during the drag.
        public ViewState Set(string id, int percent, bool final)
        {
            if (selected < 0 || id != devices[selected].Id || !info[selected].Percent.HasValue)
                return Snapshot(null);
            Device target = devices[selected];
            bool failed = false;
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
                failed = true;
            }
            if (!final && !failed) return null;

            lastPreview = null;
            // Give the driver time to reflect the write. Retry one stale read only.
            if (!failed) Thread.Sleep(45);
            DisplayInfo result = target.Describe();
            if (!failed && result.Percent != expected)
            {
                Thread.Sleep(110);
                result = target.Describe();
            }
            info[selected] = result;
            string notice = null;
            if (!result.Percent.HasValue) notice = "暂时无法读取亮度";
            else if (failed) notice = "调节失败，已显示实际亮度";
            else if (result.Percent != expected) notice = "已显示屏幕实际亮度";
            return Snapshot(notice);
        }

        public void Dispose()
        {
            foreach (Device device in devices) device.Dispose();
            devices.Clear();
        }
    }
}
