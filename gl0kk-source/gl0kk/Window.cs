// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK's window: a bar of tabs at the top (design B of 6 December 2026: the window fills the screen's working
// area), and the pages Start, Live, Grafik, Spielstände and System. Starting the game is
// foxhound's launcher's way, step for step (the same switches, the same preparation and its stamp, the same log,
// the F1 menu); the recording while it runs is Foxhound Monitor's (the same samples, report, history and overlay).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    /// The start page's first card (design B of 6 December 2026): what comes next, PLAY and its neighbours (children
    /// the page places), the bar while the game is prepared, a line of what just happened, the PC's state in cells.
    class Hero : Panel
    {
        public string Kicker = "Continue", Head = "Ready to play", Line = "", Status = "";
        public Color StatusColor = Gl.Sub;
        public double Progress = -1;     // 0..1; NaN: busy, no count; -1: no bar
        public string ProgressHead = "", ProgressText = "";
        public Control Glowing;          // (no glow in this look)
        /// The cells at the bottom (memory, the game's files, the shaders) while no bar shows.
        public List<Cell> Chips = new List<Cell>();
        float sweep;
        readonly System.Windows.Forms.Timer busy = new System.Windows.Forms.Timer();

        public Hero()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            busy.Interval = 30;
            busy.Tick += delegate { sweep = (sweep + 0.012f) % 1f; Invalidate(BarRect()); };
        }

        public void Busy(bool on) { if (on && !Program.Snapshot) busy.Start(); else busy.Stop(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) busy.Dispose();
            base.Dispose(disposing);
        }

        public Rectangle BarRect() { return new Rectangle(Gl.P(40), Gl.P(240), Math.Max(Gl.P(160), Math.Min(Gl.P(540), Width - Gl.P(150))), Gl.P(10)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 20 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Gl.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            int x = Gl.P(40), w = Width - Gl.P(80);
            Gl.Write(g, Kicker.ToUpperInvariant(), Gl.Heading, Gl.A2, new Rectangle(x, Gl.P(32), w, Gl.P(22)), Gl.LeftMid);
            Gl.Write(g, Head, Gl.Display, Gl.Text, new Rectangle(x - Gl.P(3), Gl.P(54), w, Gl.P(68)), Gl.LeftMid);
            Gl.Write(g, Line, Gl.BodyLarge, Gl.Sub, new Rectangle(x, Gl.P(122), w, Gl.P(26)), Gl.LeftMid);
            if (Progress != -1)
            {
                Gl.Write(g, ProgressHead, Gl.H3, Gl.Text, new Rectangle(x, Gl.P(166), w, Gl.P(26)), Gl.LeftMid);
                Gl.Write(g, ProgressText, Gl.Small, Gl.Sub, new Rectangle(x, Gl.P(194), Math.Min(w, Gl.P(640)), Gl.P(40)), Gl.Wrap);
                Rectangle bar = BarRect();
                using (GraphicsPath track = Gl.Round(bar, bar.Height / 2f))
                using (SolidBrush tb = new SolidBrush(Gl.Well))
                    g.FillPath(tb, track);
                RectangleF fill;
                if (double.IsNaN(Progress))
                {
                    float fw = bar.Width * 0.28f;
                    float fx = bar.X - fw + (bar.Width + fw) * sweep;
                    fill = RectangleF.Intersect(new RectangleF(fx, bar.Y, fw, bar.Height), bar);
                }
                else fill = new RectangleF(bar.X, bar.Y, (float)(bar.Width * Math.Max(0.02, Math.Min(1, Progress))), bar.Height);
                if (fill.Width > 1)
                    using (GraphicsPath fp = Gl.Round(fill, bar.Height / 2f))
                    using (SolidBrush fb = new SolidBrush(Gl.A2))
                        g.FillPath(fb, fp);
                if (!double.IsNaN(Progress))
                    Gl.Write(g, (Progress * 100).ToString("0") + " %", Gl.SmallBold, Gl.Text, new Rectangle(bar.Right + Gl.P(12), bar.Y - Gl.P(6), Gl.P(60), Gl.P(22)), Gl.LeftMid);
            }
            Gl.Write(g, Status, Gl.Small, StatusColor, new Rectangle(x, Progress != -1 ? Gl.P(312) : Gl.P(240), w, Gl.P(22)), Gl.LeftMid);
            if (Progress == -1 && Chips != null && Chips.Count > 0)
            {
                int n = Chips.Count, gap = Gl.P(12), ch = Gl.P(62);
                int cw = (w - gap * (n - 1)) / n, cy = Height - Gl.P(34) - ch;
                for (int i = 0; i < n; i++)
                {
                    Cell c = Chips[i];
                    Rectangle cr = new Rectangle(x + i * (cw + gap), cy, cw, ch);
                    using (GraphicsPath cp = Gl.Round(cr, 12 * Gl.K))
                    {
                        using (SolidBrush b = new SolidBrush(Gl.Well)) g.FillPath(b, cp);
                        using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, cp);
                    }
                    Gl.Glyph(g, c.Ok ? Gl.GCheck : Gl.GWarn, Gl.IconSmall, c.Color, new Rectangle(cr.X + Gl.P(12), cr.Y + Gl.P(11), Gl.P(20), Gl.P(20)));
                    Gl.Write(g, c.Label, Gl.Small, Gl.Mute, new Rectangle(cr.X + Gl.P(40), cr.Y + Gl.P(10), cr.Width - Gl.P(48), Gl.P(18)), Gl.LeftMid);
                    Gl.Write(g, c.Value, Gl.BodyBold, c.Ok ? Gl.Text : c.Color, new Rectangle(cr.X + Gl.P(40), cr.Y + Gl.P(30), cr.Width - Gl.P(48), Gl.P(22)), Gl.LeftMid);
                }
            }
        }
    }

    /// One save: its numbers, and whether the next start plays it.
    class SaveTile : Widget
    {
        public int Number;
        public FoxhoundMonitor.SaveStats Stats = new FoxhoundMonitor.SaveStats();
        public bool Used, Chosen;
        public double RunningSeconds;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 16 * Gl.K))
            {
                Color top = Chosen ? Gl.Mix(Gl.Card, Gl.A1, 0.16f) : Gl.Mix(Gl.Card, Gl.CardHi, hot);
                using (LinearGradientBrush b = new LinearGradientBrush(r, top, Gl.Card, 90f)) g.FillPath(b, p);
                using (Pen pen = new Pen(Chosen ? Gl.Alpha(Gl.A1, 200) : Gl.Mix(Gl.Line, Gl.A1, hot * 0.6f), Gl.K * (Chosen ? 1.5f : 1f))) g.DrawPath(pen, p);
            }
            int pad = Gl.P(20);
            Rectangle badge = new Rectangle(pad, pad, Gl.P(44), Gl.P(44));
            using (GraphicsPath bp = Gl.Round(badge, 12 * Gl.K))
            {
                if (Chosen) using (LinearGradientBrush bb = new LinearGradientBrush(badge, Gl.A1, Gl.A2, 45f)) g.FillPath(bb, bp);
                else using (SolidBrush bb = new SolidBrush(Gl.Well)) g.FillPath(bb, bp);
            }
            Gl.Write(g, Number.ToString(), Gl.Num, Chosen ? Gl.OnAccent : Gl.Sub, badge, Gl.Center);
            Gl.Write(g, "Save " + Number, Gl.H3, Gl.Text, new Rectangle(pad + Gl.P(58), pad - Gl.P(2), Width - pad * 2 - Gl.P(150), Gl.P(26)), Gl.LeftMid);
            string state = RunningSeconds > 0 ? "running now" : !Used ? "empty – starts from the beginning" : Stats.Sessions > 0 ? "last played " + FoxhoundMonitor.Saves.When(Stats.Last) : "has a save";
            Gl.Write(g, state, Gl.Small, RunningSeconds > 0 ? Gl.Good : Gl.Sub, new Rectangle(pad + Gl.P(58), pad + Gl.P(24), Width - pad * 2 - Gl.P(58), Gl.P(20)), Gl.LeftMid);
            string tag = Chosen ? "ACTIVE" : "SELECT";
            Size ts = Gl.Measure(tag, Gl.Caps);
            Rectangle tr = new Rectangle(Width - pad - ts.Width - Gl.P(20), pad, ts.Width + Gl.P(20), Gl.P(24));
            using (GraphicsPath tp = Gl.Round(tr, 12 * Gl.K))
            using (SolidBrush tb = new SolidBrush(Chosen ? Gl.Alpha(Gl.Good, 45) : Gl.Alpha(Gl.A2, (int)(25 + 40 * hot))))
                g.FillPath(tb, tp);
            Gl.Write(g, tag, Gl.Caps, Chosen ? Gl.Good : Gl.A2, tr, Gl.Center);
            int y = pad + Gl.P(66), col = (Width - pad * 2) / 3;
            string[] caps = { "PLAYED", "STARTS", "AVG FPS" };
            string[] vals = {
                Stats.Sessions > 0 ? FoxhoundMonitor.Saves.Span(Stats.Seconds + RunningSeconds) : RunningSeconds > 0 ? FoxhoundMonitor.Saves.Span(RunningSeconds) : "–",
                Stats.Sessions > 0 ? Stats.Sessions.ToString() : "–",
                FoxhoundMonitor.Util.F(Stats.Fps, 1) };
            for (int i = 0; i < 3; i++)
            {
                Gl.Write(g, caps[i], Gl.Caps, Gl.Mute, new Rectangle(pad + i * col, y, col, Gl.P(16)), Gl.LeftMid);
                Color vc = i == 2 ? Gl.ForFps(Stats.Fps) : Gl.Text;
                if (i == 2 && double.IsNaN(Stats.Fps)) vc = Gl.Sub;
                Gl.Write(g, vals[i], Gl.H3, vc, new Rectangle(pad + i * col, y + Gl.P(16), col, Gl.P(28)), Gl.LeftMid);
            }
            if (Stats.Crashes > 0)
                Gl.Write(g, Stats.Crashes + (Stats.Crashes == 1 ? " crash" : " crashes"), Gl.Small, Gl.Bad, new Rectangle(pad, Height - pad - Gl.P(16), Width - 2 * pad, Gl.P(18)), Gl.LeftMid);
        }
    }

    partial class MainWindow : Form
    {
        readonly Store store = Store.Load();
        readonly Card card = Program.FakeCard ?? Card.Detect();
        readonly string here = Setup.Here;
        readonly bool playAtOnce, prepareOnly;
        readonly ToolTip tips = new ToolTip();

        Panel top;
        GlButton minButton, closeButton;
        readonly List<string> tabOrder = new List<string>();
        const int TopHeight = 68;
        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly Dictionary<string, NavItem> nav = new Dictionary<string, NavItem>();
        string current = "";
        bool filling;

        public MainWindow(string[] args)
        {
            Engine.Refresh(store, here, card);
            for (int n = 0; n < args.Length; n++)
            {
                if (args[n] == "--play") playAtOnce = true;
                else if (args[n] == "--prepare") { playAtOnce = true; prepareOnly = true; }
                else if (args[n] == "--game" && n + 1 < args.Length && !Program.Snapshot)
                {
                    string given = args[++n];
                    string exe = File.Exists(given) ? given : Directory.Exists(given) ? Settings.FindExecutable(given) : null;
                    if (exe != null) { store.Set("game_exe", Path.GetFullPath(exe)); store.Save(); }
                }
            }
            Text = "GL0KK";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            ForeColor = Gl.Text;
            Font = Gl.Body;
            DoubleBuffered = true;
            // design B: the screen's working area (the taskbar stays seen)
            Bounds = Program.Area.Width > 0 ? Program.Area : Screen.FromPoint(Cursor.Position).WorkingArea;
            Icon ico = IconMaker.Make();
            if (ico != null) Icon = ico;
            tips.InitialDelay = 400;
            tips.AutoPopDelay = 15000;
            if (!store.Has("resolution") && card.Gb > 0 && card.Gb < 11) store.Set("resolution", "1080");
            if (!store.Has("dlss") && Settings.StreamlineDir(store).Length == 0) FindStreamline();
            BuildChrome();
            BuildStart();
            BuildLive();
            BuildGraphics();
            BuildQuality();
            BuildSaves();
            BuildSystem();
            BuildControls();
            LoadMonitorIni();
            LayoutChrome();
            Go("start");
            RefreshAll();
            watch.Interval = 40;
            watch.Tick += delegate { Watch(); };
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && current == "start" && !(ActiveControl is TextBox) && game == null && !preparing) { e.Handled = true; Play(); }
            };
            Shown += delegate
            {
                if (Program.Snapshot) return;
                // Once after the update of 3 December 2026: the PC layout for keys never changed (Controls.cs).
                MigrateControls();
                Refresh();
                StartLive();
                CheckForUpdate();
                FirstStart();
            };
            FormClosing += OnClosing;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;            // a shadow
                p.Style |= 0x20000 | 0x80000;       // minimizable from the taskbar, with its menu
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win.Round(this, false);
            if (!Program.Snapshot) Win.RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000, (uint)Keys.M);   // Ctrl+Alt+M: a mark
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1) AddMark();
            // GL0KK 1.4.6 (the owner on 7 December 2026: "Man kann den launcher auch nicht verschieben"): dragged by the
            // empty part of the bar at the top (BuildChrome), the window keeps its size while Windows moves it, and where
            // it is let go it fills that screen's working area again (FitWhereMoved).
            if (m.Msg == 0x0231) movingWindow = true;              // WM_ENTERSIZEMOVE
            base.WndProc(ref m);
            if (m.Msg == 0x0232)                                   // WM_EXITSIZEMOVE
            {
                movingWindow = false;
                FitWhereMoved(Screen.FromPoint(Cursor.Position));
            }
        }

        bool movingWindow, smallerScreenSaid;

        /// GL0KK 1.4.6: after a move (a drag by the bar, or Windows' keys such as Win+Shift+arrow), the window fills the
        /// working area of `screen` again (design B), unless it does already. Its layout stays the one made for the
        /// screen GL0KK was opened on (Program.Area): on a smaller screen one line says how it fits that one.
        void FitWhereMoved(Screen screen)
        {
            if (Program.Snapshot || !IsHandleCreated || WindowState != FormWindowState.Normal || screen == null) return;
            Rectangle area = screen.WorkingArea;
            if (Bounds == area) return;
            Bounds = area;
            if (!smallerScreenSaid && (area.Width < Program.Area.Width || area.Height < Program.Area.Height))
            {
                smallerScreenSaid = true;
                Say("GL0KK is laid out for the screen it was opened on: to fit this smaller one fully, close GL0KK and open it again on it.", Gl.Warn);
            }
        }

        // ---------- frame (design B): the bar at the top, the pages ----------

        Panel NewPage(string key)
        {
            Panel p = new Panel();
            p.BackColor = Gl.Bg;
            p.Bounds = new Rectangle(0, Gl.P(TopHeight), Gl.P(960), Gl.P(672));
            p.Visible = false;
            Controls.Add(p);
            pages[key] = p;
            return p;
        }

        /// The bar at the top: the mark, the tabs, the update's state, minimize and close.
        void BuildChrome()
        {
            top = new DoubleBufferedPanel();
            top.BackColor = Gl.Side;
            top.Paint += PaintTop;
            Controls.Add(top);
            string[,] items = { { "start", "Home" }, { "grafik", "Graphics" }, { "quality", "Quality" }, { "controls", "Controls" },
                { "saves", "Saves" }, { "live", "Performance" }, { "system", "System" } };
            for (int i = 0; i < items.GetLength(0); i++)
            {
                string key = items[i, 0];
                NavItem n = new NavItem(items[i, 1], "");
                n.Tab = true;
                n.Click += delegate { Go(key); };
                top.Controls.Add(n);
                nav[key] = n;
                tabOrder.Add(key);
            }
            minButton = new GlButton("", Gl.GMin, Look.Ghost);
            minButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            closeButton = new GlButton("", Gl.GClose, Look.Ghost);
            closeButton.Click += delegate { Close(); };
            tips.SetToolTip(minButton, "Minimize");
            tips.SetToolTip(closeButton, "Close");
            top.Controls.Add(minButton);
            top.Controls.Add(closeButton);
            Resize += delegate { LayoutChrome(); };
            // GL0KK 1.4.6: the bar's empty part (the mark, the space between the tabs and the buttons) moves the window, as
            // a title bar does (as the dialogs' tops, DarkDialog); let go, it fills the screen it is on (WndProc). A move by
            // Windows' keys fills the screen it went to.
            top.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && e.Clicks == 1 && WindowState == FormWindowState.Normal && !Program.Snapshot) Win.Drag(this);
            };
            Move += delegate
            {
                // (after the move Windows makes is through, not inside it)
                if (movingWindow || Program.Snapshot || !IsHandleCreated) return;
                BeginInvoke(new MethodInvoker(delegate { if (!movingWindow) FitWhereMoved(Screen.FromControl(this)); }));
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += FitScreen;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= FitScreen; };
        }

        /// The screen changed (its resolution, the taskbar): the window fills its working area again.
        void FitScreen(object sender, EventArgs e)
        {
            if (Program.Snapshot || !IsHandleCreated) return;
            BeginInvoke(new MethodInvoker(delegate { if (WindowState == FormWindowState.Normal) Bounds = Screen.FromControl(this).WorkingArea; }));
        }

        /// The bar over the whole width; the start page below it, the other pages at their size in the middle.
        void LayoutChrome()
        {
            if (top == null || minButton == null) return;
            int w = ClientSize.Width, h = ClientSize.Height, th = Gl.P(TopHeight);
            if (w <= 0 || h <= 0) return;
            top.Bounds = new Rectangle(0, 0, w, th);
            int x = Gl.P(40) + LogoWidth() + Gl.P(28);
            foreach (string key in tabOrder)
            {
                NavItem n = nav[key];
                int tw = n.TabWidth();
                n.Bounds = new Rectangle(x, 0, tw, th);
                x += tw;
            }
            int bh = Gl.P(36), by = (th - bh) / 2;
            closeButton.Bounds = new Rectangle(w - Gl.P(24) - Gl.P(44), by, Gl.P(44), bh);
            minButton.Bounds = new Rectangle(closeButton.Left - Gl.P(48), by, Gl.P(44), bh);
            Rectangle pill = PillRect();
            int right = pill.Width > 0 ? pill.Left - Gl.P(12) : minButton.Left - Gl.P(16);
            if (updateButton != null) updateButton.Bounds = new Rectangle(right - Gl.P(176), by, Gl.P(176), bh);
            foreach (KeyValuePair<string, Panel> p in pages)
            {
                if (p.Key == "start") { p.Value.Bounds = new Rectangle(0, th, w, h - th); continue; }
                int pw = Gl.P(960), ph = Gl.P(672);
                p.Value.Bounds = new Rectangle(Math.Max(0, (w - pw) / 2), th + Gl.P(16), pw, Math.Min(ph, Math.Max(Gl.P(200), h - th - Gl.P(16))));
            }
            top.Invalidate();
        }

        int logoWidth = -1;

        int LogoWidth()
        {
            if (logoWidth >= 0) return logoWidth;
            GraphicsPath zero, slash;
            using (GraphicsPath letters = Gl.Mark(26 * Gl.K, PointF.Empty, out zero, out slash))
            using (zero)
            using (slash)
            {
                RectangleF a = letters.GetBounds(), b = zero.GetBounds();
                logoWidth = (int)Math.Ceiling(Math.Max(a.Right, b.Right) - Math.Min(a.Left, b.Left));
            }
            return logoWidth;
        }

        /// The update's state beside the window's buttons: "Up to date" once checked; nothing while it is not known or
        /// when there is one (its button says so).
        string PillText() { return update == null && updateState == "up to date" ? "Up to date" : ""; }

        Rectangle PillRect()
        {
            string t = PillText();
            if (t.Length == 0 || minButton == null) return Rectangle.Empty;
            Size s = Gl.Measure(t, Gl.SmallBold);
            int pw = s.Width + Gl.P(26), ph = Gl.P(28);
            return new Rectangle(minButton.Left - Gl.P(20) - pw, (Gl.P(TopHeight) - ph) / 2, pw, ph);
        }

        void PaintTop(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle r = top.ClientRectangle;
            using (Pen line = new Pen(Gl.Line, Gl.K)) g.DrawLine(line, 0, r.Height - 1, r.Width, r.Height - 1);
            // the mark: GL and KK in white, the zero with its slash in the accent
            GraphicsPath zero, slash;
            using (GraphicsPath letters = Gl.Mark(26 * Gl.K, PointF.Empty, out zero, out slash))
            using (zero)
            using (slash)
            {
                RectangleF a = letters.GetBounds(), b = zero.GetBounds();
                float left = Math.Min(a.Left, b.Left), high = Math.Min(a.Top, b.Top), low = Math.Max(a.Bottom, b.Bottom);
                using (Matrix m = new Matrix())
                {
                    m.Translate(Gl.P(40) - left, (r.Height - (low - high)) / 2f - high);
                    letters.Transform(m);
                    zero.Transform(m);
                    slash.Transform(m);
                }
                using (SolidBrush t = new SolidBrush(Gl.Text)) g.FillPath(t, letters);
                using (SolidBrush ac = new SolidBrush(Gl.A2))
                {
                    g.FillPath(ac, zero);
                    g.FillPath(ac, slash);
                }
            }
            Rectangle pill = PillRect();
            if (pill.Width > 0)
            {
                using (GraphicsPath p = Gl.Round(pill, pill.Height / 2f))
                using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Side, Gl.Good, 0.14f)))
                    g.FillPath(b, p);
                Gl.Write(g, PillText(), Gl.SmallBold, Gl.Good, pill, Gl.Center);
            }
        }

        void Go(string key)
        {
            if (!pages.ContainsKey(key)) key = "start";
            current = key;
            foreach (KeyValuePair<string, Panel> p in pages) p.Value.Visible = p.Key == key;
            foreach (KeyValuePair<string, NavItem> n in nav) { n.Value.Selected = n.Key == key; n.Value.Invalidate(); }
            top.Invalidate();
            if (key == "saves") RefreshSaves();
            if (key == "start") RefreshHome();
            if (key != "controls") StopListening();
            if (key == "controls")
            {
                controlSet = ControlSet.Load();
                filling = true;
                try { FillControls(); }
                finally { filling = false; }
            }
        }

        // ---------- helpers for the pages ----------

        static Words Title(Panel page, string text)
        {
            Words w = new Words(text, Gl.H2, Gl.Text);
            w.Bounds = Gl.R(28, 4, 520, 40);
            page.Controls.Add(w);
            return w;
        }

        static Plate NewCard(Control parent, string title, string glyph, Rectangle bounds)
        {
            Plate c = new Plate();
            c.Title = title;
            c.Glyph = glyph;
            c.Bounds = bounds;
            parent.Controls.Add(c);
            return c;
        }

        /// A setting's row in a card: its name and a line below it on the left, the control on the right.
        int Row(Plate c, int y, string name, string note, Control control, int width, string tip)
        {
            int cw = (int)(c.Width / Gl.K);
            Words n = new Words(name, Gl.BodyBold, Gl.Text);
            n.Bounds = Gl.R(20, y, cw - width - 48, 20);
            Words s = new Words(note, Gl.Small, Gl.Sub);
            s.Bounds = Gl.R(20, y + 21, cw - width - 48, 18);
            control.Bounds = Gl.R(cw - 20 - width, y + 3, width, 34);
            c.Controls.Add(n);
            c.Controls.Add(s);
            c.Controls.Add(control);
            if (tip != null)
            {
                tips.SetToolTip(n, tip);
                tips.SetToolTip(control, tip);
                control.MouseEnter += delegate
                {
                    Words ex = current == "quality" ? qExplain : current == "grafik" ? explain : null;
                    if (ex != null) ex.Show(name + ": " + tip, Gl.Sub);
                };
            }
            return y + 54;
        }

        Words explain;

        void Say(string text, Color color)
        {
            hero.Status = text ?? "";
            hero.StatusColor = color;
            hero.Invalidate();
        }
    }

    class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }
}
