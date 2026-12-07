// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK 1.1: the game folder's own files, the frame the small windows share, "What's new", the vehicle keys at a
// glance, and the start page's RAM tile.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using FM = FoxhoundMonitor;

namespace GL0KK
{
    /// The game's own files foxhound needs beside its .exe. Without the four DLLs the game stops at its first call into
    /// one (victory.exe names them in its log: "missing dlls"); without MicrosoftGame.config it starts as title 0, with
    /// no room for its saves. As this game's build loads them (log lines "title dll", 3 December 2026).
    static class GameFiles
    {
        public static readonly string[] Needed = { "MicrosoftGame.config", "XboxBvhBuilder.dll", "amd_fidelityfx_loader_xbox.dll", "libHttpClient.GDK.dll", "Bink2Scarlett.dll" };

        /// Those not beside `exe` (only the DLLs with `dllsOnly`), named as in Needed; case ignored.
        public static List<string> Missing(string exe, bool dllsOnly)
        {
            List<string> missing = new List<string>();
            string dir;
            try { dir = Path.GetDirectoryName(exe); }
            catch (Exception) { return missing; }
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return missing;
            HashSet<string> names = null;
            foreach (string f in Needed)
            {
                if (dllsOnly && !f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                if (File.Exists(Path.Combine(dir, f))) continue;
                if (names == null) names = Names(dir);
                if (!names.Contains(f)) missing.Add(f);
            }
            return missing;
        }

        // The folder's file names, case ignored (a share may tell names apart by their case).
        static HashSet<string> Names(string dir)
        {
            HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (string f in Directory.GetFiles(dir)) s.Add(Path.GetFileName(f)); }
            catch (Exception) { }
            return s;
        }

        public static string Text(List<string> missing)
        {
            bool dll = false;
            foreach (string f in missing) if (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) dll = true;
            return "Not in the game's folder (beside its .exe): " + string.Join(", ", missing.ToArray()) + ".\n\n" +
                (dll ? "Without them the game stops right at the start. " : "Without it the game has no room for its saves. ") +
                "Copy every file of your copy of the game into that folder, not only the .exe.";
        }
    }

    /// GL0KK's small windows: no frame, round corners, the dark gradient, an icon and a title at the top (dragged by it),
    /// Esc closes.
    class DarkDialog : Form
    {
        protected string Head = "", Line = "", HeadGlyph = Gl.GInfo;
        protected Color HeadColor = Gl.A2;

        public DarkDialog()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            ForeColor = Gl.Text;
            Font = Gl.Body;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "GL0KK";
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left && e.Y < Gl.P(60)) Win.Drag(this); };
        }

        /// The button that closes the window, at `y`; the window `width` wide and as high as down to below the button.
        protected void Finish(int width, int y)
        {
            GlButton close = new GlButton("Close", Gl.GCheck, Look.Primary);
            close.Bounds = Gl.R(30, y, 150, 44);
            close.Click += delegate { Close(); };
            Controls.Add(close);
            ClientSize = new Size(Gl.P(width), Gl.P(y + 68));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;            // a shadow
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
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(16, 14, 36), Gl.Bg, 90f)) g.FillRectangle(b, r);
            Gl.Orb(g, r.Width * 0.9f, 0, r.Width * 0.6f, r.Height * 0.4f, Gl.A2, 40);
            Gl.Orb(g, r.Width * 0.05f, r.Height, r.Width * 0.5f, r.Height * 0.3f, Gl.A1, 34);
            using (Pen edge = new Pen(Gl.Alpha(Gl.A1, 120), Gl.K)) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            float w = r.Width / Gl.K;
            Gl.Glyph(g, HeadGlyph, Gl.IconBig, HeadColor, Gl.R(26, 24, 34, 34));
            Gl.Write(g, Head, Gl.H2, Gl.Text, Gl.R(68, 20, w - 100, 40), Gl.LeftMid);
            if (Line.Length > 0) Gl.Write(g, Line, Gl.Small, Gl.Sub, Gl.R(30, 64, w - 60, 34), Gl.Wrap);
        }
    }

    /// What is new: the READ ME's "New on …" parts, from the READ ME built into GL0KK (build.py), else the one beside it.
    static class News
    {
        public static string ReadMe()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GL0KK.ReadMe.txt"))
                    if (s != null)
                        using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (Exception) { }
            try
            {
                string file = Path.Combine(Setup.Here, "READ ME.txt");
                if (File.Exists(file)) return File.ReadAllText(file, Encoding.UTF8);
            }
            catch (Exception) { }
            return "";
        }

        /// The parts "New on …" (or "New in …"): their heading and their points, each point's lines joined.
        public static List<KeyValuePair<string, List<string>>> Parts(string text)
        {
            List<KeyValuePair<string, List<string>>> parts = new List<KeyValuePair<string, List<string>>>();
            List<string> items = null;
            StringBuilder item = null;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.Length > 0 && line[0] != ' ')
                {
                    Flush(items, ref item);
                    items = null;
                    if (line.StartsWith("New on ", StringComparison.Ordinal) || line.StartsWith("New in ", StringComparison.Ordinal))
                    {
                        items = new List<string>();
                        parts.Add(new KeyValuePair<string, List<string>>(line, items));
                    }
                    continue;
                }
                if (items == null) continue;
                string t = line.Trim();
                if (t.StartsWith("- ", StringComparison.Ordinal))
                {
                    Flush(items, ref item);
                    item = new StringBuilder(t.Substring(2));
                }
                else if (t.Length > 0 && item != null) item.Append(' ').Append(t);
            }
            Flush(items, ref item);
            return parts;
        }

        static void Flush(List<string> items, ref StringBuilder item)
        {
            if (items != null && item != null && item.Length > 0) items.Add(item.ToString());
            item = null;
        }
    }

    /// The parts of "What's new", painted; the mouse wheel and the arrow keys scroll.
    class NewsView : Control
    {
        const TextFormatFlags Flow = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
        readonly List<KeyValuePair<string, List<string>>> parts;
        int offset;

        public NewsView(List<KeyValuePair<string, List<string>>> parts)
        {
            this.parts = parts;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = true;
        }

        int TextWidth { get { return Math.Max(Gl.P(80), Width - Gl.P(36)); } }

        int ItemHeight(string item) { return TextRenderer.MeasureText(item, Gl.Body, new Size(TextWidth, int.MaxValue), Flow).Height; }

        /// The height of all parts.
        int Total()
        {
            int y = 0;
            foreach (KeyValuePair<string, List<string>> part in parts)
            {
                y += Gl.P(32);
                foreach (string item in part.Value) y += ItemHeight(item) + Gl.P(8);
                y += Gl.P(14);
            }
            return y;
        }

        public void ScrollBy(int by)
        {
            int most = Math.Max(0, Total() - Height);
            int to = Math.Max(0, Math.Min(most, offset + by));
            if (to == offset) return;
            offset = to;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-(int)(e.Delta / 120.0 * Gl.P(60)));
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int page = Math.Max(Gl.P(40), Height - Gl.P(40));
            if (e.KeyCode == Keys.Up) ScrollBy(-Gl.P(40));
            else if (e.KeyCode == Keys.Down) ScrollBy(Gl.P(40));
            else if (e.KeyCode == Keys.PageUp) ScrollBy(-page);
            else if (e.KeyCode == Keys.PageDown) ScrollBy(page);
            else if (e.KeyCode == Keys.Home) ScrollBy(-offset);
            else if (e.KeyCode == Keys.End) ScrollBy(Total());
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            int w = TextWidth, y = -offset;
            foreach (KeyValuePair<string, List<string>> part in parts)
            {
                if (y + Gl.P(32) > 0 && y < Height)
                {
                    using (SolidBrush bar = new SolidBrush(Gl.A2)) g.FillRectangle(bar, 0, y + Gl.P(5), Gl.P(3), Gl.P(16));
                    Gl.Write(g, part.Key, Gl.H3, Gl.Text, new Rectangle(Gl.P(12), y, Width - Gl.P(26), Gl.P(26)), Gl.LeftMid);
                }
                y += Gl.P(32);
                foreach (string item in part.Value)
                {
                    int h = ItemHeight(item);
                    if (y + h > 0 && y < Height)
                    {
                        using (SolidBrush dot = new SolidBrush(Gl.A1)) g.FillEllipse(dot, Gl.P(13), y + Gl.P(7), Gl.P(6), Gl.P(6));
                        TextRenderer.DrawText(g, item, Gl.Body, new Rectangle(Gl.P(28), y, w - Gl.P(8), h), Gl.Mix(Gl.Sub, Gl.Text, 0.6f), Flow);
                    }
                    y += h + Gl.P(8);
                }
                y += Gl.P(14);
            }
            int total = y + offset;
            if (total > Height)
            {
                int bh = Math.Max(Gl.P(30), (int)((long)Height * Height / total));
                int by = (int)((Height - bh) * (offset / (float)Math.Max(1, total - Height)));
                using (GraphicsPath p = Gl.Round(new RectangleF(Width - Gl.P(5), by, Gl.P(4), bh), 2 * Gl.K))
                using (SolidBrush b = new SolidBrush(Gl.Alpha(Gl.A2, 120)))
                    g.FillPath(b, p);
            }
        }
    }

    /// "What's new" (the button in the bar at the top, right).
    class NewsDialog : DarkDialog
    {
        public NewsDialog()
        {
            Head = "What's new";
            HeadGlyph = Gl.GStar;
            Line = "GL0KK " + Program.Version + ". The newest changes first; the wheel or the arrow keys scroll.";
            List<KeyValuePair<string, List<string>>> parts = News.Parts(News.ReadMe());
            if (parts.Count == 0)
            {
                List<string> none = new List<string>();
                none.Add("This GL0KK carries no list of changes.");
                parts.Add(new KeyValuePair<string, List<string>>("Nothing to show", none));
            }
            NewsView view = new NewsView(parts);
            view.Bounds = Gl.R(30, 104, 700, 430);
            Controls.Add(view);
            Finish(760, 552);
            Shown += delegate { view.Focus(); };
            MouseWheel += delegate(object s, MouseEventArgs e) { view.ScrollBy(-(int)(e.Delta / 120.0 * Gl.P(60))); };
        }
    }

    /// The keys in a driver's and a pilot's seat with the PC layout, at a glance (Controls -> "Vehicle keys"); the keys
    /// of "PC keys in vehicles" (crates\victory-hle\src\modules\gameinput.rs: DRIVING_LAYER, FLYING_LAYER) dimmed while
    /// it is off, and switched there.
    class VehicleKeysDialog : DarkDialog
    {
        class KeyRow
        {
            public readonly string[] Keys;
            public readonly string What;
            public readonly bool Layer;     // only with "PC keys in vehicles" on

            public KeyRow(string keys, string what, bool layer) { Keys = keys.Split('|'); What = what; Layer = layer; }
        }

        static readonly KeyRow[] Car = {
            new KeyRow("W", "Gas", false),
            new KeyRow("S", "Brake / reverse", false),
            new KeyRow("A|D", "Steer", false),
            new KeyRow("Space", "Handbrake", false),
            new KeyRow("F", "Get out", false),
            new KeyRow("Left mouse", "Shoot", true),
            new KeyRow("E", "Horn / nitrous", true),
            new KeyRow("Q", "Radio", true),
            new KeyRow("H", "Headlights", true) };

        static readonly KeyRow[] Air = {
            new KeyRow("W", "Throttle up", true),
            new KeyRow("S", "Throttle down", true),
            new KeyRow("A|D", "Turn (yaw)", true),
            new KeyRow("I|or|Num 8", "Nose down", true),
            new KeyRow("K|or|Num 5", "Nose up", true),
            new KeyRow("J|or|Num 4", "Roll left", true),
            new KeyRow("L|or|Num 6", "Roll right", true),
            new KeyRow("Left mouse", "Shoot", true),
            new KeyRow("G", "Landing gear", true),
            new KeyRow("Q", "Radio", true),
            new KeyRow("Mouse", "Look around", false) };

        readonly Action<bool> setLayers;
        readonly Words state;
        bool layers;

        /// `setLayers`: switches "PC keys in vehicles" (null: the switch changes only this window).
        public VehicleKeysDialog(bool layersOn, Action<bool> setLayers)
        {
            this.setLayers = setLayers;
            layers = layersOn;
            Head = "Vehicle keys";
            HeadGlyph = Gl.GGame;
            Line = "The keys of the PC layout in a driver's and in a pilot's seat. In the game, keep the control scheme on “Standard”.";
            Text = "GL0KK – Vehicle keys";
            Switch s = new Switch();
            s.On = layers;
            s.Bounds = Gl.R(30, 98, 54, 34);
            s.Toggled += delegate(bool on)
            {
                layers = on;
                if (this.setLayers != null) this.setLayers(on);
                ShowState();
                Invalidate();
            };
            Controls.Add(s);
            Words name = new Words("PC keys in vehicles", Gl.BodyBold, Gl.Text);
            name.Bounds = Gl.R(96, 105, 170, 20);
            Controls.Add(name);
            state = new Words("", Gl.Small, Gl.Sub);
            state.Bounds = Gl.R(270, 105, 460, 20);
            Controls.Add(state);
            ShowState();
            Finish(760, 540);
        }

        void ShowState()
        {
            state.Show(layers ? "On: every key below works." : "Off: the dimmed keys do what they do on foot.", layers ? Gl.Good : Gl.Warn);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Column(g, "In a car · driver's seat", Car, 30);
            Column(g, "In an aircraft · pilot's seat", Air, 400);
        }

        void Column(Graphics g, string title, KeyRow[] rows, int x)
        {
            Gl.Write(g, title.ToUpperInvariant(), Gl.Caps, Gl.A2, Gl.R(x, 150, 330, 16), Gl.LeftMid);
            int y = 174;
            foreach (KeyRow r in rows)
            {
                bool lit = layers || !r.Layer;
                int cx = Gl.P(x);
                foreach (string k in r.Keys)
                {
                    if (k == "or")
                    {
                        Gl.Write(g, "or", Gl.Small, Gl.Mute, new Rectangle(cx, Gl.P(y), Gl.P(22), Gl.P(26)), Gl.Center);
                        cx += Gl.P(22);
                    }
                    else cx += Cap(g, k, cx, Gl.P(y), lit) + Gl.P(6);
                }
                Gl.Write(g, r.What, Gl.Body, lit ? Gl.Text : Gl.Mute, new Rectangle(Gl.P(x + 150), Gl.P(y), Gl.P(190), Gl.P(26)), Gl.LeftMid);
                y += 32;
            }
        }

        /// A key cap with `key` on it; its width.
        static int Cap(Graphics g, string key, int x, int y, bool lit)
        {
            Size ts = Gl.Measure(key, Gl.SmallBold);
            int w = Math.Max(Gl.P(30), ts.Width + Gl.P(18)), h = Gl.P(26);
            Rectangle r = new Rectangle(x, y, w, h);
            using (GraphicsPath p = Gl.Round(r, 6 * Gl.K))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), lit ? Gl.CardHi : Gl.Card, lit ? Gl.Card : Gl.Well, 90f))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(lit ? Gl.Alpha(Gl.A2, 100) : Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            if (lit)
                using (Pen low = new Pen(Gl.Alpha(Gl.A1, 150), Math.Max(1f, 2 * Gl.K)))
                    g.DrawLine(low, r.X + Gl.P(6), r.Bottom - Gl.K, r.Right - Gl.P(6), r.Bottom - Gl.K);
            Gl.Write(g, key, Gl.SmallBold, lit ? Gl.Text : Gl.Mute, r, Gl.Center);
            return w;
        }
    }

    partial class MainWindow
    {
        Seg hintSeg;
        Words hintCaption;

        /// Beside PLAY: which buttons the game's hints show, as VICTORY_KEY_PROMPTS in the further switches (System page):
        /// Keyboard 1 (the keys set under Controls), Controller 0 (the Xbox buttons), PlayStation ps (GL0KK 1.4.4: a
        /// PlayStation pad's buttons, the engine's GL0KK_PROMPTS=playstation), Auto none (the buttons of the controller
        /// connected as the game starts, else the keys). victory.exe decides at the start (apps\victory\src\run.rs): it has no
        /// PlayStation buttons and takes ps as Auto; the engine gets GL0KK_PROMPTS keys, xbox or playstation, or decides itself
        /// with Auto (Engine.cs, GL0KK 1.4.1): a PlayStation pad's buttons for a DualSense or DualShock 4 then. Four choices
        /// in 310 (the 250 of three would cut "PlayStation", 60 of 61 at zoom 1).
        void BuildHintChoice()
        {
            hintCaption = new Words("IN-GAME BUTTON HINTS", Gl.Caps, Gl.A2);
            hintCaption.Bounds = Gl.R(472, 150, 310, 16);
            hero.Controls.Add(hintCaption);
            hintSeg = new Seg("Auto", "Keyboard", "Controller", "PlayStation");
            hintSeg.Bounds = Gl.R(470, 170, 310, 44);
            hintSeg.Picked += delegate(int i)
            {
                if (filling) return;
                Extra.Set(store, "KEY_PROMPTS", i == 1 ? "1" : i == 2 ? "0" : i == 3 ? "ps" : null);
                Saved();
                Say(i == 1 ? "Button hints: your keys, from the next start of the game."
                    : i == 2 ? "Button hints: the Xbox buttons, from the next start of the game."
                    : i == 3 ? "Button hints: the PlayStation buttons, from the next start of the game (with the GL0KK engine)."
                    : "Button hints: those of the controller connected as the game starts, else your keys.", Gl.Good);
            };
            string tip = "Which buttons the game's hints show. Keyboard: your keys (as set under Controls). Controller: the Xbox buttons. " +
                "PlayStation: the PlayStation buttons (with the GL0KK engine; the Classic renderer decides as with Auto). " +
                "Auto: the buttons of the controller connected as the game starts (with the engine, the PlayStation buttons for a " +
                "DualSense or DualShock 4), else your keys. Decided at each start of the game.";
            tips.SetToolTip(hintSeg, tip);
            tips.SetToolTip(hintCaption, tip);
            hero.Controls.Add(hintSeg);
        }

        void FillHintChoice()
        {
            if (hintSeg == null) return;
            string v = Extra.Get(store, "KEY_PROMPTS");
            int i = v == "1" ? 1 : v == "0" ? 2 : v == "ps" ? 3 : 0;
            if (hintSeg.Index != i) { hintSeg.Index = i; hintSeg.Invalidate(); }
            bool show = !preparing && game == null;   // GL0KK 1.4.1: for the engine too (GL0KK_PROMPTS, Engine.cs)
            hintSeg.Visible = show;
            hintCaption.Visible = show;
        }

        /// The start page's tile "RAM while playing": what the game will have left (free now minus what it takes), or
        /// while it runs what is free. A click lists the programs to close.
        void FillRamTile()
        {
            if (tRam == null) return;
            double free = Ram.FreeGb();
            if (double.IsNaN(free)) { tRam.Set("–", "", Gl.Sub); return; }
            if (game != null)
            {
                tRam.Set(FM.Util.F(free, 1) + " GB", "free now · click to free up more", free < 1.5 ? Gl.Bad : free < Ram.Enough ? Gl.Warn : Gl.Good);
                return;
            }
            double need = Ram.GameNeedGb(Foxhound.Settings.SeriesS(store)), left = free - need;
            tRam.Set(left < 0 ? FM.Util.F(-left, 1) + " GB short" : FM.Util.F(left, 1) + " GB", FM.Util.F(free, 1) + " GB free · game ≈ " + FM.Util.F(need, 0) + " GB",
                left < 1.5 ? Gl.Bad : left < Ram.Enough ? Gl.Warn : Gl.Good);
        }

        /// The RAM booster by hand (the tile): the programs to close, what the game will have left.
        void ShowRam()
        {
            double free = Ram.FreeGb();
            if (double.IsNaN(free)) return;
            List<BigProgram> big = Ram.Big(300);
            if (big.Count == 0) { Say("Nothing big to close: " + FM.Util.F(free, 1) + " GB RAM free.", Gl.Good); return; }
            double need = game != null ? 0 : Ram.GameNeedGb(Foxhound.Settings.SeriesS(store));
            using (RamDialog d = new RamDialog(big, free, need, true))
            {
                if (d.ShowDialog(this) == DialogResult.OK && d.Chosen.Count > 0)
                {
                    Cursor = Cursors.WaitCursor;
                    List<string> open = Ram.Close(d.Chosen);
                    Cursor = Cursors.Default;
                    double now = Ram.FreeGb();
                    Say("RAM free: " + FM.Util.F(now, 1) + " GB (before " + FM.Util.F(free, 1) + ")" + (open.Count > 0 ? " · still open: " + string.Join(", ", open.ToArray()) : ""),
                        open.Count > 0 ? Gl.Warn : Gl.Good);
                }
            }
            FillRamTile();
            RefreshChips();
        }

        void ShowVehicleKeys()
        {
            bool on = controlSet != null && controlSet.Layers;
            using (VehicleKeysDialog d = new VehicleKeysDialog(on, delegate(bool layers)
            {
                if (controlSet == null) return;
                controlSet.Layers = layers;
                layersSwitch.On = layers;
                SaveControls();
            }))
                d.ShowDialog(this);
        }

        /// A small window into a PNG (--snapshot), drawn off the screen.
        static void SnapDialog(Form d, string path)
        {
            d.StartPosition = FormStartPosition.Manual;
            d.Location = new Point(-32000, -32000);
            d.Show();
            Application.DoEvents();
            d.Refresh();
            using (Bitmap bmp = new Bitmap(d.Width, d.Height))
            {
                d.DrawToBitmap(bmp, new Rectangle(0, 0, d.Width, d.Height));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            d.Hide();
        }
    }
}
