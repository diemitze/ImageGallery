using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace ImageGallery
{
    internal readonly record struct ImageKey(string File, bool Full);

    // Workers exist only while there is something to decode. Holds no game objects.
    internal sealed class Loader
    {
        private const int MaxWorkers = 3;

        public readonly ConcurrentQueue<(ImageKey Key, Pixels Pixels)> Done = new ConcurrentQueue<(ImageKey, Pixels)>();

        private readonly object _lock = new object();
        private readonly Queue<ImageKey> _waiting = new Queue<ImageKey>();
        private readonly HashSet<ImageKey> _busy = new HashSet<ImageKey>();
        private int _workers;
        private bool _stopped;

        // replaces whatever was still waiting, first entry is decoded first
        public void Request(List<ImageKey> wanted)
        {
            lock (_lock)
            {
                _waiting.Clear();
                foreach (var key in wanted)
                    if (!_busy.Contains(key)) _waiting.Enqueue(key);

                while (_workers < Math.Min(MaxWorkers, _waiting.Count))
                {
                    _workers++;
                    Task.Run(Work);
                }
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                _stopped = true;
                _waiting.Clear();
                while (Done.TryDequeue(out _)) { }
            }
        }

        private void Work()
        {
            while (true)
            {
                ImageKey key;
                lock (_lock)
                {
                    if (_stopped || _waiting.Count == 0) { _workers--; return; }
                    key = _waiting.Dequeue();
                    _busy.Add(key);
                }

                Pixels pixels = null;
                try
                {
                    pixels = key.Full ? Native.Load(key.File, 1920, 1080) : ThumbCache.Load(key.File);
                }
                catch (Exception e) { Plugin.Logger.LogWarning($"{Path.GetFileName(key.File)}: {e.Message}"); }

                lock (_lock)
                {
                    _busy.Remove(key);
                    if (!_stopped && pixels != null) Done.Enqueue((key, pixels));
                }
            }
        }
    }
}
