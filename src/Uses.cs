using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Peephole
{
    public enum Kind { Microphone, Camera, Location, Screen }

    /// <summary>One time that a program used something.</summary>
    public sealed class Use
    {
        public Kind Kind;
        /// <summary>The path of the program, or the family name of an app from the store.</summary>
        public string Program;
        public DateTime Start;
        /// <summary>Null while it is still in use.</summary>
        public DateTime? Stop;
        /// <summary>Windows never wrote down the end, for example because the program crashed.</summary>
        public bool EndUnknown;

        public bool Now { get { return Stop == null && !EndUnknown; } }
        public string Key { get { return Kind + "|" + Program.ToLowerInvariant() + "|" + Start.Ticks; } }
        public TimeSpan Length(DateTime now)
        {
            var end = EndUnknown ? Start : Stop ?? now;
            return end > Start ? end - Start : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Windows writes down for every program when it last used the microphone and other things.
    /// This only reads it, for the user and for services of the computer.
    /// </summary>
    public sealed class ConsentStore
    {
        public const string Path = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

        private static readonly Dictionary<string, Kind> names = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase)
        {
            { "microphone", Kind.Microphone }, { "webcam", Kind.Camera }, { "location", Kind.Location },
            { "graphicsCaptureProgrammatic", Kind.Screen }, { "graphicsCaptureWithoutBorder", Kind.Screen }
        };

        private readonly string path;
        private readonly RegistryKey[] roots;
        private readonly Func<string, bool> running;

        public ConsentStore() : this(Path, new[] { Registry.CurrentUser, Registry.LocalMachine }, Programs.Running) { }

        public ConsentStore(string path, RegistryKey[] roots, Func<string, bool> running)
        {
            this.path = path;
            this.roots = roots;
            this.running = running;
        }

        public List<Use> Read()
        {
            var found = new Dictionary<string, Use>();
            foreach (var root in roots)
                foreach (var name in names)
                    using (var key = Open(root, path + "\\" + name.Key))
                    {
                        if (key == null) continue;
                        foreach (var child in key.GetSubKeyNames())
                        {
                            if (child != "NonPackaged") Add(found, key, child, child, name.Value);
                            else
                                using (var programs = Open(key, child))
                                    if (programs != null)
                                        foreach (var program in programs.GetSubKeyNames()) Add(found, programs, program, program.Replace('#', '\\'), name.Value);
                        }
                    }
            return found.Values.OrderByDescending(u => u.Start).ToList();
        }

        private void Add(Dictionary<string, Use> found, RegistryKey parent, string child, string program, Kind kind)
        {
            using (var key = Open(parent, child))
            {
                if (key == null) return;
                var start = Time(key.GetValue("LastUsedTimeStart"));
                if (start == null) return;
                var stop = Time(key.GetValue("LastUsedTimeStop"));
                var use = new Use { Kind = kind, Program = program, Start = start.Value, Stop = stop };
                // An older end belongs to the time before
                if (stop != null && stop < start) use.Stop = null;
                if (use.Stop == null && program.Contains("\\") && !running(program)) use.EndUnknown = true;
                found[use.Key] = use;
            }
        }

        private static RegistryKey Open(RegistryKey parent, string name)
        {
            try { return parent.OpenSubKey(name); }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; } // deleted in the meantime
        }

        private static DateTime? Time(object value)
        {
            if (!(value is long) || (long)value <= 0) return null;
            try { return DateTime.FromFileTimeUtc((long)value); }
            catch (ArgumentOutOfRangeException) { return null; }
        }
    }

    public static class Programs
    {
        public static bool Running(string path)
        {
            string name;
            try { name = Path.GetFileNameWithoutExtension(path); }
            catch (ArgumentException) { return false; }
            var all = Process.GetProcessesByName(name);
            foreach (var p in all) p.Dispose();
            return all.Length > 0;
        }

        /// <summary>A name for people: "Google Chrome" and not "chrome.exe".</summary>
        public static string Name(string program)
        {
            if (!program.Contains("\\"))
            {
                string name = program.Split('_')[0];
                name = name.Substring(name.LastIndexOf('.') + 1);
                return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
            }
            try
            {
                if (File.Exists(program))
                {
                    string text = (FileVersionInfo.GetVersionInfo(program).FileDescription ?? "").Trim();
                    if (text.Length > 1 && text.Length < 60) return text;
                }
                return Path.GetFileNameWithoutExtension(program);
            }
            catch (ArgumentException) { return program; }
            catch (IOException) { return Path.GetFileNameWithoutExtension(program); }
        }

        /// <summary>What a careful person would look at twice: a key for Texts, or null.</summary>
        public static string Odd(string program)
        {
            if (!program.Contains("\\")) return null;
            string p = program.ToLowerInvariant();
            if (p.Contains("\\appdata\\local\\temp\\") || p.Contains("\\windows\\temp\\")) return "oddTemp";
            if (p.Contains("\\downloads\\")) return "oddDownloads";
            if (p.Contains("\\$recycle.bin\\")) return "oddBin";
            // Only where it can be known, and not for a drive that is not connected
            string root = Path.GetPathRoot(program);
            if (p.Length > 2 && p[1] == ':' && Directory.Exists(root) && !File.Exists(program)) return "oddGone";
            return null;
        }
    }
}
