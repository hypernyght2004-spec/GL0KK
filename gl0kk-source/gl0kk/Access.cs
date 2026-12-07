// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// Keys: until GL0KK 1.1 the game started only for players with a key from the owner. Since GL0KK 1.2 (3 December 2026)
// the owner has turned that off: GL0KK and victory.exe start the game without a key (Play.cs and victory.exe no longer
// ask). Still in use: the owner's key pair (ECDSA P-256; the private key never leaves the owner's PC,
// %LOCALAPPDATA%\GL0KK-owner), which signs GL0KK's updates (Update.cs). The key functions below are left for the
// owner's tools (--new-keys, --make-key, --check-key) and are not asked for before a game.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Foxhound;
using Microsoft.Win32;

namespace GL0KK
{
    static class Access
    {
        // The owner's public key (EccPublicBlob, P-256), made with --new-keys on the owner's PC.
        public const string OwnerPublicKey = "RUNTMSAAAAAUNsYLzq7Ed6TtX1/XOcPeBt+6KTntjqUjN5dEjCe/6/SAsnueqtDPpnlKBhAS9ualr7MKbB4f9cyf7AnOkhOn";
        // Key numbers (8 hex digits, as --make-key prints them) that no longer open GL0KK; the same list is in
        // apps\victory\src\key.rs. dbd43fdc: a key for every PC, made only to test this.
        static readonly string[] Revoked = { "dbd43fdc" };

        public const string Prefix = "GL0KK1.";
        public static string OwnerDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GL0KK-owner"); } }
        public static string OwnerKeyFile { get { return Path.Combine(OwnerDir, "owner.key"); } }

        /// What a valid key says.
        public class Info
        {
            public string Name = "", Id = "";
            public bool Bound;
        }

        /// Whether the game may start: a valid key is kept (or the owner's private key is on this PC), else asked for
        /// (and kept when valid). False: no key, not started.
        public static bool Unlocked(IWin32Window window, Store s)
        {
            if (OwnerPublicKey.Length == 0 || Program.Snapshot) return true;
            Info info;
            string why;
            if (Check(s.Get("gl0kk_key", ""), OwnerPublicKey, PcHash(), out info, out why)) return true;
            if (IsOwnerPc()) return true;
            using (KeyDialog d = new KeyDialog(s.Get("gl0kk_key", "").Length > 0 ? why : null))
            {
                if (d.ShowDialog(window) != DialogResult.OK) return false;
                s.Set("gl0kk_key", d.Key);
                s.Save();
                return true;
            }
        }

        /// The player a kept key names ("" when none is valid).
        public static string Holder(Store s)
        {
            Info info;
            string why;
            if (OwnerPublicKey.Length > 0 && Check(s.Get("gl0kk_key", ""), OwnerPublicKey, PcHash(), out info, out why)) return info.Name;
            return IsOwnerPc() ? "owner" : "";
        }

        /// Whether `key` is valid for `publicKey` on a PC whose code hash is `pc`: what it says in `info`, or why not.
        public static bool Check(string key, string publicKey, byte[] pc, out Info info, out string why)
        {
            info = null;
            why = null;
            // (Spaces and line breaks a chat put into a pasted key do not count.)
            StringBuilder plain = new StringBuilder();
            foreach (char ch in key ?? "")
                if (!char.IsWhiteSpace(ch)) plain.Append(ch);
            key = plain.ToString();
            if (key.Length == 0) { why = "no key"; return false; }
            if (!key.StartsWith(Prefix, StringComparison.Ordinal)) { why = "this is not a GL0KK key"; return false; }
            byte[] all;
            try { all = Unbase64Url(key.Substring(Prefix.Length)); }
            catch (FormatException) { why = "the key is not complete (copy all of it)"; return false; }
            if (all.Length < 1 + 4 + 1 + 1 + 64) { why = "the key is not complete (copy all of it)"; return false; }
            byte[] payload = new byte[all.Length - 64], sig = new byte[64];
            Buffer.BlockCopy(all, 0, payload, 0, payload.Length);
            Buffer.BlockCopy(all, payload.Length, sig, 0, 64);
            try
            {
                using (CngKey k = CngKey.Import(Convert.FromBase64String(publicKey), CngKeyBlobFormat.EccPublicBlob))
                using (ECDsaCng ecdsa = new ECDsaCng(k))
                {
                    ecdsa.HashAlgorithm = CngAlgorithm.Sha256;
                    if (!ecdsa.VerifyData(payload, sig)) { why = "the key is not one of the owner's"; return false; }
                }
            }
            catch (CryptographicException) { why = "the key is not one of the owner's"; return false; }
            // version 1 | id (4) | flags (bit 0: bound to a PC) | [pc (8)] | name length | name (UTF-8)
            if (payload[0] != 1) { why = "this key is for another version of GL0KK"; return false; }
            Info i = new Info();
            i.Id = BitConverter.ToString(payload, 1, 4).Replace("-", "").ToLowerInvariant();
            int at = 6;
            i.Bound = (payload[5] & 1) != 0;
            if (i.Bound)
            {
                if (payload.Length < at + 8 + 1) { why = "the key is not complete (copy all of it)"; return false; }
                for (int b = 0; b < 8; b++)
                    if (pc == null || payload[at + b] != pc[b]) { why = "this key is made for another PC"; return false; }
                at += 8;
            }
            int n = payload[at++];
            if (payload.Length != at + n) { why = "the key is not complete (copy all of it)"; return false; }
            i.Name = Encoding.UTF8.GetString(payload, at, n);
            foreach (string r in Revoked)
                if (string.Equals(r, i.Id, StringComparison.OrdinalIgnoreCase)) { why = "this key was blocked by the owner"; return false; }
            info = i;
            return true;
        }

        /// A key for `name` (bound to the PC whose code is `pcCode` unless null), signed with the private key `privateBlob`;
        /// its number in `id`.
        public static string Make(string name, string pcCode, byte[] privateBlob, out string id)
        {
            byte[] nameBytes = Encoding.UTF8.GetBytes(name.Trim());
            if (nameBytes.Length == 0 || nameBytes.Length > 40) throw new ArgumentException("the name must have 1 to 40 bytes");
            byte[] pc = null;
            if (!string.IsNullOrEmpty(pcCode))
            {
                pc = DecodePcCode(pcCode);
                if (pc == null) throw new ArgumentException("the PC code is not valid");
            }
            byte[] rnd = new byte[4];
            using (RNGCryptoServiceProvider r = new RNGCryptoServiceProvider()) r.GetBytes(rnd);
            List<byte> p = new List<byte>();
            p.Add(1);
            p.AddRange(rnd);
            p.Add((byte)(pc != null ? 1 : 0));
            if (pc != null) p.AddRange(pc);
            p.Add((byte)nameBytes.Length);
            p.AddRange(nameBytes);
            byte[] payload = p.ToArray(), sig;
            using (CngKey k = CngKey.Import(privateBlob, CngKeyBlobFormat.EccPrivateBlob))
            using (ECDsaCng ecdsa = new ECDsaCng(k))
            {
                ecdsa.HashAlgorithm = CngAlgorithm.Sha256;
                sig = ecdsa.SignData(payload);
            }
            byte[] all = new byte[payload.Length + sig.Length];
            Buffer.BlockCopy(payload, 0, all, 0, payload.Length);
            Buffer.BlockCopy(sig, 0, all, payload.Length, sig.Length);
            id = BitConverter.ToString(rnd).Replace("-", "").ToLowerInvariant();
            return Prefix + Base64Url(all);
        }

        /// A new key pair: the private blob and the public key (base64), in `publicKey`.
        public static byte[] NewPair(out string publicKey)
        {
            CngKeyCreationParameters c = new CngKeyCreationParameters();
            c.ExportPolicy = CngExportPolicies.AllowPlaintextExport;
            using (CngKey k = CngKey.Create(CngAlgorithm.ECDsaP256, null, c))
            {
                publicKey = Convert.ToBase64String(k.Export(CngKeyBlobFormat.EccPublicBlob));
                return k.Export(CngKeyBlobFormat.EccPrivateBlob);
            }
        }

        /// The public key of a private blob (base64).
        public static string PublicOf(byte[] privateBlob)
        {
            using (CngKey k = CngKey.Import(privateBlob, CngKeyBlobFormat.EccPrivateBlob))
                return Convert.ToBase64String(k.Export(CngKeyBlobFormat.EccPublicBlob));
        }

        /// Whether the owner's private key is on this PC (the owner needs no key of their own): a key signed here with
        /// the private key that is there is valid only when it is the owner's.
        static bool IsOwnerPc()
        {
            try
            {
                if (!File.Exists(OwnerKeyFile)) return false;
                string id, why;
                Info info;
                return Check(Make("owner", null, File.ReadAllBytes(OwnerKeyFile), out id), OwnerPublicKey, null, out info, out why);
            }
            catch (Exception) { return false; }
        }

        /// This PC's code hash: 8 bytes of SHA-256 of Windows' machine id (changes when Windows is installed anew).
        public static byte[] PcHash()
        {
            string id = "";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    if (k != null) id = (k.GetValue("MachineGuid") as string) ?? "";
            }
            catch (Exception) { }
            if (id.Length == 0) id = Environment.MachineName;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes("GL0KK-PC:" + id.ToLowerInvariant()));
                byte[] eight = new byte[8];
                Buffer.BlockCopy(h, 0, eight, 0, 8);
                return eight;
            }
        }

        const string Crockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        /// This PC's code as the player reads it out: 13 characters in groups of 5.
        public static string PcCode()
        {
            byte[] h = PcHash();
            ulong v = 0;
            foreach (byte b in h) v = (v << 8) | b;
            char[] c = new char[13];
            // 64 bits in 13 digits of 5 bits (the first digit holds the top 4).
            for (int i = 12; i >= 0; i--) { c[i] = Crockford[(int)(v & 31)]; v >>= 5; }
            string s = new string(c);
            return s.Substring(0, 5) + "-" + s.Substring(5, 5) + "-" + s.Substring(10);
        }

        static byte[] DecodePcCode(string code)
        {
            string s = code.ToUpperInvariant().Replace("-", "").Replace(" ", "").Replace('O', '0').Replace('I', '1').Replace('L', '1');
            if (s.Length != 13) return null;
            ulong v = 0;
            foreach (char ch in s)
            {
                int d = Crockford.IndexOf(ch);
                if (d < 0) return null;
                v = (v << 5) | (uint)d;
            }
            byte[] b = new byte[8];
            for (int i = 7; i >= 0; i--) { b[i] = (byte)(v & 255); v >>= 8; }
            return b;
        }

        static string Base64Url(byte[] b)
        {
            return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static byte[] Unbase64Url(string s)
        {
            s = s.Trim().Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4) { case 2: s += "=="; break; case 3: s += "="; break; case 1: throw new FormatException(); }
            return Convert.FromBase64String(s);
        }

        // ---- the owner's tools (command line; the private key stays in %LOCALAPPDATA%\GL0KK-owner)

        /// --new-keys <file>: the owner's key pair, made once; the public key into <file>. 0: made, 2: there already.
        public static int NewKeysTool(string outFile)
        {
            if (File.Exists(OwnerKeyFile))
            {
                File.WriteAllText(outFile, "THERE ALREADY " + PublicOf(File.ReadAllBytes(OwnerKeyFile)) + "\r\n");
                return 2;
            }
            Directory.CreateDirectory(OwnerDir);
            string pub;
            byte[] priv = NewPair(out pub);
            File.WriteAllBytes(OwnerKeyFile, priv);
            File.WriteAllText(Path.Combine(OwnerDir, "owner.pub"), pub + "\r\n");
            File.WriteAllText(outFile, "MADE " + pub + "\r\n");
            return 0;
        }

        /// --make-key <name> --pc <code> --out <file>: a key for a player on the PC with that code, into <file> (the key
        /// alone on its first line, then its number). --pc any: a key for every PC, which can be passed on.
        /// 0: made, 1: refused (why in the file).
        public static int MakeKeyTool(string name, string pcCode, string outFile)
        {
            try
            {
                if (!File.Exists(OwnerKeyFile)) throw new InvalidOperationException("no owner key on this PC (" + OwnerKeyFile + ")");
                if (string.IsNullOrEmpty(pcCode) || pcCode.Trim().Length == 0) throw new ArgumentException("the player's PC code is needed (--pc <code>)");
                bool any = string.Equals(pcCode.Trim(), "any", StringComparison.OrdinalIgnoreCase);
                string id;
                string key = Make(name, any ? null : pcCode, File.ReadAllBytes(OwnerKeyFile), out id);
                File.WriteAllText(outFile, key + "\r\nkey number " + id + " for " + name.Trim() + (any ? ", every PC" : ", PC " + pcCode.Trim().ToUpperInvariant()) + "\r\n");
                return 0;
            }
            catch (Exception e)
            {
                File.WriteAllText(outFile, "FAILED: " + e.Message + "\r\n");
                return 1;
            }
        }

        /// --check-key <key> --out <file>: what GL0KK says of a key on this PC.
        public static int CheckKeyTool(string key, string outFile)
        {
            Info info = null;
            string why = null;
            bool ok = OwnerPublicKey.Length > 0 && Check(key, OwnerPublicKey, PcHash(), out info, out why);
            if (OwnerPublicKey.Length == 0) why = "this GL0KK has no owner key built in";
            File.WriteAllText(outFile, (ok ? "VALID " + info.Name + " (number " + info.Id + (info.Bound ? ", bound to this PC" : ", every PC") + ")" : "INVALID: " + why)
                + "\r\nPC code " + PcCode() + ", owner's PC: " + (IsOwnerPc() ? "yes" : "no") + "\r\n");
            return ok ? 0 : 1;
        }
    }

    /// Asks for the key: pasted once; the PC code shown for keys bound to a PC.
    class KeyDialog : Form
    {
        public string Key = "";
        readonly TextBox box;
        readonly Words error;
        readonly string pc = Access.PcCode();

        public KeyDialog(string problem)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "GL0KK – Key";
            Panel well = new Panel();
            well.BackColor = Gl.Well;
            well.Bounds = Gl.R(30, 124, 520, 40);
            box = new TextBox();
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Gl.Well;
            box.ForeColor = Gl.Text;
            box.Font = Gl.Mono;
            box.Bounds = new Rectangle(Gl.P(10), Gl.P(11), Gl.P(500), Gl.P(20));
            well.Controls.Add(box);
            Controls.Add(well);
            error = new Words(problem != null ? "Not accepted: " + problem + "." : "", Gl.Small, Gl.Bad);
            error.Bounds = Gl.R(30, 172, 520, 22);
            Controls.Add(error);
            Words pcWords = new Words("Your PC code:  " + pc, Gl.SmallBold, Gl.Text);
            pcWords.Bounds = Gl.R(30, 206, 400, 22);
            Controls.Add(pcWords);
            GlButton copy = new GlButton("Copy", "", Look.Ghost);
            copy.Bounds = Gl.R(440, 198, 110, 38);
            copy.Click += delegate { try { Clipboard.SetText(pc); error.Color = Gl.Good; error.Text = "PC code copied."; error.Invalidate(); } catch (Exception) { } };
            Controls.Add(copy);
            GlButton go = new GlButton("Unlock", Gl.GCheck, Look.Primary);
            go.Bounds = Gl.R(30, 252, 220, 46);
            go.Click += delegate { Try(); };
            Controls.Add(go);
            GlButton cancel = new GlButton("Cancel", "", Look.Ghost);
            cancel.Bounds = Gl.R(262, 252, 120, 46);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            ClientSize = new Size(Gl.P(580), Gl.P(322));
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; Try(); }
            };
        }

        /// For a picture of the window (--snapshot <png> --page key).
        public void Pretend(string key) { box.Text = key; }

        void Try()
        {
            Access.Info info;
            string why;
            string key = box.Text.Trim();
            if (Access.Check(key, Access.OwnerPublicKey, Access.PcHash(), out info, out why))
            {
                Key = key;
                DialogResult = DialogResult.OK;
                return;
            }
            error.Color = Gl.Bad;
            error.Text = "Not accepted: " + why + ".";
            error.Invalidate();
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle r = ClientRectangle;
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(16, 14, 36), Gl.Bg, 90f)) g.FillRectangle(b, r);
            Gl.Orb(g, r.Width * 0.9f, 0, r.Width * 0.6f, r.Height * 0.4f, Gl.A1, 40);
            using (Pen edge = new Pen(Gl.Alpha(Gl.A1, 120), Gl.K)) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            Gl.Glyph(g, Gl.GKey, Gl.IconBig, Gl.A2, Gl.R(26, 24, 34, 34));
            Gl.Write(g, "Enter your key", Gl.H2, Gl.Text, Gl.R(68, 20, 480, 40), Gl.LeftMid);
            Gl.Write(g, "The game starts only with a key from the owner, made for this PC: send the owner your PC code (below), then paste the key you get. Only once: GL0KK keeps it.", Gl.Small, Gl.Sub, Gl.R(30, 66, 520, 52), Gl.Wrap);
        }
    }
}
