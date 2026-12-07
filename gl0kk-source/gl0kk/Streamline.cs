// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// DLSS for GeForce RTX cards. The game's DLSS runs through NVIDIA's Streamline SDK, which NVIDIA's licence does not let
// us ship. GL0KK fetches it once, asked first, on the player's own PC from NVIDIA's GitHub release: the zip is checked
// against the release's SHA-256, the DLLs of its bin\x64 (Streamline and DLSS) against NVIDIA's Authenticode signature,
// and they are kept in %LOCALAPPDATA%\foxhound\streamline\v<version> with NVIDIA's licence texts.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    static class StreamlineGet
    {
        public const string Version = "2.14.16";
        public const string Url = "https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip";
        public const string Page = "https://github.com/NVIDIA-RTX/Streamline/releases/tag/v2.14.16";
        public const string Licence = "https://github.com/NVIDIA-RTX/Streamline/blob/main/license.txt";
        // The release file as GitHub lists it (its API's size and digest, 2026-12-02).
        public const long Size = 276016170;
        const string Sha256 = "32041e51db0cab709a271b72a352281b690c2abbd669a827809401a5dd23956b";

        public static string Root { get { return Path.Combine(Store.Dir, "streamline"); } }
        public static string Folder { get { return Path.Combine(Root, "v" + Version); } }

        /// A GeForce RTX card (DLSS runs on its tensor cores).
        public static bool Rtx(Card c) { return c.Nvidia && Regex.IsMatch(c.Name, @"\bRTX\b", RegexOptions.IgnoreCase); }

        /// A GeForce RTX card without Streamline's folder: DLSS can be fetched.
        public static bool Missing(Store s, Card c) { return Rtx(c) && Settings.StreamlineDir(s).Length == 0; }

        /// What is asked before the download (atPlay: at PLAY, where No plays without DLSS).
        public static string Question(bool atPlay)
        {
            return "DLSS for your GeForce RTX card\n\n" +
                "GL0KK can download NVIDIA's Streamline SDK once (263 MB) from NVIDIA's GitHub page:\n" + Page + "\n\n" +
                "NVIDIA's licence applies to it:\n" + Licence + "\n\n" +
                "Its DLSS files (about 120 MB) are kept in your AppData folder; each is checked for NVIDIA's signature.\n\n" +
                "Yes: download now; then DLSS Balanced is on (change it under Graphics).\n" +
                (atPlay ? "No: play without DLSS. You can get it later under System → NVIDIA Streamline."
                        : "No: pick an unpacked Streamline SDK folder yourself.");
        }

        /// Fetches, checks and unpacks NVIDIA's release; the folder of sl.interposer.dll, or null with the reason in `why`
        /// ("cancelled" when `stop` said so). `progress(bytes, of, step)` is called on this thread.
        public static string Get(Action<long, long, string> progress, Func<bool> stop, out string why)
        {
            why = null;
            string part = Path.Combine(Root, "download.part");
            string fresh = Folder + ".new";
            bool done = false;
            try
            {
                Directory.CreateDirectory(Root);
                long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))).AvailableFreeSpace;
                if (free < (600L << 20)) { why = "not enough free space on the drive (about 600 MB are needed)"; return null; }
                // TLS 1.2 (the .NET Framework's own default can be older).
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                progress(0, Size, "Connecting to NVIDIA's GitHub page");
                long got = 0;
                string hash;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Url);
                req.UserAgent = "GL0KK";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                using (WebResponse resp = req.GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (FileStream dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] buf = new byte[1 << 20];
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (stop()) { why = "cancelled"; return null; }
                        dst.Write(buf, 0, n);
                        sha.TransformBlock(buf, 0, n, null, 0);
                        got += n;
                        progress(got, Size, "Downloading");
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
                if (got != Size || hash != Sha256)
                {
                    why = "the download is not NVIDIA's release file (" + (got != Size ? got + " bytes instead of " + Size : "its SHA-256 differs") + ")";
                    return null;
                }
                progress(Size, Size, "Unpacking");
                if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
                Directory.CreateDirectory(fresh);
                using (ZipArchive zip = ZipFile.OpenRead(part))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string name = e.FullName.Replace('\\', '/');
                        bool x64 = name.StartsWith("bin/x64/", StringComparison.Ordinal) && name.IndexOf('/', 8) < 0 && e.Name.Length > 0;
                        // Streamline and its plugins, DLSS's own DLLs and the licence texts beside them; nothing else.
                        bool wanted = x64 && (Regex.IsMatch(e.Name, @"^(sl\.|nvngx_)[A-Za-z0-9_.]+\.dll$", RegexOptions.IgnoreCase)
                            || e.Name.EndsWith(".license.txt", StringComparison.OrdinalIgnoreCase));
                        if (!wanted && name != "license.txt" && name != "3rd-party-licenses.md") continue;
                        if (stop()) { why = "cancelled"; return null; }
                        e.ExtractToFile(Path.Combine(fresh, e.Name), true);
                    }
                }
                progress(Size, Size, "Checking NVIDIA's signatures");
                string[] dlls = Directory.GetFiles(fresh, "*.dll");
                if (!File.Exists(Path.Combine(fresh, "sl.interposer.dll")) || dlls.Length < 4)
                {
                    why = "the release does not hold Streamline's files where they are expected";
                    return null;
                }
                foreach (string dll in dlls)
                {
                    string bad = Signed(dll);
                    if (bad != null) { why = Path.GetFileName(dll) + " " + bad; return null; }
                }
                if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
                Directory.Move(fresh, Folder);
                done = true;
                return Folder;
            }
            catch (Exception e)
            {
                why = e.Message;
                return null;
            }
            finally
            {
                try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { }
                if (!done) { try { if (Directory.Exists(fresh)) Directory.Delete(fresh, true); } catch (Exception) { } }
            }
        }

        /// Null when `path` carries a valid Authenticode signature by NVIDIA Corporation, else why not.
        public static string Signed(string path)
        {
            int code = Trust.Verify(path);
            if (code != 0) return "is not validly signed (0x" + code.ToString("x8") + ")";
            try
            {
                string subject = X509Certificate.CreateFromSignedFile(path).Subject;
                if (subject.IndexOf("NVIDIA Corporation", StringComparison.OrdinalIgnoreCase) < 0) return "is signed by someone else (" + subject + ")";
            }
            catch (Exception e) { return "has a signer that cannot be read (" + e.Message + ")"; }
            return null;
        }
    }

    /// WinVerifyTrust: whether a file's Authenticode signature is valid (0) and trusted on this PC.
    static class Trust
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileData
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

        // WINTRUST_ACTION_GENERIC_VERIFY_V2
        static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        public static int Verify(string path)
        {
            FileData file = new FileData();
            file.cbStruct = (uint)Marshal.SizeOf(typeof(FileData));
            file.pcwszFilePath = path;
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileData)));
            try
            {
                Marshal.StructureToPtr(file, pFile, false);
                TrustData data = new TrustData();
                data.cbStruct = (uint)Marshal.SizeOf(typeof(TrustData));
                data.dwUIChoice = 2;                 // WTD_UI_NONE
                data.fdwRevocationChecks = 0;        // WTD_REVOKE_NONE
                data.dwUnionChoice = 1;              // WTD_CHOICE_FILE
                data.pFile = pFile;
                data.dwStateAction = 1;              // WTD_STATEACTION_VERIFY
                data.dwProvFlags = 0x10 | 0x1000;    // WTD_REVOCATION_CHECK_NONE | WTD_CACHE_ONLY_URL_RETRIEVAL
                Guid action = GenericVerifyV2;
                int code = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                data.dwStateAction = 2;              // WTD_STATEACTION_CLOSE
                WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                return code;
            }
            finally
            {
                Marshal.DestroyStructure(pFile, typeof(FileData));
                Marshal.FreeHGlobal(pFile);
            }
        }
    }

    /// The download of Streamline with its progress. OK when DLSS's folder is there (Result), else Cancel (Why says why:
    /// "cancelled" when the player stopped it).
    class StreamlineDialog : Form
    {
        public string Result, Why;
        volatile bool stop, finished;
        bool pretending;
        long got, of = StreamlineGet.Size;
        string step = "Connecting";
        readonly GlButton cancel;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();

        public StreamlineDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "GL0KK – DLSS";
            cancel = new GlButton("Cancel", "", Look.Ghost);
            cancel.Bounds = Gl.R(400, 150, 110, 44);
            cancel.Click += delegate { Stop(); };
            Controls.Add(cancel);
            ClientSize = new Size(Gl.P(540), Gl.P(214));
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Stop(); };
            tick.Interval = 250;
            tick.Tick += delegate { Invalidate(); };
        }

        /// For a picture of the window (--snapshot <png> --page dlss): a download at `bytes`, nothing running.
        public void Pretend(long bytes, string what)
        {
            got = bytes;
            step = what;
            finished = true;
            pretending = true;
        }

        void Stop()
        {
            if (finished) return;
            stop = true;
            step = "Stopping …";
            cancel.Enabled = false;
            Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (pretending) return;
            tick.Start();
            Thread worker = new Thread(delegate()
            {
                string why;
                string folder = StreamlineGet.Get(delegate(long a, long b, string s) { Interlocked.Exchange(ref got, a); Interlocked.Exchange(ref of, b); step = s; },
                    delegate { return stop; }, out why);
                finished = true;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        tick.Stop();
                        Result = folder;
                        Why = why;
                        DialogResult = folder != null ? DialogResult.OK : DialogResult.Cancel;
                    });
                }
                catch (InvalidOperationException) { }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Closed while the download runs (Alt+F4): it is stopped, and the window closes once it has.
            if (!finished) { e.Cancel = true; Stop(); }
            base.OnFormClosing(e);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win.Round(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle r = ClientRectangle;
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(16, 14, 36), Gl.Bg, 90f)) g.FillRectangle(b, r);
            Gl.Orb(g, r.Width * 0.9f, 0, r.Width * 0.6f, r.Height * 0.4f, Gl.Good, 40);
            using (Pen edge = new Pen(Gl.Alpha(Gl.A1, 120), Gl.K)) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            Gl.Glyph(g, Gl.GDown, Gl.IconBig, Gl.Good, Gl.R(26, 24, 34, 34));
            Gl.Write(g, "DLSS: NVIDIA Streamline", Gl.H2, Gl.Text, Gl.R(68, 20, 450, 40), Gl.LeftMid);
            long a = Interlocked.Read(ref got), b2 = Math.Max(1, Interlocked.Read(ref of));
            Gl.Write(g, step + " · " + (a >> 20) + " of " + (b2 >> 20) + " MB, from NVIDIA's GitHub page (once)", Gl.Small, Gl.Sub, Gl.R(30, 70, 480, 22), Gl.LeftMid);
            Rectangle bar = Gl.R(30, 104, 480, 14);
            using (SolidBrush well = new SolidBrush(Gl.Well)) g.FillRectangle(well, bar);
            int w = (int)(bar.Width * Math.Min(1.0, (double)a / b2));
            if (w > 0) using (SolidBrush fill = new SolidBrush(Gl.Good)) g.FillRectangle(fill, new Rectangle(bar.X, bar.Y, w, bar.Height));
            using (Pen line = new Pen(Gl.Line, Gl.K)) g.DrawRectangle(line, bar);
        }
    }
}
