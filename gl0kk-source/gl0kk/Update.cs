// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// Updates (GL0KK 1.1): GL0KK looks at the newest release of the owner's GitHub repository when it starts. A release
// carries the package (GL0KK-foxhound.zip) and a manifest (gl0kk-update.txt: version, the ZIP's address, size,
// SHA-256 and what is new) with its signature (gl0kk-update.sig), made with the owner's private key, the one that
// signs the players' keys (ECDSA P-256; it never leaves the owner's PC). GL0KK takes an update only when the
// signature is the owner's and the ZIP is exactly the one the manifest names (in the owner's releases, its size, its
// SHA-256); then a copy of GL0KK puts the files in place once GL0KK has closed, and starts the new one. Settings, keys,
// saves and the shader cache are not in GL0KK's folder and stay as they are.
// The owner makes the manifest with: GL0KK.exe --sign-update <zip> --version <x.y> --notes <text file> --out <log>.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GL0KK
{
    class UpdateInfo
    {
        public string Version = "", Date = "", Zip = "", Sha256 = "";
        public long Size;
        public readonly List<string> Notes = new List<string>();
    }

    static class Updater
    {
        /// The owner's repository (owner/name) whose newest release is the update; empty: no updates.
        public const string Repo = "hypernyght2004-spec/GL0KK";
        public const string ManifestName = "gl0kk-update.txt", SignatureName = "gl0kk-update.sig", ZipName = "GL0KK.zip";
        const string Head = "GL0KK-Update 1";

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GL0KK-update"); } }

        static string Releases { get { return "https://github.com/" + Repo + "/releases/"; } }

        static byte[] Fetch(string url, int most)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "GL0KK/" + Program.Version;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            using (WebResponse resp = req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream m = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    m.Write(buf, 0, n);
                    if (m.Length > most) throw new InvalidDataException("too large");
                }
                return m.ToArray();
            }
        }

        /// The newest release's manifest, checked; null with why when there is none, none can be reached, or it is not
        /// the owner's.
        public static UpdateInfo Latest(out string why)
        {
            why = null;
            if (Repo.Length == 0) { why = "no update source"; return null; }
            byte[] text, sig;
            try
            {
                text = Fetch(Releases + "latest/download/" + ManifestName, 64 * 1024);
                sig = Fetch(Releases + "latest/download/" + SignatureName, 4096);
            }
            catch (WebException e)
            {
                HttpWebResponse r = e.Response as HttpWebResponse;
                why = r != null && r.StatusCode == HttpStatusCode.NotFound ? "no release yet" : "no connection to GitHub";
                return null;
            }
            catch (Exception e) { why = e.Message; return null; }
            return Parse(text, sig, Access.OwnerPublicKey, out why);
        }

        /// The manifest if its signature checks out with `publicKey` and it names a ZIP in the owner's releases.
        public static UpdateInfo Parse(byte[] text, byte[] signature, string publicKey, out string why)
        {
            why = null;
            byte[] sig;
            try { sig = Convert.FromBase64String(Encoding.ASCII.GetString(signature).Trim()); }
            catch (FormatException) { why = "the signature is unreadable"; return null; }
            try
            {
                using (CngKey k = CngKey.Import(Convert.FromBase64String(publicKey), CngKeyBlobFormat.EccPublicBlob))
                using (ECDsaCng e = new ECDsaCng(k))
                    if (!e.VerifyData(text, sig)) { why = "not signed by the owner"; return null; }
            }
            catch (CryptographicException) { why = "the signature is unreadable"; return null; }
            UpdateInfo u = new UpdateInfo();
            string[] lines = Encoding.UTF8.GetString(text).Replace("\r\n", "\n").Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != Head) { why = "not a GL0KK update"; return null; }
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                if (key == "version") u.Version = value;
                else if (key == "date") u.Date = value;
                else if (key == "zip") u.Zip = value;
                else if (key == "sha256") u.Sha256 = value.ToLowerInvariant();
                else if (key == "size") long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out u.Size);
                else if (key == "notes")
                    foreach (string n in value.Split('|'))
                        if (n.Trim().Length > 0) u.Notes.Add(n.Trim());
            }
            Version v;
            if (!TryVersion(u.Version, out v)) { why = "the update names no version"; return null; }
            if (!u.Zip.StartsWith(Releases + "download/", StringComparison.OrdinalIgnoreCase) || u.Zip.Contains("..")) { why = "the package is not in the owner's releases"; return null; }
            if (u.Size <= 0 || u.Sha256.Length != 64) { why = "the update names no size or checksum"; return null; }
            return u;
        }

        static bool TryVersion(string s, out Version v)
        {
            v = null;
            try { v = new Version(s); return true; }
            catch (Exception) { return false; }
        }

        /// Whether the update is newer than this GL0KK.
        public static bool Newer(UpdateInfo u)
        {
            Version a, b;
            return TryVersion(u.Version, out a) && TryVersion(Program.Version, out b) && a > b;
        }

        static string Hex(byte[] b)
        {
            StringBuilder s = new StringBuilder(b.Length * 2);
            foreach (byte x in b) s.Append(x.ToString("x2", CultureInfo.InvariantCulture));
            return s.ToString();
        }

        /// The signature (Base64) of `text` with a private key (EccPrivateBlob), as the players' keys are signed.
        public static string Sign(byte[] text, byte[] privateBlob)
        {
            using (CngKey k = CngKey.Import(privateBlob, CngKeyBlobFormat.EccPrivateBlob))
            using (ECDsaCng e = new ECDsaCng(k))
                return Convert.ToBase64String(e.SignData(text));
        }

        /// Downloads the ZIP (progress: bytes so far, bytes in all), checks it against the manifest and unpacks it: the
        /// folder that holds GL0KK.exe and victory.exe, or null with why.
        public static string Download(UpdateInfo u, Action<long, long> progress, Func<bool> cancelled, out string why)
        {
            why = null;
            try
            {
                string dir = Path.Combine(Dir, u.Version);
                string zip = Path.Combine(dir, ZipName);
                Directory.CreateDirectory(dir);
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(u.Zip);
                req.UserAgent = "GL0KK/" + Program.Version;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                using (WebResponse resp = req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream f = new FileStream(zip, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[65536];
                    long done = 0;
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (cancelled()) { why = "cancelled"; return null; }
                        f.Write(buf, 0, n);
                        done += n;
                        if (done > u.Size) { why = "the download is larger than the release says"; return null; }
                        progress(done, u.Size);
                    }
                }
                if (new FileInfo(zip).Length != u.Size) { why = "the download is incomplete"; return null; }
                string sum;
                using (SHA256 sha = SHA256.Create())
                using (FileStream f = File.OpenRead(zip))
                    sum = Hex(sha.ComputeHash(f));
                if (sum != u.Sha256) { why = "the download is not the owner's package (its checksum differs)"; return null; }
                string files = Path.Combine(dir, "files");
                if (Directory.Exists(files)) Directory.Delete(files, true);
                ZipFile.ExtractToDirectory(zip, files);
                string root = Path.Combine(files, "GL0KK");
                if (!Directory.Exists(root)) root = Path.Combine(files, "GL0KK-foxhound");
                if (!Directory.Exists(root)) root = files;
                if (!File.Exists(Path.Combine(root, "GL0KK.exe")) || !File.Exists(Path.Combine(root, "victory.exe")) && !Directory.Exists(Path.Combine(root, "engine")))
                {
                    why = "the package holds no GL0KK.exe or no renderer";
                    return null;
                }
                return root;
            }
            catch (Exception e) { why = e.Message; return null; }
        }

        /// Starts a copy of GL0KK that puts the files of `root` into `target` once this GL0KK has ended, and then
        /// starts the new one there.
        public static bool Launch(string root, string target, out string why)
        {
            why = null;
            try
            {
                string updater = Path.Combine(Dir, "gl0kk-updater.exe");
                File.Copy(Application.ExecutablePath, updater, true);
                ProcessStartInfo i = new ProcessStartInfo(updater, "--apply-update \"" + root.TrimEnd('\\') + "\" \"" + target.TrimEnd('\\') + "\" " +
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
                i.UseShellExecute = false;
                i.WorkingDirectory = Dir;
                Process.Start(i);
                return true;
            }
            catch (Exception e) { why = e.Message; return false; }
        }

        /// --apply-update <from> <to> <pid>: waits for GL0KK (process pid) to end, copies every file of <from> into
        /// <to> (GL0KK.exe last: a failed copy leaves the old one, which offers the update again) and starts
        /// <to>\GL0KK.exe. A log in GL0KK-update\apply.log.
        public static int ApplyTool(string from, string to, string pidText)
        {
            StringBuilder log = new StringBuilder();
            int code = 0;
            string failed = null;
            try
            {
                int pid;
                if (int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out pid))
                {
                    try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(60000); }
                    catch (ArgumentException) { }
                }
                Thread.Sleep(400);
                List<string> all = new List<string>(Directory.GetFiles(from, "*", SearchOption.AllDirectories));
                all.Sort(delegate(string a, string b)
                {
                    bool ga = Path.GetFileName(a).Equals("GL0KK.exe", StringComparison.OrdinalIgnoreCase);
                    bool gb = Path.GetFileName(b).Equals("GL0KK.exe", StringComparison.OrdinalIgnoreCase);
                    return ga == gb ? string.CompareOrdinal(a, b) : ga ? 1 : -1;
                });
                foreach (string src in all)
                {
                    string rel = src.Substring(from.Length).TrimStart('\\', '/');
                    string dst = Path.Combine(to, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    for (int attempt = 0; ; attempt++)
                    {
                        try { File.Copy(src, dst, true); break; }
                        catch (IOException) { if (attempt >= 20) throw; Thread.Sleep(500); }
                        catch (UnauthorizedAccessException) { if (attempt >= 20) throw; Thread.Sleep(500); }
                    }
                    log.AppendLine("put in place: " + rel);
                }
            }
            catch (Exception e)
            {
                failed = e.Message;
                log.AppendLine("FAILED: " + e.Message);
                code = 1;
            }
            try { File.WriteAllText(Path.Combine(Dir, "apply.log"), log.ToString()); }
            catch (Exception) { }
            if (failed != null)
                MessageBox.Show("The update could not be put in place (" + failed + ").\n\nGL0KK starts as it was and offers the update again.",
                    "GL0KK update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            try
            {
                ProcessStartInfo i = new ProcessStartInfo(Path.Combine(to, "GL0KK.exe"));
                i.UseShellExecute = false;
                i.WorkingDirectory = to;
                Process.Start(i);
            }
            catch (Exception) { }
            return code;
        }

        /// --update-test <out>: the newest release as GL0KK sees it at its start, and its package downloaded and checked
        /// as for an update, not put in place (the download is removed again). 0: all of it fine.
        public static int TestTool(string outFile)
        {
            StringBuilder o = new StringBuilder();
            string why;
            UpdateInfo u = Latest(out why);
            if (u == null)
            {
                File.WriteAllText(outFile, "NO UPDATE SEEN: " + why + "\r\n");
                return 1;
            }
            o.AppendLine("release " + u.Version + " (" + u.Date + "), signed by the owner; newer than this GL0KK " + Program.Version + ": " + (Newer(u) ? "yes" : "no"));
            o.AppendLine("package " + u.Zip + ", " + u.Size + " bytes, sha256 " + u.Sha256);
            foreach (string n in u.Notes) o.AppendLine("  note: " + n);
            string root = Download(u, delegate(long done, long all) { }, delegate { return false; }, out why);
            if (root != null)
            {
                o.AppendLine("downloaded, size and sha256 as signed, unpacked:");
                foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    o.AppendLine("  " + f.Substring(root.Length).TrimStart('\\') + " " + new FileInfo(f).Length);
            }
            else o.AppendLine("DOWNLOAD FAILED: " + why);
            try { Directory.Delete(Path.Combine(Dir, u.Version), true); }
            catch (Exception) { }
            File.WriteAllText(outFile, o.ToString());
            return root != null ? 0 : 1;
        }

        /// --sign-update <zip> --version <x.y> --notes <file> --out <log>: on the owner's PC, the manifest and its
        /// signature beside the ZIP, for the release v<x.y> of the repository (notes: one line each). 0: made,
        /// 1: refused (why in the log).
        public static int SignTool(string zip, string version, string notesFile, string outFile)
        {
            try
            {
                if (!File.Exists(Access.OwnerKeyFile)) throw new InvalidOperationException("no owner key on this PC");
                Version v;
                if (string.IsNullOrEmpty(version) || !TryVersion(version, out v)) throw new ArgumentException("--version x.y is needed");
                byte[] data = File.ReadAllBytes(zip);
                string sum;
                using (SHA256 sha = SHA256.Create()) sum = Hex(sha.ComputeHash(data));
                List<string> notes = new List<string>();
                if (!string.IsNullOrEmpty(notesFile))
                    foreach (string l in File.ReadAllLines(notesFile, Encoding.UTF8))
                        if (l.Trim().Length > 0) notes.Add(l.Trim().Replace("|", "/"));
                StringBuilder t = new StringBuilder();
                t.Append(Head).Append('\n');
                t.Append("version=").Append(version).Append('\n');
                t.Append("date=").Append(DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\n');
                t.Append("zip=").Append(Releases).Append("download/v").Append(version).Append('/').Append(ZipName).Append('\n');
                t.Append("size=").Append(data.LongLength.ToString(CultureInfo.InvariantCulture)).Append('\n');
                t.Append("sha256=").Append(sum).Append('\n');
                t.Append("notes=").Append(string.Join("|", notes.ToArray())).Append('\n');
                byte[] text = new UTF8Encoding(false).GetBytes(t.ToString());
                string sig = Sign(text, File.ReadAllBytes(Access.OwnerKeyFile));
                string why;
                if (Parse(text, Encoding.ASCII.GetBytes(sig), Access.OwnerPublicKey, out why) == null)
                    throw new InvalidOperationException("the signature does not check out with this GL0KK's public key (" + why + ")");
                string dir = Path.GetDirectoryName(Path.GetFullPath(zip));
                File.WriteAllBytes(Path.Combine(dir, ManifestName), text);
                File.WriteAllText(Path.Combine(dir, SignatureName), sig + "\n", Encoding.ASCII);
                File.WriteAllText(outFile, "SIGNED v" + version + " " + data.LongLength + " bytes sha256 " + sum + "\r\n");
                return 0;
            }
            catch (Exception e)
            {
                File.WriteAllText(outFile, "FAILED: " + e.Message + "\r\n");
                return 1;
            }
        }
    }

    partial class MainWindow
    {
        UpdateInfo update;              // a newer release, checked
        string updateState = "";        // "up to date", or why there is none
        bool updating;
        GlButton updateButton;          // in the bar at the top, right: "What's new", or "Update x.y"

        void BuildUpdateButton()
        {
            // design B: in the bar at the top, left of the update's state
            updateButton = new GlButton("What's new", Gl.GStar, Look.Ghost);
            updateButton.Bounds = Gl.R(0, 16, 176, 36);
            updateButton.Click += delegate { if (update != null) StartUpdate(); else ShowNews(); };
            tips.SetToolTip(updateButton, "What is new in this version.");
            top.Controls.Add(updateButton);
        }

        void ShowUpdateButton()
        {
            if (updateButton == null) return;
            bool ready = update != null, unseen = store.Get("gl0kk_news", "") != Program.Version;
            updateButton.Text = ready ? "Update " + update.Version : unseen ? "New in " + Program.Version : "What's new";
            updateButton.Glyph = ready ? Gl.GRefresh : Gl.GStar;
            updateButton.Kind = ready ? Look.Primary : unseen ? Look.Secondary : Look.Ghost;
            updateButton.Visible = !preparing;
            tips.SetToolTip(updateButton, ready ? "GL0KK " + update.Version + (update.Notes.Count > 0 ? ": " + string.Join(" · ", update.Notes.ToArray()) : "") : "What is new in this version.");
            updateButton.Invalidate();
            LayoutChrome();
        }

        void ShowNews()
        {
            using (NewsDialog d = new NewsDialog()) d.ShowDialog(this);
            if (store.Get("gl0kk_news", "") != Program.Version && !Program.Snapshot)
            {
                store.Set("gl0kk_news", Program.Version);
                store.Save();
            }
            ShowUpdateButton();
        }

        /// In the background at the start: the newest release, and whether it is newer than this GL0KK.
        void CheckForUpdate()
        {
            if (Program.Snapshot || Updater.Repo.Length == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string why;
                UpdateInfo u = Updater.Latest(out why);
                Ui(delegate
                {
                    if (u != null && Updater.Newer(u))
                    {
                        update = u;
                        updateState = "";
                        if (game == null && !preparing) Say("GL0KK " + u.Version + " is ready – “Update " + u.Version + "” at the top right.", Gl.A2);
                    }
                    else updateState = u != null ? "up to date" : (why ?? "");
                    ShowUpdateButton();
                    RefreshChips();
                });
            });
        }

        void StartUpdate()
        {
            if (update == null || updating) return;
            if (game != null || preparing) { Say("Quit the game first: the update replaces GL0KK and victory.exe.", Gl.Warn); return; }
            UpdateInfo u = update;
            string notes = u.Notes.Count > 0 ? "\n\nWhat's new:\n• " + string.Join("\n• ", u.Notes.ToArray()) : "";
            string ask = "GL0KK " + u.Version + (u.Date.Length > 0 ? " (" + u.Date + ")" : "") + notes + "\n\nDownload " + FoxhoundMonitor.Util.Size(u.Size / 1048576.0) +
                " and install it now? GL0KK closes and starts again; your settings, keys and saves stay.";
            if (MessageBox.Show(this, ask, "GL0KK update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            updating = true;
            preparing = true;
            cancelled = false;
            Go("start");
            RefreshAll();
            hero.Head = "Updating …";
            hero.ProgressHead = "Downloading GL0KK " + u.Version;
            hero.ProgressText = "From the owner's GitHub releases, checked against the owner's signature.";
            hero.Progress = 0;
            play.Visible = false;
            tune.Visible = false;
            cancel.Visible = true;
            hero.Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string why;
                long shown = -1;
                string root = Updater.Download(u, delegate(long done, long all)
                {
                    long pct = done * 100 / Math.Max(1, all);
                    if (pct == shown) return;
                    shown = pct;
                    Ui(delegate
                    {
                        hero.Progress = (double)done / Math.Max(1, all);
                        hero.ProgressText = (done >> 20) + " of " + (all >> 20) + " MB · checked against the owner's signature";
                        hero.Invalidate();
                    });
                }, delegate { return cancelled; }, out why);
                Ui(delegate
                {
                    string why2 = why;
                    if (root != null && Updater.Launch(root, here, out why2))
                    {
                        hero.ProgressHead = "Installing GL0KK " + u.Version;
                        hero.ProgressText = "GL0KK closes and starts again in a moment.";
                        hero.Progress = 1;
                        hero.Invalidate();
                        preparing = false;      // (else OnClosing keeps the window, as while a game is prepared)
                        Close();
                        return;
                    }
                    updating = false;
                    preparing = false;
                    hero.Progress = -1;
                    hero.Head = "Ready to play";
                    cancel.Visible = false;
                    RefreshAll();
                    Say("The update was not installed: " + why2 + ".", why2 == "cancelled" ? Gl.Sub : Gl.Bad);
                });
            });
        }

        /// The start page's little signs under PLAY: RAM, the game's files, the update.
        void RefreshChips()
        {
            if (hero == null) return;
            List<Cell> c = new List<Cell>();
            double free = Ram.FreeGb();
            if (!double.IsNaN(free))
            {
                double left = game != null ? free : free - Ram.GameNeedGb(Foxhound.Settings.SeriesS(store));
                string value = game != null ? FoxhoundMonitor.Util.F(free, 1) + " GB free"
                    : left < 0 ? FoxhoundMonitor.Util.F(-left, 1) + " GB short" : FoxhoundMonitor.Util.F(left, 1) + " GB to spare";
                bool ok = left >= Ram.Enough;
                c.Add(new Cell("Memory", value, left < 1.5 ? Gl.Bad : ok ? Gl.Good : Gl.Warn, ok));
            }
            string exe = store.Get("game_exe", "");
            if (exe.Length == 0 || !File.Exists(exe)) c.Add(new Cell("Game files", "No game folder", Gl.Warn, false));
            else
            {
                List<string> missing = GameFiles.Missing(exe, false);
                c.Add(new Cell("Game files", missing.Count == 0 ? "Complete" : missing.Count + " missing", missing.Count == 0 ? Gl.Good : Gl.Bad, missing.Count == 0));
            }
            if (Engine.On)
            {
                bool ready = Engine.CacheReady(here, card);
                // GL0KK 1.4.6: a cache another engine filled (an update of GL0KK brought a new one) is made again, once
                bool stale = ready && Engine.CacheStale(here, card);
                c.Add(new Cell("Shader cache", stale ? "New engine: ~5 min once" : ready ? "Ready" : "First start: ~5 min", ready && !stale ? Gl.Good : Gl.Warn, ready && !stale));
            }
            hero.Chips = c;
            hero.Invalidate();
        }
    }
}
