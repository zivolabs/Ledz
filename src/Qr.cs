// SPDX-License-Identifier: GPL-2.0-only
// Código QR de um tamanho só: versão 4 (33 x 33), correção L, até 78 letras. Chega para o
// endereço do telefone e dispensa as tabelas dos outros tamanhos.
using System;
using System.Text;

namespace Ledz
{
    static class Qr
    {
        public const int Size = 33, MaxText = 78;
        const int Data = 80, Check = 20;

        static int Mul(int a, int b)
        {
            int r = 0;
            for (; b > 0; b >>= 1) { if ((b & 1) != 0) r ^= a; a <<= 1; if (a > 255) a ^= 0x11D; }
            return r;
        }

        // Dados e, no fim, a correção Reed-Solomon.
        static byte[] Words(string text)
        {
            byte[] t = Encoding.ASCII.GetBytes(text);
            if (t.Length > MaxText) throw new ArgumentException("text");
            var w = new byte[Data + Check];
            w[0] = (byte)(0x40 | t.Length >> 4);                 // modo de bytes e quantidade
            w[1] = (byte)(t.Length << 4);
            for (int i = 0; i < t.Length; i++) { w[i + 1] |= (byte)(t[i] >> 4); w[i + 2] = (byte)(t[i] << 4); }
            for (int i = t.Length + 2, k = 0; i < Data; i++, k++) w[i] = (byte)(k % 2 == 0 ? 0xEC : 0x11);

            var gen = new int[Check + 1];
            gen[0] = 1;
            for (int i = 0, root = 1; i < Check; i++, root = Mul(root, 2))
                for (int j = i + 1; j > 0; j--) gen[j] ^= Mul(gen[j - 1], root);
            var rest = new int[Data + Check];
            for (int i = 0; i < Data; i++) rest[i] = w[i];
            for (int i = 0; i < Data; i++)
            {
                int f = rest[i];
                for (int j = 0; j <= Check; j++) rest[i + j] ^= Mul(gen[j], f);
            }
            for (int i = 0; i < Check; i++) w[Data + i] = (byte)rest[Data + i];
            return w;
        }

        // [linha, coluna], verdadeiro = escuro.
        public static bool[,] Make(string text)
        {
            const int n = Size;
            var m = new bool[n, n];
            var used = new bool[n, n];
            foreach (int[] c in new[] { new[] { 3, 3 }, new[] { 3, n - 4 }, new[] { n - 4, 3 } })
                for (int r = -4; r <= 4; r++)
                    for (int k = -4; k <= 4; k++)
                    {
                        int y = c[0] + r, x = c[1] + k, d = Math.Max(Math.Abs(r), Math.Abs(k));
                        if (y < 0 || x < 0 || y >= n || x >= n) continue;
                        used[y, x] = true;
                        m[y, x] = d != 2 && d != 4;
                    }
            for (int r = -2; r <= 2; r++)
                for (int k = -2; k <= 2; k++) { used[26 + r, 26 + k] = true; m[26 + r, 26 + k] = Math.Max(Math.Abs(r), Math.Abs(k)) != 1; }
            for (int i = 8; i < n - 8; i++) { used[6, i] = used[i, 6] = true; m[6, i] = m[i, 6] = i % 2 == 0; }

            const string format = "111011111000100";             // correção L, máscara 0
            for (int i = 0; i < 15; i++)
            {
                bool on = format[i] == '1';
                int y1 = i < 8 ? 8 : i == 8 ? 7 : 14 - i, x1 = i < 6 ? i : i == 6 ? 7 : 8;
                int y2 = i < 7 ? n - 1 - i : 8, x2 = i < 7 ? 8 : n - 15 + i;
                m[y1, x1] = m[y2, x2] = on;
                used[y1, x1] = used[y2, x2] = true;
            }
            m[n - 8, 8] = used[n - 8, 8] = true;

            byte[] w = Words(text);
            int bit = 0;
            bool up = true;
            for (int col = n - 1; col > 0; col -= 2, up = !up)
            {
                if (col == 6) col--;                             // coluna dos traços
                for (int s = 0; s < n; s++)
                    for (int k = 0; k < 2; k++)
                    {
                        int y = up ? n - 1 - s : s, x = col - k;
                        if (used[y, x]) continue;
                        bool on = bit < w.Length * 8 && (w[bit >> 3] >> (7 - (bit & 7)) & 1) != 0;
                        bit++;
                        m[y, x] = on ^ (y + x) % 2 == 0;
                    }
            }
            return m;
        }
    }
}
