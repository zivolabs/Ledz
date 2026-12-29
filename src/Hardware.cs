// SPDX-License-Identifier: GPL-2.0-only
// Que peças o PC tem, para o telefone desenhar um parecido. Só lê o que o Windows já sabe.
using System;
using System.Runtime.InteropServices;

namespace Ledz
{
    static class Hardware
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool EnumDisplayDevicesW(string device, int index, ref DisplayDevice d, int flags);

        [DllImport("kernel32.dll")] static extern int GetSystemFirmwareTable(int provider, int table, byte[] buffer, int size);

        // Quem montou a placa de vídeo vem no fim do código PCI (SUBSYS_xxxxMMMM).
        static readonly string[] CardMakers = { "1EAE", "XFX", "1682", "XFX", "1043", "ASUS", "1462", "MSI", "1458", "Gigabyte", "1DA2", "Sapphire",
            "148C", "PowerColor", "1849", "ASRock", "19DA", "Zotac", "1569", "Palit", "196E", "PNY", "3842", "EVGA", "10B0", "Gainward" };

        public static string CardMaker(string id)
        {
            int at = id == null ? -1 : id.IndexOf("SUBSYS_", StringComparison.OrdinalIgnoreCase);
            if (at < 0 || id.Length < at + 15) return "";
            string code = id.Substring(at + 11, 4).ToUpperInvariant();
            for (int i = 0; i < CardMakers.Length; i += 2) if (CardMakers[i] == code) return CardMakers[i + 1];
            return "";
        }

        // Com vídeo no processador e uma placa separada, interessa a placa.
        public static int CardRank(string name)
        {
            string n = name.ToUpperInvariant();
            if (n.Contains("RTX") || n.Contains("GTX") || n.Contains("RADEON RX") || n.Contains("ARC(TM) A") || n.Contains("ARC(TM) B")) return 3;
            if (n.Contains("GEFORCE") || n.Contains("QUADRO")) return 2;
            return n.Contains("RADEON") || n.Contains("INTEL") ? 1 : 0;
        }

        static string gpu;           // não mudam com o PC ligado

        static int memory = -1;

        public static string Gpu
        {
            get
            {
                if (gpu != null) return gpu;
                string best = "";
                int rank = 0;
                var d = new DisplayDevice();
                d.Size = Marshal.SizeOf(typeof(DisplayDevice));
                for (int i = 0; i < 32 && EnumDisplayDevicesW(null, i, ref d, 0); i++)
                {
                    int r = CardRank(d.Text ?? "");
                    if (r <= rank) continue;
                    rank = r;
                    string name = d.Text.Replace("NVIDIA ", "").Replace("AMD ", "").Replace("(TM)", "").Replace("(R)", "").Trim();
                    best = (CardMaker(d.Id) + " " + name).Trim();
                }
                return gpu = best;
            }
        }

        public static string Motherboard
        {
            get
            {
                string m = Board.Maker, u = m.ToUpperInvariant();
                if (u.StartsWith("GIGABYTE")) m = "Gigabyte";
                else if (u.StartsWith("ASUS")) m = "ASUS";
                else if (u.StartsWith("MICRO-STAR")) m = "MSI";
                return (m + " " + Board.Model("")).Trim();
            }
        }

        // Quantos módulos de memória, ou 0 se a BIOS não disser.
        public static int MemorySticks
        {
            get
            {
                if (memory < 0)
                {
                    int n = 0;
                    const int Rsmb = 0x52534D42;
                    int size = GetSystemFirmwareTable(Rsmb, 0, null, 0);
                    if (size > 8 && size < 1 << 20)
                    {
                        var b = new byte[size];
                        if (GetSystemFirmwareTable(Rsmb, 0, b, size) == size) n = CountSticks(b, 8);
                    }
                    memory = n;
                }
                return memory;
            }
        }

        // Tabela SMBIOS: blocos { tipo, tamanho, ... } seguidos de textos terminados em dois zeros.
        // O tipo 17 é um encaixe de memória; tamanho 0 quer dizer vazio, e 0xFFFF, desconhecido.
        public static int CountSticks(byte[] b, int at)
        {
            int n = 0;
            while (at + 4 <= b.Length)
            {
                int len = b[at + 1];
                if (len < 4 || at + len > b.Length) break;
                if (b[at] == 17 && len >= 14)
                {
                    int mb = b[at + 12] | b[at + 13] << 8;
                    if (mb != 0 && mb != 0xFFFF) n++;
                }
                if (b[at] == 127) break;
                at += len;
                while (at + 1 < b.Length && (b[at] != 0 || b[at + 1] != 0)) at++;
                at += 2;
            }
            return n;
        }
    }
}
