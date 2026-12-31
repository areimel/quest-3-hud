using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace Hud
{
    /// <summary>
    /// Appends lines to one file from a background thread, about once a second and on
    /// <see cref="Flush"/>. A file that cannot be opened or written sets <see cref="Problem"/>, and
    /// lines are dropped from then on. Nothing here touches Unity, so any thread may call it.
    /// </summary>
    public sealed class FileLogSink : IDisposable
    {
        const int WakeMs = 1000;
        /// <summary>How long a caller waits for the disk, so that a dead one cannot hang the app.</summary>
        const int TimeoutMs = 2000;

        static readonly Encoding Utf8 = new UTF8Encoding(false);

        readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly FileStream stream;
        readonly Thread thread;
        long bytes;
        long flushAsked, flushDone;     // guarded by gate
        bool exited;                    // guarded by gate
        volatile bool problem, stopping;

        public FileLogSink(string path)
        {
            try
            {
                stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                bytes = stream.Length;
            }
            catch (Exception)
            {
                // Whatever the reason, the app runs on without a file.
                problem = true;
                return;
            }
            thread = new Thread(Run) { IsBackground = true, Name = "HUD log" };
            thread.Start();
        }

        /// <summary>The size of the file once everything accepted so far has been written.</summary>
        public long Bytes { get { return Interlocked.Read(ref bytes); } }

        public bool Problem { get { return problem; } }

        public void Enqueue(string line)
        {
            if (problem || stopping) return;
            Interlocked.Add(ref bytes, Utf8.GetByteCount(line) + 1);
            queue.Enqueue(line);
        }

        /// <summary>Returns once everything queued before the call is on disk, or the wait times out.</summary>
        public void Flush()
        {
            if (thread == null || stopping) return;
            var waited = Stopwatch.StartNew();
            lock (gate)
            {
                long mine = ++flushAsked;
                wake.Set();
                while (flushDone < mine && !exited)
                {
                    int left = TimeoutMs - (int)waited.ElapsedMilliseconds;
                    if (left <= 0 || !Monitor.Wait(gate, left)) return;
                }
            }
        }

        public void Dispose()
        {
            if (thread == null || stopping) return;
            stopping = true;
            wake.Set();
            // The thread writes what is left and closes the file.
            if (thread.Join(TimeoutMs)) wake.Dispose();
        }

        void Run()
        {
            try
            {
                bool last;
                do
                {
                    wake.WaitOne(WakeMs);
                    last = stopping;
                    long asked;
                    lock (gate) asked = flushAsked;
                    Drain();
                    lock (gate)
                    {
                        flushDone = asked;
                        Monitor.PulseAll(gate);
                    }
                }
                while (!last);
            }
            finally
            {
                try { stream.Dispose(); }
                catch (Exception) { problem = true; }
                lock (gate)
                {
                    exited = true;
                    Monitor.PulseAll(gate);
                }
            }
        }

        void Drain()
        {
            // Only what is here now, so that a busy logger cannot keep a Flush waiting.
            int count = queue.Count;
            if (count == 0) return;
            try
            {
                string line;
                while (count-- > 0 && queue.TryDequeue(out line))
                {
                    if (problem) continue;
                    byte[] data = Utf8.GetBytes(line + "\n");
                    stream.Write(data, 0, data.Length);
                }
                if (!problem) stream.Flush(true);
            }
            catch (Exception)
            {
                // A full or vanished disk: stop trying.
                problem = true;
            }
        }
    }
}
