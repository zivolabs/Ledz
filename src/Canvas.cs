// SPDX-License-Identifier: GPL-2.0-only
// O quadro: o efeito é desenhado nele inteiro e cada LED pega a cor do ponto
// em que está.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Ledz
{
    // Posição de uma zona no quadro, de 0 a 1.
    sealed class Place
    {
        public float X, Y, W, H;
        public bool Vertical;

        public Place(float x, float y, float w, float h, bool vertical) { X = x; Y = y; W = w; H = h; Vertical = vertical; }

        public Place Copy() { return new Place(X, Y, W, H, Vertical); }

        // Leva um ponto da zona (u, v) para o quadro.
        public PointF Map(float u, float v)
        {
            return Vertical ? new PointF(X + v * W, Y + u * H) : new PointF(X + u * W, Y + v * H);
        }

        public void Rotate()
        {
            // O quadro é 16:9: troca largura e altura mantendo o tamanho na tela.
            float cx = X + W / 2, cy = Y + H / 2, w = H * 9 / 16, h = W * 16 / 9;
            W = w; H = h; X = cx - w / 2; Y = cy - h / 2;
            Vertical = !Vertical;
            Clamp();
        }

        public void Clamp()
        {
            W = Math.Max(0.03f, Math.Min(1, W));
            H = Math.Max(0.04f, Math.Min(1, H));
            X = Math.Max(0, Math.Min(1 - W, X));
            Y = Math.Max(0, Math.Min(1 - H, Y));
        }
    }

    // Desenha um efeito numa imagem pequena e a amplia: bem mais leve que
    // desenhar a tela ponto a ponto.
    sealed class FieldImage : IDisposable
    {
        readonly Bitmap bmp;
        readonly byte[] px;
        readonly int w, h;

        readonly float[] xs, ys;
        readonly byte[] rgb;

        public FieldImage(int w, int h)
        {
            this.w = w; this.h = h;
            bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            px = new byte[4 * w * h];
            rgb = new byte[4 * w * h];
            xs = new float[w * h];
            ys = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    xs[y * w + x] = (x + 0.5f) / w;
                    ys[y * w + x] = (y + 0.5f) / h;
                }
        }

        // floor: brilho mínimo de cada ponto, para um LED apagado continuar visível.
        public void Draw(Graphics g, RectangleF area, string effect, Light light, double bright) { Draw(g, area, effect, light, bright, 0); }

        public void Draw(Graphics g, RectangleF area, string effect, Light light, double bright, byte floor)
        {
            EffectInfo e = Effects.Find(effect) ?? Effects.Find("off");
            Effects.RenderAs(e, light, Effects.Now, xs, ys, rgb, 0, 7, bright);
            for (int o = 0; o < px.Length; o += 4) { px[o] = Math.Max(floor, rgb[o + 2]); px[o + 1] = Math.Max(floor, rgb[o + 1]); px[o + 2] = Math.Max(floor, rgb[o]); }
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(px, 0, d.Scan0, px.Length);
            bmp.UnlockBits(d);
            // HighQualityBilinear amplia bem mais rápido que Bilinear no GDI+ (medido: 1,7 ms contra 14 ms
            // para a página Layout), com o mesmo resultado suave.
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            // Recorta meio pixel de cada borda: amplia sem escurecer as beiradas e sem
            // precisar de ImageAttributes, que deixa o desenho bem mais lento.
            g.DrawImage(bmp, Rectangle.Round(area), 0.5f, 0.5f, w - 1f, h - 1f, GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
        }

        public void Dispose() { bmp.Dispose(); }
    }

    // Painel de LEDs: o efeito ampliado por baixo de uma máscara com um furo por LED.
    // São duas imagens por quadro, tanto faz o número de LEDs. Painéis do mesmo tamanho dividem a máscara.
    sealed class LedPanel : IDisposable
    {
        readonly int pitch, led;
        readonly float radius;
        FieldImage field;
        int cols, rows;
        static readonly Dictionary<string, Bitmap> masks = new Dictionary<string, Bitmap>();

        public LedPanel(int pitch, int led, float radius) { this.pitch = pitch; this.led = led; this.radius = radius; }

        public void Draw(Graphics g, Rectangle area, float corner, string effect, Light light, double bright)
        {
            Theme.FillRound(g, Theme.Board, area, corner);
            int c = (area.Width - 4) / pitch, r = (area.Height - 4) / pitch;
            if (c < 1 || r < 1) return;
            if (field == null || c != cols || r != rows)
            {
                if (field != null) field.Dispose();
                field = new FieldImage(Math.Max(2, c), Math.Max(2, r));
                cols = c; rows = r;
            }
            var inner = new Rectangle(area.X + (area.Width - c * pitch) / 2, area.Y + (area.Height - r * pitch) / 2, c * pitch, r * pitch);
            field.Draw(g, inner, effect, light, bright, 34);
            g.DrawImageUnscaled(Mask(), inner.Location);
        }

        Bitmap Mask()
        {
            string key = cols + "x" + rows + "x" + pitch;
            Bitmap m;
            if (masks.TryGetValue(key, out m)) return m;
            if (masks.Count >= 12) ClearMasks(); // redimensionar a janela passa por muitos tamanhos
            int w = cols * pitch, h = rows * pitch;
            var tile = new int[pitch * pitch];
            float half = led / 2f, mid = pitch / 2f;
            for (int y = 0; y < pitch; y++)
                for (int x = 0; x < pitch; x++)
                {
                    // Distância até a borda do LED de cantos redondos; dela sai a transparência do ponto.
                    float dx = Math.Max(0, Math.Abs(x + 0.5f - mid) - half + radius), dy = Math.Max(0, Math.Abs(y + 0.5f - mid) - half + radius);
                    float outside = Math.Max(0, Math.Min(1, (float)Math.Sqrt(dx * dx + dy * dy) - radius + 0.5f));
                    int a = (int)(outside * 232); // sobra um pouco de luz na placa entre os LEDs
                    tile[y * pitch + x] = a << 24 | (Theme.Board.R * a / 255) << 16 | (Theme.Board.G * a / 255) << 8 | Theme.Board.B * a / 255;
                }
            var line = new int[w];
            m = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData d = m.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++) line[x] = tile[y % pitch * pitch + x % pitch];
                Marshal.Copy(line, 0, IntPtr.Add(d.Scan0, y * d.Stride), w);
            }
            m.UnlockBits(d);
            masks[key] = m;
            return m;
        }

        public static void ClearMasks()
        {
            foreach (Bitmap m in masks.Values) m.Dispose();
            masks.Clear();
        }

        public void Dispose() { if (field != null) { field.Dispose(); field = null; } }
    }

    // Página Layout: arrasta, redimensiona e gira as zonas sobre o efeito.
    sealed class LayoutCanvas : PaintedControl
    {
        class Item { public RgbDevice Device; public Zone Zone; public int Start; }

        // Posições e cores de todos os LEDs de um aparelho, calculadas uma vez por quadro.
        class Leds { public float[] X, Y; public byte[] Rgb; }

        readonly Dictionary<RgbDevice, Leds> leds = new Dictionary<RgbDevice, Leds>();
        readonly SolidBrush ledBrush = new SolidBrush(Color.Black);

        readonly Settings settings;
        readonly FieldImage field = new FieldImage(64, 36);
        readonly List<Item> items = new List<Item>();
        Item selected;
        bool resizing, dragging;
        PointF grab;

        public event Action PlacesChanged;

        public LayoutCanvas(Settings s)
        {
            settings = s;
            Dock = DockStyle.Fill;
            Focusable(AccessibleRole.Graphic);
            AccessibleName = L.T("Layout das luzes. Enter escolhe a zona, setas movem, Ctrl+setas mudam o tamanho, R gira.");
        }

        public void SetDevices(List<RgbDevice> list)
        {
            items.Clear();
            leds.Clear();
            selected = null;
            dragging = resizing = false;
            foreach (RgbDevice d in list)
            {
                leds[d] = new Leds { X = new float[d.LedCount], Y = new float[d.LedCount], Rgb = new byte[4 * d.LedCount] };
                int start = 0;
                foreach (Zone z in d.Zones)
                {
                    if (z.LedCount > 0) items.Add(new Item { Device = d, Zone = z, Start = start });
                    start += z.LedCount;
                }
            }
            Invalidate();
        }

        // Maior retângulo 16:9 que cabe no controle.
        RectangleF Area()
        {
            float w = Math.Max(16, Math.Min(Width - 2, (Height - 2) * 16f / 9)), h = w * 9 / 16;
            return new RectangleF((Width - w) / 2, 0, w, h);
        }

        Place PlaceOf(Item i) { return settings.PlaceFor(i.Device, i.Zone); }

        RectangleF Box(Item i)
        {
            RectangleF a = Area();
            Place p = PlaceOf(i);
            return new RectangleF(a.X + p.X * a.Width, a.Y + p.Y * a.Height, p.W * a.Width, p.H * a.Height);
        }

        static RectangleF Grip(RectangleF r) { return new RectangleF(r.Right - 9, r.Bottom - 9, 14, 14); }

        Item Hit(Point p)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                RectangleF r = Box(items[i]);
                r.Inflate(3, 3);
                if (r.Contains(p)) return items[i];
            }
            return null;
        }

        Place Edit(Item i)
        {
            string key = Settings.ZoneKey(i.Device, i.Zone);
            Place p;
            if (!settings.Places.TryGetValue(key, out p)) settings.Places[key] = p = PlaceOf(i).Copy();
            return p;
        }

        void Changed()
        {
            Invalidate();
            if (PlacesChanged != null) PlacesChanged();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            resizing = selected != null && Grip(Box(selected)).Contains(e.Location);
            if (!resizing)
            {
                selected = Hit(e.Location);
                if (selected != null)
                {
                    // Vai para a frente, para ser fácil pegar de novo.
                    items.Remove(selected);
                    items.Add(selected);
                    RectangleF r = Box(selected);
                    grab = new PointF(e.X - r.X, e.Y - r.Y);
                }
            }
            dragging = selected != null && e.Clicks == 1;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging)
            {
                Cursor = selected != null && Grip(Box(selected)).Contains(e.Location) ? Cursors.SizeNWSE
                    : Hit(e.Location) != null ? Cursors.SizeAll : Cursors.Default;
                return;
            }
            RectangleF a = Area();
            Place p = Edit(selected);
            if (resizing)
            {
                p.W = Math.Min(1 - p.X, (e.X - a.X) / a.Width - p.X);
                p.H = Math.Min(1 - p.Y, (e.Y - a.Y) / a.Height - p.Y);
            }
            else
            {
                p.X = (e.X - grab.X - a.X) / a.Width;
                p.Y = (e.Y - grab.Y - a.Y) / a.Height;
            }
            p.Clamp();
            Changed();
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragging = resizing = false; base.OnMouseUp(e); }

        // Teclado: Enter ou Espaço escolhe a próxima zona, setas movem (Shift: passo maior),
        // Ctrl+setas mudam o tamanho e R gira.
        protected override bool IsInputKey(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (items.Count == 0) { base.OnKeyDown(e); return; }
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                selected = items[(items.IndexOf(selected) + 1) % items.Count];
                AccessibleDescription = L.F("Zona: {0}", selected.Zone.Matrix != null ? selected.Device.Name : L.T(selected.Zone.Name));
                Invalidate();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (selected == null) selected = items[0];
            float step = e.Shift ? 0.05f : 0.01f, dx = 0, dy = 0;
            switch (e.KeyCode)
            {
                case Keys.Left: dx = -step; break;
                case Keys.Right: dx = step; break;
                case Keys.Up: dy = -step; break;
                case Keys.Down: dy = step; break;
                case Keys.R: Edit(selected).Rotate(); Changed(); e.Handled = true; return;
                default: base.OnKeyDown(e); return;
            }
            Place p = Edit(selected);
            if (e.Control) { p.W += dx; p.H += dy; }
            else { p.X += dx; p.Y += dy; }
            p.Clamp();
            Changed();
            e.Handled = true;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            dragging = false;
            if (selected == null) return;
            Edit(selected).Rotate();
            Changed();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            RectangleF a = Area();
            using (var clip = Theme.Round(a, 12)) g.SetClip(clip);
            field.Draw(g, a, settings.Main.Effect, settings.Main, 0.22 * settings.Main.Brightness / 100, 14);
            g.ResetClip();
            Theme.DrawRound(g, Theme.Border, 1, a, 12);

            double now = Effects.Now;
            foreach (var kv in leds)
            {
                RgbDevice d = kv.Key;
                Leds l = kv.Value;
                int start = 0;
                foreach (Zone z in d.Zones)
                {
                    Place zp = settings.PlaceFor(d, z);
                    for (int i = start; i < start + z.LedCount; i++)
                    {
                        PointF c = zp.Map(d.U[i], d.V[i]);
                        l.X[i] = c.X;
                        l.Y[i] = c.Y;
                    }
                    start += z.LedCount;
                }
                Light light = settings.LightFor(d.Name);
                if (settings.IsEnabled(d.Name)) Effects.Render(light, now, l.X, l.Y, l.Rgb, 0, d.Index);
            }

            foreach (Item it in items)
            {
                RectangleF r = Box(it);
                Place p = PlaceOf(it);
                bool on = settings.IsEnabled(it.Device.Name);
                Theme.FillRound(g, Color.FromArgb(215, 10, 10, 11), r, 6);
                int n = it.Zone.LedCount;
                Leds l = leds[it.Device];
                float size = it.Zone.Matrix != null
                    ? Math.Min(r.Width / it.Zone.MatrixW, r.Height / it.Zone.MatrixH) * 0.75f
                    : Math.Min(14, Math.Max(2, Math.Max(r.Width, r.Height) / Math.Max(1, n) * 0.8f));
                for (int i = it.Start; i < it.Start + n; i++)
                {
                    ledBrush.Color = on ? Color.FromArgb(Math.Max(Theme.LedOff.R, l.Rgb[4 * i]), Math.Max(Theme.LedOff.G, l.Rgb[4 * i + 1]), Math.Max(Theme.LedOff.B, l.Rgb[4 * i + 2])) : Theme.LedOff;
                    g.FillRectangle(ledBrush, a.X + l.X[i] * a.Width - size / 2, a.Y + l.Y[i] * a.Height - size / 2, size, size);
                }
                Theme.DrawRound(g, it == selected ? Theme.Accent : Color.FromArgb(70, 237, 237, 237), it == selected ? 2 : 1, r, 6);
                string label = it.Zone.Matrix != null ? it.Device.Name : L.T(it.Zone.Name);
                Theme.Draw(g, label, Theme.Font(8.5f), Theme.Text,
                    new RectangleF(r.X + 2, r.Y >= a.Y + 17 ? r.Y - 17 : r.Bottom + 2, 220, 16), false);
                if (it == selected)
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Grip(r));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { field.Dispose(); ledBrush.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
