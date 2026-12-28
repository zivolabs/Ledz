// SPDX-License-Identifier: GPL-2.0-only
// Tema escuro e controles desenhados à mão (GDI+), sem bibliotecas extras.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Ledz
{
    static class Theme
    {
        // Cinzas neutros: a única cor da janela é a das próprias luzes.
        public static readonly Color Bg = Color.FromArgb(20, 20, 21);
        public static readonly Color Sidebar = Color.FromArgb(15, 15, 16);
        public static readonly Color Card = Color.FromArgb(25, 25, 27);
        public static readonly Color CardHover = Color.FromArgb(35, 35, 37);
        public static readonly Color Border = Color.FromArgb(45, 45, 48);
        public static readonly Color Text = Color.FromArgb(237, 237, 237);
        public static readonly Color Muted = Color.FromArgb(161, 161, 166);
        public static readonly Color Accent = Color.FromArgb(237, 237, 237);
        public static readonly Color OnAccent = Color.FromArgb(20, 20, 21);
        public static readonly Color Good = Color.FromArgb(76, 195, 138);
        public static readonly Color Bad = Color.FromArgb(235, 105, 95);
        public static readonly Color LedOff = Color.FromArgb(36, 36, 38);   // LED apagado
        public static readonly Color Board = Color.FromArgb(10, 10, 11);    // placa onde os LEDs estão

        // Chave numérica: a de texto criava uma string nova a cada pintura.
        static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();

        public static Font Font(float size, FontStyle style)
        {
            int key = (int)Math.Round(size * 100) << 4 | (int)style;
            Font f;
            if (!fonts.TryGetValue(key, out f)) { f = new Font("Segoe UI", size, style); fonts[key] = f; }
            return f;
        }

        // Títulos e números: Bahnschrift, a letra de painel de instrumentos que vem no Windows 10 e 11.
        // Onde ela faltar, o GDI+ devolve outra família, e usamos a Segoe UI.
        static readonly Dictionary<int, Font> display = new Dictionary<int, Font>();

        public static Font Display(float size)
        {
            int key = (int)Math.Round(size * 100);
            Font f;
            if (!display.TryGetValue(key, out f))
            {
                f = new Font("Bahnschrift", size);
                if (f.Name != "Bahnschrift") { f.Dispose(); f = Font(size); }
                display[key] = f;
            }
            return f;
        }

        // Pincéis e canetas reaproveitados entre pinturas (só na thread da janela). Os cartões
        // animados pintavam com objetos novos a cada quadro. Com cores demais, o cache recomeça.
        static readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        static readonly Dictionary<long, Pen> pens = new Dictionary<long, Pen>();

        public static SolidBrush Brush(Color c)
        {
            SolidBrush b;
            int key = c.ToArgb();
            if (!brushes.TryGetValue(key, out b))
            {
                if (brushes.Count >= 128) { foreach (SolidBrush old in brushes.Values) old.Dispose(); brushes.Clear(); }
                b = new SolidBrush(c);
                brushes[key] = b;
            }
            return b;
        }

        public static Pen Pen(Color c, float width)
        {
            Pen p;
            long key = (long)(uint)c.ToArgb() << 32 | (uint)Math.Round(width * 100);
            if (!pens.TryGetValue(key, out p))
            {
                if (pens.Count >= 64) { foreach (Pen old in pens.Values) old.Dispose(); pens.Clear(); }
                p = new Pen(c, width);
                pens[key] = p;
            }
            return p;
        }

        public static Font Font(float size) { return Font(size, FontStyle.Regular); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
        {
            using (var path = Round(r, radius)) g.FillPath(Brush(c), path);
        }

        public static void DrawRound(Graphics g, Color c, float width, RectangleF r, float radius)
        {
            using (var path = Round(r, radius)) g.DrawPath(Pen(c, width), path);
        }

        public static void Draw(Graphics g, string s, Font f, Color c, RectangleF r, bool wrap)
        {
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix |
                (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, s, f, Rectangle.Round(r), c, flags);
        }

        // Logo: um Z aceso numa matriz de 5 x 5 LEDs.
        public static void DrawLogo(Graphics g, RectangleF r)
        {
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = r.Width;
            FillRound(g, Color.FromArgb(30, 30, 32), r, s * 0.22f);
            float pad = s * 0.17f, pitch = (s - 2 * pad) / 5, led = pitch * (s >= 32 ? 0.8f : 1f);
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                {
                    bool lit = y == 0 || y == 4 || x == 4 - y;
                    if (!lit && s < 32) continue; // apagados só atrapalham no tamanho pequeno
                    FillRound(g, lit ? Accent : Color.FromArgb(52, 52, 55),
                        new RectangleF(r.X + pad + x * pitch + (pitch - led) / 2, r.Y + pad + y * pitch + (pitch - led) / 2, led, led), s >= 32 ? led * 0.24f : 0);
                }
            g.SmoothingMode = oldMode;
        }

        // Ícone com vários tamanhos, guardado dentro do programa.
        public static Icon MakeIcon()
        {
            try
            {
                using (var stream = typeof(Theme).Assembly.GetManifestResourceStream("ledz.ico"))
                    if (stream != null) return new Icon(stream);
            }
            catch { }
            using (var bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp)) DrawLogo(g, new RectangleF(0, 0, 32, 32));
                IntPtr h = bmp.GetHicon();
                Icon icon = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return icon;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool DestroyIcon(IntPtr handle);
    }

    class PaintedControl : Control
    {
        protected bool Hover;

        public PaintedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }

        // Controles clicáveis: entram na ordem do Tab, Enter e Espaço clicam, e o leitor
        // de tela sabe o que eles são.
        protected void Focusable(AccessibleRole role)
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = role;
        }

        // Anel de foco só quando a pessoa está usando o teclado.
        protected bool KeyboardFocus { get { return Focused && ShowFocusCues; } }

        protected void DrawFocus(Graphics g, RectangleF r, float radius)
        {
            if (!KeyboardFocus) return;
            r.Inflate(-1, -1);
            Theme.DrawRound(g, Theme.Text, 2, r, radius);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (TabStop && CanFocus) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (TabStop && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                OnClick(EventArgs.Empty);
                e.Handled = e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected Graphics Prepare(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            return g;
        }
    }

    // Painel com fundo arredondado (cartão).
    sealed class CardPanel : Panel
    {
        // Linhas de um mesmo grupo encostam: só a primeira e a última têm cantos redondos.
        public bool First = true, Last = true;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float top = First ? 0 : -20, bottom = Last ? Height - 1 : Height + 20;
            Theme.FillRound(g, Theme.Card, new RectangleF(0, top, Width - 1, bottom - top), 12);
            if (!Last) g.FillRectangle(Theme.Brush(Theme.Border), 20, Height - 1, Width - 40, 1);
        }
    }

    // Botão arredondado. Main: o principal da tela, claro; os outros ficam no tom do cartão.
    sealed class UiButton : Button
    {
        bool main, hover, down;
        public bool Main { get { return main; } set { main = value; Invalidate(); } }

        public UiButton(string text, bool main)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.main = main;
            Text = AccessibleName = text;
            FlatStyle = FlatStyle.Flat;
            Font = Theme.Font(9.5f);
            Size = new Size(144, 36);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, text;
            if (!Enabled) { fill = Theme.CardHover; text = Color.FromArgb(110, 110, 115); }
            else if (main) { fill = down ? Color.FromArgb(200, 200, 202) : hover ? Color.White : Theme.Accent; text = Theme.OnAccent; }
            else { fill = down ? Theme.Card : hover ? Color.FromArgb(47, 47, 50) : Theme.CardHover; text = Theme.Text; }
            Theme.FillRound(g, fill, r, 8);
            if (!main || !Enabled) Theme.DrawRound(g, Theme.Border, 1, r, 8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height - 1), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
            {
                r.Inflate(-3, -3);
                Theme.DrawRound(g, main ? Theme.OnAccent : Theme.Text, 1.5f, r, 5);
            }
        }
    }

    // Número com setas, no lugar da caixa branca do Windows.
    sealed class NumberField : PaintedControl
    {
        readonly TextBox box = new TextBox();
        readonly Timer repeat = new Timer();
        readonly int max;
        int value, step;
        public event EventHandler ValueChanged;

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(0, Math.Min(max, value));
                bool changed = v != this.value;
                this.value = v;
                if (box.Text != v.ToString()) box.Text = v.ToString();
                if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public NumberField(int max, int value, string name)
        {
            this.max = max;
            this.value = value;
            Size = new Size(72, 32);
            BackColor = Theme.Card;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Bg;
            box.ForeColor = Theme.Text;
            box.Font = Theme.Display(10);
            box.MaxLength = 4;
            box.Text = value.ToString();
            box.AccessibleName = name;
            box.SetBounds(12, 8, 34, 18);
            box.KeyPress += delegate (object o, KeyPressEventArgs e) { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            box.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Up) { Commit(); Value++; }
                else if (e.KeyCode == Keys.Down) { Commit(); Value--; }
                else if (e.KeyCode == Keys.Enter) Commit();
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            box.GotFocus += delegate { Invalidate(); };
            box.LostFocus += delegate { Commit(); Invalidate(); };
            repeat.Tick += delegate { repeat.Interval = 60; Value += step; };
            Controls.Add(box);
        }

        void Commit()
        {
            if (Disposing || IsDisposed) return;
            int v;
            Value = int.TryParse(box.Text, out v) ? v : value;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Commit();
            if (e.X < Width - 26) { box.Focus(); return; }
            step = e.Y < Height / 2 ? 1 : -1;
            Value += step;
            repeat.Interval = 400;
            repeat.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e) { repeat.Stop(); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { repeat.Stop(); base.OnMouseCaptureChanged(e); }
        protected override void Dispose(bool disposing) { if (disposing) repeat.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, Theme.Bg, r, 8);
            Theme.DrawRound(g, box.Focused ? Theme.Accent : Hover ? Theme.Muted : Theme.Border, 1, r, 8);
            float x = Width - 21, y = Height / 2f;
            Pen p = Theme.Pen(Theme.Muted, 1.5f);
            g.DrawLines(p, new[] { new PointF(x, y - 4), new PointF(x + 4, y - 8), new PointF(x + 8, y - 4) });
            g.DrawLines(p, new[] { new PointF(x, y + 4), new PointF(x + 4, y + 8), new PointF(x + 8, y + 4) });
        }
    }

    // Teclas de atalho da página Layout.
    sealed class KeyHints : PaintedControl
    {
        readonly string[] parts; // tecla, o que faz, tecla, o que faz...

        public KeyHints(params string[] parts) { this.parts = parts; Dock = DockStyle.Bottom; Height = 40; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            int x = 0;
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                int kw = TextRenderer.MeasureText(parts[i], Theme.Font(8.5f)).Width + 8, tw = TextRenderer.MeasureText(parts[i + 1], Theme.Font(9)).Width;
                if (x + kw + tw > Width) break; // janela estreita: mostra as que cabem
                var cap = new RectangleF(x + 0.5f, 12.5f, kw, 22);
                Theme.FillRound(g, Theme.CardHover, cap, 5);
                Theme.DrawRound(g, Theme.Border, 1, cap, 5);
                TextRenderer.DrawText(g, parts[i], Theme.Font(8.5f), Rectangle.Round(cap), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, parts[i + 1], Theme.Font(9), new Rectangle(x + kw + 4, 12, tw + 4, 23), Theme.Muted, TextFormatFlags.VerticalCenter);
                x += kw + tw + 24;
            }
        }
    }

    sealed class TitleBlock : PaintedControl
    {
        public string Title, Subtitle;

        public TitleBlock(string title, string subtitle)
        {
            Title = title; Subtitle = subtitle;
            Dock = DockStyle.Top;
            Height = 72;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Theme.Draw(g, Title, Theme.Display(20), Theme.Text, new RectangleF(-4, 0, Width, 36), false);
            Theme.Draw(g, Subtitle, Theme.Font(10), Theme.Muted, new RectangleF(-2, 36, Width, 24), false);
        }
    }

    sealed class NavButton : PaintedControl
    {
        bool selected;
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        // LED da página aberta: mostra a cor que as luzes têm agora.
        Color led = Theme.LedOff;
        public Color Led
        {
            get { return led; }
            set { if (led == value) return; led = value; if (selected) Invalidate(new Rectangle(8, 8, 20, 20)); }
        }

        public NavButton(string text)
        {
            Text = text;
            Height = 36;
            Cursor = Cursors.Hand;
            BackColor = Theme.Sidebar;
            Focusable(AccessibleRole.PageTab);
            AccessibleName = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            if (selected || Hover) Theme.FillRound(g, selected ? Theme.CardHover : Theme.Card, r, 8);
            Theme.FillRound(g, selected ? led : Theme.LedOff, new RectangleF(13, 13, 10, 10), 2.5f);
            Theme.Draw(g, Text, Theme.Font(10), selected || Hover ? Theme.Text : Theme.Muted, new RectangleF(34, 8, Width - 36, Height - 8), false);
            DrawFocus(g, r, 8);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    }

    sealed class Slider : PaintedControl
    {
        int value, minimum = 0, maximum = 100;
        bool dragging;
        public event EventHandler ValueChanged;

        public int Minimum { get { return minimum; } set { minimum = value; Invalidate(); } }
        public int Maximum { get { return maximum; } set { maximum = value; Invalidate(); } }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(minimum, Math.Min(maximum, value));
                if (v == this.value) return;
                this.value = v;
                AccessibleDescription = v.ToString();
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public Slider() { Height = 24; Cursor = Cursors.Hand; Focusable(AccessibleRole.Slider); }

        protected override bool IsInputKey(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(k);
        }

        // Setas mudam um passo; Page Up/Down, um décimo; Home e End, os extremos.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int big = Math.Max(1, (maximum - minimum) / 10);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value -= 1; break;
                case Keys.Right: case Keys.Up: Value += 1; break;
                case Keys.PageDown: Value -= big; break;
                case Keys.PageUp: Value += big; break;
                case Keys.Home: Value = minimum; break;
                case Keys.End: Value = maximum; break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled = true;
        }

        void SetFromX(int x)
        {
            float k = (x - 9f) / Math.Max(1, Width - 18);
            Value = minimum + (int)Math.Round(k * (maximum - minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); dragging = true; SetFromX(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int step = Math.Max(1, (maximum - minimum) / 20);
            Value += e.Delta > 0 ? step : -step;
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            float k = maximum > minimum ? (float)(value - minimum) / (maximum - minimum) : 0;
            float cy = Height / 2f;
            var track = new RectangleF(9, cy - 2, Width - 18, 4);
            Theme.FillRound(g, Theme.Border, track, 2);
            Theme.FillRound(g, Theme.Accent, new RectangleF(9, cy - 2, track.Width * k, 4), 2);
            float kx = 9 + track.Width * k, d = Hover || dragging ? 8 : 7;
            g.FillEllipse(Theme.Brush(BackColor), kx - d - 3, cy - d - 3, 2 * d + 6, 2 * d + 6);
            g.FillEllipse(Theme.Brush(Theme.Accent), kx - d, cy - d, 2 * d, 2 * d);
            if (KeyboardFocus)
                using (var p = new Pen(Theme.Text, 2)) g.DrawEllipse(p, kx - 11, cy - 11, 22, 22);
        }
    }

    sealed class Toggle : PaintedControl
    {
        bool on;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                AccessibleDescription = on ? L.T("Ligado") : L.T("Desligado");
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        // O controle tem 52 x 36 para ser fácil de acertar; a chave desenhada tem 40 x 22.
        public Toggle()
        {
            Size = new Size(52, 36);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.CheckButton);
            AccessibleDescription = L.T("Desligado");
        }

        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var track = new RectangleF(Width - 41, (Height - 22) / 2f, 40, 22);
            Theme.FillRound(g, on ? Theme.Accent : Theme.Border, track, 11);
            float d = 16, x = on ? track.Right - d - 3 : track.X + 3;
            g.FillEllipse(Theme.Brush(on ? Theme.OnAccent : Theme.Muted), x, track.Y + 3, d, d);
            var ring = track;
            ring.Inflate(3, 3);
            ring.Width -= 2;
            DrawFocus(g, ring, 13);
        }
    }

    sealed class ColorSwatch : PaintedControl
    {
        Color color;
        public event EventHandler ColorChanged;

        public Color Color { get { return color; } set { color = value; Invalidate(); } }

        public ColorSwatch() { Size = new Size(58, 30); Cursor = Cursors.Hand; Focusable(AccessibleRole.PushButton); }

        protected override void OnClick(EventArgs e)
        {
            using (var dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.Color = color;
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    Color = dlg.Color;
                    if (ColorChanged != null) ColorChanged(this, EventArgs.Empty);
                }
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Theme.FillRound(g, color, r, 7);
            Theme.DrawRound(g, Hover ? Theme.Text : Theme.Border, 1.5f, r, 7);
            DrawFocus(g, new RectangleF(0, 0, Width, Height), 8);
        }
    }

    // Painel de LEDs com o efeito atual.
    sealed class PreviewBar : PaintedControl
    {
        readonly Func<Light> light;
        readonly LedPanel panel = new LedPanel(14, 10, 3);

        public PreviewBar(Func<Light> source) { light = source; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Light l = light();
            panel.Draw(g, new Rectangle(0, 0, Width - 1, Height - 1), 12, l.Effect, l, l.Brightness / 100.0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) panel.Dispose();
            base.Dispose(disposing);
        }
    }

    // Cartão de efeito com miniatura animada e estrela de favorito.
    sealed class EffectCard : PaintedControl
    {
        public readonly EffectInfo Info;
        readonly Func<Light> light;
        readonly LedPanel panel = new LedPanel(8, 6, 1.5f);
        bool selected, favorite, starDown;

        public event Action FavoriteToggled;

        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }
        public bool Favorite { get { return favorite; } set { favorite = value; Invalidate(); } }

        public EffectCard(EffectInfo info, Func<Light> source)
        {
            Info = info;
            light = source;
            Margin = new Padding(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.PushButton);
            AccessibleName = info.Name;
            AccessibleDescription = L.F("{0} Tecla F: favorito.", info.Description);
            SetWidth(196);
        }

        // F marca ou desmarca o favorito pelo teclado.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F)
            {
                if (FavoriteToggled != null) FavoriteToggled();
                e.Handled = true;
                return;
            }
            starDown = false;
            base.OnKeyDown(e);
        }

        const int PreviewHeight = 72; // 8 fileiras de LEDs e a borda

        public void SetWidth(int w) { Size = new Size(Math.Max(120, w), PreviewHeight + 52); }

        RectangleF Star { get { return new RectangleF(Width - 36, 14, 20, 20); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            RectangleF hit = Star;
            hit.Inflate(5, 5);
            starDown = hit.Contains(e.Location);
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Invalidate(Rectangle.Round(Star)); }

        protected override void OnClick(EventArgs e)
        {
            if (starDown)
            {
                if (FavoriteToggled != null) FavoriteToggled();
                return;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Theme.FillRound(g, selected || Hover ? Theme.CardHover : Theme.Card, r, 12);
            if (selected) Theme.DrawRound(g, Theme.Accent, 2, r, 12);
            panel.Draw(g, new Rectangle(8, 8, Width - 17, PreviewHeight), 5, Info.Id, light(), 1);
            if (favorite || Hover || KeyboardFocus) DrawStar(g, Star, favorite);
            Theme.Draw(g, Info.Name, Theme.Font(10), selected || Hover ? Theme.Text : Theme.Muted, new RectangleF(9, PreviewHeight + 19, Width - 18, 22), false);
            if (!selected) DrawFocus(g, r, 12);
            else if (KeyboardFocus) { var ring = r; ring.Inflate(-4, -4); Theme.DrawRound(g, Theme.Text, 1.5f, ring, 9); }
        }

        static void DrawStar(Graphics g, RectangleF r, bool filled)
        {
            var pts = new PointF[10];
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2 + 1;
            for (int k = 0; k < 10; k++)
            {
                double a = -Math.PI / 2 + k * Math.PI / 5, rad = (k % 2 == 0 ? r.Width : r.Width * 0.42) / 2;
                pts[k] = new PointF(cx + (float)(Math.Cos(a) * rad), cy + (float)(Math.Sin(a) * rad));
            }
            using (var back = new SolidBrush(Color.FromArgb(190, 10, 10, 11))) g.FillEllipse(back, r.X - 2, r.Y - 1, r.Width + 4, r.Height + 4);
            if (filled) using (var b = new SolidBrush(Theme.Text)) g.FillPolygon(b, pts);
            else using (var p = new Pen(Color.FromArgb(220, 255, 255, 255), 1.6f)) g.DrawPolygon(p, pts);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) panel.Dispose();
            base.Dispose(disposing);
        }
    }

    // Botão de filtro.
    sealed class Chip : PaintedControl
    {
        bool selected;
        public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

        public Chip(string text)
        {
            Text = text;
            Size = new Size(TextRenderer.MeasureText(text, Theme.Font(9.5f)).Width + 18, 32);
            Margin = new Padding(0, 2, 4, 0);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.RadioButton);
            AccessibleName = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (selected || Hover) Theme.FillRound(g, selected ? Theme.CardHover : Theme.Card, r, 8);
            if (selected) Theme.DrawRound(g, Theme.Border, 1, r, 8);
            TextRenderer.DrawText(g, Text, Theme.Font(9.5f), new Rectangle(0, 0, Width, Height - 1), selected || Hover ? Theme.Text : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            DrawFocus(g, r, 8);
        }
    }

    // Lista suspensa escura, no lugar da ComboBox clara do Windows.
    sealed class DropButton : PaintedControl
    {
        public readonly List<string> Items = new List<string>();
        int index = -1;
        public string Hint = "";           // aparece enquanto nada foi escolhido
        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return index; }
            set
            {
                if (value == index) return;
                index = value;
                AccessibleDescription = SelectedItem;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public string SelectedItem { get { return index >= 0 && index < Items.Count ? Items[index] : null; } }

        public DropButton() { Height = 36; Cursor = Cursors.Hand; Focusable(AccessibleRole.ComboBox); }

        protected override bool IsInputKey(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && index < Items.Count - 1) { SelectedIndex = index + 1; e.Handled = true; return; }
            if (e.KeyCode == Keys.Up && index > 0) { SelectedIndex = index - 1; e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var menu = new ContextMenuStrip();
            menu.Renderer = new DarkRenderer();
            menu.ShowImageMargin = false;
            menu.Font = Theme.Font(10);
            if (Items.Count > 14) menu.MaximumSize = new Size(Width + 20, 420); // lista longa: rola
            ToolStripMenuItem current = null;
            for (int i = 0; i < Items.Count; i++)
            {
                int k = i;
                var item = new ToolStripMenuItem(Items[i]);
                item.AutoSize = false;
                item.Size = new Size(Width - 4, 30);
                if (i == index) { item.Checked = true; current = item; }
                item.Click += delegate { SelectedIndex = k; };
                menu.Items.Add(item);
            }
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(this, new Point(0, Height + 2));
            if (current != null) current.Select();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Hover ? Theme.CardHover : Theme.Bg, r, 8);
            Theme.DrawRound(g, Theme.Border, 1, r, 8);
            Theme.Draw(g, SelectedItem ?? Hint, Theme.Font(10), SelectedItem == null ? Theme.Muted : Theme.Text, new RectangleF(9, 9, Width - 36, Height - 10), false);
            float x = Width - 22, y = Height / 2f - 2;
            using (var p = new Pen(Theme.Muted, 1.5f)) g.DrawLines(p, new[] { new PointF(x, y), new PointF(x + 5, y + 5), new PointF(x + 10, y) });
            DrawFocus(g, r, 8);
        }
    }

    // Caixa de texto no tema escuro: a TextBox sem borda dentro de um contorno arredondado.
    sealed class TextField : PaintedControl
    {
        public readonly TextBox Box = new TextBox();

        public TextField(string text, int width, string hint)
        {
            Size = new Size(width, 36);
            BackColor = Theme.Card;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Bg;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Font(10);
            Box.Text = text;
            Box.AccessibleName = hint;
            Box.SetBounds(12, 9, width - 24, 20);
            Resize += delegate { Box.Width = Width - 24; };
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Box.HandleCreated += delegate { SendMessage(Box.Handle, 0x1501, 1, hint); }; // texto de dica
            Cursor = Cursors.IBeam;
            Controls.Add(Box);
        }

        protected override void OnClick(EventArgs e) { Box.Focus(); base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Bg, r, 8);
            Theme.DrawRound(g, Box.Focused ? Theme.Accent : Hover ? Theme.Muted : Theme.Border, 1, r, 8);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, int wParam, string lParam);
    }

    // Menus no tema escuro.
    sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Theme.Text;
            base.OnRenderItemText(e);
        }

        class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.CardHover; } }
            public override Color MenuItemSelected { get { return Theme.CardHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.CardHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.CardHover; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.CardHover; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.CardHover; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Card; } }
        }
    }

    // Linha da página de dispositivos: nome, liga/desliga e prévia de cada zona.
    sealed class DeviceRow : PaintedControl
    {
        public readonly RgbDevice Device;
        public event Action<Zone, int> ZoneResized;
        public event Action<Zone> ZoneTested, ZoneCounted;
        readonly List<UiButton> testButtons = new List<UiButton>(), countButtons = new List<UiButton>();
        readonly Settings settings;
        readonly byte[] buf;
        readonly WaitingDevice waiting;     // placa que o ledz não está controlando
        readonly Label explain;
        public readonly Toggle Switch;
        const int Top0 = 80, Line = 40;     // onde começam as zonas e a altura de cada uma

        public DeviceRow(RgbDevice d, Settings s)
        {
            Device = d;
            settings = s;
            buf = new byte[4 * Math.Max(1, d.LedCount)];
            Margin = new Padding(0, 0, 0, 16);
            Switch = new Toggle();
            Switch.BackColor = Theme.Card;
            waiting = d as WaitingDevice;
            Switch.Checked = d.Experimental ? s.Allowed.Contains(d.Name) : s.IsEnabled(d.Name);
            if (waiting == null || waiting.Supported) Controls.Add(Switch);
            if (waiting != null)
            {
                explain = new Label();
                explain.UseMnemonic = false;
                explain.Font = Theme.Font(9);
                explain.ForeColor = Theme.Muted;
                explain.BackColor = Theme.Card;
                explain.Text = waiting.Problem != null
                    ? L.F("Não deu certo: {0}. Desligue e ligue para tentar de novo, ou conte em Configurações, Reportar um problema.", waiting.Problem)
                    : waiting.Supported
                        ? L.T("O ledz conhece esta placa, mas ainda não foi testado nela. Enquanto estiver desligada, nada é enviado a ela.")
                        : L.T("O ledz reconhece esta placa, mas ainda não a controla. Nada é enviado a ela.");
                Controls.Add(explain);
                Height = 104;
                return;
            }
            int h = Top0;
            foreach (Zone z in d.Zones)
            {
                if (z.MaxLeds > 0)
                {
                    // Quantidade de LEDs da fita, como o "Resize" do OpenRGB.
                    Zone zone = z;
                    var size = new NumberField(z.MaxLeds, z.LedCount, L.F("LEDs de {0}", L.T(z.Name)));
                    size.Location = new Point(104, h + 4);
                    size.ValueChanged += delegate { if (ZoneResized != null) ZoneResized(zone, size.Value); };
                    Controls.Add(size);
                    UiButton count = RowButton(L.T("Contar"), h);
                    count.AccessibleName = L.F("Contar os LEDs de {0}", L.T(z.Name));
                    count.Click += delegate { if (ZoneCounted != null) ZoneCounted(zone); };
                    countButtons.Add(count);
                }
                if (z.LedCount > 0)
                {
                    Zone tested = z;
                    UiButton b = RowButton(L.T("Testar"), h);
                    b.Click += delegate { if (ZoneTested != null) ZoneTested(tested); };
                    testButtons.Add(b);
                }
                h += ZoneHeight(z);
            }
            Height = h + 16;
        }

        UiButton RowButton(string text, int h)
        {
            var b = new UiButton(text, false);
            b.Font = Theme.Font(9);
            b.SetBounds(0, h + 4, 68, 32);
            Controls.Add(b);
            return b;
        }

        static int ZoneHeight(Zone z)
        {
            if (z.Matrix != null && z.MatrixW > 0) return Math.Max(Line, Math.Min(z.MatrixH * 16, 160) + 12);
            return Line;
        }

        protected override void OnResize(EventArgs e)
        {
            Switch.Location = new Point(Width - Switch.Width - 20, 20);
            if (explain != null)
            {
                // O cartão tem a altura do texto: uma ou duas linhas.
                int w = Math.Max(80, Width - 130);
                int h = TextRenderer.MeasureText(explain.Text, explain.Font, new Size(w - 6, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
                explain.SetBounds(17, 44, w, h);
                Height = 44 + h + 20;
            }
            foreach (UiButton b in testButtons) b.Left = Width - b.Width - 20;
            foreach (UiButton b in countButtons) b.Left = Width - 2 * b.Width - 28;
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Theme.FillRound(g, Theme.Card, new RectangleF(0, 0, Width - 1, Height - 1), 12);
            bool enabled = settings.IsEnabled(Device.Name);
            Theme.Draw(g, Device.Name, Theme.Display(12.5f), enabled ? Theme.Text : Theme.Muted,
                new RectangleF(17, 16, Width - 120, 24), false);
            if (waiting != null) return;
            string about = Device.Zones.Count == 1 ? L.F("{0} LEDs em {1} zona", Device.LedCount, 1) : L.F("{0} LEDs em {1} zonas", Device.LedCount, Device.Zones.Count);
            if (Device.Experimental) about = L.F("Em teste. {0}", about);
            Theme.Draw(g, enabled ? about : L.F("{0}, desligado no ledz", about),
                Theme.Font(9), Theme.Muted, new RectangleF(18, 41, Width - 120, 20), false);

            if (Device.LedCount > 0) Effects.Render(settings.LightFor(Device.Name), Effects.Now, Device.LedX, Device.LedY, buf, 0, Device.Index);

            float y = Top0, left = 200, right = Width - (countButtons.Count > 0 ? 188 : 112);
            int start = 0;
            foreach (Zone z in Device.Zones)
            {
                Theme.Draw(g, L.T(z.Name), Theme.Font(9), Theme.Muted, new RectangleF(18, y + 11, left - 30, 20), false);
                if (z.LedCount == 0)
                {
                    Theme.Draw(g, L.T("Sem LEDs. Se há algo ligado aqui, use Contar"), Theme.Font(9),
                        Theme.Muted, new RectangleF(left - 3, y + 11, right - left, 20), false);
                }
                else if (z.Matrix != null && z.MatrixW > 0)
                {
                    float cell = Math.Min(16, Math.Min((right - left) / z.MatrixW, 160f / z.MatrixH));
                    for (int row = 0; row < z.MatrixH; row++)
                        for (int col = 0; col < z.MatrixW; col++)
                        {
                            uint led = z.Matrix[row * z.MatrixW + col];
                            if (led >= z.LedCount) continue;
                            DrawLed(g, start + (int)led, enabled, new RectangleF(left + col * cell, y + row * cell, cell - 2, cell - 2));
                        }
                }
                else
                {
                    float w = Math.Min(16, (right - left) / z.LedCount);
                    float gap = w > 8 ? 3 : w > 3 ? 1 : 0, tall = w > 8 ? w - gap : 12;
                    for (int i = 0; i < z.LedCount; i++)
                        DrawLed(g, start + i, enabled, new RectangleF(left + i * w, y + (Line - tall) / 2, Math.Max(1, w - gap), tall));
                }
                y += ZoneHeight(z);
                start += z.LedCount;
            }
        }

        void DrawLed(Graphics g, int index, bool enabled, RectangleF r)
        {
            Color c = Theme.LedOff;
            if (enabled && index < Device.LedCount)
            {
                c = Color.FromArgb(buf[4 * index], buf[4 * index + 1], buf[4 * index + 2]);
                if (c.R + c.G + c.B < 18) c = Theme.LedOff;
            }
            if (r.Width >= 5) Theme.FillRound(g, c, r, r.Width * 0.24f);
            else using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
        }
    }
}
