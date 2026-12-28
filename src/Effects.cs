// SPDX-License-Identifier: GPL-2.0-only
// Efeitos: cada um é uma função que dá a cor de um ponto (x, y) do quadro,
// de 0 a 1, no instante t. Contas que valem para o quadro inteiro ficam em
// Prepare, que roda uma vez por quadro em vez de uma vez por LED.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;

namespace Ledz
{
    enum Flip { None, X, Y, Time }

    struct Frame
    {
        public double T, Sp;                    // tempo e fator de velocidade
        public double R1, G1, B1, R2, G2, B2;   // cor principal e segunda cor
        public int Salt;                        // muda o sorteio entre aparelhos
        public double[] P;                      // valores calculados em Prepare
    }

    delegate void Shader(ref Frame f, double x, double y, int i, out double r, out double g, out double b);
    delegate void Prep(ref Frame f);

    sealed class EffectInfo
    {
        public string Id, Category;
        string name, about, second;
        // Os do ledz mudam com a língua; o nome que a pessoa deu fica como está.
        public string Name { get { return Edit == null ? L.T(name) : name; } set { name = value; } }
        public string Description
        {
            get { EffectInfo from = Edit == null ? null : Effects.Find(Edit.Base); return from == null ? L.T(about) : L.F("Feito por você a partir de {0}.", from.Name); }
            set { about = value; }
        }
        public bool UsesColor, UsesSpeed, Animated;
        public string Color2Label { get { return second == null ? null : L.T(second); } set { second = value; } } // null quando não usa segunda cor
        public string Color2Key { get { return second; } }
        public Flip Flip;
        public Shader Fn;
        public Prep Prepare;
        public EffectEdit Edit;     // null nos efeitos do ledz; nos da pessoa, o que ela mudou

        // Efeito do ledz por trás deste.
        public string Root { get { return Edit != null ? Edit.Base : Id; } }

        public bool HasDirection { get { return Flip != Flip.None; } }
    }

    static class Effects
    {
        public const string Basic = "Básicos", Motion = "Movimento", Ambient = "Ambiente", LiveCat = "Ao vivo", Mine = "Meus";
        public static readonly string[] Categories = { Basic, Motion, Ambient, LiveCat };

        static readonly double[] SpeedFactor = { 0.25, 0.5, 1.0, 2.0, 4.0 };
        static readonly Stopwatch clock = Stopwatch.StartNew();
        // Trocado inteiro a cada mudança: o motor lê de outras threads, sem trava.
        static volatile Dictionary<string, EffectInfo> byId = new Dictionary<string, EffectInfo>();
        [ThreadStatic] static double[] scratch;

        public static readonly EffectInfo[] All;

        // Relógio comum ao motor e às prévias, para a tela mostrar o mesmo que as luzes.
        public static double Now { get { return clock.Elapsed.TotalSeconds; } }

        static EffectInfo E(string id, string name, string cat, string desc, Shader fn)
        {
            return new EffectInfo { Id = id, Name = name, Category = cat, Description = desc, Fn = fn, UsesSpeed = true, Animated = true };
        }

        static Effects()
        {
            const string bg = "Cor de fundo", second = "Segunda cor";
            All = new[]
            {
                // ---- básicos
                new EffectInfo { Id = "static", Name = "Cor fixa", Category = Basic, Description = "Uma cor só, parada. Não gasta processador.", UsesColor = true, Fn = Solid },
                new EffectInfo { Id = "breathing", Name = "Respiração", Category = Basic, Description = "A cor acende e apaga devagar.", UsesColor = true, UsesSpeed = true, Animated = true, Fn = Scaled, Prepare = PrepBreath },
                new EffectInfo { Id = "heartbeat", Name = "Batimento", Category = Basic, Description = "Duas batidas curtas, como um coração.", UsesColor = true, UsesSpeed = true, Animated = true, Fn = Scaled, Prepare = PrepHeart },
                new EffectInfo { Id = "spectrum", Name = "Ciclo de cores", Category = Basic, Description = "Todas as luzes passam juntas pelas cores do arco-íris.", UsesSpeed = true, Animated = true, Fn = Prepared, Prepare = PrepSpectrum },
                new EffectInfo { Id = "colorcycle", Name = "Duas cores", Category = Basic, Description = "Todas as luzes vão e voltam entre duas cores.", UsesColor = true, Color2Label = "Segunda cor", UsesSpeed = true, Animated = true, Fn = Prepared, Prepare = PrepColorCycle },
                new EffectInfo { Id = "off", Name = "Desligado", Category = Basic, Description = "Apaga todas as luzes.", Fn = Black },

                // ---- movimento
                E("wave", "Onda arco-íris", Motion, "O arco-íris atravessa todos os aparelhos.", Wave),
                E("diagonal", "Arco-íris diagonal", Motion, "O arco-íris corre na diagonal.", Diagonal),
                E("gradient", "Gradiente", Motion, "Duas cores que se misturam e deslizam.", Gradient),
                E("colorwave", "Onda de cor", Motion, "Uma faixa de cor passa sobre um fundo.", ColorWave),
                E("comet", "Cometa", Motion, "Um ponto brilhante atravessa o quadro e deixa um rastro.", Comet),
                E("scanner", "Vai e vem", Motion, "Uma faixa de luz vai de um lado ao outro.", Scanner),
                E("neonpulse", "Neon pulsante", Motion, "Faixas de duas cores em diagonal que pulsam.", NeonPulse),
                E("siren", "Sirene", Motion, "As duas metades trocam de cor, sem piscar rápido.", Siren),
                E("radial", "Ondas circulares", Motion, "Círculos saem do centro do quadro.", Radial),
                E("spiral", "Espiral", Motion, "Um arco-íris gira em volta do centro.", Spiral),
                E("tunnel", "Túnel", Motion, "Anéis coloridos parecem vir na sua direção.", Tunnel),
                E("warp", "Hiperespaço", Motion, "Estrelas saem do centro em alta velocidade.", Warp),
                E("neonslide", "Neon deslizante", Motion, "Faixas de ciano, roxo e rosa que deslizam devagar.", NeonSlide),
                E("pendulum", "Pêndulo", Motion, "Uma faixa colorida vai de um lado ao outro com rastro.", Pendulum),
                E("pulserainbow", "Arco-íris pulsante", Motion, "A onda arco-íris acende e apaga no ritmo.", PulseRainbow),
                E("ripple", "Ondulação", Motion, "Anéis surgem em lugares diferentes, como gotas na água.", Ripple),
                E("meteor", "Meteoros", Motion, "Riscos de luz caem na diagonal.", Meteor),
                E("bounce", "Bola quicando", Motion, "Uma bola de luz quica pelo quadro.", Bounce),
                E("interference", "Interferência", Motion, "Ondas de duas fontes se cruzam e formam desenhos.", Interference),
                E("checker", "Xadrez", Motion, "Quadrados de duas cores que trocam de lugar devagar.", Checker),
                E("pinwheel", "Cata-vento", Motion, "Pás de duas cores giram em volta do centro.", Pinwheel),
                E("helix", "Hélice", Motion, "Duas fitas de luz se cruzam, como um DNA.", Helix),
                E("radar", "Radar", Motion, "Um feixe gira e acende pontos por onde passa.", Radar),
                E("snake", "Cobrinha", Motion, "Uma cobra de luz percorre o quadro linha por linha.", Snake),
                E("stack", "Blocos", Motion, "Blocos de luz deslizam e se empilham até encher tudo.", Stack),
                E("curtain", "Cortina", Motion, "Uma cortina abre do centro e volta a fechar.", Curtain),
                E("traffic", "Trânsito", Motion, "Faróis brancos vão, lanternas vermelhas voltam.", Traffic),

                // ---- ambiente
                E("plasma", "Plasma", Ambient, "Manchas de cor que se misturam nas duas direções.", Plasma),
                E("lava", "Lâmpada de lava", Ambient, "Bolhas de cor que se juntam e se separam.", Lava),
                E("aurora", "Aurora", Ambient, "Cortinas de luz que ondulam devagar.", Aurora),
                E("galaxy", "Galáxia", Ambient, "Nebulosa em azul e roxo com estrelas.", Galaxy),
                E("sunset", "Pôr do sol", Ambient, "Céu em laranja, rosa e roxo.", Sunset),
                E("ocean", "Oceano", Ambient, "Ondas em tons de azul e verde.", Ocean),
                E("fire", "Fogo", Ambient, "Chamas que sobem da parte de baixo.", Fire),
                E("storm", "Tempestade", Ambient, "Nuvens escuras e um relâmpago de vez em quando.", Storm),
                E("rain", "Chuva", Ambient, "Gotas de luz caem pelo quadro.", Rain),
                E("snow", "Neve", Ambient, "Flocos caindo devagar.", Snow),
                E("digitalrain", "Chuva digital", Ambient, "Colunas verdes de símbolos caindo.", DigitalRain),
                E("bubbles", "Bolhas", Ambient, "Bolhas sobem e balançam.", Bubbles),
                E("fireflies", "Vaga-lumes", Ambient, "Pontos verdes que acendem e passeiam.", Fireflies),
                E("fireworks", "Fogos de artifício", Ambient, "Explosões coloridas em lugares diferentes.", Fireworks),
                E("twinkle", "Estrelas", Ambient, "LEDs piscam em momentos diferentes sobre um fundo.", Twinkle),
                E("confetti", "Confete", Ambient, "Pontos coloridos aparecem e somem.", Confetti),
                E("candle", "Vela", Ambient, "Luz quente que tremula como chama.", Candle),
                E("synthwave", "Synthwave", Ambient, "Céu roxo, sol listrado e grade em movimento.", Synthwave),
                E("cottoncandy", "Algodão-doce", Ambient, "Tons pastel de rosa, lilás e azul.", CottonCandy),
                E("christmas", "Natal", Ambient, "Vermelho e verde com brilhos brancos.", Christmas),
                E("waterfall", "Cachoeira", Ambient, "Água que cai e vira espuma embaixo.", Waterfall),
                E("embers", "Brasas", Ambient, "Faíscas sobem de um braseiro.", Embers),
                E("mosaic", "Vitral", Ambient, "Pedaços de vidro colorido que mudam de forma.", Mosaic),
                E("mercury", "Mercúrio", Ambient, "Duas cores que escorrem uma na outra, como metal líquido.", Mercury),
                E("petals", "Pétalas", Ambient, "Pétalas cor-de-rosa levadas pelo vento.", Petals),
                E("eclipse", "Eclipse", Ambient, "Um sol coberto, com a coroa de luz em volta.", Eclipse),

                // ---- ao vivo
                new EffectInfo { Id = "screen", Name = "Cores da tela", Category = LiveCat, Description = "As luzes acompanham o monitor principal.", Animated = true, Fn = Screen },
                new EffectInfo { Id = "screenvivid", Name = "Tela vibrante", Category = LiveCat, Description = "Como Cores da tela, mas com cores mais fortes.", Animated = true, Fn = ScreenVivid },
                new EffectInfo { Id = "audio", Name = "Som do PC", Category = LiveCat, Description = "As luzes reagem à música: graves à esquerda, agudos à direita.", UsesColor = true, Color2Label = bg, Animated = true, Fn = Audio },
                new EffectInfo { Id = "audiobars", Name = "Barras de som", Category = LiveCat, Description = "Um equalizador: cada faixa do som vira uma barra.", Animated = true, Fn = AudioBars },
                new EffectInfo { Id = "vumeter", Name = "Medidor de volume", Category = LiveCat, Description = "Uma barra verde, amarela e vermelha segue o volume do som.", Animated = true, Fn = VuMeter, Prepare = PrepVuMeter },
                new EffectInfo { Id = "bass", Name = "Pulso do grave", Category = LiveCat, Description = "Um círculo cresce no centro a cada batida.", UsesColor = true, Color2Label = bg, Animated = true, Fn = Bass },
                new EffectInfo { Id = "audiowave", Name = "Onda sonora", Category = LiveCat, Description = "Uma onda no meio do quadro cresce com a música.", UsesColor = true, Color2Label = bg, Animated = true, Fn = AudioWave },
            };

            foreach (EffectInfo e in All) byId[e.Id] = e;
            Set("gradient", true, second, Flip.X);
            Set("colorwave", true, bg, Flip.X);
            Set("comet", true, bg, Flip.X);
            Set("scanner", true, bg, Flip.None);
            Set("neonpulse", true, second, Flip.X);
            Set("siren", true, second, Flip.None);
            Set("radial", true, second, Flip.Time);
            Set("lava", true, bg, Flip.None);
            Set("aurora", true, bg, Flip.None);
            Set("rain", true, bg, Flip.Y);
            Set("snow", true, bg, Flip.None);
            Set("bubbles", true, bg, Flip.None);
            Set("twinkle", true, bg, Flip.None);
            Set("warp", true, null, Flip.Time);
            byId["wave"].Flip = Flip.X;
            byId["diagonal"].Flip = Flip.X;
            byId["spiral"].Flip = Flip.Time;
            byId["tunnel"].Flip = Flip.Time;
            byId["colorwave"].Prepare = PrepColorWave;
            byId["comet"].Prepare = PrepComet;
            byId["scanner"].Prepare = PrepScanner;
            byId["neonpulse"].Prepare = PrepNeon;
            byId["siren"].Prepare = PrepSiren;
            byId["lava"].Prepare = PrepLava;
            byId["storm"].Prepare = PrepStorm;
            byId["fireflies"].Prepare = PrepFireflies;
            byId["fireworks"].Prepare = PrepFireworks;
            Set("ripple", true, "Cor de fundo", Flip.None);
            Set("meteor", true, "Cor de fundo", Flip.None);
            Set("bounce", true, "Cor de fundo", Flip.None);
            byId["neonslide"].Flip = Flip.X;
            byId["pulserainbow"].Flip = Flip.X;
            byId["pulserainbow"].Prepare = PrepPulseRainbow;
            byId["pendulum"].Prepare = PrepPendulum;
            byId["ripple"].Prepare = PrepRipple;
            byId["bounce"].Prepare = PrepBounce;
            byId["interference"].Prepare = PrepInterference;
            Set("checker", true, second, Flip.None);
            Set("pinwheel", true, second, Flip.Time);
            Set("helix", true, second, Flip.X);
            Set("radar", true, bg, Flip.Time);
            Set("snake", true, bg, Flip.X);
            Set("stack", true, bg, Flip.X);
            Set("curtain", true, bg, Flip.None);
            Set("mercury", true, second, Flip.None);
            byId["traffic"].Flip = Flip.X;
            byId["checker"].Prepare = PrepChecker;
            byId["helix"].Prepare = PrepHelix;
            byId["radar"].Prepare = PrepRadar;
            byId["snake"].Prepare = PrepSnake;
            byId["stack"].Prepare = PrepStack;
            byId["curtain"].Prepare = PrepCurtain;
            byId["mosaic"].Prepare = PrepMosaic;
        }

        static void Set(string id, bool color, string color2, Flip flip)
        {
            EffectInfo e = byId[id];
            e.UsesColor = color; e.Color2Label = color2; e.Flip = flip;
        }

        public static void Register(EffectInfo e)
        {
            var next = new Dictionary<string, EffectInfo>(byId);
            next[e.Id] = e;
            byId = next;
        }

        public static void Unregister(string id)
        {
            var next = new Dictionary<string, EffectInfo>(byId);
            next.Remove(id);
            byId = next;
        }

        public static EffectInfo Find(string id)
        {
            EffectInfo e;
            return id != null && byId.TryGetValue(id, out e) ? e : null;
        }

        public static bool IsAnimated(string id)
        {
            EffectInfo e = Find(id);
            return e != null && e.Animated;
        }

        static Frame Begin(EffectInfo e, Light s, double t, int salt)
        {
            var f = new Frame();
            f.T = s.Reverse && e.Flip == Flip.Time ? -t : t;
            f.Sp = SpeedFactor[Math.Max(1, Math.Min(5, s.Speed)) - 1];
            f.R1 = s.Color.R; f.G1 = s.Color.G; f.B1 = s.Color.B;
            f.R2 = s.Color2.R; f.G2 = s.Color2.G; f.B2 = s.Color2.B;
            f.Salt = salt;
            if (e.Edit != null) e.Edit.Inputs(ref f);
            f.P = scratch ?? (scratch = new double[64]);
            if (e.Prepare != null) e.Prepare(ref f);
            return f;
        }

        // Escreve (R, G, B, 0) de cada LED em buf a partir de offset, já com o brilho.
        public static void Render(Light s, double t, float[] xs, float[] ys, byte[] buf, int offset, int salt)
        {
            RenderAs(Find(s.Effect) ?? byId["off"], s, t, xs, ys, buf, offset, salt, s.Brightness / 100.0);
        }

        public static void RenderAs(EffectInfo e, Light s, double t, float[] xs, float[] ys, byte[] buf, int offset, int salt, double bright)
        {
            Frame f = Begin(e, s, t, salt);
            bool fx = s.Reverse && e.Flip == Flip.X, fy = s.Reverse && e.Flip == Flip.Y;
            Shader fn = e.Fn;
            double r, g, b;
            EffectEdit edit = e.Edit;
            if (edit != null)
            {
                for (int i = 0, o = offset; i < xs.Length; i++, o += 4)
                {
                    double x = xs[i], y = ys[i];
                    edit.Move(ref x, ref y);
                    if (fx) x = 1 - x;
                    if (fy) y = 1 - y;
                    fn(ref f, x, y, i, out r, out g, out b);
                    edit.Paint(x, y, ref r, ref g, ref b);
                    buf[o] = Clamp(r * bright); buf[o + 1] = Clamp(g * bright); buf[o + 2] = Clamp(b * bright); buf[o + 3] = 0;
                }
                return;
            }
            for (int i = 0, o = offset; i < xs.Length; i++, o += 4)
            {
                fn(ref f, fx ? 1 - xs[i] : xs[i], fy ? 1 - ys[i] : ys[i], i, out r, out g, out b);
                buf[o] = Clamp(r * bright); buf[o + 1] = Clamp(g * bright); buf[o + 2] = Clamp(b * bright); buf[o + 3] = 0;
            }
        }

        // Cor de um único ponto, sem brilho. Mais lento: use Render para muitos pontos.
        public static void Shade(string id, Light s, double t, float x, float y, int i, int salt, out double r, out double g, out double b)
        {
            EffectInfo e = Find(id) ?? byId["off"];
            Frame f = Begin(e, s, t, salt);
            if (s.Reverse && e.Flip == Flip.X) x = 1 - x;
            if (s.Reverse && e.Flip == Flip.Y) y = 1 - y;
            e.Fn(ref f, x, y, i, out r, out g, out b);
        }

        // ------------------------------------------------------- ajudantes

        static void Lerp(ref Frame f, double k, out double r, out double g, out double b)
        {
            r = f.R2 + (f.R1 - f.R2) * k; g = f.G2 + (f.G1 - f.G2) * k; b = f.B2 + (f.B1 - f.B2) * k;
        }

        static double Hash(int n)
        {
            unchecked
            {
                uint x = (uint)n;
                x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
                return (x & 0xFFFFFF) / 16777216.0;
            }
        }

        // Ruído suave de 0 a 1.
        static double Noise(double x, double y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            double fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            double a = Cell(xi, yi), b = Cell(xi + 1, yi), c = Cell(xi, yi + 1), d = Cell(xi + 1, yi + 1);
            return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
        }

        static double Cell(int x, int y) { return Hash(unchecked(x * 374761393 + y * 668265263)); }

        static byte Clamp(double v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v + 0.5); }

        static double Frac(double v) { return v - Math.Floor(v); }

        static double Sat(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        // Distância ao centro, corrigida para o quadro 16:9.
        static double Dist(double x, double y, double cx, double cy)
        {
            double dx = (x - cx) * 16 / 9, dy = y - cy;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // Matiz de 0 a 1, saturação e valor máximos; resultado de 0 a 255.
        internal static void Hsv(double h, out double r, out double g, out double b)
        {
            double x = Frac(h) * 6;
            int sector = (int)x;
            double f = x - sector;
            double q = 255 * (1 - f), u = 255 * f;
            switch (sector)
            {
                case 0: r = 255; g = u; b = 0; break;
                case 1: r = q; g = 255; b = 0; break;
                case 2: r = 0; g = 255; b = u; break;
                case 3: r = 0; g = q; b = 255; break;
                case 4: r = u; g = 0; b = 255; break;
                default: r = 255; g = 0; b = q; break;
            }
        }

        // --------------------------------------------------------- básicos

        static void Solid(ref Frame f, double x, double y, int i, out double r, out double g, out double b) { r = f.R1; g = f.G1; b = f.B1; }

        static void Black(ref Frame f, double x, double y, int i, out double r, out double g, out double b) { r = g = b = 0; }

        // Cor principal vezes P[0].
        static void Scaled(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = f.P[0];
            r = f.R1 * k; g = f.G1 * k; b = f.B1 * k;
        }

        // Cor única calculada em Prepare.
        static void Prepared(ref Frame f, double x, double y, int i, out double r, out double g, out double b) { r = f.P[0]; g = f.P[1]; b = f.P[2]; }

        static void PrepBreath(ref Frame f) { f.P[0] = 0.06 + 0.94 * (0.5 - 0.5 * Math.Cos(f.T * f.Sp / 4.0 * 2 * Math.PI)); }

        static void PrepHeart(ref Frame f)
        {
            // Limitado a pouco mais de uma batida dupla por segundo.
            double ph = Frac(f.T * Math.Min(f.Sp, 1.5) * 0.9);
            double k = Math.Exp(-Math.Pow((ph - 0.06) / 0.035, 2)) + 0.65 * Math.Exp(-Math.Pow((ph - 0.24) / 0.045, 2));
            f.P[0] = 0.08 + 0.92 * Math.Min(1, k);
        }

        static void PrepSpectrum(ref Frame f) { Hsv(f.T * f.Sp / 10.0, out f.P[0], out f.P[1], out f.P[2]); }

        // -------------------------------------------------------- movimento

        static void Wave(ref Frame f, double x, double y, int i, out double r, out double g, out double b) { Hsv(x * 0.9 - f.T * f.Sp / 4.0, out r, out g, out b); }

        static void Diagonal(ref Frame f, double x, double y, int i, out double r, out double g, out double b) { Hsv((x + y * 0.56) * 0.6 - f.T * f.Sp / 4.0, out r, out g, out b); }

        static void Gradient(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Lerp(ref f, 0.5 + 0.5 * Math.Sin(2 * Math.PI * (x * 0.75 - f.T * f.Sp / 6.0)), out r, out g, out b);
        }

        static void PrepColorWave(ref Frame f) { f.P[0] = Frac(f.T * f.Sp / 3.0) * 1.6 - 0.3; }

        static void ColorWave(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double d = Math.Abs(x - f.P[0]);
            Lerp(ref f, d < 0.25 ? 0.5 + 0.5 * Math.Cos(Math.PI * d / 0.25) : 0, out r, out g, out b);
        }

        static void PrepComet(ref Frame f) { f.P[0] = Frac(f.T * f.Sp / 3.0) * 1.5; }

        static void Comet(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double d = f.P[0] - x, k = d >= 0 && d < 0.5 ? 1 - d * 2 : 0;
            Lerp(ref f, k * k, out r, out g, out b);
        }

        static void PrepScanner(ref Frame f) { f.P[0] = 0.5 - 0.5 * Math.Cos(f.T * f.Sp * 1.8); }

        static void Scanner(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Lerp(ref f, Math.Max(0, 1 - Math.Abs(x - f.P[0]) * 7), out r, out g, out b);
        }

        static void PrepNeon(ref Frame f) { f.P[0] = 0.55 + 0.45 * (0.5 + 0.5 * Math.Sin(f.T * Math.Min(f.Sp, 2) * 2.2)); }

        static void NeonPulse(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = 0.5 + 0.5 * Math.Sin(2 * Math.PI * ((x + y * 0.6) * 1.5 - f.T * f.Sp * 0.3));
            k = k * k * (3 - 2 * k);
            Lerp(ref f, k, out r, out g, out b);
            r *= f.P[0]; g *= f.P[0]; b *= f.P[0];
        }

        // Troca suave, no máximo cerca de uma vez por segundo.
        static void PrepSiren(ref Frame f) { f.P[0] = 0.5 + 0.5 * Math.Sin(2 * Math.PI * f.T * Math.Min(f.Sp, 2) * 0.55); }

        static void Siren(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double side = Sat((x - 0.5) * 8 + 0.5);            // 0 à esquerda, 1 à direita
            double a = f.P[0], k1 = a * (1 - side), k2 = (1 - a) * side;
            r = f.R1 * k1 + f.R2 * k2; g = f.G1 * k1 + f.G2 * k2; b = f.B1 * k1 + f.B2 * k2;
        }

        static void Radial(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Lerp(ref f, 0.5 + 0.5 * Math.Sin(2 * Math.PI * (Dist(x, y, 0.5, 0.5) * 2 - f.T * f.Sp / 3.0)), out r, out g, out b);
        }

        static void Spiral(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double dx = (x - 0.5) * 16 / 9, dy = y - 0.5;
            Hsv(Math.Atan2(dy, dx) / (2 * Math.PI) + Math.Sqrt(dx * dx + dy * dy) - f.T * f.Sp / 5.0, out r, out g, out b);
        }

        static void Tunnel(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double dx = (x - 0.5) * 16 / 9, dy = y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
            double v = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (0.18 / (d + 0.06) + f.T * f.Sp * 0.35));
            Hsv(Math.Atan2(dy, dx) / (2 * Math.PI) + f.T * f.Sp * 0.04, out r, out g, out b);
            double k = v * v * Math.Min(1, d * 5);
            r *= k; g *= k; b *= k;
        }

        static void Warp(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double dx = (x - 0.5) * 16 / 9, dy = y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
            int lane = (int)((Math.Atan2(dy, dx) + Math.PI) / (2 * Math.PI) * 40);
            double h = Hash(lane * 7 + 11);
            double pos = Frac(f.T * f.Sp * 0.22 * (0.5 + h) + h * 10) * 0.95;
            double width = 0.02 + 0.1 * pos;
            double k = d > 0.04 ? Math.Exp(-Math.Pow((d - pos) / width, 2)) * pos * 1.6 : 0;
            k = Math.Min(1, k);
            r = (180 + 0.3 * f.R1) * k; g = (190 + 0.25 * f.G1) * k; b = 255 * k;
        }

        // ---------------------------------------------------------- ambiente

        static void Plasma(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double v = Math.Sin(x * 6 + t) + Math.Sin(y * 5 - t * 0.8) + Math.Sin((x + y) * 5 + t * 0.6);
            Hsv(v / 6 + t / 20, out r, out g, out b);
        }

        static void PrepLava(ref Frame f)
        {
            double t = f.T * f.Sp;
            for (int k = 0; k < 6; k++)
            {
                f.P[2 * k] = 0.5 + 0.4 * Math.Sin(t * 0.11 * (1 + k * 0.37) + k * 1.7);
                f.P[2 * k + 1] = 0.5 + 0.42 * Math.Sin(t * 0.14 * (1 + k * 0.23) + k * 2.9);
            }
        }

        static void Lava(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double sum = 0;
            for (int k = 0; k < 6; k++)
            {
                double dx = (x - f.P[2 * k]) * 16 / 9, dy = y - f.P[2 * k + 1];
                sum += 0.016 / (dx * dx + dy * dy + 0.0015);
            }
            double k1 = Sat((sum - 0.75) / 0.5);
            Lerp(ref f, k1 * k1 * (3 - 2 * k1), out r, out g, out b);
        }

        static void Aurora(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double k = 0.5 + 0.5 * Math.Sin(x * 8 + Math.Sin(y * 4 + t * 0.5) * 1.5 + t * 0.4);
            Lerp(ref f, k * k, out r, out g, out b);
        }

        static void Galaxy(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double n = Noise(x * 3 + t * 0.05, y * 3) * 0.6 + Noise(x * 7 - t * 0.08, y * 7 + 3) * 0.4;
            double v = Sat((n - 0.25) * 1.6);
            Hsv(0.6 + 0.28 * n, out r, out g, out b);
            v = v * v * 0.85;
            r *= v; g *= v; b *= v;
            double h = Hash(i * 13 + f.Salt * 977 + 5);
            if (h > 0.93)
            {
                double s = Math.Max(0, Math.Sin(t * (1 + h * 2) + h * 40));
                double add = 255 * s * s * s;
                r = Math.Min(255, r + add); g = Math.Min(255, g + add); b = Math.Min(255, b + add);
            }
        }

        static void Sunset(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double v = Sat(y + 0.07 * Math.Sin(x * 3 + t * 0.2) + 0.05 * (Noise(x * 4 + t * 0.05, y * 2) - 0.5));
            // Do alto para baixo: roxo, rosa, laranja, amarelo-claro.
            if (v < 0.4) { double k = v / 0.4; r = 45 + 210 * k; g = 20 + 70 * k; b = 95 - 5 * k; }
            else if (v < 0.75) { double k = (v - 0.4) / 0.35; r = 255; g = 90 + 80 * k; b = 90 - 30 * k; }
            else { double k = (v - 0.75) / 0.25; r = 255; g = 170 + 50 * k; b = 60 + 80 * k; }
        }

        static void Ocean(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double v = 0.5 + 0.25 * Math.Sin(x * 7 + t * 0.7 + Math.Sin(y * 5 - t * 0.4)) + 0.25 * Math.Sin(y * 9 - x * 4 + t * 0.5);
            r = 0; g = 30 + 190 * v * v; b = 110 + 145 * v;
        }

        static void Fire(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double n = Noise(x * 9, y * 4 + t * 1.6) * 0.65 + Noise(x * 19, y * 8 + t * 2.6) * 0.35;
            double k = Sat(n * 1.3 + y * 0.9 - 0.75); // mais quente embaixo
            r = 255 * Math.Min(1, k * 2.2); g = 190 * Math.Max(0, k * 1.5 - 0.35); b = 60 * Math.Max(0, k * 2 - 1.4);
        }

        // Relâmpago: no máximo um a cada 1,4 s, com brilho que cai em 0,35 s.
        static void PrepStorm(ref Frame f)
        {
            double rate = 0.35 * Math.Min(f.Sp, 2), u = Math.Abs(f.T) * rate;
            int w = (int)Math.Floor(u);
            double flash = 0;
            if (Hash(w * 977 + 1) > 0.45)
            {
                double age = (u - w - (0.15 + 0.5 * Hash(w * 31 + 7))) / rate;
                if (age >= 0 && age < 0.35) flash = Math.Exp(-age * 9) * (age < 0.07 ? 1 : 0.75);
            }
            f.P[0] = flash;
            f.P[1] = 0.15 + 0.7 * Hash(w * 53 + 3);
        }

        static void Storm(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double n = Noise(x * 4 + t * 0.15, y * 3 - t * 0.05);
            r = 8 + 25 * n; g = 14 + 32 * n; b = 32 + 55 * n;
            double k = f.P[0] * (0.35 + 0.65 * Math.Exp(-Math.Abs(x - f.P[1]) * 3.5));
            r = Math.Min(255, r + 210 * k); g = Math.Min(255, g + 215 * k); b = Math.Min(255, b + 255 * k);
        }

        static void Rain(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double h = Hash((int)(x * 24) + 31);
            double d = Frac(Frac(f.T * f.Sp * (0.25 + 0.35 * h) + h * 7) - y);
            double k = Math.Max(0, 1 - d * 4);
            Lerp(ref f, k * k, out r, out g, out b);
        }

        static void Snow(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = 0, t = f.T * f.Sp;
            for (int layer = 0; layer < 3; layer++)
            {
                int n = 14 + 8 * layer, col = (int)(x * n);
                double h = Hash(col * 31 + layer * 101 + 9);
                double cx = (col + 0.5) / n + 0.012 * Math.Sin(t * 1.3 + h * 9);
                double cy = Frac(t * 0.06 * (1 + layer * 0.5) * (0.6 + h) + h * 5) * 1.2 - 0.1;
                double dx = (x - cx) * 16 / 9, dy = y - cy, rad = 0.014 + 0.008 * (2 - layer), q = (dx * dx + dy * dy) / (rad * rad);
                if (q < 9) k += Math.Exp(-q) * (1 - layer * 0.25); // além de 3 raios a luz é invisível
            }
            Lerp(ref f, Math.Min(1, k), out r, out g, out b);
        }

        static void DigitalRain(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            int col = (int)(x * 28);
            double h = Hash(col * 13 + 3);
            double head = Frac(f.T * f.Sp * 0.18 * (0.5 + h) + h * 3) * 1.4 - 0.2;
            double d = head - y;
            double k = d >= 0 && d < 0.6 ? (1 - d / 0.6) * (1 - d / 0.6) : 0;
            k *= 0.7 + 0.3 * Hash(col * 7 + (int)(y * 30) * 13 + (int)(f.T * f.Sp * 6));
            double tip = d >= 0 && d < 0.04 ? 1 - d / 0.04 : 0;
            r = Math.Min(255, 40 * k + 200 * tip); g = Math.Min(255, 255 * k + 255 * tip); b = Math.Min(255, 90 * k + 200 * tip);
        }

        static void Bubbles(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            int col = (int)(x * 9);
            double h = Hash(col * 17 + 5);
            double cx = (col + 0.5) / 9 + 0.03 * Math.Sin(t + h * 6);
            double cy = 1.1 - Frac(t * 0.12 * (0.6 + h) + h) * 1.3;
            double rad = 0.035 + 0.035 * h, d = Dist(x, y, cx, cy), off = (d - rad) / 0.012;
            double k = (off < 3 && off > -3 ? Math.Exp(-off * off) : 0) + (d < rad ? 0.25 : 0);
            Lerp(ref f, Math.Min(1, k), out r, out g, out b);
        }

        static void PrepFireflies(ref Frame f)
        {
            double t = f.T * f.Sp;
            for (int j = 0; j < 12; j++)
            {
                double h = Hash(j * 37 + 2);
                f.P[3 * j] = 0.5 + 0.46 * Math.Sin(t * 0.07 * (1 + j * 0.3) + j * 2.1);
                f.P[3 * j + 1] = 0.5 + 0.44 * Math.Sin(t * 0.09 * (1 + h) + j * 1.3);
                double s = 0.5 + 0.5 * Math.Sin(t * 0.9 * (0.7 + h) + j);
                f.P[3 * j + 2] = s * s * s;
            }
        }

        static void Fireflies(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = 0;
            for (int j = 0; j < 12; j++)
            {
                double dx = (x - f.P[3 * j]) * 16 / 9, dy = y - f.P[3 * j + 1], q = dx * dx + dy * dy;
                if (q < 0.016 && f.P[3 * j + 2] > 0.01) k += Math.Exp(-q / 0.0018) * f.P[3 * j + 2];
            }
            k = Math.Min(1, k);
            r = 2 + 190 * k; g = 16 + 239 * k; b = 8 + 70 * k;
        }

        static void PrepFireworks(ref Frame f)
        {
            double rate = 0.4 * Math.Min(f.Sp, 2);
            for (int j = 0; j < 3; j++)
            {
                double u = Math.Abs(f.T) * rate + j / 3.0;
                int n = (int)Math.Floor(u);
                f.P[4 * j] = 0.15 + 0.7 * Hash(n * 7 + j * 131);
                f.P[4 * j + 1] = 0.15 + 0.5 * Hash(n * 13 + j * 71 + 3);
                f.P[4 * j + 2] = u - n;              // idade, de 0 a 1
                f.P[4 * j + 3] = Hash(n * 29 + j * 17);
                f.P[12 + j] = n;
            }
        }

        static void Fireworks(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            r = 3; g = 3; b = 10;
            for (int j = 0; j < 3; j++)
            {
                double cx = f.P[4 * j], cy = f.P[4 * j + 1], a = f.P[4 * j + 2];
                double dx = (x - cx) * 16 / 9, dy = y - cy, d = Math.Sqrt(dx * dx + dy * dy);
                double rad = 0.04 + 0.3 * a, off = (d - rad) / 0.03;
                if (off > 2.2 || off < -2.2) continue;   // fora do anel: nada a somar
                double ring = Math.Exp(-off * off) * (1 - a) * Math.Sqrt(1 - a);
                if (ring < 0.01) continue;
                int ray = (int)((Math.Atan2(dy, dx) + Math.PI) * 4);
                ring *= 0.35 + 0.65 * Hash(ray + (int)f.P[12 + j] * 3);
                double cr, cg, cb;
                Hsv(f.P[4 * j + 3], out cr, out cg, out cb);
                r += cr * ring; g += cg * ring; b += cb * ring;
            }
            r = Math.Min(255, r); g = Math.Min(255, g); b = Math.Min(255, b);
        }

        static void Twinkle(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double h = Hash(i * 7919 + f.Salt * 104729 + 1);
            double v = Math.Sin(2 * Math.PI * (f.T * f.Sp * 0.35 * (0.6 + h) + h * 13));
            Lerp(ref f, v > 0 ? Math.Pow(v, 10) : 0, out r, out g, out b);
        }

        static void Confetti(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            // Cada LED troca de cor sempre que termina um ciclo.
            double h = Hash(i * 6007 + f.Salt * 7907 + 5), c = Math.Abs(f.T) * f.Sp * (0.25 + 0.35 * h) + h * 11;
            int cycle = (int)c;
            Hsv(Hash(i * 131 + cycle * 104729 + f.Salt), out r, out g, out b);
            double k = Hash(i * 31 + cycle * 7919 + f.Salt) < 0.5 ? Math.Sin(Math.PI * Frac(c)) : 0;
            k *= k;
            r *= k; g *= k; b *= k;
        }

        // ------------------------------------------------------ efeitos 1.7
        // O que vale para o quadro inteiro fica em Prep*; por LED, só contas simples.

        static void PrepColorCycle(ref Frame f)
        {
            double k = 0.5 - 0.5 * Math.Cos(f.T * f.Sp * 0.7);
            f.P[0] = f.R2 + (f.R1 - f.R2) * k; f.P[1] = f.G2 + (f.G1 - f.G2) * k; f.P[2] = f.B2 + (f.B1 - f.B2) * k;
        }

        static void NeonSlide(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double s = 0.5 + 0.5 * Math.Sin(2 * Math.PI * (x * 0.8 + y * 0.25 - f.T * f.Sp * 0.12));
            Hsv(0.5 + 0.42 * s, out r, out g, out b);      // de ciano a rosa, passando pelo roxo
            r = r * 0.9 + 25; g = g * 0.9 + 25; b = b * 0.9 + 25;   // um pouco de branco: neon
        }

        static void PrepPendulum(ref Frame f)
        {
            double a = f.T * f.Sp * 1.3;
            f.P[0] = 0.5 - 0.5 * Math.Cos(a);                 // posição
            f.P[1] = Math.Sin(a) >= 0 ? 1 : -1;               // sentido
            Hsv(f.T * f.Sp * 0.03, out f.P[2], out f.P[3], out f.P[4]);
        }

        static void Pendulum(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double d = (x - f.P[0]) * f.P[1];                 // negativo = atrás da faixa
            double k = d > 0 ? Math.Max(0, 1 - d * 18) : Math.Max(0, 1 + d * 4);
            k *= k;
            r = f.P[2] * k; g = f.P[3] * k; b = f.P[4] * k;
        }

        static void PrepPulseRainbow(ref Frame f) { double v = 0.5 + 0.5 * Math.Cos(f.T * f.Sp * 2.4); f.P[0] = 0.25 + 0.75 * v * v; }

        static void PulseRainbow(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Hsv(x * 0.9 - f.T * f.Sp / 5.0, out r, out g, out b);
            r *= f.P[0]; g *= f.P[0]; b *= f.P[0];
        }

        static void PrepRipple(ref Frame f)
        {
            double rate = 0.5 * Math.Min(f.Sp, 2);
            for (int j = 0; j < 3; j++)
            {
                double u = Math.Abs(f.T) * rate + j / 3.0;
                int n = (int)Math.Floor(u);
                f.P[3 * j] = 0.15 + 0.7 * Hash(n * 17 + j * 101);
                f.P[3 * j + 1] = 0.15 + 0.7 * Hash(n * 23 + j * 57 + 9);
                f.P[3 * j + 2] = u - n;                       // idade, de 0 a 1
            }
        }

        static void Ripple(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = 0;
            for (int j = 0; j < 3; j++)
            {
                double a = f.P[3 * j + 2], d = Dist(x, y, f.P[3 * j], f.P[3 * j + 1]) - a * 0.55;
                if (d > -0.06 && d < 0.06) k += (1 - Math.Abs(d) / 0.06) * (1 - a);
            }
            Lerp(ref f, Math.Min(1, k), out r, out g, out b);
        }

        static void Meteor(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double u = x + y * 0.5;                           // coordenada inclinada
            int lane = (int)Math.Floor(u * 14);
            double h = Hash(lane * 41 + 7);
            double d = Frac(f.T * f.Sp * (0.2 + 0.25 * h) + h * 5) * 1.6 - 0.3 - y;
            double k = d >= 0 && d < 0.4 ? 1 - d / 0.4 : 0;
            k *= k * (h > 0.35 ? 1 : 0);                       // nem toda faixa tem meteoro
            Lerp(ref f, k, out r, out g, out b);
            if (d >= 0 && d < 0.03 && h > 0.35) { r = 255; g = 255; b = 255; } // cabeça branca
        }

        static void PrepBounce(ref Frame f)
        {
            double t = f.T * f.Sp;
            f.P[0] = 0.08 + 0.84 * (1 - Math.Abs(1 - 2 * Frac(t * 0.17)));   // vai e volta na horizontal
            f.P[1] = 0.9 - 0.8 * Math.Abs(Math.Sin(t * 1.1));                // quica no chão
        }

        static void Bounce(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double d = Dist(x, y, f.P[0], f.P[1]), k = d < 0.09 ? 1 - d / 0.09 : 0;
            Lerp(ref f, Math.Sqrt(k), out r, out g, out b);
        }

        static void PrepInterference(ref Frame f)
        {
            double t = f.T * f.Sp;
            f.P[0] = 0.5 + 0.35 * Math.Cos(t * 0.21); f.P[1] = 0.5 + 0.35 * Math.Sin(t * 0.27);
            f.P[2] = 0.5 + 0.35 * Math.Cos(t * 0.19 + 2); f.P[3] = 0.5 + 0.35 * Math.Sin(t * 0.23 + 1);
            f.P[4] = t * 0.9;
        }

        static void Interference(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double v = Math.Sin(Dist(x, y, f.P[0], f.P[1]) * 22 - f.P[4]) + Math.Sin(Dist(x, y, f.P[2], f.P[3]) * 22 - f.P[4]);
            Hsv(0.25 * v + f.P[4] * 0.02, out r, out g, out b);
            double k = 0.35 + 0.65 * (v * v / 4);
            r *= k; g *= k; b *= k;
        }

        static void Candle(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double k = 0.45 + 0.35 * Noise(x * 5 + 3, t * 2.3) + 0.2 * Noise(x * 13, t * 6.1);
            r = 255 * k; g = 120 * k * k; b = 22 * k * k;
        }

        static void Synthwave(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            const double horizon = 0.56;
            if (y < horizon)
            {
                double v = y / horizon;                       // céu: roxo em cima, rosa no horizonte
                r = 40 + 200 * v; g = 10 + 40 * v; b = 90 + 40 * v;
                // Sol: meio disco amarelo-rosa, com faixas que engrossam perto do horizonte.
                double d = Dist(x, y, 0.5, horizon);
                if (d < 0.34)
                {
                    double s = (horizon - y) / 0.34;              // 0 no horizonte, 1 no topo
                    bool gap = s < 0.5 && Frac(s * 8) < (0.5 - s) * 1.1;
                    if (!gap) { r = 255; g = 90 + 150 * s; b = 120 - 80 * s; }
                }
                return;
            }
            double p = (y - horizon) / (1 - horizon) + 0.04;  // perto de 0 no horizonte
            double row = Frac(0.25 / p + f.T * f.Sp * 0.6), col = Frac((x - 0.5) / p * 0.9 + 0.5);
            double line = Math.Max(row < 0.1 ? 1 - row / 0.1 : 0, col < 0.07 || col > 0.93 ? 1 : 0) * Math.Min(1, p * 3);
            r = 18 + 237 * line; g = 0 + 40 * line; b = 40 + 200 * line;
        }

        static void CottonCandy(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double s = 0.5 + 0.5 * Math.Sin(x * 3.1 + y * 2.3 - t * 0.35);
            Hsv(0.55 + 0.38 * s, out r, out g, out b);
            r = r * 0.55 + 115; g = g * 0.55 + 115; b = b * 0.55 + 115;   // pastel: metade branco
        }

        static void Christmas(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double band = Frac(x * 3 - f.T * f.Sp * 0.08);
            if (band < 0.5) { r = 220; g = 10; b = 20; } else { r = 10; g = 170; b = 40; }
            double h = Hash(i * 7349 + f.Salt * 31 + 3), c = Math.Abs(f.T) * f.Sp * (0.3 + 0.3 * h) + h * 9;
            if (Hash(i * 131 + (int)c * 977) > 0.82)
            {
                double k = Math.Sin(Math.PI * Frac(c));
                k *= k;
                r += (255 - r) * k; g += (255 - g) * k; b += (255 - b) * k;
            }
        }

        // ------------------------------------------------------ efeitos 2.0

        static void PrepChecker(ref Frame f) { double k = 0.5 + 0.5 * Math.Sin(f.T * Math.Min(f.Sp, 2) * 0.9); f.P[0] = k * k * (3 - 2 * k); }

        static void Checker(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            bool odd = (((int)(x * 8) + (int)(y * 4.5)) & 1) == 1;
            Lerp(ref f, odd ? f.P[0] : 1 - f.P[0], out r, out g, out b);
        }

        static void Pinwheel(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double a = Math.Atan2(y - 0.5, (x - 0.5) * 16 / 9) / (2 * Math.PI) * 4 - f.T * f.Sp * 0.3;
            Lerp(ref f, Sat(0.5 + 1.6 * (Math.Abs(Frac(a) * 2 - 1) - 0.5)), out r, out g, out b);
        }

        static void PrepHelix(ref Frame f) { f.P[0] = f.T * f.Sp * 1.4; }

        static void Helix(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double a = x * 9.5 - f.P[0], s = 0.36 * Math.Sin(a), depth = 0.45 * Math.Cos(a);
            double k1 = Math.Max(0, 1 - Math.Abs(y - 0.5 - s) * 5.5) * (0.55 + depth);
            double k2 = Math.Max(0, 1 - Math.Abs(y - 0.5 + s) * 5.5) * (0.55 - depth);
            r = Math.Min(255, f.R1 * k1 + f.R2 * k2); g = Math.Min(255, f.G1 * k1 + f.G2 * k2); b = Math.Min(255, f.B1 * k1 + f.B2 * k2);
        }

        // Quatro alvos em lugares fixos; cada um acende quando o feixe passa e apaga aos poucos.
        static void PrepRadar(ref Frame f)
        {
            double turn = f.T * f.Sp * 0.22;
            f.P[0] = turn;
            for (int j = 0; j < 4; j++)
            {
                double a = (j + 0.7 * Hash(j * 61 + 5)) / 4, d = 0.16 + 0.28 * Hash(j * 29 + 11);
                f.P[3 * j + 1] = 0.5 + Math.Cos(a * 2 * Math.PI) * d * 9 / 16;
                f.P[3 * j + 2] = 0.5 + Math.Sin(a * 2 * Math.PI) * d;
                double age = 1 - Frac(turn - a);
                f.P[3 * j + 3] = age * age;
            }
        }

        static void Radar(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double tail = 1 - Frac(f.P[0] - Math.Atan2(y - 0.5, (x - 0.5) * 16 / 9) / (2 * Math.PI));
            double k = tail * tail * tail * tail * 0.8;
            for (int j = 0; j < 4; j++)
            {
                double d = Dist(x, y, f.P[3 * j + 1], f.P[3 * j + 2]);
                if (d < 0.09) k += (1 - d / 0.09) * f.P[3 * j + 3];
            }
            Lerp(ref f, Math.Min(1, k), out r, out g, out b);
        }

        static void PrepSnake(ref Frame f) { f.P[0] = Frac(f.T * f.Sp * 0.09) * (96 + 22); }

        static void Snake(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            int row = Math.Max(0, Math.Min(5, (int)(y * 6)));
            double along = row * 16 + ((row & 1) == 0 ? x : 1 - x) * 16, d = f.P[0] - along;
            Lerp(ref f, d >= 0 && d < 22 ? 1 - d / 22 * 0.85 : 0, out r, out g, out b);
        }

        // P[0]: início da parte cheia; P[1]: bloco a caminho; P[2]: brilho (apaga no fim do ciclo).
        static void PrepStack(ref Frame f)
        {
            const int n = 10;
            double u = Frac(f.T * f.Sp * 0.07) * (n + 2);
            int k = Math.Min(n, (int)u);
            f.P[0] = 1 - (double)k / n;
            f.P[1] = k < n ? (u - k) * f.P[0] : -1;
            f.P[2] = u > n + 1 ? n + 2 - u : 1;
        }

        static void Stack(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            bool lit = x >= f.P[0] || (x < f.P[1] && x > f.P[1] - 0.1);
            double edge = Frac(x * 10);
            Lerp(ref f, lit ? f.P[2] * (edge < 0.12 ? 0.55 : 1) : 0, out r, out g, out b);
        }

        static void PrepCurtain(ref Frame f) { f.P[0] = 0.55 * (0.5 - 0.5 * Math.Cos(f.T * f.Sp * 0.6)); }

        static void Curtain(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double k = Sat((Math.Abs(x - 0.5) - f.P[0]) * 14 + 1);
            Lerp(ref f, k * (0.72 + 0.28 * Math.Sin(x * 55)), out r, out g, out b);
        }

        static void Traffic(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            int lane = (int)(y * 6);
            bool back = lane >= 3;
            double h = Hash(lane * 47 + 13), d = Frac(f.T * f.Sp * (0.16 + 0.12 * h) + h * 5 - (back ? 1 - x : x));
            double k = 0;
            for (int j = 0; j < 3; j++)                        // três carros por pista, a distâncias diferentes
            {
                double q = Frac(d + j / 3.0 + 0.12 * Hash(lane * 5 + j * 19));
                if (q < 0.2) k = Math.Max(k, 1 - q / 0.2);
            }
            k *= k;
            if (back) { r = 6 + 249 * k; g = 2 + 14 * k; b = 6 + 6 * k; }
            else { r = 6 + 239 * k; g = 6 + 234 * k; b = 10 + 215 * k; }
        }

        static void Waterfall(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp;
            double k = Sat((Noise(x * 14, y * 2.5 - t * 1.8) * 0.6 + Noise(x * 31 + 7, y * 5 - t * 2.9) * 0.4 - 0.22) * 1.6);
            double foam = y > 0.78 ? (y - 0.78) / 0.22 * (0.5 + 0.5 * Noise(x * 18 + t * 0.7, t * 1.3)) : 0;
            k = Math.Min(1, k * k + foam * 0.8);
            r = 215 * k * k; g = 45 + 200 * k; b = 130 + 125 * k;
        }

        static void Embers(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp, bed = Sat((y - 0.6) * 2.2) * (0.45 + 0.55 * Noise(x * 8, t * 0.8)), k = 0;
            for (int j = 0; j < 2; j++)
            {
                int n = 17 + 10 * j, col = (int)(x * n + 0.35 * Math.Sin(y * 5 + t + j));
                double h = Hash(col * 23 + j * 71 + 4), d = y - (1 - Frac(t * 0.13 * (0.5 + h) + h * 7));
                if (h > 0.4 && d >= 0 && d < 0.13) k += (1 - d / 0.13) * (0.35 + 0.65 * y);
            }
            k = Math.Min(1, bed * 0.8 + k);
            r = 255 * Math.Min(1, k * 1.25); g = 150 * k * k; b = 30 * k * k * k;
        }

        static void PrepMosaic(ref Frame f)
        {
            double t = f.T * f.Sp;
            for (int j = 0; j < 9; j++)
            {
                f.P[3 * j] = (j % 3 + 0.5) / 3 + 0.16 * Math.Sin(t * 0.17 * (1 + 0.2 * j) + j * 2.4);
                f.P[3 * j + 1] = (j / 3 + 0.5) / 3 + 0.16 * Math.Cos(t * 0.21 * (1 + 0.15 * j) + j * 1.9);
                f.P[3 * j + 2] = j * 0.382 + t * 0.012;
            }
        }

        static void Mosaic(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double d1 = 9, d2 = 9;
            int near = 0;
            for (int j = 0; j < 9; j++)
            {
                double dx = (x - f.P[3 * j]) * 16 / 9, dy = y - f.P[3 * j + 1], d = dx * dx + dy * dy;
                if (d < d1) { d2 = d1; d1 = d; near = j; } else if (d < d2) d2 = d;
            }
            Hsv(f.P[3 * near + 2], out r, out g, out b);
            double k = 0.12 + 0.88 * Sat((Math.Sqrt(d2) - Math.Sqrt(d1)) * 9);   // chumbo entre os vidros
            r *= k; g *= k; b *= k;
        }

        static void Mercury(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp, q = Noise(x * 3 + t * 0.12, y * 2.5 - t * 0.05);
            double k = Sat((Noise(x * 4 + q * 2.6, y * 3 + q * 2 - t * 0.14) - 0.3) * 2.5);
            Lerp(ref f, k * k * (3 - 2 * k), out r, out g, out b);
        }

        static void Petals(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp, k = 0;
            for (int j = 0; j < 3; j++)
            {
                double u = x - t * 0.03 * (1 + 0.4 * j) - y * 0.25;      // o vento leva para o lado
                int n = 7 + 3 * j, col = (int)Math.Floor(u * n);
                double h = Hash(col * 37 + j * 113 + 6);
                double cx = (Frac(u * n) - 0.5) / n + 0.02 * Math.Sin(t * 0.9 + h * 8);
                double cy = y - (Frac(t * 0.07 * (0.6 + h) + h * 3) * 1.3 - 0.15);
                double tilt = 0.5 + 0.5 * Math.Sin(t * 1.1 + h * 12), dx = cx * 16 / 9 / 0.055, dy = cy / (0.02 + 0.035 * tilt), q = dx * dx + dy * dy;
                if (q < 1) k = Math.Max(k, (1 - q * 0.6) * (1 - 0.2 * j));
            }
            r = 30 + 225 * k; g = 8 + 132 * k; b = 26 + 154 * k;
        }

        static void Eclipse(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double t = f.T * f.Sp, dx = (x - 0.5) * 16 / 9, dy = y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
            double k = 0;
            if (d >= 0.2)
            {
                double ux = dx / d, uy = dy / d;                          // direção do raio, sem emenda no ruído
                k = Math.Exp(-(d - 0.2) * 5) * (0.45 + 0.75 * Noise(ux * 3 + 9 + t * 0.15, uy * 3 + 9 - t * 0.11));
                if (d < 0.235) k += 0.5 * (1 - (d - 0.2) / 0.035);
                k = Math.Min(1, k);
            }
            r = 6 + 249 * k; g = 3 + 187 * k * Math.Sqrt(k); b = 12 + 108 * k * k * k;
        }

        static void PrepVuMeter(ref Frame f) { f.P[0] = Live.AudioOn ? Live.Volume() : 0.55 + 0.35 * Math.Sin(f.T * 2.1) * Math.Cos(f.T * 0.7); }

        static void VuMeter(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            // Verde até 60%, amarelo até 85%, vermelho no fim.
            if (x < 0.6) { r = 30; g = 230; b = 60; } else if (x < 0.85) { r = 255; g = 200; b = 0; } else { r = 255; g = 30; b = 30; }
            double k = x <= f.P[0] ? 1 : 0.05;
            r *= k; g *= k; b *= k;
        }

        // ----------------------------------------------------------- ao vivo

        static void Screen(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            if (Live.ScreenOn) { Live.ScreenColor((float)x, (float)y, out r, out g, out b); return; }
            r = 30 + 130 * x; g = 90 + 60 * y; b = 170 - 90 * x; // miniatura enquanto está parado
        }

        static void ScreenVivid(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Screen(ref f, x, y, i, out r, out g, out b);
            double gray = (r + g + b) / 3;
            r = Sat((gray + (r - gray) * 1.9) * 1.15 / 255) * 255; g = Sat((gray + (g - gray) * 1.9) * 1.15 / 255) * 255; b = Sat((gray + (b - gray) * 1.9) * 1.15 / 255) * 255;
        }

        static double Level(ref Frame f, double x)
        {
            return Live.AudioOn ? Live.Band((float)x) : Sat(0.45 + 0.35 * Math.Sin(x * 11 + f.T * 2.3) * Math.Cos(x * 4 - f.T * 1.1));
        }

        static void Audio(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            Lerp(ref f, Live.AudioOn ? Live.Band((float)x) : 0.5 + 0.5 * Math.Sin(x * 22) * Math.Cos(x * 9), out r, out g, out b);
        }

        static void AudioBars(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double level = Level(ref f, Math.Floor(x * 16) / 15.0);
            Hsv(0.33 * y, out r, out g, out b);            // verde embaixo, vermelho em cima
            double k = y > 1 - level ? 1 : 0.06;
            r *= k; g *= k; b *= k;
        }

        static void AudioWave(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double half = 0.05 + 0.45 * Level(ref f, Math.Abs(x - 0.5) * 2), d = Math.Abs(y - 0.5);
            Lerp(ref f, d < half ? 1 - 0.6 * d / half : Math.Max(0, 1 - (d - half) * 14) * 0.4, out r, out g, out b);
        }

        static void Bass(ref Frame f, double x, double y, int i, out double r, out double g, out double b)
        {
            double level = Live.AudioOn ? Live.Bass() : 0.5 + 0.4 * Math.Sin(f.T * 3);
            double rad = 0.08 + 0.55 * level, d = Dist(x, y, 0.5, 0.5);
            double k = d < rad ? 1 - (d / rad) * (d / rad) * 0.5 : Math.Exp(-(d - rad) * 14) * 0.5;
            Lerp(ref f, k * (0.35 + 0.65 * level), out r, out g, out b);
        }
    }
}
