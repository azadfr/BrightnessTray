using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace BrightnessTray
{
    internal enum ActionKind { Scan, Read, Preview, Commit, Clear, Wheel }
    internal sealed class Request
    {
        public readonly ActionKind Kind;
        public readonly string Id;
        public readonly int Percent;
        public readonly WheelBatch Wheel;
        public Request(ActionKind kind, string id, int percent)
        {
            Kind = kind; Id = id; Percent = percent;
        }

        public Request(string id, int? initialTarget)
        {
            Kind = ActionKind.Wheel;
            Id = id;
            Wheel = new WheelBatch(initialTarget);
        }
    }

    // All access to this mailbox is serialized by the owner's gate. There is at most
    // one pending action. Refreshing the UI must never discard an unsent final write.
    internal sealed class Mailbox
    {
        public const int Interval = 80;
        private Request pending;
        private long nextPreview;
        public long Version { get; private set; }

        public void Scroll(string id, int ticks, bool fine)
        {
            if (ticks == 0) return;
            if (pending != null && (pending.Kind == ActionKind.Scan || pending.Kind == ActionKind.Clear))
                return;
            if (pending == null || pending.Kind != ActionKind.Wheel || pending.Id != id)
            {
                int? initial = null;
                if (pending != null && pending.Id == id &&
                    (pending.Kind == ActionKind.Commit || pending.Kind == ActionKind.Preview))
                    initial = pending.Percent;
                pending = new Request(id, initial);
            }
            pending.Wheel.Add(ticks, fine);
            Version++;
        }

        public void Offer(Request request)
        {
            if (pending != null)
            {
                if (request.Kind == ActionKind.Read) return;
                if ((pending.Kind == ActionKind.Scan || pending.Kind == ActionKind.Clear) &&
                    request.Kind != ActionKind.Scan && request.Kind != ActionKind.Clear) return;
            }
            if (request.Kind == ActionKind.Scan || request.Kind == ActionKind.Clear)
                nextPreview = 0;
            pending = request;
            Version++;
        }

        public Request Take(long now, out int wait)
        {
            wait = Timeout.Infinite;
            if (pending == null) return null;
            if ((pending.Kind == ActionKind.Preview || pending.Kind == ActionKind.Wheel) && now < nextPreview)
            {
                wait = (int)(nextPreview - now);
                return null;
            }
            Request request = pending;
            pending = null;
            if (request.Kind == ActionKind.Preview || request.Kind == ActionKind.Commit || request.Kind == ActionKind.Wheel)
                nextPreview = now + Interval;
            return request;
        }
    }

    internal sealed class DisplayWorker : IDisposable
    {
        private readonly object gate = new object();
        private readonly Mailbox inbox = new Mailbox();
        private readonly Thread thread;
        private readonly Action<Action> post;
        private readonly Action<ViewState> update;
        private readonly Func<List<Device>> discover;
        private bool stopped;
        private DeviceSet current;

        public DisplayWorker(Func<List<Device>> discover, Action<Action> post, Action<ViewState> update)
        {
            this.discover = discover; this.post = post; this.update = update;
            thread = new Thread(Run);
            thread.Name = "BrightnessTray.Displays";
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Send(ActionKind kind, string id = null, int percent = 0)
        {
            lock (gate)
            {
                if (stopped) return;
                inbox.Offer(new Request(kind, id, percent));
                Monitor.Pulse(gate);
            }
        }

        public void Scroll(string id, int ticks, bool fine)
        {
            lock (gate)
            {
                if (stopped) return;
                inbox.Scroll(id, ticks, fine);
                Monitor.Pulse(gate);
            }
        }

        private void Run()
        {
            Stopwatch clock = Stopwatch.StartNew();
            try
            {
                for (;;)
                {
                    long version;
                    Request request;
                    lock (gate)
                    {
                        while (true)
                        {
                            if (stopped) return;
                            int wait;
                            request = inbox.Take(clock.ElapsedMilliseconds, out wait);
                            if (request != null) break;
                            Monitor.Wait(gate, wait);
                        }
                        version = inbox.Version;
                    }

                    ViewState result;
                    try { result = Execute(request); }
                    catch (Exception error)
                    {
                        Trace.WriteLine(error);
                        result = new ViewState(new DisplayInfo[0], null, "检测失败，请重新检测显示器");
                    }
                    if (result != null) Publish(version, result);
                }
            }
            finally { Clear(); }
        }

        private ViewState Execute(Request request)
        {
            if (request.Kind == ActionKind.Scan)
            {
                Clear();
                List<Device> found = discover();
                try { current = new DeviceSet(found, request.Id); }
                catch
                {
                    foreach (Device item in found) item.Dispose();
                    throw;
                }
                return current.Snapshot(null);
            }
            if (request.Kind == ActionKind.Clear) { Clear(); return null; }
            if (current == null) return null;
            if (request.Kind == ActionKind.Read) return current.Read();
            if (request.Kind == ActionKind.Wheel) return current.Scroll(request.Id, request.Wheel);
            return current.Set(request.Id, request.Percent, request.Kind == ActionKind.Commit);
        }

        private void Publish(long version, ViewState state)
        {
            post(delegate
            {
                // A delayed result must not move the slider under the pointer or
                // resurrect a screen removed since the driver call started.
                lock (gate)
                {
                    if (stopped || inbox.Version != version) return;
                }
                update(state);
            });
        }

        private void Clear()
        {
            if (current != null) current.Dispose();
            current = null;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (stopped) return;
                stopped = true;
                Monitor.Pulse(gate);
            }
            // A defective DDC driver must not block application exit indefinitely.
            thread.Join(700);
        }
    }
}
