// SPDX-License-Identifier: GPL-2.0-only
// Efeitos editados: um efeito do ledz visto por outra lente. As posições são giradas,
// ampliadas ou espelhadas antes da conta, e as cores são trocadas depois dela. Assim
// qualquer efeito pode ser editado sem código próprio.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace Ledz
{
    // Como a paleta entra no efeito:
    // Ramp: a mistura entre as duas cores percorre a paleta. Hue: cada matiz vira um ponto dela.
    // Luma: do escuro ao claro. Across/Down: a paleta fica parada, espalhada no quadro. Pair: só as pontas.
    enum PaletteMode { Ramp, Hue, Luma, Across, Down, Pair }

    sealed class EffectEdit
    {
        public const int MaxColors = 6;

        public string Base;                              // efeito de origem
        public List<Color> Colors = new List<Color>();   // vazia = cores do próprio efeito
        public int Size = 100;                           // 25..300 %
        public int Angle;                                // 0..345 graus
        public int Hue;                                  // 0..345 graus
        public int Saturation = 100;                     // 0..100 %
        public bool Mirror;

        // Calculado uma vez em Compile; depois disso, só lido (o motor usa noutra thread).
        PaletteMode mode;
        double ax, bx, ay, by, hueShift, sat, hueFrom, hueSpan;
        bool moved, recolor;
        float[] ramp, ring;
        const int Steps = 256;

        public bool HasPalette { get { return Colors.Count > 0; } }

        public string ColorText
        {
            get
            {
                var hex = new List<string>();
                foreach (Color c in Colors) hex.Add(string.Format("{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B));
                return string.Join(",", hex);
            }
        }

        public EffectEdit Copy()
        {
            var c = new EffectEdit { Base = Base, Size = Size, Angle = Angle, Hue = Hue, Saturation = Saturation, Mirror = Mirror };
            c.Colors.AddRange(Colors);
            return c;
        }

        static PaletteMode ModeOf(EffectInfo e)
        {
            switch (e.Id)
            {
                case "static": case "breathing": case "heartbeat": case "warp": case "vumeter": return PaletteMode.Across;
                case "audiobars": return PaletteMode.Down;
                case "siren": case "helix": return PaletteMode.Pair;
                case "fire": case "sunset": case "ocean": case "storm": case "candle": case "digitalrain": case "fireflies":
                case "synthwave": case "screen": case "screenvivid": case "waterfall": case "embers": case "petals":
                case "eclipse": case "traffic": return PaletteMode.Luma;
            }
            return e.Color2Label != null ? PaletteMode.Ramp : PaletteMode.Hue;
        }

        public void Compile(EffectInfo from)
        {
            mode = ModeOf(from);
            // Divide pela largura do quadro girado: os cantos continuam dentro de 0 a 1.
            double a = Angle * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), k = 100.0 / Size / (Math.Abs(c) + Math.Abs(s));
            ax = c * k; bx = s * k; ay = -s * k; by = c * k;
            moved = Size != 100 || Angle != 0 || Mirror;
            hueShift = HasPalette ? 0 : Hue / 360.0;
            sat = Saturation / 100.0;
            recolor = hueShift != 0 || sat != 1;
            // Efeitos que só usam uma parte do arco-íris: essa parte percorre a paleta toda.
            hueFrom = 0; hueSpan = 0;
            if (from.Id == "neonslide") { hueFrom = 0.5; hueSpan = 0.42; }
            else if (from.Id == "cottoncandy") { hueFrom = 0.55; hueSpan = 0.38; }
            else if (from.Id == "galaxy") { hueFrom = 0.62; hueSpan = 0.24; }
            if (!HasPalette) return;
            ramp = Blend(false);
            ring = Blend(true);
        }

        // Tabela com a paleta já misturada; no anel, a última cor volta à primeira.
        float[] Blend(bool closed)
        {
            var t = new float[3 * Steps];
            int n = Colors.Count, parts = closed ? n : Math.Max(1, n - 1);
            for (int i = 0; i < Steps; i++)
            {
                double p = (double)i / (closed ? Steps : Steps - 1) * parts;
                int j = Math.Min(parts - 1, (int)p);
                double u = p - j;
                Color a = Colors[Math.Min(n - 1, j)], b = Colors[closed ? (j + 1) % n : Math.Min(n - 1, j + 1)];
                t[3 * i] = (float)(a.R + (b.R - a.R) * u); t[3 * i + 1] = (float)(a.G + (b.G - a.G) * u); t[3 * i + 2] = (float)(a.B + (b.B - a.B) * u);
            }
            return t;
        }

        // Cores que o efeito recebe. Em branco e preto, o resultado dele vira a posição na paleta.
        public void Inputs(ref Frame f)
        {
            if (!HasPalette) return;
            if (mode == PaletteMode.Pair)
            {
                Color a = Colors[0], b = Colors[Colors.Count - 1];
                f.R1 = a.R; f.G1 = a.G; f.B1 = a.B; f.R2 = b.R; f.G2 = b.G; f.B2 = b.B;
                return;
            }
            f.R1 = f.G1 = f.B1 = 255;
            f.R2 = f.G2 = f.B2 = 0;
        }

        public void Move(ref double x, ref double y)
        {
            if (!moved) return;
            if (Mirror) x = 1 - Math.Abs(2 * x - 1);
            double dx = x - 0.5, dy = y - 0.5;
            x = Fold(0.5 + dx * ax + dy * bx);
            y = Fold(0.5 + dx * ay + dy * by);
        }

        // Fora do quadro, o desenho se repete espelhado, sem emenda.
        static double Fold(double v)
        {
            if (v >= 0 && v <= 1) return v;
            v = Math.Abs(v) % 2;
            return v > 1 ? 2 - v : v;
        }

        static double At(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        void Pick(float[] table, double p, double k, out double r, out double g, out double b)
        {
            int i = 3 * Math.Min(Steps - 1, (int)(At(p) * Steps));
            r = table[i] * k; g = table[i + 1] * k; b = table[i + 2] * k;
        }

        public void Paint(double x, double y, ref double r, ref double g, ref double b)
        {
            if (HasPalette && mode != PaletteMode.Pair)
            {
                double max = Math.Max(r, Math.Max(g, b));
                if (mode == PaletteMode.Ramp) Pick(ramp, r / 255, 1, out r, out g, out b);
                else if (mode == PaletteMode.Across) Pick(ramp, x, max / 255, out r, out g, out b);
                else if (mode == PaletteMode.Down) Pick(ramp, 1 - y, max / 255, out r, out g, out b);
                else if (mode == PaletteMode.Luma) Pick(ramp, (0.3 * r + 0.59 * g + 0.11 * b) / 200, Math.Sqrt(max / 255), out r, out g, out b);
                else if (max > 0)
                {
                    double h, s;
                    Split(r, g, b, max, out h, out s);
                    if (hueSpan > 0) Pick(ramp, (h - hueFrom) / hueSpan, 1, out r, out g, out b);
                    else Pick(ring, h, 1, out r, out g, out b);
                    double v = max / 255, white = 255 * (1 - s);
                    r = v * (r * s + white); g = v * (g * s + white); b = v * (b * s + white);
                }
            }
            if (!recolor) return;
            double top = Math.Max(r, Math.Max(g, b));
            if (top <= 0) return;
            double hue, sa;
            Split(r, g, b, top, out hue, out sa);
            sa *= sat;
            Effects.Hsv(hue + hueShift, out r, out g, out b);
            double val = top / 255, w = 255 * (1 - sa);
            r = val * (r * sa + w); g = val * (g * sa + w); b = val * (b * sa + w);
        }

        // Matiz e saturação, de 0 a 1.
        static void Split(double r, double g, double b, double max, out double h, out double s)
        {
            double d = max - Math.Min(r, Math.Min(g, b));
            s = d / max;
            if (d <= 0) { h = 0; return; }
            h = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
            h /= 6;
            if (h < 0) h += 1;
        }
    }

    // Os efeitos da pessoa: um arquivo por efeito, na pasta "efeitos" ao lado dos ajustes.
    static class MyEffects
    {
        static string dir;
        static readonly List<EffectInfo> list = new List<EffectInfo>();   // só na thread da janela

        public static List<EffectInfo> All { get { return list; } }

        // Muda quando a lista muda: o telefone compara para saber se a sua está velha.
        public static int Version = Environment.TickCount & 0xFFFFFF;

        static string PathOf(string id) { return Path.Combine(dir, id + ".ini"); }

        public static void Load(string folder)
        {
            foreach (EffectInfo e in list) Effects.Unregister(e.Id);
            list.Clear();
            Version++;
            dir = folder;
            if (!Directory.Exists(dir)) return;
            string[] files = Directory.GetFiles(dir, "meu-*.ini");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                try
                {
                    EffectInfo e = Read(Path.GetFileNameWithoutExtension(file).ToLowerInvariant(), File.ReadAllLines(file, Encoding.UTF8));
                    if (e == null) continue;
                    Effects.Register(e);
                    list.Add(e);
                }
                catch (IOException) { }                    // arquivo ilegível: os outros continuam valendo
                catch (UnauthorizedAccessException) { }
            }
        }

        static int Num(string v, int lo, int hi, int fallback)
        {
            int n;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? Math.Max(lo, Math.Min(hi, n)) : fallback;
        }

        // Também lê os que vêm do telefone, no mesmo formato.
        public static EffectInfo Read(string id, string[] lines)
        {
            var d = new EffectEdit();
            string name = null;
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k == "nome") name = v;
                else if (k == "base") d.Base = v;
                else if (k == "tamanho") d.Size = Num(v, 25, 300, 100);
                else if (k == "direcao") d.Angle = Num(v, 0, 345, 0);
                else if (k == "tom") d.Hue = Num(v, 0, 345, 0);
                else if (k == "saturacao") d.Saturation = Num(v, 0, 100, 100);
                else if (k == "espelhar") d.Mirror = v == "1";
                else if (k == "cores")
                    foreach (string hex in v.Split(','))
                    {
                        int n;
                        if (hex.Trim().Length == 6 && d.Colors.Count < EffectEdit.MaxColors && int.TryParse(hex.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n))
                            d.Colors.Add(Color.FromArgb(n >> 16 & 255, n >> 8 & 255, n & 255));
                    }
            }
            return Make(id, name, d);
        }

        public static string CleanName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "") if (!char.IsControl(c)) sb.Append(c);
            string s = sb.ToString().Trim();
            return s.Length > 40 ? s.Substring(0, 40).Trim() : s;
        }

        // Monta o efeito; null se a origem não existe (por exemplo, arquivo de uma versão mais nova).
        public static EffectInfo Make(string id, string name, EffectEdit edit)
        {
            EffectInfo from = Effects.Find(edit.Base);
            if (from == null || from.Edit != null || from.Id == "off") return null;
            name = CleanName(name);
            edit.Compile(from);
            return new EffectInfo
            {
                Id = id, Name = name.Length > 0 ? name : from.Name, Category = Effects.Mine,
                Fn = from.Fn, Prepare = from.Prepare, Flip = from.Flip, Animated = from.Animated, UsesSpeed = from.UsesSpeed,
                UsesColor = from.UsesColor && !edit.HasPalette, Color2Label = edit.HasPalette ? null : from.Color2Key, Edit = edit
            };
        }

        public static string NewId()
        {
            for (int n = 1; ; n++)
                if (Effects.Find("meu-" + n) == null && !File.Exists(PathOf("meu-" + n))) return "meu-" + n;
        }

        // Grava e passa a listar. Erros de disco sobem para a janela mostrar.
        public static void Save(EffectInfo e)
        {
            EffectEdit d = e.Edit;
            Directory.CreateDirectory(dir);
            string tmp = PathOf(e.Id) + ".tmp";
            File.WriteAllLines(tmp, new[]
            {
                "nome=" + e.Name, "base=" + d.Base, "cores=" + d.ColorText, "tamanho=" + d.Size, "direcao=" + d.Angle,
                "tom=" + d.Hue, "saturacao=" + d.Saturation, "espelhar=" + (d.Mirror ? 1 : 0)
            }, Encoding.UTF8);
            if (File.Exists(PathOf(e.Id))) File.Replace(tmp, PathOf(e.Id), null);
            else File.Move(tmp, PathOf(e.Id));
            Effects.Register(e);
            int at = list.FindIndex(delegate (EffectInfo x) { return x.Id == e.Id; });
            if (at >= 0) list[at] = e; else list.Add(e);
            Version++;
        }

        public static void Delete(string id)
        {
            File.Delete(PathOf(id));
            list.RemoveAll(delegate (EffectInfo x) { return x.Id == id; });
            Effects.Unregister(id);
            Version++;
        }
    }
}
