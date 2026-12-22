using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;

namespace Peephole
{
    public sealed class Row
    {
        public string Name { get; set; }
        public string Where { get; set; }
        public string Program { get; set; }
        public string Odd { get; set; }
        public string What { get; set; }
        public string When { get; set; }
        public string Length { get; set; }
        public string TrustText { get; set; }
        public Brush Color { get; set; }
        public Brush LengthColor { get; set; }
        public FontWeight LengthWeight { get; set; }
        public Visibility OddShown { get; set; }
        public Visibility TrustShown { get; set; }
        public Visibility FileShown { get; set; }
    }

    public sealed class MainWindow
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private static readonly Dictionary<Kind, Brush> colors = new Dictionary<Kind, Brush>
        {
            { Kind.Microphone, Paint("#D2402A") }, { Kind.Camera, Paint("#1F78C1") }, { Kind.Location, Paint("#B98422") }, { Kind.Screen, Paint("#7A4FB5") }
        };
        private static readonly Brush ink = Paint("#1A2330"), muted = Paint("#525D6B"), line = Paint("#D3DBE5"), band = Paint("#EDF1F6"), red = Paint("#B3261E"), calm = Paint("#17375E"), alarm = Paint("#A3231B");

        private readonly Settings settings;
        private readonly History history;
        private readonly ConsentStore store;
        private readonly bool pictures;
        private readonly Forms.NotifyIcon tray;
        private readonly DispatcherTimer timer;
        private readonly Dictionary<string, string> names = new Dictionary<string, string>();
        private Func<string, string> oddness = Programs.Odd;
        private Func<DateTime> clock = () => DateTime.UtcNow;
        private List<Use> uses = new List<Use>();
        private Window window;
        private Watcher watcher;
        private string alerted, shownRows;
        private bool filling, told, quitting, sure;

        private static Brush Paint(string color)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(color);
            b.Freeze();
            return b;
        }

        public MainWindow(Settings settings, ConsentStore store, bool pictures)
        {
            this.settings = settings;
            this.store = store;
            this.pictures = pictures;
            history = new History(settings.Folder);
            Texts.Language = settings.Language == "tr" || settings.Language == "en" ? settings.Language : Texts.Default;
            Build();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => { if (uses.Any(u => u.Now)) Draw(); };
            if (pictures) return;
            tray = new Forms.NotifyIcon { Text = "Peephole", Visible = true, Icon = TrayIcon(false) };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Show(); };
            tray.BalloonTipClicked += (s, e) => Show();
            Menu();
            Look();
            watcher = new Watcher(ConsentStore.Path, new[] { Registry.CurrentUser, Registry.LocalMachine }, () => window.Dispatcher.BeginInvoke(new Action(Look)));
        }

        private T Find<T>(string name) where T : class
        {
            var found = window.FindName(name) as T;
            if (found == null) throw new InvalidOperationException("Missing in window.xaml: " + name);
            return found;
        }

        private void Build()
        {
            string xaml;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml"))
            using (var reader = new StreamReader(stream)) xaml = reader.ReadToEnd();
            xaml = Regex.Replace(xaml, @"\{\{(\w+)\}\}", m => SecurityElement.Escape(Texts.Get(m.Groups[1].Value)));
            window = (Window)XamlReader.Parse(xaml);
            window.Icon = Picture(true, 64);

            foreach (var name in new[] { "Day", "Week", "Month" }) Find<RadioButton>(name).Checked += (s, e) => Draw();
            Find<Canvas>("Chart").SizeChanged += (s, e) => Draw();
            Find<ListBox>("Rows").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(RowClicked));
            filling = true;
            foreach (var pair in new Dictionary<string, string> { { "AlertsAll", "all" }, { "AlertsNew", "new" }, { "AlertsOff", "off" } })
            {
                var button = Find<RadioButton>(pair.Key);
                string value = pair.Value;
                button.IsChecked = settings.Alerts == value;
                button.Checked += (s, e) => { if (!filling) { settings.Alerts = value; settings.Save(); } };
            }
            var auto = Find<CheckBox>("Auto");
            auto.IsChecked = !pictures && Autostart;
            auto.Click += (s, e) => Autostart = auto.IsChecked == true;
            filling = false;
            Find<Button>("Permissions").Click += (s, e) => Start("ms-settings:privacy-microphone");
            Find<Button>("LanguageButton").Click += (s, e) =>
            {
                Texts.Language = settings.Language = Texts.Language == "tr" ? "en" : "tr";
                settings.Save();
                Again();
            };
            var clear = Find<Button>("Clear");
            clear.Click += (s, e) =>
            {
                if (!sure)
                {
                    sure = true;
                    clear.Content = Texts.Get("clearSure");
                    clear.Foreground = red;
                    return;
                }
                history.Clear();
                Again();
                Look();
            };
            clear.LostKeyboardFocus += (s, e) => { sure = false; clear.Content = Texts.Get("clear"); clear.ClearValue(Control.ForegroundProperty); };
            window.Closing += (s, e) =>
            {
                if (quitting || pictures) return;
                e.Cancel = true;
                window.Hide();
                timer.Stop();
                if (told) return;
                told = true;
                tray.ShowBalloonTip(4000, "Peephole", Texts.Get("stillHere"), Forms.ToolTipIcon.None);
            };
        }

        /// <summary>The same window with new texts.</summary>
        private void Again()
        {
            sure = false;
            var old = window;
            Build();
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = old.Left;
            window.Top = old.Top;
            window.Width = old.ActualWidth;
            window.Height = old.ActualHeight;
            Menu();
            Show();
            quitting = true;
            old.Close();
            quitting = false;
        }

        public void Show()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
            timer.Start();
            Look();
        }

        private void Menu()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add(Texts.Get("openWindow"), null, (s, e) => Show());
            menu.Items.Add(Texts.Get("quit"), null, (s, e) => Quit());
            if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose();
            tray.ContextMenuStrip = menu;
        }

        public void Quit()
        {
            quitting = true;
            watcher.Dispose();
            tray.Visible = false;
            tray.Dispose();
            Application.Current.Shutdown();
        }

        private void Look()
        {
            List<Use> begun;
            try { begun = history.Add(store.Read(), clock()); }
            catch (IOException) { return; } // the file is open somewhere else; the next look brings it
            catch (UnauthorizedAccessException) { return; }
            uses = history.All;
            foreach (var use in begun.Where(u => settings.ShouldAlert(u, uses)).Take(2))
            {
                string odd = oddness(use.Program);
                tray.ShowBalloonTip(6000, Texts.Get("alert" + use.Kind, Name(use.Program)), odd == null ? Folder(use.Program) : Texts.Get(odd), odd == null ? Forms.ToolTipIcon.None : Forms.ToolTipIcon.Warning);
            }
            string now = string.Join("|", Watching().Select(u => u.Key));
            if (now != alerted)
            {
                alerted = now;
                var old = tray.Icon;
                tray.Icon = TrayIcon(now != "");
                if (old != null) old.Dispose();
                string text = Headline();
                tray.Text = text.Length > 63 ? text.Substring(0, 62) + "…" : text;
            }
            if (window.IsVisible) Draw();
        }

        private List<Use> Watching() { return uses.Where(u => u.Now && (u.Kind == Kind.Microphone || u.Kind == Kind.Camera)).ToList(); }

        private string Name(string program)
        {
            string name;
            if (!names.TryGetValue(program, out name)) names[program] = name = Programs.Name(program);
            return name;
        }

        private static string Folder(string program)
        {
            if (!program.Contains("\\")) return "Microsoft Store";
            try { return Path.GetDirectoryName(program); }
            catch (ArgumentException) { return program; }
        }

        private string Headline()
        {
            var now = Watching();
            if (now.Count == 0) return Texts.Get("nobody");
            var programs = now.Select(u => u.Program).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (programs.Count > 1) return Texts.Get("nowSeveral", programs.Count);
            return Texts.Get(now.Select(u => u.Kind).Distinct().Count() > 1 ? "nowBoth" : now[0].Kind == Kind.Camera ? "nowCamera" : "nowMicrophone", Name(programs[0]));
        }

        private int Days { get { return Find<RadioButton>("Month").IsChecked == true ? 30 : Find<RadioButton>("Week").IsChecked == true ? 7 : 1; } }

        private void Draw()
        {
            var now = clock();
            var watching = Watching();
            Find<Canvas>("Open").Visibility = watching.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            Find<Canvas>("Shut").Visibility = watching.Count > 0 ? Visibility.Hidden : Visibility.Visible;
            Find<TextBlock>("State").Text = Headline();
            Find<Border>("Door").Background = watching.Count > 0 ? alarm : calm;
            var first = watching.OrderBy(u => u.Start).FirstOrDefault();
            Find<TextBlock>("StateHint").Text = first == null ? Texts.Get("nobodyHint") : Texts.Get("since", first.Start.ToLocalTime().ToString("HH:mm", Texts.Culture), Texts.Length(first.Length(now)));

            var from = now.AddDays(-Days);
            var shown = uses.Where(u => u.Now || (u.EndUnknown ? u.Start : u.Stop.Value) >= from).ToList();
            Chart(shown, from, now);
            Find<TextBlock>("Empty").Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var rows = shown.GroupBy(u => u.Kind + "|" + u.Program.ToLowerInvariant()).Select(g => MakeRow(g.OrderByDescending(u => u.Start).ToList(), now)).ToList();
            // Only when something is different, or the list would jump back to the top every second
            string signature = string.Join("\n", rows.Select(r => r.Program + r.What + r.When + r.Length + r.TrustText + r.Odd));
            var list = Find<ListBox>("Rows");
            if (signature == shownRows && list.ItemsSource != null) return;
            shownRows = signature;
            list.ItemsSource = rows;
        }

        private Row MakeRow(List<Use> group, DateTime now)
        {
            var last = group[0];
            string odd = oddness(last.Program);
            var total = new TimeSpan(group.Sum(u => u.Length(now).Ticks));
            bool file = last.Program.Contains("\\"), alerts = last.Kind == Kind.Microphone || last.Kind == Kind.Camera, trusted = settings.Trusted.Contains(last.Program);
            string times = group.Count == 1 ? "" : Texts.Get("times", group.Count) + ", ";
            return new Row
            {
                Name = Name(last.Program), Program = last.Program, Where = Folder(last.Program),
                Odd = odd == null ? "" : Texts.Get(odd), OddShown = odd == null ? Visibility.Collapsed : Visibility.Visible,
                What = Texts.Get(last.Kind.ToString()), Color = colors[last.Kind], When = Texts.When(last.Start, now),
                Length = last.Now ? Texts.Get("inUse") : group.All(u => u.EndUnknown) ? Texts.Get("endUnknown") : times + Texts.Length(total),
                LengthColor = last.Now ? red : ink, LengthWeight = last.Now ? FontWeights.SemiBold : FontWeights.Normal,
                TrustText = Texts.Get(trusted ? "distrust" : "trust"), TrustShown = alerts ? Visibility.Visible : Visibility.Collapsed,
                FileShown = file && odd != "oddGone" ? Visibility.Visible : Visibility.Collapsed
            };
        }

        private void Chart(List<Use> shown, DateTime from, DateTime now)
        {
            var chart = Find<Canvas>("Chart");
            chart.Children.Clear();
            const double left = 108, lane = 30;
            double width = chart.ActualWidth - left;
            if (width < 50) return;
            Func<DateTime, double> x = t => left + width * Math.Max(0, Math.Min(1, (t - from).TotalSeconds / (now - from).TotalSeconds));

            foreach (Kind kind in Enum.GetValues(typeof(Kind)))
            {
                double y = (int)kind * lane;
                Put(chart, new Rectangle { Width = width, Height = lane - 8, Fill = band, RadiusX = 3, RadiusY = 3 }, left, y);
                Put(chart, new TextBlock { Text = Texts.Get(kind.ToString()), Foreground = ink }, 0, y + 1);
            }
            var local = from.ToLocalTime();
            var mark = Days == 1 ? local.Date.AddHours(local.Hour / 4 * 4 + 4) : local.Date.AddDays(1);
            int step = Days == 30 ? 5 : 1;
            while (mark.ToUniversalTime() < now)
            {
                double at = x(mark.ToUniversalTime());
                Put(chart, new Rectangle { Width = 1, Height = 4 * lane - 4, Fill = line }, Math.Round(at), 0);
                if (at < left + width - 46) Put(chart, new TextBlock { Text = mark.ToString(Days == 1 ? "HH:mm" : "d MMM", Texts.Culture), Foreground = muted, FontSize = 13 }, at + 3, 4 * lane);
                mark = Days == 1 ? mark.AddHours(4) : mark.AddDays(step);
            }
            foreach (var use in shown)
            {
                var end = use.EndUnknown ? use.Start : use.Stop ?? now;
                double a = x(use.Start), b = Math.Max(a + 4, x(end));
                if (b > left + width) a = Math.Min(a, left + width - 4);
                var bar = new Rectangle { Width = Math.Min(b, left + width) - a, Height = lane - 8, Fill = colors[use.Kind], RadiusX = 2, RadiusY = 2 };
                bar.ToolTip = Name(use.Program) + "\n" + Texts.When(use.Start, now) + ", " + (use.EndUnknown ? Texts.Get("endUnknown") : Texts.Length(use.Length(now)));
                Put(chart, bar, a, (int)use.Kind * lane);
            }
            Put(chart, new TextBlock { Text = Texts.Get("now"), Foreground = muted, FontSize = 13, Width = 40, TextAlignment = TextAlignment.Right }, left + width - 40, 4 * lane);
        }

        private static void Put(Canvas canvas, UIElement what, double x, double y)
        {
            Canvas.SetLeft(what, x);
            Canvas.SetTop(what, y);
            canvas.Children.Add(what);
        }

        private void RowClicked(object sender, RoutedEventArgs e)
        {
            var button = e.OriginalSource as Button;
            if (button == null) return;
            var row = button.Tag as Row;
            if (row == null)
            {
                // Only shows the file, and never starts it
                Start("explorer.exe", "/select,\"" + (string)button.Tag + "\"");
                return;
            }
            if (!settings.Trusted.Remove(row.Program)) settings.Trusted.Add(row.Program);
            settings.Save();
            Draw();
        }

        private static void Start(string what, string with = "")
        {
            try { using (Process.Start(new ProcessStartInfo(what, with) { UseShellExecute = true })) { } }
            catch (System.ComponentModel.Win32Exception) { }
        }

        private static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Peephole") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("Peephole", "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray");
                    else k.DeleteValue("Peephole", false);
            }
        }

        private static BitmapSource Picture(bool open, int size)
        {
            // The lens of the window, without the fine lines that nobody sees at this size
            var g = new DrawingGroup();
            using (var d = g.Open())
            {
                d.DrawEllipse(Paint("#C79F52"), null, new Point(100, 100), 98, 98);
                d.DrawEllipse(Paint("#191C20"), null, new Point(100, 100), 74, 74);
                if (open)
                {
                    d.DrawGeometry(Paint("#F5F2EA"), null, Geometry.Parse("M36,100 C62,52 138,52 164,100 C138,148 62,148 36,100 Z"));
                    d.DrawEllipse(Paint("#D2402A"), null, new Point(100, 100), 30, 30);
                    d.DrawEllipse(Paint("#191C20"), null, new Point(100, 100), 14, 14);
                }
                else d.DrawGeometry(null, new Pen(Paint("#F5F2EA"), 14) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse("M54,92 C74,122 126,122 146,92"));
            }
            var visual = new DrawingVisual();
            using (var d = visual.RenderOpen())
            {
                d.PushTransform(new ScaleTransform(size / 200.0, size / 200.0));
                d.DrawDrawing(g);
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        private static System.Drawing.Icon TrayIcon(bool open)
        {
            using (var memory = new MemoryStream())
            {
                Save(Picture(open, 32), memory);
                var png = memory.ToArray();
                var ico = new MemoryStream();
                var w = new BinaryWriter(ico);
                w.Write(new byte[] { 0, 0, 1, 0, 1, 0, 32, 32, 0, 0, 1, 0, 32, 0 });
                w.Write(png.Length);
                w.Write(22);
                w.Write(png);
                ico.Position = 0;
                return new System.Drawing.Icon(ico);
            }
        }

        private static void Save(BitmapSource picture, Stream to)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            encoder.Save(to);
        }

        /// <summary>Draws the window into files, with invented programs, for the README and for tests.</summary>
        public static int Pictures(string folder)
        {
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Directory.CreateDirectory(folder);
            var now = DateTime.Today.AddHours(16).AddMinutes(20).ToUniversalTime();
            Func<Kind, string, double, double, Use> use = (kind, program, hoursAgo, minutes) => new Use { Kind = kind, Program = program, Start = now.AddHours(-hoursAgo), Stop = minutes < 0 ? (DateTime?)null : now.AddHours(-hoursAgo).AddMinutes(minutes) };
            const string meet = @"C:\Program Files\Meeting\Meeting.exe", game = @"C:\Games\Tower\Tower.exe", odd = @"C:\Users\you\AppData\Local\Temp\upd8\svc.exe", browser = @"C:\Program Files\Browser\Browser.exe";
            foreach (var language in new[] { "en", "tr" })
            {
                var s = new Settings { Folder = Path.Combine(folder, "none"), Language = language };
                s.Trusted.Add(meet);
                var main = new MainWindow(s, null, true) { clock = () => now, oddness = p => p == odd ? "oddTemp" : null };
                foreach (var name in new[] { meet, game, odd, browser }) main.names[name] = Path.GetFileNameWithoutExtension(name);
                main.uses = new List<Use>
                {
                    use(Kind.Microphone, game, 1.2, 38), use(Kind.Screen, meet, 3.4, 25), use(Kind.Microphone, meet, 4, 62), use(Kind.Camera, meet, 4, 51),
                    use(Kind.Location, browser, 6.1, 0.1), use(Kind.Microphone, meet, 20.5, 45), use(Kind.Location, browser, 22, 0.1), use(Kind.Camera, meet, 50, 30)
                };
                main.Snap(Path.Combine(folder, language + "-quiet.png"));
                main.uses.Insert(0, use(Kind.Microphone, odd, 0.21, -1));
                main.Snap(Path.Combine(folder, language + "-now.png"));
                main.Find<RadioButton>("Week").IsChecked = true;
                main.Snap(Path.Combine(folder, language + "-week.png"));
            }
            using (var f = File.Create(Path.Combine(folder, "icon.png"))) Save(Picture(true, 256), f);
            return 0;
        }

        private void Snap(string path)
        {
            var content = Find<DockPanel>("Root");
            var root = content.Parent as Border;
            if (root == null)
            {
                // What is in a window that was never shown is not drawn
                window.Content = null;
                root = new Border { Resources = window.Resources, UseLayoutRounding = true, Child = content };
                System.Windows.Documents.TextElement.SetForeground(root, window.Foreground);
                System.Windows.Documents.TextElement.SetFontFamily(root, window.FontFamily);
                System.Windows.Documents.TextElement.SetFontSize(root, window.FontSize);
            }
            var size = new Size(900, 760);
            for (int i = 0; i < 2; i++)
            {
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                Draw();
                root.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.ContextIdle);
            }
            root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(1800, 1520, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(root);
            using (var f = File.Create(path)) Save(bitmap, f);
        }
    }
}
