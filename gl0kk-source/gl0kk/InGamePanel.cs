// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK 1.4 (the owner, 6 December 2026: "nichts mehr von Larp"): the count of pipelines the engine makes while the
// game shows, in GL0KK's own panel at the top of the game's screen, in place of the engine's own one in the picture.
// From the engine's lines "gl0kk-progress <made> <of> <1: from the cache>" and "gl0kk-progress-done" (ui_fix.py in
// the engine's build). Click-through, never the active window, over the game; as the overlay at the top left.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GL0KK
{
    class InGamePanel : Form
    {
        int made, of;
        bool cache, first;

        public InGamePanel()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Gl.Card;
            Opacity = 0.96;
            Text = "GL0KK";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Bounds = new Rectangle(-20000, -20000, Gl.P(560), Gl.P(96));
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x20 | 0x80000 | 0x08000000 | 0x8;   // tool window, click-through, layered, no activation, topmost
                return p;
            }
        }

        /// The count at the top of `screen`, in the middle; `first`: the first load of the game world (one more line
        /// says that this happens once).
        public void Set(int made, int of, bool cache, bool first, Rectangle screen)
        {
            this.made = made;
            this.of = of;
            this.cache = cache;
            this.first = first;
            int w = Gl.P(560), h = Gl.P(first ? 122 : 96);
            Bounds = new Rectangle(screen.Left + (screen.Width - w) / 2, screen.Top + Gl.P(28), w, h);
            Invalidate();
            if (!Visible) Show();
            // stays over the game (no move, no size, no activation)
            FoxhoundMonitor.Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        /// For --snapshot --page pipes: the panel drawn into `b`.
        public void Pretend(int made, int of, bool cache, bool first)
        {
            this.made = made;
            this.of = of;
            this.cache = cache;
            this.first = first;
            ClientSize = new Size(Gl.P(560), Gl.P(first ? 122 : 96));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle r = ClientRectangle;
            g.Clear(Gl.Card);
            using (Pen edge = new Pen(Gl.Line, Math.Max(1f, Gl.K))) g.DrawRectangle(edge, 0, 0, r.Width - 1, r.Height - 1);
            float w = r.Width / Gl.K;
            // the mark, small: GL and KK in white, the zero with its slash in the accent
            GraphicsPath zero, slash;
            using (GraphicsPath letters = Gl.Mark(15 * Gl.K, PointF.Empty, out zero, out slash))
            using (zero)
            using (slash)
            {
                RectangleF a = letters.GetBounds(), b = zero.GetBounds();
                float left = Math.Min(a.Left, b.Left), high = Math.Min(a.Top, b.Top), low = Math.Max(a.Bottom, b.Bottom);
                using (Matrix m = new Matrix())
                {
                    m.Translate(Gl.P(22) - left, Gl.P(30) - (low - high) / 2f - high);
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
            string head = cache ? "Loading pipelines" : "Preparing pipelines";
            Gl.Write(g, head, Gl.BodyBold, Gl.Text, Gl.R(96, 18, w - 300, 24), Gl.LeftMid);
            double part = of > 0 ? Math.Min(1.0, (double)made / of) : 0;
            string count = string.Format(FoxhoundMonitor.Util.De, "{0:N0} / {1:N0}", made, of);
            Gl.Write(g, count, Gl.Body, Gl.Sub, Gl.R(w - 222, 18, 140, 24), Gl.RightMid);
            Gl.Write(g, (part * 100).ToString("0") + " %", Gl.SmallBold, Gl.Text, Gl.R(w - 74, 18, 52, 24), Gl.RightMid);
            Rectangle bar = Gl.R(22, 56, w - 44, 8);
            using (GraphicsPath track = Gl.Round(bar, bar.Height / 2f))
            using (SolidBrush tb = new SolidBrush(Gl.Well))
                g.FillPath(tb, track);
            RectangleF fill = new RectangleF(bar.X, bar.Y, (float)(bar.Width * Math.Max(0.02, part)), bar.Height);
            using (GraphicsPath fp = Gl.Round(fill, bar.Height / 2f))
            using (SolidBrush fb = new SolidBrush(Gl.A2))
                g.FillPath(fb, fp);
            if (first)
                Gl.Write(g, "Only at the first load of the game world – later starts are quick.", Gl.Small, Gl.Mute, Gl.R(22, 80, w - 44, 26), Gl.LeftMid);
        }
    }

    /// GL0KK 1.4, the first start with the engine (the owner, 6 December 2026): before the game opens, what the first load
    /// of the game world brings, so that nobody wonders. "Start game" (or Enter) opens the game; "Cancel" (or Esc) ends it.
    class FirstStartDialog : DarkDialog
    {
        public FirstStartDialog()
        {
            Head = "Ready to start";
            HeadGlyph = Gl.GCheck;
            HeadColor = Gl.Good;
            Line = "The shaders and pipelines are prepared.";
            GlButton start = new GlButton("Start game", Gl.GPlay, Look.Primary);
            start.Bounds = Gl.R(30, 250, 190, 46);
            start.Click += delegate { DialogResult = DialogResult.OK; };
            Controls.Add(start);
            GlButton cancel = new GlButton("Cancel", "", Look.Ghost);
            cancel.Bounds = Gl.R(232, 250, 130, 46);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) DialogResult = DialogResult.OK; };
            ClientSize = new Size(Gl.P(640), Gl.P(322));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float w = ClientSize.Width / Gl.K;
            Gl.Write(g, "One more step, only this once: when the game world loads for the first time, the game makes about 23,000 more pipelines. Its loading screen then stays a few minutes longer, with GL0KK's bar at the top.",
                Gl.Body, Gl.Text, Gl.R(30, 106, w - 60, 72), Gl.Wrap);
            Gl.Write(g, "From the next start on, everything is prepared here in the launcher before the game opens.",
                Gl.Body, Gl.Sub, Gl.R(30, 186, w - 60, 48), Gl.Wrap);
        }
    }
}
