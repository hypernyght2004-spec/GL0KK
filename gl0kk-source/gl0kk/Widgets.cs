// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// GL0KK's controls: painted by hand in its look (buttons, the tabs at the top, tiles, switches, lists, the
// frame-rate graph), with a soft fade when the mouse comes and goes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GL0KK
{
    class Widget : Control
    {
        static readonly List<Widget> moving = new List<Widget>();
        static Timer clock;
        protected float hot, press;
        float hotTo, pressTo;

        public Widget()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Gl.Body;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hotTo = 1; Kick(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hotTo = 0; pressTo = 0; Kick(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressTo = 1; Kick(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressTo = 0; Kick(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        void Kick()
        {
            if (Program.Snapshot) { hot = hotTo; press = pressTo; Invalidate(); return; }
            if (!moving.Contains(this)) moving.Add(this);
            if (clock == null)
            {
                clock = new Timer();
                clock.Interval = 15;
                clock.Tick += Step;
            }
            clock.Start();
        }

        static void Step(object sender, EventArgs e)
        {
            for (int i = moving.Count - 1; i >= 0; i--)
            {
                Widget w = moving[i];
                if (w.IsDisposed) { moving.RemoveAt(i); continue; }
                bool done = true;
                w.hot = Toward(w.hot, w.hotTo, 0.16f, ref done);
                w.press = Toward(w.press, w.pressTo, 0.34f, ref done);
                w.Invalidate();
                if (done) moving.RemoveAt(i);
            }
            if (moving.Count == 0) clock.Stop();
        }

        static float Toward(float v, float to, float step, ref bool done)
        {
            if (Math.Abs(to - v) <= step) return to;
            done = false;
            return v + Math.Sign(to - v) * step;
        }

        /// The colour behind this control (its parent's, for a parent that is a card).
        protected Color Behind
        {
            get
            {
                if (BackColor.A == 255) return BackColor;
                Plate c = Parent as Plate;
                return c != null ? c.Fill : Gl.Bg;
            }
        }
    }

    enum Look { Primary, Secondary, Ghost, Danger }

    class GlButton : Widget
    {
        public Look Kind;
        public string Glyph;
        public float Radius = 10;
        public bool Big;
        public bool Selected;   // (Secondary) outlined in the accent

        public GlButton(string text, string glyph, Look kind)
        {
            Text = text;
            Glyph = glyph ?? "";
            Kind = kind;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            float s = press * Gl.K * 1.2f;
            RectangleF r = new RectangleF(0.5f + s, 0.5f + s, Width - 1f - 2 * s, Height - 1f - 2 * s);
            float rad = Radius * Gl.K;
            bool on = Enabled;
            using (GraphicsPath p = Gl.Round(r, rad))
            {
                if (Kind == Look.Primary)
                {
                    // design B: the accent, flat, with dark words on it
                    using (SolidBrush b = new SolidBrush(on ? Gl.Mix(Gl.A2, Color.White, hot * 0.16f) : Gl.CardHi)) g.FillPath(b, p);
                }
                else if (Kind == Look.Secondary)
                {
                    using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.CardHi, Gl.Line, hot * 0.7f))) g.FillPath(b, p);
                    Color edge = Selected ? Gl.A2 : Gl.Mix(Gl.Edge2, Gl.A2, hot * 0.5f);
                    using (Pen pen = new Pen(on ? edge : Gl.Line, Gl.K)) g.DrawPath(pen, p);
                }
                else if (Kind == Look.Danger)
                {
                    using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Alpha(Gl.Bad, 40), Gl.Alpha(Gl.Bad, 90), hot))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Gl.Alpha(Gl.Bad, 150), Gl.K)) g.DrawPath(pen, p);
                }
                else if (hot > 0.01f)
                {
                    using (SolidBrush b = new SolidBrush(Gl.Alpha(Gl.CardHi, (int)(255 * hot)))) g.FillPath(b, p);
                }
            }
            Color fore = !on ? Gl.Mute : Kind == Look.Primary ? Gl.OnAccent : Kind == Look.Danger ? Gl.Mix(Gl.Bad, Color.White, 0.3f + hot * 0.4f)
                : Kind == Look.Ghost ? Gl.Mix(Gl.Sub, Gl.Text, hot) : Gl.Text;
            Font f = Big ? Gl.ButtonBig : Gl.Button;
            Font gf = Big ? Gl.IconBig : Gl.IconSmall;
            Size ts = Gl.Measure(Text, f);
            int gw = Glyph.Length > 0 ? Gl.P(Big ? 24 : 16) : 0;
            int gap = Glyph.Length > 0 && Text.Length > 0 ? Gl.P(Big ? 12 : 8) : 0;
            int x = (Width - gw - gap - ts.Width) / 2;
            if (gw > 0) Gl.Glyph(g, Glyph, gf, fore, new Rectangle(x, 0, gw, Height));
            if (Text.Length > 0) Gl.Write(g, Text, f, fore, new Rectangle(x + gw + gap, 0, ts.Width + Gl.P(4), Height), Gl.LeftMid);
        }
    }

    class NavItem : Widget
    {
        public string Glyph;
        public bool Selected;
        public string Badge = "";
        public bool Tab;   // design B: a tab in the bar at the top (its words; a line under the chosen one)

        public NavItem(string text, string glyph) { Text = text; Glyph = glyph; }

        /// The width a tab needs.
        public int TabWidth() { return Gl.Measure(Text, Gl.NavBold).Width + Gl.P(30); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            if (Tab)
            {
                Color tc = Selected ? Gl.Text : Gl.Mix(Gl.Sub, Gl.Text, hot);
                Gl.Write(g, Text, Selected ? Gl.NavBold : Gl.Nav, tc, new Rectangle(0, 0, Width, Height), Gl.Center);
                if (Selected)
                    using (SolidBrush b = new SolidBrush(Gl.A2)) g.FillRectangle(b, Gl.P(12), Height - Gl.P(3), Width - Gl.P(24), Gl.P(3));
                if (Badge.Length > 0)
                    using (SolidBrush d = new SolidBrush(Gl.Good)) g.FillEllipse(d, Width - Gl.P(12), Height / 2 - Gl.P(10), Gl.P(6), Gl.P(6));
                return;
            }
            RectangleF r = new RectangleF(Gl.P(12), 1, Width - Gl.P(24), Height - 2);
            using (GraphicsPath p = Gl.Round(r, 10 * Gl.K))
            {
                if (Selected)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(r, Gl.Alpha(Gl.A1, 90), Gl.Alpha(Gl.A2, 14), 0f)) g.FillPath(b, p);
                    using (Pen pen = new Pen(Gl.Alpha(Gl.A1, 110), Gl.K)) g.DrawPath(pen, p);
                }
                else if (hot > 0.01f)
                    using (SolidBrush b = new SolidBrush(Gl.Alpha(Gl.CardHi, (int)(220 * hot)))) g.FillPath(b, p);
            }
            if (Selected)
            {
                RectangleF bar = new RectangleF(0, Height * 0.24f, Gl.P(4), Height * 0.52f);
                using (GraphicsPath bp = Gl.Round(bar, 2 * Gl.K))
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), Gl.A2, Gl.A1, 90f))
                    g.FillPath(b, bp);
            }
            Color c = Selected ? Gl.Text : Gl.Mix(Gl.Sub, Gl.Text, hot);
            Gl.Glyph(g, Glyph, Gl.Icon, Selected ? Gl.A2 : c, new Rectangle(Gl.P(26), 0, Gl.P(24), Height));
            Gl.Write(g, Text, Selected ? Gl.BodyBold : Gl.Body, c, new Rectangle(Gl.P(60), 0, Width - Gl.P(70), Height), Gl.LeftMid);
            if (Badge.Length > 0)
            {
                Size bs = Gl.Measure(Badge, Gl.Caps);
                Rectangle br = new Rectangle(Width - Gl.P(24) - bs.Width - Gl.P(12), (Height - Gl.P(18)) / 2, bs.Width + Gl.P(12), Gl.P(18));
                using (GraphicsPath bp = Gl.Round(br, 9 * Gl.K))
                using (SolidBrush b = new SolidBrush(Gl.Alpha(Gl.Good, 50)))
                    g.FillPath(b, bp);
                Gl.Write(g, Badge, Gl.Caps, Gl.Good, br, Gl.Center);
            }
        }
    }

    /// A number with its caption and a line below, on a card of its own.
    class StatTile : Widget
    {
        public string Caption, Value = "–", Note = "", Glyph;
        public Color Accent, ValueColor;

        public StatTile(string caption, string glyph, Color accent)
        {
            Caption = caption;
            Glyph = glyph;
            Accent = accent;
            ValueColor = Gl.Text;
            Cursor = Cursors.Default;
        }

        public void Set(string value, string note, Color color)
        {
            if (Value == value && Note == note && ValueColor == color) return;
            Value = value; Note = note; ValueColor = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 14 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Gl.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            int pad = Gl.P(16);
            Rectangle badge = new Rectangle(Width - pad - Gl.P(30), pad - Gl.P(2), Gl.P(30), Gl.P(30));
            using (GraphicsPath bp = Gl.Round(badge, 9 * Gl.K))
            using (SolidBrush bb = new SolidBrush(Gl.Alpha(Accent, 36)))
                g.FillPath(bb, bp);
            Gl.Glyph(g, Glyph, Gl.IconSmall, Accent, badge);
            Gl.Write(g, Caption.ToUpperInvariant(), Gl.Caps, Gl.Sub, new Rectangle(pad, pad, Width - 2 * pad - Gl.P(34), Gl.P(16)), Gl.LeftMid);
            int top = pad + Gl.P(18), bottom = Height - pad - Gl.P(17);
            Gl.Write(g, Value, Gl.Num, ValueColor, new Rectangle(pad - Gl.P(1), top, Width - 2 * pad, Math.Max(Gl.P(20), bottom - top)), Gl.LeftMid);
            Gl.Write(g, Note, Gl.Small, Gl.Sub, new Rectangle(pad, bottom, Width - 2 * pad, Gl.P(18)), Gl.LeftMid);
        }
    }

    /// Two to four choices side by side; the chosen one lit.
    class Seg : Widget
    {
        public string[] Names = new string[0];
        public int Index;
        public event Action<int> Picked;
        int over = -1;

        public Seg(params string[] names) { Names = names; }

        int At(int x)
        {
            if (Names.Length == 0 || Width <= 0) return -1;
            return Math.Max(0, Math.Min(Names.Length - 1, x * Names.Length / Width));
        }

        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.X); if (i != over) { over = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { over = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.X);
            if (Enabled && i >= 0 && i != Index)
            {
                Index = i;
                Invalidate();
                if (Picked != null) Picked(i);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = 10 * Gl.K;
            using (GraphicsPath p = Gl.Round(r, rad))
            {
                using (SolidBrush b = new SolidBrush(Gl.Well)) g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            if (Names.Length == 0) return;
            float w = (Width - Gl.P(6)) / (float)Names.Length;
            for (int i = 0; i < Names.Length; i++)
            {
                RectangleF cell = new RectangleF(Gl.P(3) + i * w, Gl.P(3), w, Height - Gl.P(6));
                bool chosen = i == Index;
                if (chosen || i == over)
                    using (GraphicsPath cp = Gl.Round(RectangleF.Inflate(cell, -1, 0), rad - Gl.P(3)))
                    {
                        if (chosen)
                            using (SolidBrush b = new SolidBrush(Enabled ? Gl.A2 : Gl.Line)) g.FillPath(b, cp);
                        else using (SolidBrush b = new SolidBrush(Gl.CardHi)) g.FillPath(b, cp);
                    }
                Color fore = !Enabled ? Gl.Mute : chosen ? Gl.OnAccent : i == over ? Gl.Text : Gl.Sub;
                Gl.Write(g, Names[i], chosen ? Gl.SmallBold : Gl.Small, fore, Rectangle.Round(cell), Gl.Center | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// A list that opens below: the chosen entry and a chevron.
    class Choice : Widget
    {
        public string[] Names = new string[0];
        public int Index;
        public event Action<int> Picked;

        public Choice(params string[] names) { Names = names; }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled || Names.Length == 0) return;
            ContextMenuStrip menu = Menu();
            menu.Closed += delegate { BeginInvoke(new MethodInvoker(menu.Dispose)); };
            menu.Show(this, new Point(0, Height + Gl.P(4)));
        }

        /// The list of its choices, as it opens below it.
        public ContextMenuStrip Menu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenu();
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = false;
            menu.Font = Gl.Body;
            menu.BackColor = Gl.Card;
            menu.ForeColor = Gl.Text;
            for (int i = 0; i < Names.Length; i++)
            {
                int n = i;
                ToolStripMenuItem item = new ToolStripMenuItem((i == Index ? "✓  " : "     ") + Names[i]);
                item.ForeColor = i == Index ? Gl.A2 : Gl.Text;
                item.Padding = new Padding(Gl.P(4), Gl.P(5), Gl.P(10), Gl.P(5));
                item.Click += delegate
                {
                    if (n == Index) return;
                    Index = n;
                    Invalidate();
                    if (Picked != null) Picked(n);
                };
                menu.Items.Add(item);
            }
            menu.MinimumSize = new Size(Width, 0);
            return menu;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 10 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Well, Gl.CardHi, hot))) g.FillPath(b, p);
                using (Pen pen = new Pen(Enabled ? Gl.Mix(Gl.Line, Gl.A1, hot) : Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            string text = Index >= 0 && Index < Names.Length ? Names[Index] : "";
            Gl.Write(g, text, Gl.Body, Enabled ? Gl.Text : Gl.Mute, new Rectangle(Gl.P(12), 0, Width - Gl.P(40), Height), Gl.LeftMid);
            Gl.Glyph(g, Gl.GDown, Gl.IconSmall, Enabled ? Gl.Mix(Gl.Sub, Gl.A2, hot) : Gl.Mute, new Rectangle(Width - Gl.P(32), 0, Gl.P(22), Height));
        }
    }

    class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Gl.Text : e.Item.ForeColor;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(Point.Empty, e.Item.Size);
            using (SolidBrush b = new SolidBrush(e.Item.Selected ? Gl.CardHi : Gl.Card)) e.Graphics.FillRectangle(b, r);
            if (e.Item.Selected)
                using (SolidBrush a = new SolidBrush(Gl.A1)) e.Graphics.FillRectangle(a, new Rectangle(0, Gl.P(6), Gl.P(3), r.Height - Gl.P(12)));
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(Gl.Line)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Gl.Card; } }
        public override Color MenuBorder { get { return Gl.Line; } }
        public override Color MenuItemBorder { get { return Gl.CardHi; } }
        public override Color MenuItemSelected { get { return Gl.CardHi; } }
        public override Color ImageMarginGradientBegin { get { return Gl.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Gl.Card; } }
        public override Color ImageMarginGradientEnd { get { return Gl.Card; } }
        public override Color SeparatorDark { get { return Gl.Line; } }
        public override Color SeparatorLight { get { return Gl.Line; } }
    }

    /// On or off.
    class Switch : Widget
    {
        bool on;
        public event Action<bool> Toggled;

        public bool On { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled) return;
            on = !on;
            Invalidate();
            if (Toggled != null) Toggled(on);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            float h = Gl.P(24), w = Gl.P(44);
            RectangleF track = new RectangleF(Width - w - 0.5f, (Height - h) / 2f, w, h);
            using (GraphicsPath p = Gl.Round(track, h / 2))
            {
                if (on && Enabled)
                    using (SolidBrush b = new SolidBrush(Gl.A2)) g.FillPath(b, p);
                else
                {
                    using (SolidBrush b = new SolidBrush(Gl.Mix(Gl.Well, Gl.CardHi, hot))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
                }
            }
            float k = h - Gl.P(8);
            float x = on ? track.Right - k - Gl.P(4) : track.X + Gl.P(4);
            using (SolidBrush b = new SolidBrush(on && Enabled ? Color.White : Gl.Sub)) g.FillEllipse(b, x, track.Y + Gl.P(4), k, k);
        }
    }

    /// A rounded panel; a title with its icon at the top when it has one.
    class Plate : Panel
    {
        public string Title = "", Note = "", Glyph = "";
        public Color Fill;
        public Color Edge;
        public bool CapsTitle;   // design B: the title in small capitals, grey, without its icon

        public Plate()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Fill = Gl.Card;
            Edge = Gl.Line;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 18 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(Edge, Gl.K)) g.DrawPath(pen, p);
            }
            if (Title.Length > 0 && CapsTitle)
                Dash.Title(g, Title, new Rectangle(Gl.P(24), Gl.P(20), Width - Gl.P(48), Gl.P(24)));
            else if (Title.Length > 0)
            {
                int x = Gl.P(20);
                if (Glyph.Length > 0)
                {
                    Gl.Glyph(g, Glyph, Gl.IconSmall, Gl.A2, new Rectangle(x, Gl.P(16), Gl.P(20), Gl.P(22)));
                    x += Gl.P(28);
                }
                Gl.Write(g, Title, Gl.H3, Gl.Text, new Rectangle(x, Gl.P(14), Width - x - Gl.P(20), Gl.P(26)), Gl.LeftMid);
                if (Note.Length > 0)
                    Gl.Write(g, Note, Gl.Small, Gl.Sub, new Rectangle(Gl.P(20), Gl.P(14), Width - Gl.P(40), Gl.P(26)), Gl.RightMid);
            }
        }
    }

    /// Text on a card (or the page), painted like the rest.
    class Words : Control
    {
        public Color Color;
        public TextFormatFlags Flags = Gl.LeftMid;

        public Words(string text, Font font, Color color)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Text = text;
            Font = font;
            Color = color;
        }

        public void Show(string text, Color color)
        {
            if (Text == text && Color == color) return;
            Text = text;
            Color = color;
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Gl.Write(e.Graphics, Text, Font, Color, ClientRectangle, Flags);
        }
    }

    /// Frames a second over the last minutes: the line, the area below it, and the 30 a second the title aims at.
    class FpsGraph : Widget
    {
        public List<FoxhoundMonitor.Sample> Samples = new List<FoxhoundMonitor.Sample>();
        public int Span = 180;
        public double Target = 30;
        public string Empty = "No data yet: the graph appears once the game runs.";

        public FpsGraph() { Cursor = Cursors.Default; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle plot = new Rectangle(Gl.P(36), Gl.P(8), Width - Gl.P(48), Height - Gl.P(30));
            List<FoxhoundMonitor.Sample> data = Samples;
            int from = Math.Max(0, data.Count - Span);
            // As on the screen: each second's FPS times its frames shown per frame of the game; the target likewise, by
            // the last second that has a rate.
            double scale = 1;
            for (int i = data.Count - 1; i >= from; i--) if (!double.IsNaN(data[i].Fps)) { scale = data[i].Shown > 1 ? data[i].Shown : 1; break; }
            double target = Target * scale;
            double top = target * 2;
            for (int i = from; i < data.Count; i++) if (!double.IsNaN(data[i].Fps)) top = Math.Max(top, Shown(data[i]) * 1.15);
            top = Math.Ceiling(top / 15) * 15;
            using (Pen grid = new Pen(Gl.Alpha(Gl.Line, 160), Gl.K))
                for (double v = 0; v <= top + 0.1; v += 15)
                {
                    float y = (float)(plot.Bottom - v / top * plot.Height);
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    Gl.Write(g, v.ToString("0"), Gl.Small, Gl.Mute, new Rectangle(0, (int)y - Gl.P(9), Gl.P(28), Gl.P(18)), Gl.RightMid);
                }
            float ty = (float)(plot.Bottom - target / top * plot.Height);
            using (Pen t = new Pen(Gl.Alpha(Gl.Warn, 170), Gl.K * 1.2f))
            {
                t.DashStyle = DashStyle.Dash;
                g.DrawLine(t, plot.Left, ty, plot.Right, ty);
            }
            List<PointF> pts = new List<PointF>();
            int n = data.Count - from;
            for (int i = from; i < data.Count; i++)
            {
                if (double.IsNaN(data[i].Fps)) continue;
                float x = plot.Left + (float)(i - from) / Math.Max(1, Span - 1) * plot.Width;
                float y = (float)(plot.Bottom - Math.Min(top, Shown(data[i])) / top * plot.Height);
                pts.Add(new PointF(x, y));
            }
            if (pts.Count < 2)
            {
                Size es = Gl.Measure(Empty, Gl.Small);
                Rectangle box = new Rectangle(plot.X + (plot.Width - es.Width) / 2 - Gl.P(14), plot.Y + plot.Height / 2 - Gl.P(16) - Gl.P(34), es.Width + Gl.P(28), Gl.P(32));
                using (GraphicsPath bp = Gl.Round(box, 10 * Gl.K))
                {
                    using (SolidBrush bb = new SolidBrush(Gl.CardHi)) g.FillPath(bb, bp);
                    using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, bp);
                }
                Gl.Write(g, Empty, Gl.Small, Gl.Sub, box, Gl.Center);
                return;
            }
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddLines(pts.ToArray());
                area.AddLine(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, pts[pts.Count - 1].X, plot.Bottom);
                area.AddLine(pts[pts.Count - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                area.CloseFigure();
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(plot.X, plot.Y - 1, plot.Width, plot.Height + 2), Gl.Alpha(Gl.A2, 90), Gl.Alpha(Gl.A1, 0), 90f))
                    g.FillPath(b, area);
            }
            using (Pen line = new Pen(Gl.A2, Gl.K * 2f))
            {
                line.LineJoin = LineJoin.Round;
                g.DrawLines(line, pts.ToArray());
            }
            PointF last = pts[pts.Count - 1];
            using (SolidBrush dot = new SolidBrush(Gl.A2)) g.FillEllipse(dot, last.X - Gl.P(4), last.Y - Gl.P(4), Gl.P(8), Gl.P(8));
            Gl.Write(g, "−" + Span / 60 + " min", Gl.Small, Gl.Mute, new Rectangle(plot.Left, plot.Bottom + Gl.P(4), Gl.P(80), Gl.P(18)), Gl.LeftMid);
            Gl.Write(g, "now", Gl.Small, Gl.Mute, new Rectangle(plot.Right - Gl.P(80), plot.Bottom + Gl.P(4), Gl.P(80), Gl.P(18)), Gl.RightMid);
            Gl.Write(g, "Target " + target.ToString("0"), Gl.Small, Gl.Warn, new Rectangle(plot.Right - Gl.P(90), (int)ty - Gl.P(20), Gl.P(88), Gl.P(18)), Gl.RightMid);
        }

        static double Shown(FoxhoundMonitor.Sample s) { return s.Fps * (s.Shown > 1 ? s.Shown : 1); }
    }

    class SessionRow
    {
        public DateTime Start, End;
        public int Profile;
        public double Seconds, Fps = double.NaN, Low = double.NaN;
        public bool Crash;
        public string File = "";
        public string Log = "";    // the engine's session: its log (it has no report)
    }

    /// The last sessions: when, how long, the frame rate.
    class SessionList : Widget
    {
        public List<SessionRow> Rows = new List<SessionRow>();
        public event Action<SessionRow> Opened;
        int over = -1;

        int RowHeight { get { return Gl.P(44); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = e.Y / RowHeight;
            if (i >= Rows.Count) i = -1;
            if (i != over) { over = i; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { over = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = e.Y / RowHeight;
            if (i >= 0 && i < Rows.Count && Opened != null) Opened(Rows[i]);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            if (Rows.Count == 0)
            {
                Gl.Write(g, "No session recorded yet. After your first game, its length and FPS show here.", Gl.Small, Gl.Sub, ClientRectangle, Gl.Wrap);
                return;
            }
            int h = RowHeight;
            for (int i = 0; i < Rows.Count; i++)
            {
                SessionRow r = Rows[i];
                Rectangle row = new Rectangle(0, i * h, Width, h - Gl.P(4));
                if (row.Bottom > Height) break;
                using (GraphicsPath p = Gl.Round(row, 10 * Gl.K))
                using (SolidBrush b = new SolidBrush(i == over ? Gl.CardHi : Gl.Well))
                    g.FillPath(b, p);
                Color dot = r.Crash ? Gl.Bad : Gl.Good;
                using (SolidBrush d = new SolidBrush(dot)) g.FillEllipse(d, row.X + Gl.P(12), row.Y + row.Height / 2 - Gl.P(4), Gl.P(8), Gl.P(8));
                string when = FoxhoundMonitor.Saves.When(r.Start);
                Gl.Write(g, when, Gl.BodyBold, Gl.Text, new Rectangle(row.X + Gl.P(30), row.Y, Gl.P(130), row.Height), Gl.LeftMid);
                string what = FoxhoundMonitor.Saves.Span(r.Seconds) + " · Save " + r.Profile + (r.Crash ? " · crash" : "");
                Gl.Write(g, what, Gl.Small, r.Crash ? Gl.Bad : Gl.Sub, new Rectangle(row.X + Gl.P(160), row.Y, row.Width - Gl.P(330), row.Height), Gl.LeftMid);
                string fps = double.IsNaN(r.Fps) ? "– FPS" : "avg " + FoxhoundMonitor.Util.F(r.Fps, 1) + " FPS";
                Gl.Write(g, fps, Gl.BodyBold, Gl.ForFps(r.Fps), new Rectangle(row.Right - Gl.P(170), row.Y, Gl.P(90), row.Height), Gl.RightMid);
                string low = double.IsNaN(r.Low) ? "" : "1 %: " + FoxhoundMonitor.Util.F(r.Low, 0);
                Gl.Write(g, low, Gl.Small, Gl.Sub, new Rectangle(row.Right - Gl.P(74), row.Y, Gl.P(62), row.Height), Gl.RightMid);
            }
        }
    }

    /// The log's latest messages (errors red, warnings amber).
    class MessageList : Widget
    {
        public List<FoxhoundMonitor.LogLine> Lines = new List<FoxhoundMonitor.LogLine>();

        public MessageList() { Cursor = Cursors.Default; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (Lines.Count == 0)
            {
                Gl.Write(g, "No warnings. The game's messages show here once it runs.", Gl.Small, Gl.Sub, ClientRectangle, Gl.Wrap);
                return;
            }
            int y = 0, h = Gl.P(20);
            for (int i = Math.Max(0, Lines.Count - Height / h); i < Lines.Count; i++)
            {
                FoxhoundMonitor.LogLine l = Lines[i];
                Color c = l.Level >= 3 ? Gl.Bad : l.Level == 2 ? Gl.Warn : Gl.Sub;
                Gl.Write(g, l.Text, Gl.Small, c, new Rectangle(0, y, Width, h), Gl.LeftMid);
                y += h;
            }
        }
    }
}
