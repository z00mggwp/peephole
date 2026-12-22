using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Peephole
{
    /// <summary>
    /// Windows only remembers the last time for each program. This keeps all of them,
    /// in a text file that is easy to read, and only on this computer.
    /// </summary>
    public sealed class History
    {
        private const string Head = "what,start,end,program";
        private readonly string file;
        private readonly Dictionary<string, Use> uses = new Dictionary<string, Use>();
        public int KeepDays = 90;

        public History(string folder)
        {
            file = Path.Combine(folder, "history.csv");
            if (!File.Exists(file)) return;
            foreach (var line in File.ReadAllLines(file, Encoding.UTF8).Skip(1))
            {
                var use = Parse(line);
                if (use != null) uses[use.Key] = use;
            }
        }

        public List<Use> All { get { return uses.Values.OrderByDescending(u => u.Start).ToList(); } }

        /// <summary>Takes in what Windows says now. Gives back what has just begun.</summary>
        public List<Use> Add(IEnumerable<Use> current, DateTime now)
        {
            var begun = new List<Use>();
            var latest = new HashSet<string>();
            bool changed = false;
            foreach (var use in current)
            {
                latest.Add(use.Key);
                Use old;
                bool known = uses.TryGetValue(use.Key, out old);
                if (known && old.Stop == use.Stop && old.EndUnknown == use.EndUnknown) continue;
                if (!known && use.Start < now.AddDays(-KeepDays)) continue;
                uses[use.Key] = use;
                changed = true;
                if (!known && use.Now) begun.Add(use);
            }
            // The program has begun again so soon that the end was never seen
            foreach (var use in uses.Values.Where(u => u.Now && !latest.Contains(u.Key)))
            {
                use.EndUnknown = true;
                changed = true;
            }
            foreach (var key in uses.Where(u => !u.Value.Now && u.Value.Start < now.AddDays(-KeepDays)).Select(u => u.Key).ToList())
            {
                uses.Remove(key);
                changed = true;
            }
            if (changed) Save();
            return begun;
        }

        public void Clear()
        {
            uses.Clear();
            File.Delete(file);
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var text = new StringBuilder(Head).Append("\r\n");
            foreach (var use in uses.Values.OrderBy(u => u.Start)) text.Append(Line(use)).Append("\r\n");
            // Never half a file, also when the computer is switched off right now
            File.WriteAllText(file + ".new", text.ToString(), new UTF8Encoding(true));
            if (File.Exists(file)) File.Replace(file + ".new", file, null);
            else File.Move(file + ".new", file);
        }

        public static string Line(Use use)
        {
            string end = use.EndUnknown ? "unknown" : use.Stop == null ? "" : Text(use.Stop.Value);
            return use.Kind + "," + Text(use.Start) + "," + end + ",\"" + use.Program.Replace("\"", "\"\"") + "\"";
        }

        private static string Text(DateTime time)
        {
            return time.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
        }

        public static Use Parse(string line)
        {
            var parts = line.Split(new[] { ',' }, 4);
            Kind kind;
            DateTime start, stop = DateTime.MinValue;
            if (parts.Length < 4 || !Enum.TryParse(parts[0], out kind) || !Enum.IsDefined(typeof(Kind), kind) || !Time(parts[1], out start)) return null;
            if (parts[2] != "" && parts[2] != "unknown" && !Time(parts[2], out stop)) return null;
            string program = parts[3].Trim();
            if (program.Length > 1 && program[0] == '"') program = program.Substring(1, program.Length - 2).Replace("\"\"", "\"");
            if (program == "") return null;
            return new Use { Kind = kind, Start = start, Program = program, EndUnknown = parts[2] == "unknown", Stop = stop == DateTime.MinValue ? (DateTime?)null : stop };
        }

        private static bool Time(string text, out DateTime time)
        {
            return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out time);
        }
    }

    /// <summary>Settings as "name=value" lines.</summary>
    public sealed class Settings
    {
        public static readonly string DefaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Peephole");
        public string Folder, Language = "";
        /// <summary>all, new or off</summary>
        public string Alerts = "all";
        public HashSet<string> Trusted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Settings Load(string folder)
        {
            var s = new Settings { Folder = folder };
            string file = Path.Combine(folder, "settings.txt");
            if (!File.Exists(file)) return s;
            foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
            {
                int at = line.IndexOf('=');
                if (at < 1) continue;
                string value = line.Substring(at + 1).Trim();
                switch (line.Substring(0, at).Trim())
                {
                    case "language": s.Language = value; break;
                    case "alerts": if (value == "all" || value == "new" || value == "off") s.Alerts = value; break;
                    case "trusted": if (value != "") s.Trusted.Add(value); break;
                }
            }
            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            var lines = new List<string> { "language=" + Language, "alerts=" + Alerts };
            lines.AddRange(Trusted.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).Select(t => "trusted=" + t));
            File.WriteAllLines(Path.Combine(Folder, "settings.txt"), lines, new UTF8Encoding(false));
        }

        /// <summary>Location and screen do not get an alert, because that happens all the time.</summary>
        public bool ShouldAlert(Use use, IEnumerable<Use> before)
        {
            if (Alerts == "off" || Trusted.Contains(use.Program)) return false;
            if (use.Kind != Kind.Microphone && use.Kind != Kind.Camera) return false;
            if (Alerts == "all") return true;
            return !before.Any(b => b.Key != use.Key && b.Kind == use.Kind && string.Equals(b.Program, use.Program, StringComparison.OrdinalIgnoreCase));
        }
    }
}
