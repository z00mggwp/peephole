using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Peephole
{
    /// <summary>Tells when Windows writes something down. Between that it sleeps and costs nothing.</summary>
    public sealed class Watcher : IDisposable
    {
        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, int filter, SafeWaitHandle handle, bool async);

        /// <summary>
        /// Watches one key. Windows makes the notes only when a program first uses something,
        /// so as long as they are missing, this waits at the nearest key above them.
        /// </summary>
        private sealed class Place : IDisposable
        {
            private readonly RegistryKey root;
            private readonly string path;
            private RegistryKey key;
            private string at;
            public readonly AutoResetEvent Changed = new AutoResetEvent(false);

            public Place(RegistryKey root, string path)
            {
                this.root = root;
                this.path = path;
            }

            public void Wait()
            {
                // Again when a deeper key has come up between looking and waiting, or when this one was just deleted
                for (int i = 0; i < 20; i++)
                {
                    string nearest = Nearest();
                    if (nearest == null) return;
                    if (key == null || nearest != at)
                    {
                        Close();
                        key = Open(nearest);
                        at = nearest;
                    }
                    if (key == null) continue;
                    const int nameOrValue = 1 | 4;
                    if (RegNotifyChangeKeyValue(key.Handle, at == path, nameOrValue, Changed.SafeWaitHandle, true) != 0) Close();
                    else if (Nearest() == at) return;
                }
            }

            private string Nearest()
            {
                for (string p = path; ; p = p.Substring(0, p.LastIndexOf('\\')))
                {
                    using (var k = Open(p)) if (k != null) return p;
                    if (!p.Contains("\\")) return null;
                }
            }

            private RegistryKey Open(string name)
            {
                try { return root.OpenSubKey(name); }
                catch (System.Security.SecurityException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
                catch (System.IO.IOException) { return null; }
            }

            private void Close()
            {
                if (key != null) key.Dispose();
                key = null;
            }

            public void Dispose()
            {
                Close();
                Changed.Dispose();
            }
        }

        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Thread thread;

        public Watcher(string path, RegistryKey[] roots, Action changed)
        {
            var ready = new ManualResetEvent(false);
            thread = new Thread(() =>
            {
                // A request ends together with the thread that made it, so all of them are made here
                var places = roots.Select(r => new Place(r, path)).ToArray();
                var all = new WaitHandle[] { stop }.Concat(places.Select(p => p.Changed)).ToArray();
                foreach (var p in places) p.Wait();
                ready.Set();
                while (true)
                {
                    // Once in a while without a message too: a program can crash, and Windows does not write that down
                    int which = WaitHandle.WaitAny(all, 20000);
                    if (which == 0) break;
                    if (which != WaitHandle.WaitTimeout)
                    {
                        places[which - 1].Wait();
                        // Start and end are two values, so wait for both
                        if (stop.WaitOne(60)) break;
                    }
                    changed();
                }
                foreach (var p in places) p.Dispose();
            }) { IsBackground = true, Name = "Watcher" };
            thread.Start();
            ready.WaitOne();
        }

        public void Dispose()
        {
            stop.Set();
            if (Thread.CurrentThread != thread) thread.Join(3000);
        }
    }
}
