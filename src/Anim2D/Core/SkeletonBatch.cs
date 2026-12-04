using System;
using System.Collections.Generic;
using System.Threading;

namespace Anim2D
{
    /// <summary>
    /// Updates and draws many characters on all the device's cores (a low-tier phone has four, a mid-tier one eight), with a
    /// pool of worker threads made once - nothing is allocated per frame. Draw order stays the list's order. Game callbacks
    /// (animation events, starts, ends) are not called on the workers: they are sent on the calling thread when the batch is
    /// done. Characters run by a <see cref="StateMachineInstance"/> are updated by the machine, not by the batch. In a browser
    /// (no threads) or on a one-core device the batch simply works on the calling thread.
    /// </summary>
    public sealed class SkeletonBatch : IDisposable
    {
        readonly Thread[] _threads;
        readonly DrawList[] _lists;
        readonly ManualResetEventSlim[] _go;
        readonly CountdownEvent _done;
        volatile bool _quit;
        // the job of the moment
        IReadOnlyList<SkeletonInstance>? _items;
        float _dt;
        bool _draw, _world;
        int _next;

        /// <summary>The number of threads that work (the calling thread included).</summary>
        public int Threads => _threads.Length + 1;

        /// <param name="threads">How many threads in all (0: as many as the device has cores, up to 8).</param>
        public SkeletonBatch(int threads = 0)
        {
            int workers = OperatingSystem.IsBrowser() ? 0 : Math.Clamp((threads > 0 ? threads : Environment.ProcessorCount) - 1, 0, 7);
            _threads = new Thread[workers];
            _lists = new DrawList[workers + 1];
            _go = new ManualResetEventSlim[workers];
            _done = new CountdownEvent(Math.Max(1, workers));
            for (int i = 0; i <= workers; i++) _lists[i] = new DrawList();
            for (int i = 0; i < workers; i++)
            {
                int w = i;
                _go[i] = new ManualResetEventSlim(false);
                _threads[i] = new Thread(() => Work(w + 1)) { IsBackground = true, Name = "Anim2D batch " + (w + 1) };
                _threads[i].Start();
            }
        }

        /// <summary>Advances each character's animations by <paramref name="delta"/> and computes its world transforms.</summary>
        public void Update(IReadOnlyList<SkeletonInstance> items, float delta)
        {
            _items = items; _dt = delta; _draw = false;
            Run();
            SendNotes(items);
        }

        /// <summary>
        /// Adds the characters to <paramref name="target"/> in list order (world transforms first when
        /// <paramref name="updateWorld"/>), each thread filling its own list for a part of them.
        /// </summary>
        public void Draw(IReadOnlyList<SkeletonInstance> items, DrawList target, bool updateWorld = false)
        {
            _items = items; _draw = true; _world = updateWorld;
            var s63 = _lists.AsSpan();
            for (int i63 = 0; i63 < s63.Length; i63++)
            {
                var l = s63[i63];
                l.Clear();
                l.PixelsPerUnit = target.PixelsPerUnit;
                l.StaticShapes = target.StaticShapes;
                l.CopyProjection(target);
                l.CopyView(target);
            }
            Run();
            var s72 = _lists.AsSpan();
            for (int i72 = 0; i72 < s72.Length; i72++) { var l = s72[i72]; target.Append(l); }
            SendNotes(items);
        }

        void Run()
        {
            // this thread takes a share too: its notes wait with the workers' so all are sent in list order
            bool held = TrackPlayer.HoldNotes;
            TrackPlayer.HoldNotes = true;
            try
            {
                Interlocked.Exchange(ref _next, 0);
                if (_threads.Length == 0) { Part(0); return; }
                _done.Reset(_threads.Length);
                var s86 = _go.AsSpan();
                for (int i86 = 0; i86 < s86.Length; i86++) { var g = s86[i86]; g.Set(); }
                Part(0);
                _done.Wait();
            }
            finally { TrackPlayer.HoldNotes = held; }
        }

        void Work(int index)
        {
            TrackPlayer.HoldNotes = true;
            var go = _go[index - 1];
            while (true)
            {
                go.Wait();
                go.Reset();
                if (_quit) return;
                try { Part(index); }
                finally { _done.Signal(); }
            }
        }

        /// <summary>One thread's share: drawing takes an even, contiguous part (order kept); updating takes small chunks as they come.</summary>
        void Part(int index)
        {
            var items = _items!;
            int n = items.Count;
            if (_draw)
            {
                int parts = _lists.Length, from = n * index / parts, to = n * (index + 1) / parts;
                var list = _lists[index];
                for (int i = from; i < to; i++)
                {
                    if (_world) items[i].UpdateWorldTransform();
                    list.Add(items[i]);
                }
                return;
            }
            const int chunk = 4;
            while (true)
            {
                int start = Interlocked.Add(ref _next, chunk) - chunk;
                if (start >= n) return;
                for (int i = start; i < Math.Min(n, start + chunk); i++)
                {
                    items[i].Animate(_dt);
                    items[i].UpdateWorldTransform();
                }
            }
        }

        /// <summary>Notes kept on the workers, sent on this thread: each character's, and its nested parts' (in order).</summary>
        static void SendNotes(IReadOnlyList<SkeletonInstance> items)
        {
            for (int i = 0; i < items.Count; i++) Send(items[i]);
            static void Send(SkeletonInstance s)
            {
                s.Tracks.SendNotes();
                var s143 = s.Slots.AsSpan();
                for (int i143 = 0; i143 < s143.Length; i143++)
                {
                    var slot = s143[i143];
                    if (slot.Part is { } p) Send(p.Skeleton);
                    var s146 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(slot.Repeats);
                    for (int i146 = 0; i146 < s146.Length; i146++) { var r = s146[i146]; Send(r.Skeleton); }
                }
            }
        }

        public void Dispose()
        {
            _quit = true;
            var s154 = _go.AsSpan();
            for (int i154 = 0; i154 < s154.Length; i154++) { var g = s154[i154]; g.Set(); }
            var s155 = _threads.AsSpan();
            for (int i155 = 0; i155 < s155.Length; i155++) { var t = s155[i155]; t.Join(); }
            var s156 = _go.AsSpan();
            for (int i156 = 0; i156 < s156.Length; i156++) { var g = s156[i156]; g.Dispose(); }
            _done.Dispose();
        }
    }
}
