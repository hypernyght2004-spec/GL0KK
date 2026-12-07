// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK 1.4.6: the engine's saves kept after each session, as cloud saves keep them: a copy of the played
// profile's saves and the game's stored settings (Engine.DataDir: data or data-profile2..4, 7952987A\saves and
// \storage) in a folder of its own, by default %LOCALAPPDATA%\GL0KK\save-backups, or one the player chose (a OneDrive
// folder, say: save_backup_dir in launcher.ini). A copy is made only when something changed since the newest one; the
// newest 10 of each profile are kept. A restore keeps a copy of the saves as they are first, then puts the chosen
// copy in their place.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Foxhound;

namespace GL0KK
{
    static class Backups
    {
        /// How many copies of each profile are kept.
        public const int KeepCount = 10;
        static readonly string[] Parts = { "saves", "storage" };
        const string Stamp = "yyyyMMdd-HHmmss";
        const string Mark = "gl0kk-backup.txt";

        /// The folder the copies go to (a subfolder per profile).
        public static string Root(Store s)
        {
            string chosen = s.Get("save_backup_dir", "");
            if (chosen.Length > 0) return chosen;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GL0KK", "save-backups");
        }

        /// For a test only (target\claude\envtest146): a folder in place of the played profile's game folder, so that a
        /// test never touches the player's saves. Null in GL0KK.
        internal static string TestLive;

        /// The played profile's game folder (its saves and storage), and its copies' folder.
        static string Live(Store s) { return TestLive ?? Path.Combine(Engine.DataDir(s), "7952987A"); }
        public static string Mine(Store s) { return Path.Combine(Root(s), Path.GetFileName(Engine.DataDir(s))); }

        /// The files of the saves and the storage (paths relative to `top`), in a fixed order.
        static List<string> Files(string top)
        {
            List<string> all = new List<string>();
            foreach (string part in Parts)
            {
                string dir = Path.Combine(top, part);
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) all.Add(f.Substring(top.Length).TrimStart('\\'));
            }
            all.Sort(StringComparer.OrdinalIgnoreCase);
            return all;
        }

        /// Whether `files` (as Files lists them) hold a save: a file in the saves folder, not only the game's settings.
        static bool HasSave(List<string> files)
        {
            return files.Exists(delegate(string f) { return f.StartsWith(Parts[0] + "\\", StringComparison.OrdinalIgnoreCase); });
        }

        /// What the files are: their names, sizes and contents, as one hash (the same saves give the same one).
        static string Print(string top, List<string> files)
        {
            using (SHA1 sha = SHA1.Create())
            {
                foreach (string f in files)
                {
                    byte[] name = Encoding.UTF8.GetBytes(f.ToLowerInvariant() + "\n");
                    sha.TransformBlock(name, 0, name.Length, null, 0);
                    byte[] data = File.ReadAllBytes(Path.Combine(top, f));
                    sha.TransformBlock(data, 0, data.Length, null, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        /// The copies of the played profile, newest first (folders named by the time they were made, with GL0KK's mark).
        public static List<string> List(Store s)
        {
            List<string> found = new List<string>();
            try
            {
                string mine = Mine(s);
                if (!Directory.Exists(mine)) return found;
                foreach (string d in Directory.GetDirectories(mine))
                {
                    DateTime t;
                    string name = Path.GetFileName(d);
                    if (name.Length >= Stamp.Length && File.Exists(Path.Combine(d, Mark))
                        && DateTime.TryParseExact(name.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                        found.Add(d);
                }
            }
            catch (Exception) { }
            found.Sort(StringComparer.OrdinalIgnoreCase);
            found.Reverse();
            return found;
        }

        /// When a copy was made, in words.
        public static string When(string backup)
        {
            DateTime t;
            string name = Path.GetFileName(backup);
            if (name.Length >= Stamp.Length && DateTime.TryParseExact(name.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                return t.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + (name.EndsWith("-before-restore", StringComparison.Ordinal) ? " (before a restore)" : "");
            return name;
        }

        /// A copy of the played profile's saves now, unless they are as in the newest copy (`always`: anyway, with
        /// `suffix` in its name; `trim`: the oldest beyond KeepCount go after it). A line for the status, or null when
        /// there was nothing to keep.
        public static string Keep(Store s, bool always = false, string suffix = "", bool trim = true)
        {
            string to = null;
            try
            {
                string live = Live(s);
                List<string> files = Files(live);
                // (no save yet, only the game's settings, as after "New save": nothing to keep)
                if (!HasSave(files)) return null;
                string print = Print(live, files);
                List<string> copies = List(s);
                if (!always && copies.Count > 0)
                {
                    string last = Path.Combine(copies[0], Mark);
                    foreach (string line in File.ReadAllLines(last))
                        if (line == "print " + print) return null;
                }
                string folder = Path.Combine(Mine(s), DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture) + suffix);
                if (Directory.Exists(folder)) return null;
                to = folder;
                foreach (string f in files)
                {
                    string dst = Path.Combine(to, f);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(Path.Combine(live, f), dst);
                }
                // (the mark last: a copy that broke off has none, is not listed and goes below)
                File.WriteAllText(Path.Combine(to, Mark), "GL0KK save backup\nprint " + print + "\nfiles " + files.Count.ToString(CultureInfo.InvariantCulture) + "\n");
                if (trim) Trim(s);
                return "Save backed up (" + When(to) + ").";
            }
            catch (Exception e)
            {
                try { if (to != null && Directory.Exists(to) && !File.Exists(Path.Combine(to, Mark))) Directory.Delete(to, true); }
                catch (Exception) { }
                return Failed + e.Message;
            }
        }

        /// How Keep's line begins when the copy failed.
        public const string Failed = "The save could not be backed up: ";

        /// The oldest copies beyond KeepCount go (only folders with GL0KK's mark, in the profile's copies' folder).
        static void Trim(Store s)
        {
            List<string> copies = List(s);
            for (int i = KeepCount; i < copies.Count; i++)
            {
                try
                {
                    string d = copies[i];
                    if (!File.Exists(Path.Combine(d, Mark)) || !string.Equals(Path.GetDirectoryName(d), Mine(s), StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.Delete(d, true);
                }
                catch (Exception) { }
            }
        }

        /// The chosen copy in place of the played profile's saves; the saves as they were are kept as a copy first.
        /// A line for the status.
        public static string Restore(Store s, string backup)
        {
            bool cleared = false, keptBefore = false;
            try
            {
                if (!File.Exists(Path.Combine(backup, Mark))) return "Not restored: that is not a backup made by GL0KK.";
                List<string> files = Files(backup);
                if (!HasSave(files)) return "Not restored: that backup has no save.";
                string live = Live(s);
                // (the copy before: not trimmed yet, so that the chosen copy, if it is the oldest, stays until it is back;
                // none when there is no save, as after "New save" before the game was played)
                if (HasSave(Files(live)))
                {
                    string kept = Keep(s, true, "-before-restore", false);
                    if (kept == null || kept.StartsWith(Failed, StringComparison.Ordinal)) return "Not restored: the save as it is could not be backed up first." + (kept != null ? " " + kept : "");
                    keptBefore = true;
                }
                cleared = true;
                foreach (string part in Parts)
                {
                    string dir = Path.Combine(live, part);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                }
                foreach (string f in files)
                {
                    string dst = Path.Combine(live, f);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(Path.Combine(backup, f), dst);
                }
                string when = When(backup);
                Trim(s);
                return Restored + when + ".";
            }
            catch (Exception e)
            {
                if (!cleared) return "Not restored: " + e.Message;
                return "Not completely restored (" + e.Message + ")." + (keptBefore ? " The save as it was is in the backup “before a restore”: bring that one back." : "");
            }
        }

        /// How Restore's line begins when the backup is back.
        public const string Restored = "Restored: the save as of ";
    }
}
