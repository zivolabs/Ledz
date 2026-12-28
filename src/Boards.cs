// SPDX-License-Identifier: GPL-2.0-only
// Placas-mãe de outras marcas. Os pacotes foram conferidos no código do OpenRGB (GPL-2.0),
// mas nenhuma destas placas foi testada com o ledz: por isso ficam desligadas até a pessoa
// aceitar experimentar, e antes disso o ledz não abre o aparelho para enviar nada.
//
// Mesma regra de Devices.cs: nenhum comando conhecido que grave na memória da placa.
// Na ASUS isso exclui 0x3F (gravar); na ASRock, 0x12 (gravar) e 0x15 (mudar a configuração).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace Ledz
{
    static class Board
    {
        static string Read(string value)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                object v = k == null ? null : k.GetValue(value);
                return v == null ? "" : v.ToString().Trim();
            }
        }

        public static string Maker { get { return Read("BaseBoardManufacturer"); } }
        public static string Model(string fallback) { string m = Read("BaseBoardProduct"); return m.Length == 0 ? fallback : m; }
    }

    // Placa reconhecida que o ledz não está controlando. Só guarda o nome: nada é enviado.
    sealed class WaitingDevice : RgbDevice
    {
        public readonly bool Supported;      // falso: o ledz ainda não sabe controlar
        public readonly string Problem;      // por que não abriu, ou null

        public WaitingDevice(string name, bool supported, string problem)
        {
            Name = name;
            Supported = supported;
            Problem = problem;
            Experimental = true;
            Layout();
        }

        public override void Send(bool force) { }
    }

    // ASUS Aura por USB: placas-mãe (mainboard) e o controlador só de fitas das mais antigas.
    sealed class AsusAura : RgbDevice
    {
        const int PerPacket = 20, MaxStrip = 120;
        class Channel { public int Direct, Start, Count; }

        readonly IHidPort hid;
        readonly byte[] pkt = new byte[65], reply;
        readonly List<Channel> channels = new List<Channel>();
        readonly List<int> effects = new List<int>();   // canais que passam ao controle direto
        readonly bool mainboard;
        readonly byte[] last;

        public AsusAura(IHidPort hid, int inputLen, bool mainboard, string name, Settings s)
        {
            this.hid = hid;
            this.mainboard = mainboard;
            Name = name;
            Experimental = true;
            reply = new byte[Math.Max(65, inputLen)];

            if (!Ask(0xB0, 0x30, -1)) throw new IOException(L.T("a placa não informou as zonas"));
            var table = new byte[60];
            Buffer.BlockCopy(reply, 4, table, 0, 60);
            int headers = table[0x02], leds = mainboard ? table[0x1B] : 0, rgb = mainboard ? table[0x1D] : 0;
            if (headers > 8) throw new IOException(L.T("a placa informou um número de zonas inesperado"));
            if (leds < rgb) rgb = 0;

            int start = 0;
            if (leds > 0)
            {
                // Primeiro as luzes da própria placa, depois os headers 12V, no mesmo canal.
                if (leds > rgb) Add("Placa", leds - rgb, 0);
                for (int i = 0; i < rgb; i++) Add("12V " + (i + 1), 1, 0);
                channels.Add(new Channel { Direct = 4, Start = 0, Count = leds });
                start = leds;
            }
            for (int i = 0; i < headers; i++)
            {
                int n = Math.Min(MaxStrip, s.ZoneSize(Name, "ARGB " + (i + 1), 64));
                Add("ARGB " + (i + 1), n, MaxStrip);
                channels.Add(new Channel { Direct = i, Start = start, Count = n });
                start += n;
            }
            if (Zones.Count == 0) throw new IOException(L.T("a placa não informou nenhuma zona com luzes"));
            if (mainboard) FindEffectChannels(leds > 0, headers);
            Layout();
            last = new byte[Colors.Length];
        }

        void Add(string name, int leds, int max) { Zones.Add(new Zone { Name = name, LedCount = leds, MaxLeds = max }); }

        byte[] Packet(int command)
        {
            Array.Clear(pkt, 0, pkt.Length);
            pkt[0] = 0xEC; pkt[1] = (byte)command;
            return pkt;
        }

        // Pergunta e espera a resposta certa, saltando respostas antigas que estejam na fila.
        bool Ask(int command, int answer, int channel)
        {
            hid.Write(Packet(command), 500);
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 40 && clock.ElapsedMilliseconds < 500; i++)
            {
                Array.Clear(reply, 0, reply.Length);
                if (hid.Read(reply, 500) < 0) return false;
                if (reply[0] == 0xEC && reply[1] == answer && (channel < 0 || reply[2] == channel)) return true;
            }
            return false;
        }

        // Pergunta à placa que canais existem; se ela não disser, usa a ordem conhecida.
        void FindEffectChannels(bool hasFixed, int headers)
        {
            var found = new List<int>();
            bool anyFixed = false;
            var seen = new bool[headers];
            for (int ch = 0; ch < 16; ch++)
            {
                byte[] p = Packet(0x31);
                p[2] = (byte)ch;
                hid.Write(p, 500);
                if (!Ask(0xB1, 0x31, ch) || reply[3] == 0) break;
                int type = reply[3] & 0xF0, index = reply[3] & 15;
                found.Add(ch);
                if (type == 0x10) anyFixed = true;
                else if (type == 0x20 && index < headers) seen[index] = true;
            }
            if (found.Count > 0 && (!hasFixed || anyFixed) && Array.IndexOf(seen, false) < 0) { effects.AddRange(found); return; }
            // Os canais são seguidos a partir do 0. Todos passam ao controle direto, por isso
            // não importa qual deles é o fixo.
            for (int ch = 0; ch < headers + (hasFixed ? 1 : 0); ch++) effects.Add(ch);
        }

        public override void Acquire()
        {
            if (!mainboard)
            {
                foreach (Channel c in channels)
                {
                    byte[] p = Packet(0x3B);
                    p[2] = (byte)c.Direct; p[4] = 0xFF;
                    hid.Write(p, 500);
                }
                return;
            }
            // Fala com as fitas pelo protocolo da primeira geração, como o OpenRGB faz ao abrir.
            byte[] g = Packet(0x52);
            g[2] = 0x53; g[4] = 1;
            hid.Write(g, 500);
            hid.Read(reply, 100);
            System.Threading.Thread.Sleep(50);
            foreach (int ch in effects)
            {
                byte[] p = Packet(0x35);
                p[2] = (byte)ch; p[5] = 0xFF;   // p[4] fica 0: não mexe no efeito com o PC desligado
                hid.Write(p, 500);
            }
        }

        public override void Send(bool force)
        {
            foreach (Channel c in channels)
            {
                bool changed = force;
                for (int i = 4 * c.Start; i < 4 * (c.Start + c.Count) && !changed; i++) changed = Colors[i] != last[i];
                if (!changed) continue;
                // O canal vai sempre inteiro: a placa só mostra as cores no último pacote.
                for (int first = 0; first < c.Count; first += PerPacket)
                {
                    int n = Math.Min(PerPacket, c.Count - first);
                    byte[] p = Packet(0x40);
                    p[2] = (byte)(c.Direct | (first + n >= c.Count ? 0x80 : 0));
                    p[3] = (byte)first; p[4] = (byte)n;
                    for (int i = 0; i < n; i++)
                    {
                        int src = 4 * (c.Start + first + i);
                        p[5 + 3 * i] = Colors[src]; p[6 + 3 * i] = Colors[src + 1]; p[7 + 3 * i] = Colors[src + 2];
                    }
                    hid.Write(p, 500);
                }
                Buffer.BlockCopy(Colors, 4 * c.Start, last, 4 * c.Start, 4 * c.Count);
            }
        }

        public override void Dispose() { hid.Dispose(); }
    }

    // ASRock Polychrome por USB. A quantidade de LEDs vem da placa: mudá-la por aqui exigiria
    // escrever a configuração, então quem quiser outro valor muda na BIOS ou no Polychrome.
    sealed class AsrockPolychrome : RgbDevice
    {
        const int Absent = 0x1E, MaxStrip = 100;
        static readonly string[] Names = { "12V 1", "12V 2", "ARGB 1", "ARGB 2", "Chipset", "Tampa traseira", "Placa", "ARGB 3 ou áudio" };

        readonly IHidPort hid;
        readonly byte[] pkt = new byte[65], reply;
        readonly List<int> zoneIds = new List<int>();
        readonly bool[] swap;        // por LED: ordem R, G em vez de G, R
        readonly byte[] last;
        readonly int streamLeds;

        public AsrockPolychrome(IHidPort hid, int inputLen, string name)
        {
            this.hid = hid;
            Name = name;
            Experimental = true;
            reply = new byte[Math.Max(65, inputLen)];

            var counts = new byte[8];
            Ask(2); Buffer.BlockCopy(reply, 5, counts, 0, 8);
            Ask(3); int swapBits = reply[5];
            Ask(1); int present = reply[5];
            var order = new List<bool>();
            int stream = 8;
            for (int z = 0; z < 8; z++)
            {
                if (counts[z] == Absent || (present >> z & 1) == 0) continue;
                if (counts[z] > MaxStrip) throw new IOException(L.T("a placa informou um número de LEDs inesperado"));
                bool argb = z == 2 || z == 3 || z == 7;
                Zones.Add(new Zone { Name = Names[z], LedCount = counts[z] });
                zoneIds.Add(z);
                stream += argb ? MaxStrip : counts[z];
                for (int i = 0; i < counts[z]; i++) order.Add((swapBits >> z & 1) != 0);
            }
            if (order.Count == 0) throw new IOException(L.T("a placa não informou nenhuma zona com luzes"));
            streamLeds = stream;
            swap = order.ToArray();
            Layout();
            last = new byte[Colors.Length];
        }

        byte[] Packet(int command)
        {
            Array.Clear(pkt, 0, pkt.Length);
            pkt[1] = (byte)command;      // pkt[0] é o número do relatório: sempre 0
            return pkt;
        }

        // Lê uma tabela de configuração (0x14 só lê). Os dados começam no byte 5 da resposta.
        void Ask(int table)
        {
            byte[] p = Packet(0x14);
            p[3] = (byte)table;
            hid.Write(p, 500);
            Array.Clear(reply, 0, reply.Length);
            if (hid.Read(reply, 1000) < 13) throw new IOException(L.T("a placa não respondeu"));
        }

        // A placa responde a cada pacote; ler mantém a fila vazia.
        void Exchange(byte[] p)
        {
            hid.Write(p, 500);
            hid.Read(reply, 200);
        }

        public override void Acquire()
        {
            foreach (int z in zoneIds)
            {
                byte[] p = Packet(0x10);
                p[3] = (byte)z;
                p[4] = 0x0F;             // cor direta, LED por LED
                p[8] = 0xE0; p[9] = 0xFF;
                Exchange(p);
            }
        }

        public override void Send(bool force)
        {
            bool changed = force;
            for (int i = 0; i < Colors.Length && !changed; i++) changed = Colors[i] != last[i];
            if (!changed) return;
            // Um só fluxo com todas as zonas seguidas: 18 LEDs no primeiro pacote e 19 nos outros.
            int led = 0;
            for (bool head = true; led < streamLeds; head = false)
            {
                byte[] p = Packet(0x10);
                p[3] = 0xFF;
                p[4] = (byte)(head ? 0xE3 : 0xE4);
                if (head) p[7] = 0xFF;
                p[64] = 0x65;
                int at = head ? 9 : 5;
                for (int n = head ? 18 : 19; n > 0 && led < streamLeds; n--, led++, at += 3)
                {
                    if (led >= LedCount) continue;   // sobra do fluxo: apagada
                    int c = 4 * led;
                    p[at] = Colors[swap[led] ? c : c + 1];
                    p[at + 1] = Colors[swap[led] ? c + 1 : c];
                    p[at + 2] = Colors[c + 2];
                }
                Exchange(p);
            }
            Buffer.BlockCopy(Colors, 0, last, 0, Colors.Length);
        }

        public override void Dispose() { hid.Dispose(); }
    }
}
