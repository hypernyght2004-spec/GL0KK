// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// F1 in the game: GL0KK's pause menu over it (in place of foxhound's settings window). Back to the game, restart
// (takes changed settings), the launcher's window, quit; the overlay and the priority at once; the frame rate now.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GL0KK
{
    class GameMenu : Form
    {
        public event Action Back, Restart, Quit, Launcher;
        public event Action<bool> OverlayChanged;
        public event Action<int> PriorityChanged;
        public event Action<double> SensitivityChanged;
        readonly Slider sens;
        readonly Words mouse;
        readonly StatTile fps, limit, time;
        readonly Switch overlay;
        readonly Seg priority;
        bool filling;

        public GameMenu()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Bg;
            KeyPreview = true;
            DoubleBuffered = true;
            ClientSize = new Size(Gl.P(940), Gl.P(520));
            Text = "GL0KK – Pause";
            int x = 32, w = 536, tw = (w - 24) / 3;
            fps = Tile("FPS", Gl.GSpeed, Gl.A2, x, 96, tw);
            limit = Tile("Bottleneck", Gl.GInfo, Gl.A3, x + tw + 12, 96, tw);
            time = Tile("Played", Gl.GGame, Gl.A1, x + 2 * (tw + 12), 96, tw);
            GlButton back = Button("Back to game", Gl.GPlay, Look.Primary, x, 204, w, 52);
            back.Big = true;
            back.Click += delegate { if (Back != null) Back(); };
            int half = (w - 12) / 2;
            GlButton restart = Button("Restart", Gl.GRefresh, Look.Secondary, x, 268, half, 44);
            restart.Click += delegate { if (Restart != null) Restart(); };
            GlButton launcher = Button("Open launcher", Gl.GHome, Look.Secondary, x + half + 12, 268, half, 44);
            launcher.Click += delegate { if (Launcher != null) Launcher(); };
            GlButton quit = Button("Quit game", Gl.GStop, Look.Danger, x, 324, w, 44);
            quit.Click += delegate { if (Quit != null) Quit(); };
            Words ol = new Words("Overlay", Gl.BodyBold, Gl.Text);
            ol.Bounds = Gl.R(x, 392, 80, 24);
            Controls.Add(ol);
            overlay = new Switch();
            overlay.Bounds = Gl.R(x + 80, 387, 54, 34);
            overlay.Toggled += delegate(bool on) { if (!filling && OverlayChanged != null) OverlayChanged(on); };
            Controls.Add(overlay);
            Words pl = new Words("Priority", Gl.BodyBold, Gl.Text);
            pl.Bounds = Gl.R(x + 170, 392, 80, 24);
            Controls.Add(pl);
            priority = new Seg("Normal", "Above", "High");
            priority.Bounds = Gl.R(x + 250, 387, 286, 34);
            priority.Picked += delegate(int i) { if (!filling && PriorityChanged != null) PriorityChanged(i); };
            Controls.Add(priority);
            mouse = new Words("Mouse", Gl.BodyBold, Gl.Text);
            mouse.Bounds = Gl.R(x, 440, 80, 24);
            Controls.Add(mouse);
            sens = new Slider();
            sens.Min = 0.2; sens.Max = 6; sens.Step = 0.1;
            sens.Format = delegate(double v) { return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "×"; };
            sens.Bounds = Gl.R(x + 72, 433, w - 72, 38);
            sens.Moved += delegate(double v) { if (!filling && SensitivityChanged != null) SensitivityChanged(v); };
            Controls.Add(sens);
            Words note = new Words("Change graphics: “Open launcher”, then “Restart”. F1 or Esc: back.", Gl.Small, Gl.Mute);
            note.Bounds = Gl.R(x, 484, w, 20);
            Controls.Add(note);
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if ((e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1) && Back != null) { e.Handled = true; Back(); }
            };
        }

        StatTile Tile(string caption, string glyph, Color accent, int x, int y, int w)
        {
            StatTile t = new StatTile(caption, glyph, accent);
            t.Bounds = Gl.R(x, y, w, 92);
            t.Set("–", "", Gl.Sub);
            Controls.Add(t);
            return t;
        }

        GlButton Button(string text, string glyph, Look kind, int x, int y, int w, int h)
        {
            GlButton b = new GlButton(text, glyph, kind);
            b.Bounds = Gl.R(x, y, w, h);
            Controls.Add(b);
            return b;
        }

        protected override bool ShowWithoutActivation { get { return false; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;   // a shadow
                p.ExStyle |= 0x80;         // no taskbar entry, no Alt+Tab
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win.Round(this);
        }

        int[] keys = new int[48];
        bool engineMode;   // GL0KK 1.4.2: the engine's game (one more row: Focus)
        bool playStation;  // GL0KK 1.4.4: the game shows a PlayStation pad's buttons (GL0KK_PROMPTS=playstation)

        /// The keys behind the pad's buttons the game shows (its prompts are a pad's).
        public void SetKeys(int[] now)
        {
            Array.Copy(now, keys, Math.Min(48, now.Length));
            Invalidate();
        }

        /// GL0KK 1.4, the engine's game: its mouse speed is set in the game itself ([ and ]), not with the slider (which
        /// sets Classic's).
        public void EngineMode(bool on)
        {
            engineMode = on;
            sens.Visible = !on;
            mouse.Text = on ? "Mouse speed: the keys [ and ] in the game" : "Mouse";
            mouse.Width = on ? Gl.P(536) : Gl.P(80);
        }

        /// GL0KK 1.4.4: the keys panel names the buttons as the game shows them: a PlayStation pad's (the engine started
        /// with GL0KK_PROMPTS=playstation) or the Xbox pad's.
        public void PlayStation(bool on)
        {
            if (playStation == on) return;
            playStation = on;
            Invalidate();
        }

        public void Fill(bool overlayOn, int priorityIndex, double sensitivity)
        {
            filling = true;
            sens.Set(sensitivity, false);
            overlay.On = overlayOn;
            priority.Index = Math.Max(0, Math.Min(2, priorityIndex));
            priority.Invalidate();
            filling = false;
        }

        /// `shown`: frames on the screen per frame of the game (frame generation); FPS and ms as on the screen, the colour
        /// by the game's own rate.
        public void ShowLive(double fpsNow, double msFrame, string limitNow, double seconds, double shown = 1)
        {
            if (!(shown > 1)) shown = 1;
            fps.Set(FoxhoundMonitor.Util.F(fpsNow * shown, 0), double.IsNaN(msFrame) ? "" : FoxhoundMonitor.Util.F(msFrame / shown, 1) + " ms/frame", Gl.ForFps(fpsNow));
            limit.Set(string.IsNullOrEmpty(limitNow) ? "–" : limitNow, limitNow == "CPU" ? "CPU limits" : limitNow == "GPU" ? "GPU limits" : "", limitNow == "CPU" ? Gl.Warn : Gl.Text);
            time.Set(double.IsNaN(seconds) ? "–" : FoxhoundMonitor.Saves.Span(seconds), "this session", Gl.Text);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle r = ClientRectangle;
            using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(14, 16, 34), Gl.Bg, 90f)) g.FillRectangle(b, r);
            Gl.Orb(g, r.Width * 0.85f, 0, r.Width * 0.6f, r.Height * 0.45f, Gl.A1, 70);
            Gl.Orb(g, r.Width * 0.05f, r.Height, r.Width * 0.5f, r.Height * 0.35f, Gl.A2, 40);
            using (Pen edge = new Pen(Gl.Alpha(Gl.A1, 120), Gl.K)) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            GraphicsPath cut;
            using (GraphicsPath mark = Gl.Mark(22 * Gl.K, new PointF(Gl.P(32), Gl.P(26)), out cut))
            using (cut)
            {
                RectangleF mb = mark.GetBounds();
                using (LinearGradientBrush mbr = new LinearGradientBrush(new RectangleF(mb.X - 1, mb.Y, mb.Width + 2, mb.Height), Gl.A2, Gl.A3, 0f))
                {
                    g.FillPath(mbr, mark);
                    g.FillPath(mbr, cut);
                }
                Gl.Write(g, "PAUSE", Gl.Caps, Gl.Sub, new Rectangle((int)mb.Right + Gl.P(14), Gl.P(30), Gl.P(120), Gl.P(18)), Gl.LeftMid);
            }
            Gl.Write(g, "The game keeps running in the background.", Gl.Small, Gl.Mute, Gl.R(32, 62, 520, 20), Gl.LeftMid);
            PaintKeys(g);
        }

        // The pad's buttons as the game shows them, and the keys that press them.
        static readonly string[] Buttons = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "LS", "RS", "View", "Menu", "D-Pad" };
        static readonly int[] Functions = { 2, 3, 4, 5, 10, 11, 14, 15, 12, 13, 1, 0, -1 };
        // GL0KK 1.4.4: the same buttons as a PlayStation pad's, as the engine draws them (the four face buttons are
        // symbols, drawn by PsSymbol: cross, circle, square, triangle, in these colours).
        static readonly string[] PsButtons = { "", "", "", "", "L1", "R1", "L2", "R2", "L3", "R3", "Touchpad", "Options", "D-Pad" };
        static readonly Color[] PsColors = { Color.FromArgb(124, 178, 232), Color.FromArgb(255, 102, 102), Color.FromArgb(232, 140, 200),
            Color.FromArgb(64, 224, 176) };

        void PaintKeys(Graphics g)
        {
            Rectangle panel = Gl.R(600, 24, 316, 472);
            using (GraphicsPath p = Gl.Round(panel, 16 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Gl.Card))) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            Gl.Write(g, "KEYS", Gl.Caps, Gl.A2, new Rectangle(panel.X + Gl.P(18), panel.Y + Gl.P(14), Gl.P(200), Gl.P(16)), Gl.LeftMid);
            Gl.Write(g, "The game shows controller buttons:", Gl.Small, Gl.Sub, new Rectangle(panel.X + Gl.P(18), panel.Y + Gl.P(32), panel.Width - Gl.P(30), Gl.P(18)), Gl.LeftMid);
            int y = panel.Y + Gl.P(58), row = engineMode ? Gl.P(29) : Gl.P(31);
            for (int i = 0; i < Buttons.Length; i++)
            {
                bool round = i < 4;   // the face buttons (A, B, X, Y)
                Rectangle badge = new Rectangle(panel.X + Gl.P(18), y + Gl.P(3), round ? Gl.P(25) : playStation ? Gl.P(60) : Gl.P(52), Gl.P(25));
                Color face = playStation ? Gl.CardHi : Buttons[i] == "A" ? Color.FromArgb(52, 199, 89) : Buttons[i] == "B" ? Color.FromArgb(240, 82, 82) : Buttons[i] == "X" ? Color.FromArgb(64, 140, 255) : Buttons[i] == "Y" ? Color.FromArgb(250, 196, 40) : Gl.CardHi;
                using (GraphicsPath bp = round ? Circle(badge) : Gl.Round(badge, 8 * Gl.K))
                {
                    using (SolidBrush bb = new SolidBrush(face)) g.FillPath(bb, bp);
                    if (!round || playStation) using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, bp);
                }
                if (round && playStation) PsSymbol(g, i, badge);
                else Gl.Write(g, playStation ? PsButtons[i] : Buttons[i], Gl.SmallBold, round ? Color.FromArgb(20, 20, 24) : Gl.Text, badge, Gl.Center);
                string what = Functions[i] >= 0 ? KeyNames.Pair(keys, Functions[i]) : DPad();
                Gl.Write(g, what, Gl.BodyBold, Gl.Text, new Rectangle(panel.X + Gl.P(84), y, panel.Width - Gl.P(96), row), Gl.LeftMid);
                y += row;
            }
            // GL0KK 1.4.2: the engine presses both sticks at once with Caps Lock (its key "focus"): the game's Focus.
            if (engineMode)
            {
                Rectangle badge = new Rectangle(panel.X + Gl.P(18), y + Gl.P(3), playStation ? Gl.P(60) : Gl.P(52), Gl.P(25));
                using (GraphicsPath bp = Gl.Round(badge, 8 * Gl.K))
                {
                    using (SolidBrush bb = new SolidBrush(Gl.CardHi)) g.FillPath(bb, bp);
                    using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, bp);
                }
                Gl.Write(g, playStation ? "L3+R3" : "LS+RS", Gl.SmallBold, Gl.Text, badge, Gl.Center);
                Gl.Write(g, "Caps Lock (Focus)", Gl.BodyBold, Gl.Text, new Rectangle(panel.X + Gl.P(84), y, panel.Width - Gl.P(96), row), Gl.LeftMid);
            }
        }

        static GraphicsPath Circle(Rectangle r)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddEllipse(r);
            return p;
        }

        /// GL0KK 1.4.4: a PlayStation face button's symbol in its badge `r` (0 cross, 1 circle, 2 square, 3 triangle), half
        /// the badge across, in its colour.
        static void PsSymbol(Graphics g, int which, Rectangle r)
        {
            float s = r.Width * 0.5f, h = s / 2f, cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen pen = new Pen(PsColors[which], Math.Max(1.5f, 2f * Gl.K)))
            {
                pen.LineJoin = LineJoin.Round;
                if (which == 0)
                {
                    g.DrawLine(pen, cx - h, cy - h, cx + h, cy + h);
                    g.DrawLine(pen, cx - h, cy + h, cx + h, cy - h);
                }
                else if (which == 1) g.DrawEllipse(pen, cx - h, cy - h, s, s);
                else if (which == 2) g.DrawRectangle(pen, cx - h, cy - h, s, s);
                else
                {
                    float tall = s * 0.9f, top = cy - tall * 0.55f;
                    g.DrawPolygon(pen, new PointF[] { new PointF(cx, top), new PointF(cx + h * 1.1f, top + tall), new PointF(cx - h * 1.1f, top + tall) });
                }
            }
        }

        /// The D-pad: the arrows when they are its keys, the digits beside them.
        string DPad()
        {
            int up = keys[12], down = keys[14], left = keys[16], right = keys[18];
            bool arrows = up == 0x26 && down == 0x28 && left == 0x25 && right == 0x27;
            string first = arrows ? "Arrow keys" : KeyNames.Short(up) + " " + KeyNames.Short(down) + " " + KeyNames.Short(left) + " " + KeyNames.Short(right);
            int u2 = keys[13], d2 = keys[15], l2 = keys[17], r2 = keys[19];
            if (u2 == 0 && d2 == 0 && l2 == 0 && r2 == 0) return first;
            return first + " / " + "\u2191" + KeyNames.Short(u2) + " \u2193" + KeyNames.Short(d2) + " \u2190" + KeyNames.Short(l2) + " \u2192" + KeyNames.Short(r2);
        }
    }
}
