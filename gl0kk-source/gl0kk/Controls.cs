// GL0KK by the GL0KK Team - original: https://github.com/hypernyght2004-spec/GL0KK. Free software under the GNU GPL
// v3 or later, with additional terms for GL0KK's name, logo and this credit (GPL section 7): see NOTICE.md.
// The Steuerung page: the mouse (camera speed, the least push, up and down) and the keys of the stand-in pad
// (launcher\Launcher.cs, ControlSet: %LOCALAPPDATA%\foxhound\controls.txt). The game reads the file again within half
// a second, so every change works at once, also while playing.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Foxhound;

namespace GL0KK
{
    /// A value on a track: drag or click; the wheel steps it.
    class Slider : Widget
    {
        public double Min = 0, Max = 1, Step = 0.05, Value;
        public Func<double, string> Format = delegate(double v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); };
        public event Action<double> Moved;
        bool dragging;

        Rectangle Track() { return new Rectangle(Gl.P(10), Height / 2 - Gl.P(3), Width - Gl.P(84), Gl.P(6)); }

        void SetFrom(int x)
        {
            Rectangle t = Track();
            double f = Math.Max(0, Math.Min(1, (x - t.X) / (double)Math.Max(1, t.Width)));
            Set(Min + f * (Max - Min), true);
        }

        public void Set(double v, bool tell)
        {
            v = Math.Round(Math.Max(Min, Math.Min(Max, v)) / Step) * Step;
            v = Math.Round(v, 4);
            if (Math.Abs(v - Value) < 1e-9) return;
            Value = v;
            Invalidate();
            if (tell && Moved != null) Moved(v);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            dragging = true;
            Capture = true;
            SetFrom(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFrom(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Enabled) Set(Value + Math.Sign(e.Delta) * Step, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            Rectangle t = Track();
            using (GraphicsPath p = Gl.Round(t, t.Height / 2f))
            using (SolidBrush b = new SolidBrush(Gl.Well))
            {
                g.FillPath(b, p);
                using (Pen pen = new Pen(Gl.Line, Gl.K)) g.DrawPath(pen, p);
            }
            float f = (float)((Value - Min) / Math.Max(1e-9, Max - Min));
            RectangleF fill = new RectangleF(t.X, t.Y, Math.Max(t.Height, t.Width * f), t.Height);
            using (GraphicsPath p = Gl.Round(fill, t.Height / 2f))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(t.X - 1, t.Y, t.Width + 2, t.Height), Enabled ? Gl.A1 : Gl.Line, Enabled ? Gl.A2 : Gl.Line, 0f))
                g.FillPath(b, p);
            float kx = t.X + t.Width * f, r = Gl.P(9) + hot * Gl.K * 1.5f;
            if (Enabled) Gl.Glow(g, new RectangleF(kx - r, Height / 2f - r, 2 * r, 2 * r), r, Gl.A2, 60, 6 * Gl.K);
            using (SolidBrush k = new SolidBrush(Enabled ? Color.White : Gl.Sub)) g.FillEllipse(k, kx - r, Height / 2f - r, 2 * r, 2 * r);
            Gl.Write(g, Format(Value), Gl.BodyBold, Enabled ? Gl.Text : Gl.Mute, new Rectangle(Width - Gl.P(64), 0, Gl.P(64), Height), Gl.RightMid);
        }
    }

    /// One key of a function: its name; lit while it waits for a key.
    class KeyCell : Widget
    {
        public int Slot;
        public int Key;
        public bool Listening;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gl.Hq(g);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath p = Gl.Round(r, 8 * Gl.K))
            {
                using (SolidBrush b = new SolidBrush(Listening ? Gl.Mix(Gl.Well, Gl.A1, 0.25f) : Gl.Mix(Gl.Well, Gl.CardHi, hot))) g.FillPath(b, p);
                using (Pen pen = new Pen(Listening ? Gl.A2 : Gl.Mix(Gl.Line, Gl.A1, hot * 0.7f), Gl.K * (Listening ? 1.5f : 1f))) g.DrawPath(pen, p);
            }
            string text = Listening ? "Press a key …" : KeyNames.Of(Key);
            Color c = Listening ? Gl.A2 : Key == 0 ? Gl.Mute : Gl.Text;
            Gl.Write(g, text, Key == 0 && !Listening ? Gl.Small : Gl.SmallBold, c, Rectangle.Round(r), Gl.Center | TextFormatFlags.EndEllipsis);
        }
    }

    static class KeyNames
    {
        /// Short, for the help in the pause menu.
        public static string Short(int vk)
        {
            switch (vk)
            {
                case 0x01: return "Mouse L";
                case 0x02: return "Mouse R";
                case 0x04: return "Wheel";
                case 0x05: return "Mouse 4";
                case 0x06: return "Mouse 5";
                case 0x08: return "Bksp";
                case 0x10: return "Shift";
                case 0x20: return "Space";
                case 0x25: return "\u2190";
                case 0x26: return "\u2191";
                case 0x27: return "\u2192";
                case 0x28: return "\u2193";
            }
            return Of(vk);
        }

        /// Both keys of a function, "Q", "Leertaste / Enter", or "–".
        public static string Pair(int[] keys, int function)
        {
            int a = keys[2 * function], b = keys[2 * function + 1];
            if (a == 0 && b == 0) return "–";
            if (a == 0 || b == 0) return Short(a != 0 ? a : b);
            return Short(a) + " / " + Short(b);
        }

        public static readonly string[] Functions = {
            "Menu (Start)", "View / map (View)", "A", "B", "X", "Y", "D-pad up", "D-pad down", "D-pad left", "D-pad right",
            "LB (left bumper)", "RB (right bumper)", "LS (press left stick)", "RS (press right stick)", "LT (left trigger)", "RT (right trigger)",
            "Move forward", "Move back", "Move left", "Move right", "Camera up", "Camera down", "Camera left", "Camera right",
        };

        public static string Of(int vk)
        {
            switch (vk)
            {
                case 0: return "–";
                case 0x01: return "Left mouse";
                case 0x02: return "Right mouse";
                case 0x04: return "Wheel click";
                case 0x05: return "Mouse side 1";
                case 0x06: return "Mouse side 2";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x25: return "Left arrow";
                case 0x26: return "Up arrow";
                case 0x27: return "Right arrow";
                case 0x28: return "Down arrow";
                case 0x2E: return "Del";
            }
            return ControlSet.KeyName(vk);
        }
    }

    partial class MainWindow
    {
        ControlSet controlSet;
        readonly KeyCell[] keyCells = new KeyCell[48];
        KeyCell listening;
        Switch mouseSwitch, invertSwitch, layersSwitch, directSwitch, padEffectsSwitch;
        Slider sensSlider, zoneSlider;
        Words keysNote;

        // The PC layout: the keys as GTA on PC has them (the game's default scheme, "Standard"). On foot: WASD, mouse,
        // Space jump (A), Ctrl crouch (B), R melee (X), F or E enter (Y), Q cover (RB), Tab weapons (LB), Shift run (LS),
        // C look behind (RS), right mouse aim (LT), left mouse shoot (RT), arrow up or the wheel click the phone, the other
        // arrows the D-pad, M the map, Esc or P the pause menu, I J K L look. With the PC layers (layers 1) in a car and in
        // an aircraft (victory.exe). Function order as ControlSet.Names.
        static readonly int[] PcLayout = {
            0x1B, 0x50,   0x4D, 0,      0x20, 0x0D,   0x11, 0x08,   0x52, 0,      0x46, 0x45,
            0x26, 0x04,   0x28, 0,      0x25, 0,      0x27, 0,
            0x09, 0,      0x51, 0,      0x10, 0,      0x43, 0,      0x02, 0,      0x01, 0,
            0x57, 0,      0x53, 0,      0x41, 0,      0x44, 0,      0x49, 0,      0x4B, 0,      0x4A, 0,      0x4C, 0,
        };

        // The old "PC layout" (until 3 December 2026): the pad's letters on the keys of the same name, A on the space bar.
        static readonly int[] OldPcLayout = {
            0x1B, 0,      0x09, 0x4D,   0x20, 0x0D,   0x42, 0x08,   0x58, 0x52,   0x59, 0x46,
            0x26, 0x31,   0x28, 0x33,   0x25, 0x34,   0x27, 0x32,
            0x51, 0,      0x45, 0,      0x10, 0,      0x56, 0x04,   0x02, 0x5A,   0x01, 0,
            0x57, 0,      0x53, 0,      0x41, 0,      0x44, 0,      0x49, 0,      0x4B, 0,      0x4A, 0,      0x4C, 0,
        };

        /// Keys never changed by hand (Foxhound's default layout or the old PC layout) become the PC layout with its
        /// layers; keys changed by hand and the mouse settings stay. Whether the keys were changed.
        internal static bool ToPcLayout(ControlSet c)
        {
            if (!SameKeys(c.Keys, new ControlSet().Keys) && !SameKeys(c.Keys, OldPcLayout)) return false;
            Array.Copy(PcLayout, c.Keys, 48);
            c.Layers = true;
            return true;
        }

        static bool SameKeys(int[] a, int[] b)
        {
            for (int i = 0; i < 48; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// Once (launcher.ini "controls_pc"): the PC layout for whoever never changed the keys, and for a controls
        /// file not made yet.
        void MigrateControls()
        {
            if (store.Get("controls_pc", "0") == "1") return;
            bool made = System.IO.File.Exists(ControlSet.FilePath);
            ControlSet c = ControlSet.Load();
            if (ToPcLayout(c))
            {
                c.Save();
                controlSet = c;
                filling = true;
                try { FillControls(); }
                finally { filling = false; }
                if (made) Say("Keys set to the PC layout (as GTA on PC). Controls -> \"Default\" brings back the old one.", Gl.Good);
            }
            store.Set("controls_pc", "1");
            store.Save();
        }

        void BuildControls()
        {
            controlSet = ControlSet.Load();
            Panel page = NewPage("controls");
            Title(page, "Controls");
            Words note = new Words("Takes effect at once – also in a running game · a controller works at the same time", Gl.Small, Gl.Mute);
            note.Flags = Gl.RightMid;
            note.Bounds = Gl.R(420, 14, 512, 24);
            page.Controls.Add(note);

            Plate m = NewCard(page, "Mouse and controller", Gl.GGame, Gl.R(28, 52, 904, 158));
            // GL0KK 1.4.2: the engine's direct camera (GL0KK_MOUSE_CAMERA, Engine.cs), in the card's head as the vehicle
            // keys' switch is in the keys' card. GL0KK 1.4.6: its label as wide as its words, so that the PlayStation
            // pad's switch fits before it (labels measured: the words' width follows the zoom).
            const string directWords = "Direct camera (1:1)", padWords = "DualSense effects";
            int dlw = Gl.Measure(directWords, Gl.SmallBold).Width + Gl.P(4);
            Words dl = new Words(directWords, Gl.SmallBold, Gl.Text);
            dl.Flags = Gl.RightMid;
            dl.Bounds = new Rectangle(Gl.P(904 - 20 - 54 - 8) - dlw, Gl.P(17), dlw, Gl.P(20));
            m.Controls.Add(dl);
            // GL0KK 1.4.6: a PlayStation pad's effects (Engine.cs, GL0KK_DS_TRIGGERS): the engine forwards the game's
            // adaptive triggers, light bar, R2 notch and PS5 rumble whenever such a pad is connected; off: none of them.
            padEffectsSwitch = new Switch();
            padEffectsSwitch.Bounds = new Rectangle(dl.Left - Gl.P(28 + 54), Gl.P(10), Gl.P(54), Gl.P(34));
            padEffectsSwitch.Toggled += delegate(bool on) { if (filling) return; store.Set("ds_triggers", on ? "auto" : "off"); Saved(); };
            m.Controls.Add(padEffectsSwitch);
            int plw = Gl.Measure(padWords, Gl.SmallBold).Width + Gl.P(4);
            Words pl = new Words(padWords, Gl.SmallBold, Gl.Text);
            pl.Flags = Gl.RightMid;
            pl.Bounds = new Rectangle(padEffectsSwitch.Left - Gl.P(8) - plw, Gl.P(17), plw, Gl.P(20));
            m.Controls.Add(pl);
            string padTip = "With the GL0KK engine and a PlayStation controller. On: the game's own effects for it – the DualSense's " +
                "adaptive triggers (resistance in L2 and R2, the notch in R2 in vehicles), the light bar's colours and the PS5 rumble – " +
                "whenever one is connected, also after the game started. Off: none of them, the triggers move freely. From the next start of the game.";
            tips.SetToolTip(pl, padTip);
            tips.SetToolTip(padEffectsSwitch, padTip);
            directSwitch = new Switch();
            directSwitch.Bounds = Gl.R(904 - 20 - 54, 10, 54, 34);
            directSwitch.Toggled += delegate(bool on) { if (filling) return; store.Set("mouse_camera", on ? "direct" : "stick"); Saved(); };
            m.Controls.Add(directSwitch);
            string directTip = "With the GL0KK engine. On: the mouse turns the camera directly, 1:1 as in a PC game, without the " +
                "smoothing and the run-up of a controller's stick, so it reacts at once. Speed: [ and ] in the game. Menus, the map and the " +
                "weapon wheel take the mouse as before. Off: the mouse moves the right stick. From the next start of the game.";
            tips.SetToolTip(dl, directTip);
            tips.SetToolTip(directSwitch, directTip);
            Words ml = new Words("Camera with the mouse", Gl.BodyBold, Gl.Text);
            ml.Bounds = Gl.R(20, 56, 180, 20);
            m.Controls.Add(ml);
            Words ms = new Words("Pointer hidden in the game", Gl.Small, Gl.Sub);
            ms.Bounds = Gl.R(20, 78, 180, 18);
            m.Controls.Add(ms);
            mouseSwitch = new Switch();
            mouseSwitch.Bounds = Gl.R(20, 104, 54, 34);
            mouseSwitch.Toggled += delegate(bool on) { if (filling) return; controlSet.Mouse = on; SaveControls(); };
            m.Controls.Add(mouseSwitch);

            Words sl = new Words("Sensitivity", Gl.BodyBold, Gl.Text);
            sl.Bounds = Gl.R(224, 56, 280, 20);
            m.Controls.Add(sl);
            Words ss = new Words("how fast the camera follows the mouse", Gl.Small, Gl.Sub);
            ss.Bounds = Gl.R(224, 78, 280, 18);
            m.Controls.Add(ss);
            sensSlider = new Slider();
            sensSlider.Min = 0.2; sensSlider.Max = 6; sensSlider.Step = 0.1;
            sensSlider.Format = delegate(double v) { return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "×"; };
            sensSlider.Bounds = Gl.R(216, 102, 300, 38);
            sensSlider.Moved += delegate(double v) { if (filling) return; controlSet.Sensitivity = v; SaveControls(); };
            m.Controls.Add(sensSlider);
            tips.SetToolTip(sensSlider, "1.0×: the stick is fully pressed at 1200 mouse units per second. Higher: even small movements turn faster.");

            Words zl = new Words("Minimum deflection", Gl.BodyBold, Gl.Text);
            zl.Bounds = Gl.R(544, 56, 230, 20);
            m.Controls.Add(zl);
            Words zs = new Words("so that small movements register", Gl.Small, Gl.Sub);
            zs.Bounds = Gl.R(544, 78, 230, 18);
            m.Controls.Add(zs);
            zoneSlider = new Slider();
            zoneSlider.Min = 0; zoneSlider.Max = 0.6; zoneSlider.Step = 0.01;
            zoneSlider.Format = delegate(double v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); };
            zoneSlider.Bounds = Gl.R(536, 102, 230, 38);
            zoneSlider.Moved += delegate(double v) { if (filling) return; controlSet.Deadzone = v; SaveControls(); };
            m.Controls.Add(zoneSlider);
            tips.SetToolTip(zoneSlider, "The stick is pressed at least this far as soon as the mouse moves. The game ignores small stick deflections (its dead zone): if the camera is sluggish or jerky with slow movements, raise this; if it jumps, lower it.");

            Words il = new Words("Invert Y", Gl.BodyBold, Gl.Text);
            il.Bounds = Gl.R(800, 56, 90, 20);
            m.Controls.Add(il);
            invertSwitch = new Switch();
            invertSwitch.Bounds = Gl.R(800, 104, 54, 34);
            invertSwitch.Toggled += delegate(bool on) { if (filling) return; controlSet.InvertY = on; SaveControls(); };
            m.Controls.Add(invertSwitch);

            Plate k = NewCard(page, "Keys", Gl.GKey, Gl.R(28, 226, 904, 438));
            GlButton pc = new GlButton("PC layout", Gl.GStar, Look.Primary);
            pc.Bounds = Gl.R(904 - 20 - 150 - 10 - 120, 10, 150, 34);
            pc.Click += delegate { ApplyLayout(PcLayout, true, "PC layout set, as GTA on PC (WASD, Space jump, F enter, Q cover, in a car W/S). In the game: control scheme “Standard”."); };
            tips.SetToolTip(pc, "As GTA on PC. On foot: WASD · mouse · Space jump · Ctrl crouch · R melee · F or E enter · Q cover · Tab weapons · Shift run · C look behind · right mouse aim · left mouse shoot · arrow up or wheel click phone · M map · Esc pause. In a car: W/S gas and brake · Space handbrake · left mouse shoot · E horn/nitrous · Q radio · H lights · F exit. In an aircraft: W/S throttle · A/D yaw · numpad 8/5/4/6 or I/K/J/L pitch and roll · G landing gear. In the game, keep the control scheme on “Standard”.");
            k.Controls.Add(pc);
            GlButton std = new GlButton("Default", Gl.GRefresh, Look.Secondary);
            std.Bounds = Gl.R(904 - 20 - 120, 10, 120, 34);
            std.Click += delegate
            {
                ControlSet d = new ControlSet();
                int[] keys = new int[48];
                Array.Copy(d.Keys, keys, 48);
                ApplyLayout(keys, false, "The default layout set.");
            };
            k.Controls.Add(std);
            GlButton vehicles = new GlButton("Vehicle keys", Gl.GGame, Look.Ghost);
            vehicles.Bounds = Gl.R(110, 10, 170, 34);
            vehicles.Click += delegate { ShowVehicleKeys(); };
            tips.SetToolTip(vehicles, "Every key in a car and in an aircraft at a glance, and the switch “PC keys in vehicles”.");
            k.Controls.Add(vehicles);
            Words ll = new Words("PC keys in vehicles", Gl.SmallBold, Gl.Text);
            ll.Flags = Gl.RightMid;
            ll.Bounds = Gl.R(904 - 20 - 150 - 10 - 120 - 16 - 54 - 8 - 170, 17, 170, 20);
            k.Controls.Add(ll);
            layersSwitch = new Switch();
            layersSwitch.Bounds = Gl.R(904 - 20 - 150 - 10 - 120 - 16 - 54, 10, 54, 34);
            layersSwitch.Toggled += delegate(bool on) { if (filling) return; controlSet.Layers = on; SaveControls(); };
            k.Controls.Add(layersSwitch);
            string layersTip = "On: in a car the left mouse button shoots, the right one does nothing, E is horn/nitrous, Q the radio, H the lights; in an aircraft W/S are the throttle, A/D yaw, numpad 8/5/4/6 or I/K/J/L pitch and roll, G the landing gear, left mouse shoots. Off: the keys do the same everywhere. W and S are gas and brake in a driver's seat either way. The PC layout turns it on.";
            tips.SetToolTip(ll, layersTip);
            tips.SetToolTip(layersSwitch, layersTip);
            for (int i = 0; i < 24; i++)
            {
                int col = i / 12, row = i % 12;
                int x = 20 + col * 444, y = 54 + row * 30;
                Words l = new Words(KeyNames.Functions[i], Gl.Body, Gl.Text);
                l.Bounds = Gl.R(x, y, 164, 26);
                k.Controls.Add(l);
                for (int s = 0; s < 2; s++)
                {
                    KeyCell c = new KeyCell();
                    c.Slot = 2 * i + s;
                    c.Bounds = Gl.R(x + 168 + s * 128, y, 120, 26);
                    c.MouseDown += KeyCellDown;
                    k.Controls.Add(c);
                    keyCells[2 * i + s] = c;
                }
            }
            keysNote = new Words("Click a field, then press a key or mouse button. Del clears it, so does a right-click.", Gl.Small, Gl.Mute);
            keysNote.Bounds = Gl.R(20, 410, 864, 20);
            k.Controls.Add(keysNote);
        }

        void FillControls()
        {
            if (controlSet == null) return;
            mouseSwitch.On = controlSet.Mouse;
            directSwitch.On = store.Get("mouse_camera", "direct") != "stick";
            padEffectsSwitch.On = store.Get("ds_triggers", "auto") != "off";
            invertSwitch.On = controlSet.InvertY;
            layersSwitch.On = controlSet.Layers;
            sensSlider.Set(controlSet.Sensitivity, false);
            zoneSlider.Set(controlSet.Deadzone, false);
            for (int n = 0; n < 48; n++)
            {
                keyCells[n].Key = controlSet.Keys[n];
                keyCells[n].Listening = keyCells[n] == listening;
                keyCells[n].Invalidate();
            }
        }

        void SaveControls()
        {
            if (!Program.Snapshot) controlSet.Save();
        }

        void ApplyLayout(int[] keys, bool layers, string said)
        {
            Array.Copy(keys, controlSet.Keys, 48);
            controlSet.Layers = layers;
            SaveControls();
            StopListening();
            filling = true;
            try { FillControls(); }
            finally { filling = false; }
            keysNote.Show(said, Gl.Good);
        }

        void KeyCellDown(object sender, MouseEventArgs e)
        {
            KeyCell c = (KeyCell)sender;
            if (listening == c)
            {
                int vk = e.Button == MouseButtons.Left ? 0x01 : e.Button == MouseButtons.Right ? 0x02 : e.Button == MouseButtons.Middle ? 0x04
                    : e.Button == MouseButtons.XButton1 ? 0x05 : e.Button == MouseButtons.XButton2 ? 0x06 : 0;
                if (vk != 0) Bind(vk);
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                StopListening();
                listening = c;
                Bind(0);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            StopListening();
            listening = c;
            c.Listening = true;
            c.Invalidate();
            keysNote.Show(KeyNames.Functions[c.Slot / 2] + ": press a key or mouse button (Del: empty).", Gl.A2);
            Focus();
        }

        void StopListening()
        {
            if (listening == null) return;
            listening.Listening = false;
            listening.Invalidate();
            listening = null;
        }

        void Bind(int vk)
        {
            KeyCell c = listening;
            if (c == null) return;
            controlSet.Keys[c.Slot] = vk;
            SaveControls();
            c.Key = vk;
            StopListening();
            string also = "";
            for (int m = 0; m < 48; m++)
                if (vk != 0 && m != c.Slot && controlSet.Keys[m] == vk) also += (also.Length > 0 ? ", " : "") + KeyNames.Functions[m / 2];
            keysNote.Show(vk == 0 ? KeyNames.Functions[c.Slot / 2] + ": field cleared." : also.Length > 0 ? KeyNames.Of(vk) + " is also: " + also + " (both get pressed)." : KeyNames.Functions[c.Slot / 2] + ": " + KeyNames.Of(vk) + " ✓", also.Length > 0 ? Gl.Warn : Gl.Good);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (listening != null)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.F1 || k == Keys.F2)
                {
                    keysNote.Show("F1 and F2 belong to GL0KK (pause menu, save a picture).", Gl.Warn);
                    return true;
                }
                Bind(k == Keys.Delete ? 0 : (int)k & 0xFF);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
