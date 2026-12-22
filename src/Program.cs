using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace Peephole
{
    public static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int process);

        [STAThread]
        public static int Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
            string first = args.Length > 0 ? args[0] : "";
            if (first == "--pictures" && args.Length > 1) return MainWindow.Pictures(args[1]);
            if (first != "" && first != "--tray")
            {
                AttachConsole(-1);
                return Command(first);
            }
            bool only;
            using (var mutex = new Mutex(true, "Peephole-" + Environment.UserName, out only))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Peephole-show-" + Environment.UserName))
            {
                if (!only)
                {
                    show.Set();
                    return 0;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var main = new MainWindow(Settings.Load(Settings.DefaultFolder), new ConsentStore(), false);
                ThreadPool.RegisterWaitForSingleObject(show, (s, t) => app.Dispatcher.BeginInvoke(new Action(main.Show)), null, -1, false);
                if (first != "--tray") main.Show();
                app.Run();
                GC.KeepAlive(mutex);
                return 0;
            }
        }

        private static int Command(string what)
        {
            var now = DateTime.UtcNow;
            switch (what)
            {
                case "--list":
                case "--csv":
                    // What Windows knows now, together with what was written down before. Nothing is saved
                    var known = new History(Settings.DefaultFolder).All;
                    var all = new ConsentStore().Read();
                    var keys = all.Select(u => u.Key).ToList();
                    all.AddRange(known.Where(u => !keys.Contains(u.Key)));
                    all = all.OrderByDescending(u => u.Start).ToList();
                    if (what == "--csv")
                    {
                        Console.WriteLine("what,start,end,program");
                        foreach (var u in all) Console.WriteLine(History.Line(u));
                        return 0;
                    }
                    Texts.Language = "en";
                    if (all.Count == 0) Console.WriteLine("Windows has not written down anything.");
                    foreach (var u in all)
                    {
                        string odd = Programs.Odd(u.Program);
                        Console.WriteLine("{0,-11}{1,-17}{2,-13}{3}{4}", u.Kind, u.Start.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), u.Now ? "IN USE NOW" : u.EndUnknown ? "?" : Texts.Length(u.Length(now)), u.Program, odd == null ? "" : "   (" + Texts.Get(odd) + ")");
                    }
                    // For scripts: is somebody watching or listening?
                    return all.Any(u => u.Now && (u.Kind == Kind.Microphone || u.Kind == Kind.Camera)) ? 1 : 0;
                default:
                    Console.WriteLine("Peephole          open the window\nPeephole --tray   start in the corner, next to the clock\nPeephole --list   print everything; the exit code is 1 while the microphone or camera is in use\nPeephole --csv    the same as CSV");
                    return what == "--help" ? 0 : 2;
            }
        }
    }
}
