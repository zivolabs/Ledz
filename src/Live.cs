// SPDX-License-Identifier: GPL-2.0-only
// Fontes ao vivo: cores da tela e som do PC. Cada uma só roda enquanto um
// efeito ativo precisa dela. Nada é gravado nem enviado para fora do PC.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ledz
{
    static class Live
    {
        public const int W = 32, H = 18, BandCount = 16;
        public static volatile bool ScreenOn, AudioOn;
        public static volatile string AudioError;

        static readonly float[] screen = new float[W * H * 3];
        static readonly float[] bands = new float[BandCount];
        static Thread screenThread, audioThread;

        // Chamado pelo motor: liga ou desliga cada fonte.
        public static void Use(bool wantScreen, bool wantAudio)
        {
            ScreenOn = wantScreen;
            AudioOn = wantAudio;
            if (wantScreen && (screenThread == null || !screenThread.IsAlive)) screenThread = Begin(ScreenLoop);
            if (wantAudio && (audioThread == null || !audioThread.IsAlive)) audioThread = Begin(AudioLoop);
        }

        static Thread Begin(ThreadStart body)
        {
            var t = new Thread(body);
            t.IsBackground = true;
            t.Start();
            return t;
        }

        public static void ScreenColor(float x, float y, out double r, out double g, out double b)
        {
            int px = Math.Max(0, Math.Min(W - 1, (int)(x * W))), py = Math.Max(0, Math.Min(H - 1, (int)(y * H)));
            int o = 3 * (py * W + px);
            r = screen[o]; g = screen[o + 1]; b = screen[o + 2];
        }

        // Intensidade do som (0 a 1): graves à esquerda, agudos à direita.
        public static double Band(float x)
        {
            double p = Math.Max(0, Math.Min(1, x)) * (BandCount - 1);
            int i = Math.Min(BandCount - 2, (int)p);
            return bands[i] + (bands[i + 1] - bands[i]) * (p - i);
        }

        // Média das três faixas mais graves.
        public static double Bass() { return (bands[0] + bands[1] + bands[2]) / 3; }

        // Volume geral: média de todas as faixas, puxada para cima para a barra se mexer.
        public static double Volume()
        {
            double sum = 0;
            for (int i = 0; i < BandCount; i++) sum += bands[i];
            return Math.Min(1, sum / BandCount * 1.4);
        }

        // ---------------------------------------------------------- tela

        static void ScreenLoop()
        {
            var raw = new byte[W * H * 4];
            var area = new Rectangle(0, 0, W, H);
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppRgb))
            using (Graphics g = Graphics.FromImage(bmp)) // um só, em vez de um novo a cada captura
            {
                while (ScreenOn)
                {
                    try
                    {
                        {
                            IntPtr dst = g.GetHdc(), src = GetDC(IntPtr.Zero);
                            try
                            {
                                SetStretchBltMode(dst, 4); // HALFTONE: média das cores de cada área
                                StretchBlt(dst, 0, 0, W, H, src, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0x00CC0020);
                            }
                            finally { ReleaseDC(IntPtr.Zero, src); g.ReleaseHdc(dst); }
                        }
                        BitmapData d = bmp.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        try { Marshal.Copy(d.Scan0, raw, 0, raw.Length); }
                        finally { bmp.UnlockBits(d); }
                        for (int i = 0; i < W * H; i++)
                            for (int c = 0; c < 3; c++)
                                screen[3 * i + c] += (raw[4 * i + 2 - c] - screen[3 * i + c]) * 0.45f; // suaviza
                    }
                    catch { } // por exemplo, na tela de bloqueio
                    Thread.Sleep(66);
                }
            }
            Array.Clear(screen, 0, screen.Length);
        }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int op);

        // ----------------------------------------------------------- som

        const int N = 1024;

        static void AudioLoop()
        {
            while (AudioOn)
            {
                try { AudioError = null; Capture(); }
                catch (Exception e) { AudioError = e.Message; }
                Array.Clear(bands, 0, bands.Length);
                for (int i = 0; i < 20 && AudioOn; i++) Thread.Sleep(100);
            }
        }

        static void Capture()
        {
            object en = null, client = null, cap = null;
            IMMDevice dev = null;
            IntPtr fmt = IntPtr.Zero;
            bool started = false;
            try
            {
                en = new MMDeviceEnumerator();
                Check(((IMMDeviceEnumerator)en).GetDefaultAudioEndpoint(0, 0, out dev));
                Guid id = typeof(IAudioClient).GUID;
                Check(dev.Activate(ref id, 23, IntPtr.Zero, out client));
                var ac = (IAudioClient)client;
                Check(ac.GetMixFormat(out fmt));
                int channels = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), bits = Marshal.ReadInt16(fmt, 14);
                if (bits != 32 || channels < 1) throw new NotSupportedException(L.T("formato de som não suportado"));
                Check(ac.Initialize(0, 0x00020000, 2000000, 0, fmt, IntPtr.Zero)); // LOOPBACK
                id = typeof(IAudioCaptureClient).GUID;
                Check(ac.GetService(ref id, out cap));
                var cc = (IAudioCaptureClient)cap;
                Check(ac.Start());
                started = true;

                var ring = new float[N];
                int pos = 0;
                var block = new float[0];
                while (AudioOn)
                {
                    Thread.Sleep(25);
                    uint frames;
                    bool any = false;
                    Check(cc.GetNextPacketSize(out frames));
                    while (frames > 0)
                    {
                        IntPtr data;
                        uint flags;
                        long p1, p2;
                        Check(cc.GetBuffer(out data, out frames, out flags, out p1, out p2));
                        int count = (int)frames * channels;
                        if (block.Length < count) block = new float[count];
                        bool silent = (flags & 2) != 0;
                        if (!silent) Marshal.Copy(data, block, 0, count);
                        Check(cc.ReleaseBuffer(frames));
                        for (int f = 0; f < frames; f++)
                        {
                            float sum = 0;
                            if (!silent) for (int c = 0; c < channels; c++) sum += block[f * channels + c];
                            ring[pos] = sum / channels;
                            pos = (pos + 1) % N;
                        }
                        any = true;
                        Check(cc.GetNextPacketSize(out frames));
                    }
                    // Sem som tocando o Windows não manda nada: deixa as luzes caírem.
                    if (!any) for (int i = 0; i < bands.Length; i++) bands[i] *= 0.82f;
                    else Analyze(ring, pos, rate, bands);
                }
            }
            finally
            {
                if (started) ((IAudioClient)client).Stop();
                if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
                if (cap != null) Marshal.ReleaseComObject(cap);
                if (client != null) Marshal.ReleaseComObject(client);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        // Divide o som em faixas de 50 Hz a 12 kHz.
        // Tabelas calculadas uma vez: janela, senos e cossenos da FFT e limites de cada faixa.
        // Antes, cada análise (40 por segundo) criava 16 KB de memória nova e recalculava tudo.
        static readonly double[] window = MakeWindow();
        static readonly double[] cosT = new double[N / 2], sinT = new double[N / 2];
        static readonly int[] bandLo = new int[BandCount], bandHi = new int[BandCount];
        static int bandRate;
        [ThreadStatic] static double[] workRe, workIm;

        static Live()
        {
            for (int k = 0; k < N / 2; k++) { cosT[k] = Math.Cos(-2 * Math.PI * k / N); sinT[k] = Math.Sin(-2 * Math.PI * k / N); }
        }

        static double[] MakeWindow()
        {
            var w = new double[N];
            for (int i = 0; i < N; i++) w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
            return w;
        }

        static void BandLimits(int rate)
        {
            if (bandRate == rate) return;
            for (int b = 0; b < BandCount; b++)
            {
                double from = 50 * Math.Pow(240, (double)b / BandCount), to = 50 * Math.Pow(240, (b + 1.0) / BandCount);
                bandLo[b] = Math.Max(1, (int)(from * N / rate));
                bandHi[b] = Math.Min(N / 2 - 1, Math.Max(bandLo[b], (int)(to * N / rate)));
            }
            bandRate = rate;
        }

        public static void Analyze(float[] ring, int pos, int rate, float[] result)
        {
            double[] re = workRe ?? (workRe = new double[N]);
            double[] im = workIm ?? (workIm = new double[N]);
            for (int i = 0; i < N; i++) { re[i] = ring[(pos + i) & (N - 1)] * window[i]; im[i] = 0; }
            Fft(re, im);
            BandLimits(rate);
            for (int b = 0; b < BandCount; b++)
            {
                double peak2 = 0; // compara o quadrado e tira a raiz uma vez só
                for (int i = bandLo[b]; i <= bandHi[b]; i++) peak2 = Math.Max(peak2, re[i] * re[i] + im[i] * im[i]);
                double peak = Math.Sqrt(peak2) * 4 / N;
                double level = Math.Max(0, Math.Min(1, (20 * Math.Log10(peak + 1e-9) + 55) / 45));
                result[b] = (float)(level > result[b] ? result[b] + (level - result[b]) * 0.7 : Math.Max(level, result[b] * 0.86));
            }
        }

        static void Fft(double[] re, double[] im)
        {
            for (int i = 1, j = 0; i < N; i++)
            {
                int bit = N >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; }
            }
            for (int len = 2; len <= N; len <<= 1)
            {
                int step = N / len;
                for (int k = 0; k < len / 2; k++)
                {
                    double wr = cosT[k * step], wi = sinT[k * step];
                    for (int i = k; i < N; i += len)
                    {
                        int j = i + len / 2;
                        double xr = re[j] * wr - im[j] * wi, xi = re[j] * wi + im[j] * wr;
                        re[j] = re[i] - xr; im[j] = im[i] - xi;
                        re[i] += xr; im[i] += xi;
                    }
                }
            }
        }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int share, int flags, long duration, long period, IntPtr fmt, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint n);
            [PreserveSig] int GetStreamLatency(out long n);
            [PreserveSig] int GetCurrentPadding(out uint n);
            [PreserveSig] int IsFormatSupported(int share, IntPtr fmt, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr fmt);
            [PreserveSig] int GetDevicePeriod(out long a, out long b);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out long pos, out long qpc);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
    }
}
