// SPDX-License-Identifier: GPL-2.0-only
// Uma thread procura os aparelhos; cada aparelho tem a sua própria thread de
// envio, para um lento não atrasar os outros. Todas usam o mesmo relógio,
// então o efeito continua em sincronia.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ledz
{
    sealed class Engine
    {
        // Programas que disputam os mesmos aparelhos.
        static readonly string[] Rivals = { "SignalRgb", "OpenRGB", "RGBFusion", "LeveRGB" };
        // Programas dos fabricantes. Podem mudar as cores da placa deles, mas ficam sempre abertos
        // em segundo plano: aparecem no relatório de problemas em vez de pausar o ledz.
        static readonly string[] VendorApps = { "LightingService", "ArmouryCrate.Service", "ArmouryCrate", "AsrPolychromeRGB", "MSI.CentralServer", "MysticLight" };
        static readonly Light Dark = new Light { Effect = "off" };

        class Worker
        {
            public RgbDevice Device;
            public Thread Thread;
            public volatile bool Stop;
            public readonly AutoResetEvent Wake = new AutoResetEvent(false);
        }

        // Pedido de teste de uma zona. Não muda depois de criado.
        class ZoneTest
        {
            public string Device, Zone;
            public DateTime Until;
            public int Led;          // diferente de 0: contagem de LEDs (ver PaintProbe)
        }

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object workersGate = new object();
        readonly List<Worker> workers = new List<Worker>();
        readonly bool simulate;
        volatile Settings current;   // cópia que não muda; trocada inteira a cada ajuste
        volatile ZoneTest test, probeShown;
        volatile bool stopping, rescan, locked, failed, deviceHint, nightOff;
        const double FadeSeconds = 0.6;
        Thread thread;

        public event Action<string, bool> StatusChanged;      // texto, tudo certo
        public event Action<List<RgbDevice>> DevicesChanged;

        public int Errors;
        public string LastError = "";

        public Engine(Settings s, bool simulate) { current = s.Clone(); this.simulate = simulate; }

        public void Start()
        {
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Start();
        }

        public void Update(Settings s)
        {
            current = s.Clone();
            WakeAll();
        }

        // Bloqueio do Windows: as luzes só apagam se a opção estiver ligada.
        public void SetLocked(bool value) { locked = value; WakeAll(); }

        // Horário noturno: apaga as luzes sem mudar os ajustes.
        public void SetNightOff(bool value) { if (nightOff == value) return; nightOff = value; WakeAll(); }

        // Acende só uma zona por alguns segundos.
        public void TestZone(string device, string zone)
        {
            test = new ZoneTest { Device = device, Zone = zone, Until = DateTime.UtcNow.AddSeconds(10) };
            WakeAll();
        }

        // Contagem de LEDs: reabre a placa com a fita no tamanho máximo e acende o LED pedido.
        // Vale até EndProbe. O resultado serve para perguntar ProbeReady.
        public object ProbeZone(string device, string zone, int led)
        {
            ZoneTest old = test;
            var t = new ZoneTest { Device = device, Zone = zone, Led = led, Until = DateTime.MaxValue };
            test = t;
            WakeAll();
            if (old == null || old.Led == 0 || old.Device != device || old.Zone != zone) Rescan();
            return t;
        }

        // A luz deste pedido já foi mandada para a placa?
        public bool ProbeReady(object probe) { return probe != null && ReferenceEquals(probeShown, probe); }

        public void EndProbe()
        {
            test = null;
            probeShown = null;
            Rescan();                // volta ao tamanho guardado
            WakeAll();
        }

        public void Rescan() { rescan = true; wake.Set(); }

        // O Windows avisou que algum aparelho USB entrou ou saiu.
        public void DeviceEvent() { deviceHint = true; wake.Set(); }

        public void Stop()
        {
            stopping = true;
            WakeAll();
            if (thread != null) thread.Join(8000);
        }

        void WakeAll()
        {
            wake.Set();
            lock (workersGate) foreach (Worker w in workers) w.Wake.Set();
        }

        void Report(string text, bool ok)
        {
            var h = StatusChanged;
            if (h != null) h(text, ok);
        }

        void Fail(string text)
        {
            Interlocked.Increment(ref Errors);
            LastError = text;
            Report(text, false);
        }

        void Publish(List<RgbDevice> list)
        {
            var h = DevicesChanged;
            if (h != null) h(list);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ProcessEntry
        {
            public int Size, Usage, ProcessId;
            public IntPtr HeapId;
            public int ModuleId, Threads, ParentId, BasePriority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool Process32First(IntPtr snap, ref ProcessEntry e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool Process32Next(IntPtr snap, ref ProcessEntry e);
        [DllImport("kernel32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool CloseHandle(IntPtr h);

        // Uma só leitura da lista de processos, só com os nomes. Process.GetProcessesByName
        // lê a lista inteira, com detalhes, a cada nome procurado.
        static string FindRival()
        {
            HashSet<string> names = RunningNames();
            foreach (string rival in Rivals)
                if (names.Contains(rival.ToLowerInvariant())) return rival;
            return null;
        }

        // Todos os que estão abertos, para o relatório de problemas.
        public static List<string> OpenRivals()
        {
            HashSet<string> names = RunningNames();
            var open = new List<string>();
            foreach (string[] apps in new[] { Rivals, VendorApps })
                foreach (string app in apps)
                    if (names.Contains(app.ToLowerInvariant())) open.Add(app);
            return open;
        }

        // Nomes dos programas abertos, em minúsculas e sem ".exe".
        public static HashSet<string> RunningNames()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) return names;
            try
            {
                var entry = new ProcessEntry();
                entry.Size = Marshal.SizeOf(typeof(ProcessEntry));
                for (bool ok = Process32First(snap, ref entry); ok; ok = Process32Next(snap, ref entry))
                    names.Add(Path.GetFileNameWithoutExtension(entry.ExeFile).ToLowerInvariant());
            }
            finally { CloseHandle(snap); }
            return names;
        }

        void CloseAll()
        {
            Worker[] old;
            lock (workersGate)
            {
                old = workers.ToArray();
                workers.Clear();
            }
            foreach (Worker w in old) { w.Stop = true; w.Wake.Set(); }
            foreach (Worker w in old)
            {
                w.Thread.Join(3000);
                w.Device.Dispose();
            }
        }

        void OpenAll()
        {
            CloseAll();
            failed = false;
            Settings s = current;
            ZoneTest p = test;
            if (p != null && p.Led != 0)
            {
                // Só nesta abertura: os ajustes guardados não mudam. O aparelho limita ao seu máximo.
                s = s.Clone();
                s.Sizes[p.Device + "/" + p.Zone] = int.MaxValue;
            }
            var errors = new List<string>();
            List<RgbDevice> devices = Devices.Open(s, simulate, errors);
            foreach (RgbDevice d in devices) d.PlaceLeds(s);
            Publish(devices);

            // As placas que esperam a pessoa aceitar não têm thread nem contam como aparelhos.
            var ready = new List<RgbDevice>();
            WaitingDevice waiting = null;
            foreach (RgbDevice d in devices)
            {
                var w = d as WaitingDevice;
                if (w == null) ready.Add(d);
                else if (waiting == null || w.Problem != null) waiting = w;
            }

            if (errors.Count > 0)
            {
                Fail(string.Join("; ", errors));
                failed = true;
            }
            else if (waiting != null && waiting.Problem != null) Fail(waiting.Name + ": " + waiting.Problem);
            else if (ready.Count == 0 && waiting != null)
                Report(waiting.Supported ? L.T("Placa em teste: ligue em Dispositivos") : L.T("Placa ainda sem suporte"), false);
            else if (ready.Count == 0) Report(L.T("Nenhum aparelho compatível encontrado"), false);
            else
            {
                int leds = 0;
                foreach (RgbDevice d in ready) leds += d.LedCount;
                Report(L.F(ready.Count == 1 ? "{0} aparelho, {1} LEDs" : "{0} aparelhos, {1} LEDs", ready.Count, leds), true);
            }

            foreach (RgbDevice d in ready)
            {
                var w = new Worker { Device = d };
                w.Thread = new Thread(delegate () { Drive(w); });
                w.Thread.IsBackground = true;
                lock (workersGate) workers.Add(w);
                w.Thread.Start();
            }
        }

        void Run()
        {
            string signature = null, rival = null;
            DateTime nextRival = DateTime.MinValue, nextScan = DateTime.MinValue, retryAt = DateTime.MaxValue, hintAt = DateTime.MaxValue;

            while (!stopping)
            {
                DateTime now = DateTime.UtcNow;
                if (deviceHint)
                {
                    // Espera o Windows terminar de instalar o aparelho antes de procurar.
                    deviceHint = false;
                    hintAt = now.AddSeconds(1.5);
                }
                if (rescan || now >= nextRival)
                {
                    nextRival = now.AddSeconds(5);
                    string found = simulate ? null : FindRival();
                    if (found != null && (rescan || rival != found))
                    {
                        CloseAll();
                        Publish(new List<RgbDevice>());
                        Report(L.F("Pausado: feche o {0}, que usa os mesmos aparelhos", found), false);
                        signature = null;
                    }
                    if (found == null && rival != null) nextScan = now;
                    rival = found;
                }
                if (rival != null) rescan = false;
                else if (rescan || now >= nextScan || now >= hintAt || now >= retryAt)
                {
                    // Sem aviso do Windows, confere a lista de aparelhos só a cada 30 s.
                    nextScan = now.AddSeconds(30);
                    hintAt = DateTime.MaxValue;
                    string sig = Devices.Signature(simulate);
                    if (rescan || sig != signature || now >= retryAt)
                    {
                        signature = sig;
                        retryAt = DateTime.MaxValue;
                        OpenAll();
                    }
                    rescan = false;
                }
                if (failed && retryAt == DateTime.MaxValue) retryAt = DateTime.UtcNow.AddSeconds(15);

                // Tela e som só são lidos se um aparelho ligado estiver usando.
                Settings s = current;
                bool screen = false, audio = false;
                if (!(locked && s.OffWhenLocked) && !nightOff)
                    lock (workersGate)
                        foreach (Worker w in workers)
                        {
                            if (w.Device.Failed || !s.IsEnabled(w.Device.Name)) continue;
                            EffectInfo e = Effects.Find(s.LightFor(w.Device.Name).Effect);
                            string id = e != null ? e.Root : null; // um efeito editado usa a fonte do original
                            screen |= id == "screen" || id == "screenvivid";
                            audio |= id == "audio" || id == "audiobars" || id == "bass" || id == "vumeter" || id == "audiowave";
                        }
                Live.Use(screen, audio);

                wake.WaitOne(1000);
            }
            Live.Use(false, false);
            CloseAll();
        }

        // Laço de um aparelho. Parado, só reenvia a cada 5 s ou quando algo muda.
        void Drive(Worker w)
        {
            RgbDevice d = w.Device;
            Settings last = null;
            ZoneTest lastTest = null;
            bool active = false, lastDark = false;
            DateTime lastSend = DateTime.MinValue;
            // Transição: ao trocar de efeito, mistura o antigo com o novo por 0,6 s.
            Light shown = null, from = null;
            string shownLook = null;
            double fadeStart = 0;
            byte[] fadeBuf = new byte[d.Colors.Length];
            var frame = new Stopwatch();
            try
            {
                while (!stopping && !w.Stop)
                {
                    Settings s = current;
                    if (!s.IsEnabled(d.Name))
                    {
                        // Desligado no ledz: devolve o controle ao aparelho.
                        if (active) { d.Release(); active = false; }
                        w.Wake.WaitOne(5000);
                        continue;
                    }
                    if (!active) { d.Acquire(); active = true; last = null; }

                    frame.Restart();
                    DateTime now = DateTime.UtcNow;
                    ZoneTest t = test;
                    if (t != null && (t.Device != d.Name || now >= t.Until)) t = null;
                    bool dark = t == null && ((locked && s.OffWhenLocked) || nightOff);
                    Light light = dark ? Dark : s.LightFor(d.Name);
                    bool wasFading = from != null;
                    if (!ReferenceEquals(light, shown))
                    {
                        string look = light.Pack();
                        if (shownLook != null && look != shownLook && t == null) { from = shown; fadeStart = Effects.Now; }
                        shown = light;
                        shownLook = look;
                    }
                    double fade = from == null ? 1 : (Effects.Now - fadeStart) / FadeSeconds;
                    if (fade >= 1) from = null;
                    bool fadeEnded = wasFading && from == null; // manda o quadro final mesmo em efeito parado
                    bool animated = t == null && (from != null || Effects.IsAnimated(light.Effect));

                    if (!ReferenceEquals(s, last)) d.PlaceLeds(s);
                    bool force = !ReferenceEquals(s, last) || t != lastTest || dark != lastDark || (now - lastSend).TotalSeconds >= 5 || fadeEnded;
                    if (animated || force)
                    {
                        bool probed = false;
                        if (t != null && t.Led != 0) probed = d.PaintProbe(t.Zone, t.Led);
                        else if (t != null) d.PaintTest(t.Zone);
                        else
                        {
                            double now2 = Effects.Now;
                            Effects.Render(light, now2, d.LedX, d.LedY, d.Colors, 0, d.Index);
                            if (from != null)
                            {
                                if (fadeBuf.Length != d.Colors.Length) fadeBuf = new byte[d.Colors.Length];
                                Effects.Render(from, now2, d.LedX, d.LedY, fadeBuf, 0, d.Index);
                                double k = fade * fade * (3 - 2 * fade);
                                for (int i = 0; i < fadeBuf.Length; i++)
                                    d.Colors[i] = (byte)(fadeBuf[i] + (d.Colors[i] - fadeBuf[i]) * k + 0.5);
                            }
                        }
                        // Parado, manda tudo a cada mudança; animado, o próximo quadro completa o que faltar.
                        bool full = !animated || last == null || t != lastTest || (now - lastSend).TotalSeconds >= 5;
                        d.Send(full);
                        if (probed) probeShown = t;
                        if (full) lastSend = now;
                        d.Frames++;
                        last = s;
                        lastTest = t;
                        lastDark = dark;
                    }

                    // Desconta o tempo gasto no envio para manter o ritmo pedido.
                    int wait = animated ? Math.Max(1, 1000 / s.Fps - (int)frame.ElapsedMilliseconds) : t != null ? 250 : 1000;
                    w.Wake.WaitOne(wait);
                }
            }
            catch (Exception e)
            {
                if (w.Stop || stopping) return;
                d.Failed = true;
                if (!d.Experimental) failed = true; // placa em teste: não insiste sozinho
                Fail(d.Name + ": " + e.Message);
                wake.Set();
            }
        }
    }
}
