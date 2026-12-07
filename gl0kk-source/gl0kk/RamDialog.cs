// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// The RAM booster (GL0KK 1.1): before the game starts, how much RAM it will have left (free now minus what it takes),
// and the programs to close for more. Windows are asked to close as when their X is clicked (a program may ask to
// save first); browsers, messengers and background apps that are still running after that (in the tray, without a
// window) are ended, nothing else is. Windows' own processes, security, fan, keyboard/mouse/RGB, VPN, audio and
// anti-cheat software are never listed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GL0KK
{
    enum RamKind { Browser, Background, Messenger, Other }

    class BigProgram
    {
        public string Name;
        public double Mb;            // the RAM its processes hold together (working sets), MB
        public bool Browser;
        public RamKind Kind = RamKind.Other;
        public readonly List<int> Windows = new List<int>();
        public readonly List<int> All = new List<int>();

        /// Ticked at first: browsers and background apps (the game needs neither); messengers and the rest by choice.
        public bool Ticked { get { return Kind == RamKind.Browser || Kind == RamKind.Background; } }

        public string Note
        {
            get
            {
                if (Name.Equals("claude", StringComparison.OrdinalIgnoreCase)) return "the Claude app";
                if (Name.Equals("Discord", StringComparison.OrdinalIgnoreCase)) return "keep open for voice or a stream";
                switch (Kind)
                {
                    case RamKind.Browser: return Windows.Count > 0 ? "browser" : "browser in the background";
                    case RamKind.Background: return Windows.Count > 0 ? "not needed while playing" : "runs in the background";
                    case RamKind.Messenger: return "messenger";
                    default: return "";
                }
            }
        }
    }

    static class Ram
    {
        /// Below this much free RAM while playing, the layer loads textures only up close and Windows pages to disk
        /// (Foxhound Monitor's "Little RAM free").
        public const double Enough = 3.0;

        /// What the game takes of RAM: 20.8 GB at most on an RX 9070 XT + 7800X3D (3 December 2026); the Series S
        /// profile (1080p) about 2 GB less.
        // GL0KK 1.4's engine: about 11 GB (measured 2026-12-06 on the city walk, 10.0 to 10.8 GB in use); the
        // Classic renderer: 19 to 21.
        public static double GameNeedGb(bool seriesS) { return Engine.On ? (seriesS ? 9.0 : 11.0) : (seriesS ? 19.0 : 21.0); }

        static readonly string[] Never = { "gl0kk", "gl0kk-updater", "gl0kk-engine", "victory", "victory-diag", "foxhound", "foxhound monitor", "explorer", "dwm",
            "svchost", "system", "idle", "csrss", "winlogon", "lsass", "services", "msmpeng", "mpdefendercoreservice", "nissrv", "securityhealthservice",
            "securityhealthsystray", "radeonsoftware", "amdrsserv", "amdrssrcext", "taskmgr", "shellexperiencehost", "startmenuexperiencehost", "searchhost",
            "textinputhost", "applicationframehost", "systemsettings", "vmmem", "vmmemws", "audiodg", "steam", "steamwebhelper", "epicgameslauncher",
            "obs64", "nvcontainer", "nvidia share", "nvidia app", "fontdrvhost", "sihost", "ctfmon", "runtimebroker", "msedgewebview2", "lockapp",
            "conhost", "windowsterminal", "openconsole", "cmd", "powershell", "pwsh", "py", "python", "pythonw",
            // fans, sensors, keyboards, mice, lighting, case screens: closing them can stop a fan curve or a key binding
            "fancontrol", "msiafterburner", "rtss", "rtsshooksloader64", "encoderserver", "lghub", "lghub_agent", "lghub_system_tray", "icue",
            "corsair.service", "razer synapse 3", "razer synapse service", "razercentralservice", "razer central", "rzsdkservice", "armourycrate.service",
            "armourycrateservice", "armourysocketserver", "lightingservice", "steelseriesgg", "steelseriessonar", "steelseriesengine", "gk6+", "rgbfusion",
            "signalrgb", "openrgb", "usblcdnew", "trcc", "hwinfo64", "aida64", "nzxt cam", "cam", "wooting", "wootility", "glorious core",
            // audio
            "voicemeeter", "voicemeeterpro", "voicemeeter8", "voicemeeter8x64", "nahimicsvc64", "nahimicsvc32", "nahimic3", "realtekaudioservice",
            "rtkauduservice64", "equalizerapo",
            // VPN and network
            "warp-svc", "cloudflare warp", "nordvpn", "nordvpn-service", "protonvpn", "protonvpnservice", "protonvpn.wireguardservice", "expressvpn",
            "openvpn", "openvpn-gui", "openvpnserv", "wireguard", "mullvad-vpn", "mullvad-daemon", "tailscale", "tailscale-ipn", "zerotier_desktop_ui",
            // anti-cheat
            "easyanticheat", "easyanticheat_eos", "vgc", "vgtray", "faceit", "faceitservice", "beservice", "battleye" };
        static readonly string[] Browsers = { "opera", "opera_gx", "chrome", "msedge", "firefox", "brave", "vivaldi", "arc", "thorium", "librewolf", "waterfox", "zen" };
        static readonly string[] Background = { "robloxplayerbeta", "robloxplayerlauncher", "googleplaygamesservices", "microsoft.media.player", "spotify",
            "onedrive", "widgets", "phoneexperiencehost", "yourphone", "copilot", "microsoft.copilot", "wallpaper32", "wallpaper64", "lively" };
        static readonly string[] Messengers = { "discord", "whatsapp", "whatsapp.root", "telegram", "signal", "ms-teams", "teams", "slack", "skype", "claude" };

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        /// Free RAM in GB (what Windows can hand out at once).
        public static double FreeGb()
        {
            MemoryStatus m = new MemoryStatus();
            m.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
            return GlobalMemoryStatusEx(ref m) ? m.AvailPhys / 1073741824.0 : double.NaN;
        }

        public static RamKind KindOf(string name)
        {
            string n = name.ToLowerInvariant();
            if (Array.IndexOf(Browsers, n) >= 0) return RamKind.Browser;
            if (Array.IndexOf(Background, n) >= 0) return RamKind.Background;
            if (Array.IndexOf(Messengers, n) >= 0) return RamKind.Messenger;
            return RamKind.Other;
        }

        /// Whether GL0KK never lists the program (Windows, security, fans, input devices, lighting, VPN, audio, anti-cheat).
        public static bool Untouchable(string name) { return Array.IndexOf(Never, name.ToLowerInvariant()) >= 0; }

        /// The programs to offer, the most RAM first: those with a window that hold at least `atLeastMb`, and browsers,
        /// messengers and background apps from 40 MB on, with or without a window.
        public static List<BigProgram> Big(double atLeastMb)
        {
            Dictionary<string, BigProgram> by = new Dictionary<string, BigProgram>(StringComparer.OrdinalIgnoreCase);
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == me || p.SessionId == 0) continue;
                    string name = p.ProcessName;
                    if (Untouchable(name)) continue;
                    BigProgram b;
                    if (!by.TryGetValue(name, out b))
                    {
                        b = new BigProgram();
                        b.Name = name;
                        b.Kind = KindOf(name);
                        b.Browser = b.Kind == RamKind.Browser;
                        by[name] = b;
                    }
                    b.Mb += p.WorkingSet64 / 1048576.0;
                    b.All.Add(p.Id);
                    if (p.MainWindowHandle != IntPtr.Zero) b.Windows.Add(p.Id);
                }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
            List<BigProgram> list = new List<BigProgram>();
            foreach (BigProgram b in by.Values)
            {
                bool known = b.Kind != RamKind.Other;
                if (known ? b.Mb >= 40 : b.Windows.Count > 0 && b.Mb >= atLeastMb) list.Add(b);
            }
            list.Sort(delegate(BigProgram a, BigProgram b) { return b.Mb.CompareTo(a.Mb); });
            return list;
        }

        /// Closes the programs: each window as with its X; then, after a few seconds, what is still running of browsers,
        /// messengers and background apps is ended (they keep nothing unsaved: tabs and chats come back). The names of
        /// those still open.
        public static List<string> Close(List<BigProgram> programs)
        {
            List<Process> asked = new List<Process>();
            foreach (BigProgram b in programs)
                foreach (int id in b.Windows)
                {
                    try
                    {
                        Process p = Process.GetProcessById(id);
                        if (p.CloseMainWindow()) asked.Add(p); else p.Dispose();
                    }
                    catch (Exception) { }
                }
            DateTime until = DateTime.Now.AddSeconds(asked.Count > 0 ? 5 : 0);
            foreach (Process p in asked)
            {
                try { p.WaitForExit((int)Math.Max(0, (until - DateTime.Now).TotalMilliseconds)); }
                catch (Exception) { }
            }
            foreach (Process p in asked) p.Dispose();
            foreach (BigProgram b in programs)
            {
                if (b.Kind == RamKind.Other) continue;
                foreach (int id in b.All)
                {
                    try { using (Process p = Process.GetProcessById(id)) if (!p.HasExited) p.Kill(); }
                    catch (Exception) { }
                }
            }
            List<string> open = new List<string>();
            foreach (BigProgram b in programs)
                foreach (int id in b.All)
                {
                    try { using (Process p = Process.GetProcessById(id)) if (!p.HasExited && !open.Contains(b.Name)) open.Add(b.Name); }
                    catch (Exception) { }
                }
            return open;
        }
    }

    /// "More RAM for the game": the programs, the safe ones ticked, and what the game will have left.
    class RamDialog : Form
    {
        public readonly List<BigProgram> Chosen = new List<BigProgram>();
        public bool AskAgain = true;
        readonly List<KeyValuePair<BigProgram, Switch>> rows = new List<KeyValuePair<BigProgram, Switch>>();
        readonly double free, need;
        readonly bool manual;
        readonly Words after;

        public RamDialog(List<BigProgram> programs, double freeGb) : this(programs, freeGb, Ram.GameNeedGb(false), false) { }

        /// `needGb`: what the game will still take (0 while it runs); `manual`: opened from the start page (no "play").
        public RamDialog(List<BigProgram> programs, double freeGb, double needGb, bool manual)
        {
            free = freeGb;
            need = needGb;
            this.manual = manual;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "GL0KK – RAM";
            int n = Math.Min(8, programs.Count);
            int y = 132;
            for (int i = 0; i < n; i++)
            {
                BigProgram b = programs[i];
                Switch s = new Switch();
                s.On = b.Ticked;
                s.Bounds = Gl.R(30, y, 54, 34);
                s.Toggled += delegate(bool on) { ShowAfter(); };
                Controls.Add(s);
                string note = b.Note;
                Words w = new Words(b.Name + (note.Length > 0 ? "  ·  " + note : ""), Gl.BodyBold, Gl.Text);
                w.Bounds = Gl.R(96, y + 6, 390, 22);
                Controls.Add(w);
                Words m = new Words(FoxhoundMonitor.Util.Size(b.Mb), Gl.BodyBold, b.Mb >= 1024 ? Gl.Warn : Gl.Sub);
                m.Flags = Gl.RightMid;
                m.Bounds = Gl.R(490, y + 6, 110, 22);
                Controls.Add(m);
                rows.Add(new KeyValuePair<BigProgram, Switch>(b, s));
                y += 42;
            }
            y += 6;
            after = new Words("", Gl.H3, Gl.Good);
            after.Bounds = Gl.R(30, y, 570, 28);
            Controls.Add(after);
            y += 32;
            Words tip = new Words("Tip: Discord → Settings → Advanced → Hardware acceleration off frees its video memory, and Discord stays on for voice. OneDrive: pause syncing while you play.", Gl.Small, Gl.Sub);
            tip.Flags = Gl.Wrap;
            tip.Bounds = Gl.R(30, y, 570, 38);
            Controls.Add(tip);
            y += 46;
            if (!manual)
            {
                Switch again = new Switch();
                again.On = false;
                again.Bounds = Gl.R(30, y, 54, 34);
                again.Toggled += delegate(bool on) { AskAgain = !on; };
                Controls.Add(again);
                Words aw = new Words("Don't ask again", Gl.Small, Gl.Sub);
                aw.Bounds = Gl.R(96, y + 7, 200, 20);
                Controls.Add(aw);
                y += 50;
            }
            GlButton go = new GlButton(manual ? "Close checked" : "Close & play", manual ? Gl.GCheck : Gl.GPlay, Look.Primary);
            go.Bounds = Gl.R(30, y, 230, 46);
            go.Click += delegate
            {
                foreach (KeyValuePair<BigProgram, Switch> r in rows) if (r.Value.On) Chosen.Add(r.Key);
                DialogResult = DialogResult.OK;
            };
            Controls.Add(go);
            int x = 272;
            if (!manual)
            {
                GlButton just = new GlButton("Just play", "", Look.Secondary);
                just.Bounds = Gl.R(x, y, 150, 46);
                just.Click += delegate { DialogResult = DialogResult.Ignore; };
                Controls.Add(just);
                x += 162;
            }
            GlButton cancel = new GlButton("Cancel", "", Look.Ghost);
            cancel.Bounds = Gl.R(x, y, 120, 46);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            ClientSize = new Size(Gl.P(630), Gl.P(y + 70));
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
            ShowAfter();
        }

        /// What the game will have left (or, while it runs, what will be free) with the ticked programs closed.
        void ShowAfter()
        {
            double closing = 0;
            foreach (KeyValuePair<BigProgram, Switch> r in rows) if (r.Value.On) closing += r.Key.Mb / 1024.0;
            double left = free + closing - need;
            string what = need > 0 ? " left while playing" : " free";
            Color c = left < 1.5 ? Gl.Bad : left < Ram.Enough ? Gl.Warn : Gl.Good;
            if (left < 0)
                after.Show((closing > 0.05 ? "After closing: still about " : "Now: about ") + FoxhoundMonitor.Util.F(-left, 1) + " GB short while playing", c);
            else
                after.Show((closing > 0.05 ? "After closing: about " : "Now: about ") + FoxhoundMonitor.Util.F(left, 1) + " GB" + what +
                    (left >= Ram.Enough ? "  ✓" : ""), c);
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
            Gl.Orb(g, r.Width * 0.9f, 0, r.Width * 0.6f, r.Height * 0.4f, Gl.A2, 40);
            Gl.Orb(g, r.Width * 0.05f, r.Height, r.Width * 0.5f, r.Height * 0.3f, Gl.A1, 34);
            using (Pen edge = new Pen(Gl.Alpha(Gl.A1, 120), Gl.K)) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            Gl.Glyph(g, Gl.GChip, Gl.IconBig, Gl.A2, Gl.R(26, 24, 34, 34));
            Gl.Write(g, manual ? "Free up RAM" : "More RAM for the game", Gl.H2, Gl.Text, Gl.R(68, 20, 540, 40), Gl.LeftMid);
            double rest = free - need;
            string line = need > 0
                ? "Free now: " + FoxhoundMonitor.Util.F(free, 1) + " GB · the game takes about " + FoxhoundMonitor.Util.F(need, 0) + " GB · " +
                  (rest >= 0 ? "left while playing: about " + FoxhoundMonitor.Util.F(rest, 1) + " GB" : "short by about " + FoxhoundMonitor.Util.F(-rest, 1) + " GB") +
                  ". Below 3 GB the game loads textures only up close (blurry) and Windows pages to disk (stutter)."
                : "Free now: " + FoxhoundMonitor.Util.F(free, 1) + " GB. Below 3 GB the game loads textures only up close (blurry) and Windows pages to disk (stutter).";
            Gl.Write(g, line + " Checked programs are closed: windows as with their X, background apps are ended.", Gl.Small, Gl.Sub, Gl.R(30, 64, 570, 60), Gl.Wrap);
        }
    }
}
