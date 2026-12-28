// SPDX-License-Identifier: GPL-2.0-only
// Controle direto dos aparelhos. Protocolos conferidos no código do OpenRGB
// (GPL-2.0) e no Wooting RGB SDK (MPL-2.0).
//
// Regra deste arquivo: nenhum comando que grave na memória permanente.
// Na Gigabyte isso exclui 0x5E (salvar), 0x33 (calibração) e 0x47 (persistir).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Ledz
{
    sealed class Zone
    {
        public string Name;
        public int LedCount;
        public int MaxLeds;          // maior que 0 quando o tamanho pode ser ajustado
        public int MatrixW, MatrixH;
        public uint[] Matrix;        // índice do LED dentro da zona, ou 0xFFFFFFFF
    }

    abstract class RgbDevice : IDisposable
    {
        public string Name;
        public readonly List<Zone> Zones = new List<Zone>();
        public int Index, LedCount;
        public float[] U, V;         // posição de cada LED dentro da sua zona, de 0 a 1
        public float[] LedX, LedY;   // posição de cada LED no quadro, de 0 a 1
        public byte[] Colors;        // R, G, B, 0 por LED
        public volatile int Frames;  // quadros calculados, para o teste
        public bool Experimental;    // nunca testado de verdade: só funciona se a pessoa aceitar
        public volatile bool Failed;          // parou de responder; fica fora até a próxima busca

        // Manda Colors para o aparelho. force repete mesmo sem mudança.
        public abstract void Send(bool force);
        public virtual void Dispose() { }

        // Assume e devolve o controle das luzes.
        public virtual void Acquire() { }
        public virtual void Release() { }

        // Teste de zona: só ela acesa. Nas fitas, o primeiro LED fica verde e o último, vermelho.
        public void PaintTest(string zone)
        {
            Array.Clear(Colors, 0, Colors.Length);
            int start = 0;
            foreach (Zone z in Zones)
            {
                if (z.Name == zone)
                    for (int i = 0; i < z.LedCount; i++)
                    {
                        int o = 4 * (start + i);
                        bool first = z.MaxLeds > 0 && i == 0, end = z.MaxLeds > 0 && i == z.LedCount - 1;
                        Colors[o] = (byte)(end ? 255 : first ? 0 : 90);
                        Colors[o + 1] = (byte)(end ? 0 : first ? 255 : 90);
                        Colors[o + 2] = (byte)(end || first ? 0 : 90);
                    }
                start += z.LedCount;
            }
        }

        // Contagem de LEDs: o LED pedido (a partir de 1) vermelho e os anteriores azuis.
        // Com led = -1, a zona inteira fica vermelha. Diz se a zona estava aberta por inteiro.
        public bool PaintProbe(string zone, int led)
        {
            Array.Clear(Colors, 0, Colors.Length);
            int start = 0;
            foreach (Zone z in Zones)
            {
                if (z.Name == zone)
                {
                    for (int i = 0; i < z.LedCount && (led < 0 || i < led); i++)
                    {
                        bool red = led < 0 || i == led - 1;
                        Colors[4 * (start + i)] = (byte)(red ? 255 : 0);
                        Colors[4 * (start + i) + 2] = (byte)(red ? 0 : 60);
                    }
                    return z.LedCount == z.MaxLeds;
                }
                start += z.LedCount;
            }
            return false;
        }

        protected void Layout()
        {
            LedCount = 0;
            foreach (Zone z in Zones) LedCount += z.LedCount;
            U = new float[LedCount];
            V = new float[LedCount];
            LedX = new float[LedCount];
            LedY = new float[LedCount];
            Colors = new byte[4 * LedCount];
            int start = 0;
            foreach (Zone z in Zones)
            {
                for (int i = 0; i < z.LedCount; i++)
                {
                    U[start + i] = (i + 0.5f) / z.LedCount;
                    V[start + i] = 0.5f;
                }
                if (z.Matrix != null)
                    for (int cell = 0; cell < z.Matrix.Length; cell++)
                        if (z.Matrix[cell] < z.LedCount)
                        {
                            U[start + (int)z.Matrix[cell]] = (cell % z.MatrixW + 0.5f) / z.MatrixW;
                            V[start + (int)z.Matrix[cell]] = (cell / z.MatrixW + 0.5f) / z.MatrixH;
                        }
                start += z.LedCount;
            }
        }

        // Aplica as posições escolhidas na página Layout.
        public void PlaceLeds(Settings s)
        {
            int start = 0;
            foreach (Zone z in Zones)
            {
                Place p = s.PlaceFor(this, z);
                for (int i = start; i < start + z.LedCount; i++)
                {
                    System.Drawing.PointF at = p.Map(U[i], V[i]);
                    LedX[i] = at.X;
                    LedY[i] = at.Y;
                }
                start += z.LedCount;
            }
        }
    }

    static class Devices
    {
        static bool IsGigabyte(HidInfo d)
        {
            return d.Vid == 0x048D && (d.Pid == 0x5711 || d.Pid == 0x5702 || d.Pid == 0x8297 || d.Pid == 0x8950) && d.UsagePage == 0xFF89 && d.Usage == 0xCC;
        }

        static bool IsAsusBoard(HidInfo d)
        {
            if (d.Vid != 0x0B05 || d.UsagePage < 0xFF00 || d.OutputLen != 65) return false;
            if (d.Pid == 0x19AF) return d.UsagePage == 0xFF72 && d.Usage == 0xA1;
            return d.Pid == 0x18F3 || d.Pid == 0x1939 || d.Pid == 0x1AA6 || d.Pid == 0x1BED;
        }

        static bool IsAsusStrips(HidInfo d)
        {
            return d.Vid == 0x0B05 && d.UsagePage >= 0xFF00 && d.OutputLen == 65 && (d.Pid == 0x1867 || d.Pid == 0x1872 || d.Pid == 0x18A3 || d.Pid == 0x18A5);
        }

        static bool IsAsrock(HidInfo d) { return d.Vid == 0x26CE && (d.Pid == 0x01A2 || d.Pid == 0x01A6) && d.OutputLen == 65; }

        // MSI: só reconhecida. O OpenRGB avisa que este controlador já foi estragado por
        // programas no passado, e sem uma placa para testar o ledz não manda nada a ele.
        static bool IsMsi(HidInfo d)
        {
            return (d.Vid == 0x0DB0 && d.Pid == 0x0076) || (d.Vid == 0x1462 && d.Pid >= 0x7B00 && d.Pid <= 0x7EFF);
        }

        // 80HE: o último dígito do PID muda com o modo de controle (0, 1 ou 2).
        static bool IsWooting(HidInfo d)
        {
            return d.Vid == 0x31E3 && d.Pid >= 0x1400 && d.Pid <= 0x1402 && d.UsagePage == 0xFF55 && d.OutputLen >= 256;
        }

        static List<HidInfo> Supported()
        {
            return Hid.Enumerate(0x048D, 0x31E3, 0x0B05, 0x26CE, 0x0DB0, 0x1462).FindAll(delegate (HidInfo d) { return NameOf(d) != null; });
        }

        // Nome mostrado, sem abrir o aparelho. null = não é conhecido.
        public static string NameOf(HidInfo d)
        {
            if (IsGigabyte(d)) return "Gigabyte " + Board.Model("RGB Fusion 2");
            if (IsAsusBoard(d)) return "ASUS " + Board.Model("Aura");
            if (IsAsusStrips(d)) return "ASUS " + Board.Model("Aura") + " (ARGB)";
            if (IsAsrock(d)) return "ASRock " + Board.Model("Polychrome");
            if (IsMsi(d)) return "MSI " + Board.Model("Mystic Light");
            if (IsWooting(d)) return "Wooting 80HE";
            return null;
        }

        // Os que já foram testados com o ledz de verdade.
        public static bool IsTested(HidInfo d) { return IsWooting(d) || (IsGigabyte(d) && d.Pid == 0x5711); }

        static RgbDevice Create(HidInfo d, Settings s)
        {
            if (IsWooting(d)) return new Wooting80He(d);
            IHidPort port = new HidHandle(d.Path);
            try { return Create(d, port, s); }
            catch { port.Dispose(); throw; }
        }

        public static RgbDevice Create(HidInfo d, IHidPort port, Settings s)
        {
            string name = NameOf(d);
            RgbDevice device;
            if (IsGigabyte(d)) device = new GigabyteFusion2(port, d.Pid, s);
            else if (IsAsrock(d)) device = new AsrockPolychrome(port, d.InputLen, name);
            else device = new AsusAura(port, d.InputLen, IsAsusBoard(d), name, s);
            device.Experimental = !IsTested(d);
            return device;
        }

        // Abre um aparelho. O que nunca foi testado só abre se a pessoa aceitou; sem isso,
        // fica à espera e nada é enviado.
        public static RgbDevice OpenOne(HidInfo d, Settings s, Func<HidInfo, Settings, RgbDevice> create)
        {
            if (IsTested(d)) return create(d, s);
            string name = NameOf(d);
            if (IsMsi(d)) return new WaitingDevice(name, false, null);
            if (!s.Allowed.Contains(name)) return new WaitingDevice(name, true, null);
            // Com falha não tenta de novo sozinho: insistir numa placa desconhecida é pior.
            try { return create(d, s); }
            catch (Exception e) { return new WaitingDevice(name, true, e.Message); }
        }

        // Muda quando um aparelho é ligado ou desligado.
        public static string Signature(bool simulate)
        {
            if (simulate) return "sim";
            var paths = new List<string>();
            foreach (HidInfo d in Supported()) paths.Add(d.Path);
            paths.Sort();
            return string.Join("|", paths);
        }

        public static List<RgbDevice> Open(Settings s, bool simulate, List<string> errors)
        {
            var list = new List<RgbDevice>();
            if (simulate)
            {
                list.Add(new GigabyteFusion2(null, 0x5711, s));
                list.Add(new Wooting80He(null));
            }
            else
            {
                foreach (HidInfo d in Supported())
                {
                    string name = NameOf(d);
                    // Uma placa pode aparecer em mais de uma interface: a primeira basta.
                    if (!IsTested(d) && list.Exists(delegate (RgbDevice o) { return o.Name == name; })) continue;
                    try { list.Add(OpenOne(d, s, Create)); }
                    catch (Exception e) { errors.Add((IsGigabyte(d) ? "Gigabyte" : "Wooting") + ": " + e.Message); }
                }
            }
            for (int i = 0; i < list.Count; i++) list[i].Index = i;
            return list;
        }
    }

    // Placas Gigabyte com RGB Fusion 2 por USB. Testado no chip IT5711; os anteriores (5702,
    // 8297 e 8950) usam os mesmos pacotes, com só dois headers ARGB.
    sealed class GigabyteFusion2 : RgbDevice
    {
        const int LedsPerPacket = 19;
        const int MaxStrip = 256;
        static readonly int[] Buckets = { 32, 64, 256, 512, 1024 };

        // Cabeçalho do pacote e bit que desliga o efeito interno, por header ARGB.
        static readonly byte[] HeaderId = { 0x58, 0x59, 0x62, 0x63 };
        static readonly byte[] DisableBit = { 0x01, 0x02, 0x08, 0x10 };

        // Header 12V e luzes da placa. A tabela exata de cada placa não foi confirmada, então
        // todos recebem a mesma cor (lista genérica do OpenRGB, sem os que são de fita).
        static readonly int[] SingleNew = { 0, 1, 2, 3, 4, 9, 10 }, SingleOld = { 0, 1, 2, 3, 4, 7 };

        class Strip { public int Header, Start, Count; public int R, G, B; }

        readonly IHidPort hid;       // null na simulação
        readonly bool isNew;         // IT5711
        readonly int[] singleZones;
        readonly List<Strip> strips = new List<Strip>();
        readonly byte[] last;
        readonly int singleLed, disableMask;
        readonly int[] bucket = { 1, 1, 1, 0, 0, 0 };
        readonly bool lampArray, resize;
        DateTime lastSingle = DateTime.MinValue;

        public GigabyteFusion2(IHidPort port, int pid, Settings s)
        {
            Name = "Gigabyte " + Board.Model("RGB Fusion 2");
            hid = port;
            isNew = pid == 0x5711;
            singleZones = isNew ? SingleNew : SingleOld;
            uint[] order = { 0x00010002, 0x00010002, 0x00010002, 0 };

            if (hid != null)
            {
                byte[] r = Query(0x60);
                byte[] c = isNew ? Query(0x61) : new byte[64]; // os antigos não têm a segunda tabela
                if (r[0] != 0xCC || r[1] == 0) throw new IOException(L.T("resposta inesperada da placa"));
                for (int i = 0; i < 3; i++)
                {
                    bucket[2 * i] = r[8 + i] & 15;
                    bucket[2 * i + 1] = r[8 + i] >> 4;
                }
                lampArray = (r[11] & 2) != 0;
                order[0] = BitConverter.ToUInt32(r, 44);
                order[1] = BitConverter.ToUInt32(r, 48);
                order[2] = BitConverter.ToUInt32(c, 4);
                order[3] = BitConverter.ToUInt32(c, 8);
            }

            int start = 0, mask = 0;
            for (int h = 0; h < HeaderId.Length; h++)
            {
                int r = (int)(order[h] >> 16) & 255, g = (int)(order[h] >> 8) & 255, b = (int)order[h] & 255;
                // Ordem de cores zerada ou inválida: o header não existe nesta placa.
                if (r > 2 || g > 2 || b > 2 || r == g || g == b || r == b) continue;

                var zone = new Zone();
                zone.Name = "ARGB " + (h + 1);
                zone.MaxLeds = MaxStrip;
                zone.LedCount = Math.Min(MaxStrip, s.ZoneSize(Name, zone.Name, 64));
                Zones.Add(zone);

                var strip = new Strip();
                strip.Header = h; strip.Start = start; strip.Count = zone.LedCount;
                strip.R = r; strip.G = g; strip.B = b;
                strips.Add(strip);
                start += zone.LedCount;
                mask |= DisableBit[h];

                int need = 0;
                while (Buckets[need] < zone.LedCount) need++;
                if (need > bucket[h]) { bucket[h] = need; resize = true; }
            }

            var single = new Zone();
            single.Name = "12V e placa";
            single.LedCount = 1;
            Zones.Add(single);
            singleLed = start;
            Layout();
            last = new byte[Colors.Length];
            disableMask = mask;
        }

        // Só prepara a placa quando ela está ligada no ledz.
        public override void Acquire()
        {
            if (hid == null) return;
            if (lampArray) Command(0x48, 0, 0);
            for (int reg = 0x20; reg <= 0x27; reg++) Command(reg, 0, 0);
            if (isNew) for (int reg = 0x90; reg <= 0x92; reg++) Command(reg, 0, 0);
            Command(0x28, 0xFF, isNew ? 0x07 : 0);
            Command(0x31, 0, 0);
            // Só aumenta a capacidade se uma fita passar do que a placa já aceita.
            if (resize)
            {
                byte[] p = Packet(0x34);
                for (int i = 0; i < 3; i++) p[2 + i] = (byte)(bucket[2 * i + 1] << 4 | bucket[2 * i]);
                hid.SetFeature(p);
            }
            Command(0x32, disableMask, 0);
            Thread.Sleep(50);
        }

        // Um só pacote de 64 bytes, limpo e reaproveitado a cada envio.
        readonly byte[] pkt = new byte[64];

        byte[] Packet(int command)
        {
            Array.Clear(pkt, 0, pkt.Length);
            pkt[0] = 0xCC; pkt[1] = (byte)command;
            return pkt;
        }

        void Command(int command, int a, int b)
        {
            byte[] p = Packet(command);
            p[2] = (byte)a; p[3] = (byte)b;
            hid.SetFeature(p);
        }

        byte[] Query(int command)
        {
            Command(command, 0, 0);
            var r = new byte[64];
            r[0] = 0xCC;
            hid.GetFeature(r);
            return r;
        }

        bool Changed(int firstLed, int count)
        {
            for (int i = 4 * firstLed; i < 4 * (firstLed + count); i++)
                if (Colors[i] != last[i]) return true;
            return false;
        }

        void Remember(int firstLed, int count)
        {
            Buffer.BlockCopy(Colors, 4 * firstLed, last, 4 * firstLed, 4 * count);
        }

        public override void Send(bool force)
        {
            if (hid == null) return;
            foreach (Strip s in strips)
            {
                for (int first = 0; first < s.Count; first += LedsPerPacket)
                {
                    int n = Math.Min(LedsPerPacket, s.Count - first);
                    if (!force && !Changed(s.Start + first, n)) continue; // este trecho não mudou
                    byte[] p = Packet(HeaderId[s.Header]);
                    int offset = first * 3;
                    p[2] = (byte)offset; p[3] = (byte)(offset >> 8); p[4] = (byte)(n * 3);
                    for (int i = 0; i < n; i++)
                    {
                        int src = 4 * (s.Start + first + i), dst = 5 + 3 * i;
                        p[dst + s.R] = Colors[src];
                        p[dst + s.G] = Colors[src + 1];
                        p[dst + s.B] = Colors[src + 2];
                    }
                    hid.SetFeature(p);
                    Remember(s.Start + first, n);
                }
            }

            // Estas zonas usam um caminho mais lento: no máximo 10 vezes por segundo.
            DateTime now = DateTime.UtcNow;
            if (!force && (!Changed(singleLed, 1) || (now - lastSingle).TotalMilliseconds < 100)) return;
            int mask = 0, c = 4 * singleLed;
            foreach (int zone in singleZones)
            {
                byte[] p = Packet(zone < 8 ? 0x20 + zone : 0x90 + zone - 8);
                int bit = 1 << zone;
                mask |= bit;
                p[2] = (byte)bit; p[3] = (byte)(bit >> 8);
                p[11] = 1;           // cor fixa
                p[12] = 255;         // brilho máximo: o brilho já está na cor
                p[14] = Colors[c + 2]; p[15] = Colors[c + 1]; p[16] = Colors[c]; // B, G, R
                hid.SetFeature(p);
            }
            Command(0x28, mask & 255, mask >> 8);
            Remember(singleLed, 1);
            lastSingle = now;
        }

        public override void Dispose() { if (hid != null) hid.Dispose(); }
    }

    // Wooting 80HE com a interface nova (página de uso 0xFF55).
    sealed class Wooting80He : RgbDevice
    {
        const int Rows = 6, Cols = 17, BufferCols = 21;
        // Posições da matriz 6 x 17 sem LED (linha * 17 + coluna).
        static readonly int[] Missing = { 9, 47, 64, 66, 67, 80, 84, 98 };

        readonly HidHandle hid;      // null na simulação
        readonly int inputLen;
        readonly int[] slot;         // posição de cada LED no buffer 6 x 21
        readonly byte[] report;
        readonly byte[] last;
        byte[] reply;

        public Wooting80He(HidInfo info)
        {
            Name = "Wooting 80HE";
            var zone = new Zone();
            zone.Name = "Teclas";
            zone.MatrixW = Cols;
            zone.MatrixH = Rows;
            zone.Matrix = new uint[Rows * Cols];
            var slots = new List<int>();
            for (int cell = 0; cell < zone.Matrix.Length; cell++)
            {
                if (Array.IndexOf(Missing, cell) >= 0) { zone.Matrix[cell] = 0xFFFFFFFF; continue; }
                zone.Matrix[cell] = (uint)slots.Count;
                slots.Add(cell / Cols * BufferCols + cell % Cols);
            }
            slot = slots.ToArray();
            zone.LedCount = slot.Length;
            Zones.Add(zone);
            Layout();
            last = new byte[Colors.Length];

            if (info == null) return;
            inputLen = info.InputLen;
            // O Windows exige o tamanho do maior relatório. O relatório 4 (510 bytes) é o
            // menor em que cabem os 255 bytes usados aqui.
            report = new byte[info.OutputLen];
            report[0] = 4; report[1] = 0xD1; report[2] = 0xDA; report[3] = 11;
            hid = new HidHandle(info.Path);
        }

        bool owned;

        public override void Acquire()
        {
            if (hid == null) return;
            owned = true;
            Feature(33);             // inicia o controle de cores
        }

        public override void Release()
        {
            if (hid == null || !owned) return;
            owned = false;
            Feature(32);             // devolve as cores do próprio teclado
        }

        void Feature(byte command)
        {
            hid.SetFeature(new byte[] { 1, 0xD1, 0xDA, command, 0, 0, 0, 0 });
            if (reply == null) reply = new byte[inputLen];
            hid.Read(reply, 300); // o teclado responde a cada comando
        }

        public override void Send(bool force)
        {
            if (hid == null) return;
            bool changed = force;
            for (int i = 0; i < Colors.Length && !changed; i++) changed = Colors[i] != last[i];
            if (!changed) return;
            for (int i = 0; i < slot.Length; i++)
            {
                int c = (Colors[4 * i] & 0xF8) << 8 | (Colors[4 * i + 1] & 0xFC) << 3 | Colors[4 * i + 2] >> 3; // RGB565
                report[4 + 2 * slot[i]] = (byte)c;
                report[5 + 2 * slot[i]] = (byte)(c >> 8);
            }
            hid.Write(report, 500);
            Buffer.BlockCopy(Colors, 0, last, 0, Colors.Length);
        }

        public override void Dispose()
        {
            if (hid == null) return;
            try { Release(); } catch { }
            hid.Dispose();
        }
    }
}
