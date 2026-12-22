using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
using Peephole;

/// <summary>Works in a key of its own in the registry and in a temporary folder.</summary>
public static class Tests
{
    private const string Key = @"Software\Peephole-test";
    private static int passed, failed;
    private static readonly DateTime now = new DateTime(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
    private static readonly HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static void Check(string what, bool ok)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (ok) passed++;
        else failed++;
    }

    private static void Write(string path, DateTime start, DateTime? stop)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key + "\\" + path))
        {
            k.SetValue("LastUsedTimeStart", start.ToFileTimeUtc(), RegistryValueKind.QWord);
            k.SetValue("LastUsedTimeStop", stop == null ? 0L : stop.Value.ToFileTimeUtc(), RegistryValueKind.QWord);
        }
    }

    private static ConsentStore Store() { return new ConsentStore(Key, new[] { Registry.CurrentUser }, running.Contains); }

    public static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "peephole-" + Guid.NewGuid().ToString("N"));
        Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        try
        {
            Reading();
            Remembering(folder);
            Alerts(folder);
            Watching();
            WatchingNothing();
            Words();
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    private static void Reading()
    {
        Check("a computer without any notes", Store().Read().Count == 0);
        Write(@"microphone\NonPackaged\C:#Apps#call.exe", now.AddHours(-2), now.AddHours(-1));
        Write(@"webcam\NonPackaged\C:#Apps#call.exe", now.AddMinutes(-5), null);
        Write(@"webcam\Microsoft.WindowsCamera_8wekyb3d8bbwe", now.AddDays(-1), now.AddDays(-1).AddSeconds(8));
        Write(@"graphicsCaptureProgrammatic\NonPackaged\C:#Apps#record.exe", now.AddHours(-3), now.AddHours(-4));
        using (var k = Registry.CurrentUser.CreateSubKey(Key + @"\location\NonPackaged\C:#never.exe")) k.SetValue("Value", "Allow");
        using (var k = Registry.CurrentUser.CreateSubKey(Key + @"\microphone\Broken_app"))
        {
            k.SetValue("LastUsedTimeStart", "nonsense");
            k.SetValue("LastUsedTimeStop", long.MaxValue, RegistryValueKind.QWord);
        }
        Write(@"contacts\Something_else", now, now);
        running.Add(@"C:\Apps\call.exe");

        var uses = Store().Read();
        Check("everything is found, and nothing else", uses.Count == 4);
        Check("the newest is first", uses[0].Kind == Kind.Camera && uses[0].Program == @"C:\Apps\call.exe");
        Check("it is still in use", uses[0].Now && uses[0].Length(now) == TimeSpan.FromMinutes(5));
        Check("one that has ended", !uses[1].Now && uses[1].Length(now) == TimeSpan.FromHours(1));
        Check("an end before the start belongs to the time before", uses[2].Kind == Kind.Screen && uses[2].Stop == null);
        Check("a program that is gone does not use anything", uses[2].EndUnknown && !uses[2].Now && uses[2].Length(now) == TimeSpan.Zero);
        Check("an app from the store", uses[3].Program == "Microsoft.WindowsCamera_8wekyb3d8bbwe" && Programs.Name(uses[3].Program) == "Windows Camera");
    }

    private static void Remembering(string folder)
    {
        var history = new History(folder);
        var begun = history.Add(Store().Read(), now);
        Check("only what is in use now has just begun", begun.Count == 1 && begun[0].Kind == Kind.Camera);
        Check("nothing new the second time", history.Add(Store().Read(), now).Count == 0);

        Write(@"webcam\NonPackaged\C:#Apps#call.exe", now.AddMinutes(-5), now);
        history.Add(Store().Read(), now);
        Write(@"webcam\NonPackaged\C:#Apps#call.exe", now.AddMinutes(1), null);
        Check("the same program begins again", history.Add(Store().Read(), now.AddMinutes(1)).Count == 1);
        var camera = history.All.Where(u => u.Program == @"C:\Apps\call.exe" && u.Kind == Kind.Camera).ToList();
        Check("Windows forgets the first time, the history does not", camera.Count == 2 && camera[1].Stop == now && camera[0].Now);

        Write(@"webcam\NonPackaged\C:#Apps#call.exe", now.AddMinutes(2), null);
        history.Add(Store().Read(), now.AddMinutes(2));
        Check("an end that nobody has seen", history.All.Count(u => u.Now) == 1 && history.All.Count(u => u.EndUnknown) == 2);

        var again = new History(folder);
        Check("the file has everything", again.All.Select(History.Line).SequenceEqual(history.All.Select(History.Line)));
        string file = Path.Combine(folder, "history.csv");
        File.AppendAllText(file, "nonsense\r\nCamera,2026-13-45,,x\r\n7,2026-12-22T00:00:00Z,,x\r\n,,,\r\n\"");
        Check("broken lines do no harm", new History(folder).All.Count == again.All.Count);
        again.Add(Store().Read(), now.AddDays(91));
        Check("old things are forgotten, but not what is in use", again.All.Count == 1 && again.All[0].Now);
        again.Clear();
        Check("deleting", again.All.Count == 0 && !File.Exists(file));

        var odd = new Use { Kind = Kind.Microphone, Program = "C:\\a, \"b\"\\ç.exe", Start = now, Stop = now.AddTicks(1) };
        var back = History.Parse(History.Line(odd));
        Check("strange names survive", back.Program == odd.Program && back.Start == odd.Start && back.Stop == odd.Stop);
    }

    private static void Alerts(string folder)
    {
        var s = Settings.Load(folder);
        var use = new Use { Kind = Kind.Microphone, Program = @"C:\x.exe", Start = now };
        var before = new[] { new Use { Kind = Kind.Microphone, Program = @"c:\X.exe", Start = now.AddDays(-1) } };
        Check("alerts are on at first", s.ShouldAlert(use, before));
        Check("but not for the location", !s.ShouldAlert(new Use { Kind = Kind.Location, Program = "x", Start = now }, before));
        s.Alerts = "new";
        Check("a known program", !s.ShouldAlert(use, before.Concat(new[] { use })));
        Check("a new program", s.ShouldAlert(use, new[] { use }));
        Check("known for something else", s.ShouldAlert(new Use { Kind = Kind.Camera, Program = @"C:\x.exe", Start = now }, before));
        s.Alerts = "all";
        s.Trusted.Add(@"C:\X.EXE");
        s.Language = "tr";
        s.Save();
        s = Settings.Load(folder);
        Check("settings are kept, and a trusted program is quiet", s.Language == "tr" && !s.ShouldAlert(use, new Use[0]));
        s.Trusted.Clear();
        s.Alerts = "off";
        Check("off", !s.ShouldAlert(use, new Use[0]));
    }

    private static void Watching()
    {
        int times = 0;
        using (var changed = new AutoResetEvent(false))
        using (new Watcher(Key, new[] { Registry.CurrentUser }, () => { times++; changed.Set(); }))
        {
            Check("quiet while nothing happens", !changed.WaitOne(400));
            for (int i = 0; i < 3; i++)
            {
                Write(@"microphone\NonPackaged\C:#new" + i + ".exe", now, null);
                Check("a change is seen at once, number " + (i + 1), changed.WaitOne(3000));
                changed.WaitOne(300);
            }
        }
        int after = times;
        Write(@"microphone\NonPackaged\C:#late.exe", now, null);
        Thread.Sleep(300);
        Check("and nothing any more after the end", times == after);
    }

    private static void WatchingNothing()
    {
        // A new user: Windows has not made the key yet
        const string deep = Key + @"\not\there\yet";
        using (var changed = new AutoResetEvent(false))
        using (new Watcher(deep, new[] { Registry.CurrentUser }, () => changed.Set()))
        {
            Write(@"not\there\yet\microphone\NonPackaged\C:#first.exe", now, null);
            Check("a key that did not exist before", changed.WaitOne(3000));
            while (changed.WaitOne(300)) { }
            Write(@"not\there\yet\microphone\NonPackaged\C:#first.exe", now, now);
            Check("and what happens in it later", changed.WaitOne(3000));
            Registry.CurrentUser.DeleteSubKeyTree(Key + @"\not");
            while (changed.WaitOne(300)) { }
            Write(@"not\there\yet\webcam\NonPackaged\C:#second.exe", now, null);
            Check("also after it was deleted", changed.WaitOne(3000));
        }
    }

    private static void Words()
    {
        foreach (var language in new[] { "tr", "en" })
        {
            Texts.Language = language;
            Check("all texts in " + language, Texts.Keys.All(k => Texts.Get(k).Trim().Length > 0));
        }
        Check("lengths", Texts.Length(TimeSpan.FromSeconds(59.9)) == "59 s" && Texts.Length(TimeSpan.FromMinutes(61)) == "1 h 1 min");
        Check("days", Texts.When(now, now).StartsWith("Today") && Texts.When(now.AddDays(-1), now).StartsWith("Yesterday") && Texts.When(now.AddDays(-5), now).StartsWith("17 Dec"));
        Check("a temporary folder is odd", Programs.Odd(@"C:\Users\x\AppData\Local\Temp\a.exe") == "oddTemp");
        Check("a file that is gone", Programs.Odd(@"C:\no-such-folder\a.exe") == "oddGone");
        string here = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Check("a normal program is not odd, and has a name", !File.Exists(here) || Programs.Odd(here) == null && Programs.Name(here).Length > 1);
        Check("an app from the store is not odd", Programs.Odd("A.B_c") == null);
    }
}
