// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
using Microsoft.Win32;

[assembly: AssemblyTitle("ledz")]
[assembly: AssemblyProduct("ledz")]
[assembly: AssemblyVersion("2.2.1.0")]
[assembly: AssemblyInformationalVersion("2.2.1")]

namespace Ledz
{
    static class Program
    {
        // Anota o erro em %LOCALAPPDATA%\ledz\erros.log (no máximo ~64 KB, recomeça depois).
        static void LogCrash(Exception e)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ledz");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "erros.log");
                if (File.Exists(file) && new FileInfo(file).Length > 65536) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + Application.ProductVersion + "\r\n" + e + "\r\n\r\n");
            }
            catch { } // anotar o erro nunca pode causar outro
        }

        [STAThread]
        static void Main(string[] args)
        {
            string config = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ledz", "settings.ini");
            int page = 0, testSeconds = 0;
            bool simulate = false, background = false, uninstall = false, install = false, update = false;
            string snapshot = null, report = null, effect = null;
            if (args.Length == 1 && args[0] == "--firewall") { Environment.ExitCode = Firewall.Write(); return; }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                bool hasNext = i + 1 < args.Length;
                if (a == "--config" && hasNext) config = args[++i];
                else if (a == "--page" && hasNext) int.TryParse(args[++i], out page);
                else if (a == "--effect" && hasNext) effect = args[++i];
                else if (a == "--snapshot" && hasNext) snapshot = args[++i];
                else if (a == "--simulate") simulate = true;
                else if (a == "--test" && i + 2 < args.Length) { int.TryParse(args[++i], out testSeconds); report = args[++i]; }
                else if (a == "--background") background = true;
                else if (a == "--install") install = true;
                else if (a == "--update") update = true;
                else if (a == "--uninstall") uninstall = true;
                else if (a == "--wait" && hasNext)
                {
                    // Depois de instalar: espera a cópia anterior fechar.
                    int pid;
                    if (int.TryParse(args[++i], out pid))
                        try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(15000); } catch (ArgumentException) { }
                }
            }

            L.Init(config);
            string id = "ledz-" + Path.GetFullPath(config).ToLowerInvariant().GetHashCode().ToString("X");
            if (uninstall)
            {
                Uninstall(id);
                return;
            }
            if (install)
            {
                // Mesma instalação do botão, sem janela. Fecha a cópia aberta para poder trocar o arquivo.
                try
                {
                    CloseRunning(id);
                    if (!Installer.RunningInstalled) Installer.Install();
                }
                catch (Exception e) { Console.Error.WriteLine(e.Message); Environment.ExitCode = 1; }
                return;
            }
            if (snapshot == null && report == null && !simulate && OfferUpdate(id)) return;

            bool first;
            using (var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-exit"))
            using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-show", out first))
            {
                if (!first)
                {
                    // Já está aberto: pede para a outra cópia mostrar a janela. Aberto pelo
                    // início do Windows, só sai, sem abrir janela nenhuma.
                    if (!background) showSignal.Set();
                    return;
                }

                Settings s = Settings.Load(config);
                Updater.CleanupOld();
                if (update)
                {
                    try
                    {
                        UpdateInfo u = Updater.Find(s.UpdateSource);
                        if (u != null) Updater.Apply(Updater.Download(u), "--background --config \"" + config + "\"" + (simulate ? " --simulate" : ""));
                        Console.WriteLine(u == null ? "sem atualização" : "atualizado para " + Updater.Show(u.Version));
                    }
                    catch (Exception e) { Console.Error.WriteLine(e.Message); Environment.ExitCode = 1; }
                    return;
                }
                if (effect != null && Effects.Find(effect) != null) { s.Main.Effect = effect; s.Overrides.Clear(); }
                if (report != null)
                {
                    RunTest(s, simulate, testSeconds, report);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // Um erro inesperado fica anotado num arquivo, em vez de sumir sem rastro
                // (o ledz roda quase sempre sem janela).
                Application.ThreadException += delegate (object o, ThreadExceptionEventArgs e) { LogCrash(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate (object o, UnhandledExceptionEventArgs e) { LogCrash(e.ExceptionObject as Exception); };

                var form = new MainForm(s, snapshot, simulate);
                var ctx = new ApplicationContext();
                form.FormClosed += delegate { ctx.ExitThread(); };
                form.Boot(page);

                var listener = new Thread(delegate ()
                {
                    while (true)
                    {
                        try
                        {
                            bool show = WaitHandle.WaitAny(new WaitHandle[] { showSignal, exitSignal }) == 0;
                            form.BeginInvoke(show ? new Action(form.ShowWindow) : new Action(form.ExitApp));
                        }
                        catch { return; } // a janela já fechou
                    }
                });
                listener.IsBackground = true;
                listener.Start();

                if (background) form.GoBackground(false);
                else form.ShowWindow();
                Application.Run(ctx);
            }
        }

        // Pede para a cópia aberta sair do jeito normal (devolvendo as cores do teclado) e espera.
        static void CloseRunning(string id)
        {
            EventWaitHandle exit;
            if (!EventWaitHandle.TryOpenExisting(id + "-exit", out exit)) return;
            using (exit) exit.Set();
            for (int i = 0; i < 100; i++)
            {
                EventWaitHandle show;
                if (!EventWaitHandle.TryOpenExisting(id + "-show", out show)) break;
                show.Dispose();
                Thread.Sleep(100);
            }
            Thread.Sleep(300);
        }

        // Aberto de fora da instalação e mais novo que a cópia instalada: oferece atualizar.
        static bool OfferUpdate(string id)
        {
            Version installed = Installer.InstalledVersion(), mine = typeof(Program).Assembly.GetName().Version;
            if (Installer.RunningInstalled || installed == null || installed >= mine) return false;
            if (MessageBox.Show(L.F("Atualizar o ledz instalado da versão {0} para a {1}?\n\nSeus ajustes e perfis continuam.", Updater.Show(installed), Updater.Show(mine)), "ledz", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            try
            {
                CloseRunning(id);
                Installer.Install();
                Process.Start(Installer.TargetExe).Dispose();
            }
            catch (Exception e) { MessageBox.Show(L.F("Não deu certo: {0}", e.Message), "ledz"); }
            return true;
        }

        static void Uninstall(string id)
        {
            if (MessageBox.Show(L.T("Desinstalar o ledz deste computador? Seus ajustes e perfis serão mantidos."), "ledz",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                // Fecha a cópia aberta do jeito normal, para devolver as cores do teclado.
                CloseRunning(id);
                Installer.Uninstall();
                MessageBox.Show(L.T("O ledz foi desinstalado."), "ledz");
                Installer.DeleteExe();
            }
            catch (Exception e) { MessageBox.Show(L.F("Não deu certo: {0}", e.Message), "ledz"); }
        }

        // --test segundos arquivo: roda sem janela e grava um resumo.
        static void RunTest(Settings s, bool simulate, int seconds, string file)
        {
            var log = new StringBuilder();
            var devices = new List<RgbDevice>();
            var engine = new Engine(s, simulate);
            engine.StatusChanged += delegate (string text, bool ok) { lock (log) log.AppendLine((ok ? "ok: " : "aviso: ") + text); };
            engine.DevicesChanged += delegate (List<RgbDevice> list)
            {
                lock (log) devices = list;
                lock (log)
                    foreach (RgbDevice d in list)
                        foreach (Zone z in d.Zones) log.AppendLine("  " + d.Name + " / " + z.Name + ": " + z.LedCount);
            };
            engine.Start();
            Thread.Sleep(1500);
            foreach (RgbDevice d in devices) d.Frames = 0;
            TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            Thread.Sleep(seconds * 1000);
            double sec = clock.Elapsed.TotalSeconds;
            Process me = Process.GetCurrentProcess();
            lock (log)
                foreach (RgbDevice d in devices) log.AppendFormat("{0}: {1:0.0} quadros/s{2}\r\n", d.Name, d.Frames / sec, s.IsEnabled(d.Name) ? "" : " (desligado)");
            lock (log)
                log.AppendFormat("CPU total: {0:0.00}%; memória privada: {1:0.0} MB; erros: {2} {3}\r\n",
                    (me.TotalProcessorTime - cpu).TotalSeconds / sec / Environment.ProcessorCount * 100,
                    me.PrivateMemorySize64 / 1048576.0, engine.Errors, engine.LastError);
            lock (log) log.AppendLine("som: " + (Live.AudioError ?? "sem erro"));
            engine.Stop();
            lock (log) File.WriteAllText(file, log.ToString(), Encoding.UTF8);
        }
    }

    partial class MainForm : Form
    {
        readonly Settings settings;
        readonly Engine engine;
        readonly string snapshotDir;
        readonly bool simulateMode;

        // Atualizações
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        readonly Panel banner;
        readonly Label bannerText;
        UpdateInfo pendingUpdate;
        string updateError;
        DateTime lastCheck = DateTime.MinValue;
        bool checking, downloading, bannerDismissed, manualCheck;
        Label updateLabel;
        UiButton updateButton, install, bannerUpdate, bannerLater;
        readonly Panel sidebar, content;
        static readonly string[] NavNames = { "Efeitos", "Layout", "Dispositivos", "Perfis", "Configurações" };
        readonly List<NavButton> navs = new List<NavButton>();
        readonly List<Control> pages = new List<Control>();
        readonly Label statusLabel, usageLabel;
        readonly System.Windows.Forms.Timer animTimer, usageTimer, saveTimer;
        readonly Icon appIcon;
        NotifyIcon tray;
        bool exiting;
        int currentPage;

        // As páginas só existem com a janela aberta. Rodando escondido, sobra o motor.
        bool built;
        List<RgbDevice> lastDevices = new List<RgbDevice>();
        string lastProblem = L.T("Procurando aparelhos...");

        // Efeitos
        FlowLayoutPanel cardsFlow;
        TextBox search;
        readonly List<Chip> chips = new List<Chip>();
        string filter = "Todos";
        int tick;

        // Troca automática de efeito
        readonly System.Windows.Forms.Timer cycleTimer = new System.Windows.Forms.Timer();
        DateTime nextCycle = DateTime.MaxValue;
        Toggle startupToggle;

        PreviewBar preview;
        readonly List<EffectCard> cards = new List<EffectCard>();
        CardPanel paramsCard;
        UiButton editButton;
        Label emptyEffects;
        bool editing;                       // janela de edição aberta
        Label paramTitle, paramDesc, brightLabel, speedLabel, color2Label;
        Control rowColor, rowColor2, rowSpeed, rowBright, rowReverse;
        Toggle reverse;
        ColorSwatch swatch1, swatch2;
        Slider brightSlider, speedSlider;

        // Aparelho que a página Efeitos está ajustando (null = todos)
        string targetDevice;
        DropButton targetBox;
        bool loading;

        Light Target { get { return targetDevice == null ? settings.Main : settings.LightFor(targetDevice); } }

        LayoutCanvas layoutCanvas;

        // Perfis
        FlowLayoutPanel profileList;
        readonly System.Windows.Forms.Timer resizeTimer = new System.Windows.Forms.Timer();

        // Dispositivos
        FlowLayoutPanel deviceList;
        CardPanel emptyCard;
        Label emptyText;
        readonly List<DeviceRow> deviceRows = new List<DeviceRow>();

        // Uso de recursos
        TimeSpan lastCpu;
        DateTime lastCpuAt;

        public MainForm(Settings s, string snapshot, bool simulate)
        {
            settings = s;
            snapshotDir = snapshot;
            simulateMode = simulate;
            appIcon = Theme.MakeIcon();

            Text = "ledz";
            Icon = appIcon;
            Size area = Screen.PrimaryScreen.WorkingArea.Size;
            MinimumSize = Fit(new Size(960, 740), area);
            ClientSize = new Size(1120, 720);
            Size = Fit(Size, area);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            DoubleBuffered = true;

            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(24, 24, 24, 24);
            content.BackColor = Theme.Bg;

            sidebar = new Panel();
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = 208;
            sidebar.BackColor = Theme.Sidebar;
            sidebar.Paint += PaintSidebar;

            for (int i = 0; i < NavNames.Length; i++)
            {
                int index = i;
                var nav = new NavButton(L.T(NavNames[i]));
                nav.SetBounds(12, 84 + i * 40, 184, 36);
                nav.Click += delegate { ShowPage(index); };
                nav.AccessibleDescription = "Ctrl+" + (i + 1);
                navs.Add(nav);
                sidebar.Controls.Add(nav);
            }

            if (!Installer.RunningInstalled)
            {
                install = MakeButton(L.T("Instalar no PC"));
                install.Click += delegate { InstallApp(); };
                sidebar.Controls.Add(install);
            }

            statusLabel = MakeLabel(L.T("Procurando aparelhos..."), Theme.Font(9), Theme.Muted);
            statusLabel.BackColor = Theme.Sidebar;
            usageLabel = MakeLabel("", Theme.Display(9), Theme.Muted);
            usageLabel.BackColor = Theme.Sidebar;
            sidebar.Controls.Add(statusLabel);
            sidebar.Controls.Add(usageLabel);
            sidebar.Resize += delegate
            {
                if (install != null) install.SetBounds(12, sidebar.Height - 140, 184, 36);
                statusLabel.SetBounds(43, sidebar.Height - 84, 157, 36);
                usageLabel.SetBounds(43, sidebar.Height - 44, 157, 20);
            };

            banner = new Panel();
            banner.Dock = DockStyle.Top;
            banner.Height = 84;
            banner.Padding = new Padding(0, 0, 0, 24);
            banner.BackColor = Theme.Bg;
            banner.Visible = false;
            var bannerCard = new CardPanel();
            bannerCard.Dock = DockStyle.Fill;
            banner.Controls.Add(bannerCard);
            bannerText = MakeLabel("", Theme.Font(9.5f), Theme.Text);
            bannerText.BackColor = Theme.Card;
            bannerText.AccessibleRole = AccessibleRole.Alert;
            bannerUpdate = MakeButton(L.T("Atualizar agora"), true);
            bannerLater = MakeButton(L.T("Depois"));
            bannerLater.Width = 90;
            bannerUpdate.Click += delegate { DoUpdate(); };
            bannerLater.Click += delegate { bannerDismissed = true; RefreshUpdateUi(); };
            bannerCard.Controls.Add(bannerText);
            bannerCard.Controls.Add(bannerUpdate);
            bannerCard.Controls.Add(bannerLater);
            bannerCard.Resize += delegate
            {
                bannerLater.Location = new Point(bannerCard.Width - bannerLater.Width - 12, 12);
                bannerUpdate.Location = new Point(bannerLater.Left - bannerUpdate.Width - 8, 12);
                bannerText.SetBounds(16, 12, Math.Max(10, bannerUpdate.Left - 32), 38);
            };
            content.Controls.Add(banner);

            Controls.Add(content);
            Controls.Add(sidebar);

            rulesTimer.Interval = 5000;
            rulesTimer.Tick += delegate { CheckRules(); };
            rulesTimer.Start();

            // Primeira verificação 15 s depois de abrir; depois, a cada 6 horas.
            updateTimer.Interval = 15000;
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = 6 * 60 * 60 * 1000;
                if (settings.AutoUpdate) CheckUpdates(false);
            };
            updateTimer.Start();

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 33;
            animTimer.Tick += delegate { AnimateVisible(); };

            usageTimer = new System.Windows.Forms.Timer();
            usageTimer.Interval = 1000;
            usageTimer.Tick += delegate { UpdateUsage(); };

            resizeTimer.Interval = 1200;
            resizeTimer.Tick += delegate { resizeTimer.Stop(); engine.Rescan(); };

            cycleTimer.Interval = 5000;
            cycleTimer.Tick += delegate { if (!editing && settings.CycleMinutes > 0 && DateTime.UtcNow >= nextCycle) CycleEffect(); };
            cycleTimer.Start();
            ResetCycle();

            saveTimer = new System.Windows.Forms.Timer();
            saveTimer.Interval = 600;
            saveTimer.Tick += delegate { saveTimer.Stop(); settings.Save(); };

            engine = new Engine(settings, simulate);
            SystemEvents.PowerModeChanged += OnPower;
            SystemEvents.SessionSwitch += OnSession;
            engine.StatusChanged += OnStatus;
            engine.DevicesChanged += OnDevices;
        }

        // Num portátil com a escala em 150%, a tela tem menos de 740 de altura: sem isto, o fim da janela ficava fora dela.
        public static Size Fit(Size wanted, Size area) { return new Size(Math.Min(wanted.Width, area.Width), Math.Min(wanted.Height, area.Height)); }

        // Troca a língua sem fechar o ledz: refaz as páginas e o menu do ícone.
        void ApplyLanguage()
        {
            for (int i = 0; i < navs.Count; i++) navs[i].Text = navs[i].AccessibleName = L.T(NavNames[i]);
            if (install != null) install.Text = install.AccessibleName = L.T("Instalar no PC");
            bannerUpdate.Text = bannerUpdate.AccessibleName = L.T("Atualizar agora");
            bannerLater.Text = bannerLater.AccessibleName = L.T("Depois");
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            TearDownPages();
            BuildPages();
            UpdateTimers();
            settings.Save();
            engine.Rescan(); // o estado no canto volta a ser escrito, na língua nova
        }

        // Cria a janela (sem mostrar) e liga o motor.
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Barras de rolagem e barra de título escuras (Windows 10/11).
        public static void DarkScroll(Control c)
        {
            c.HandleCreated += delegate { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            try { DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
            UpdateHotkey();
        }

        public void Boot(int page)
        {
            CreateHandle();
            currentPage = Math.Max(0, Math.Min(navs.Count - 1, page));
            engine.Start();
            CheckRules();
            UpdatePhone();
        }

        void BuildPages()
        {
            if (built) return;
            SuspendLayout();
            pages.Add(BuildEffectsPage());
            pages.Add(BuildLayoutPage());
            pages.Add(BuildDevicesPage());
            pages.Add(BuildProfilesPage());
            pages.Add(BuildSettingsPage());
            foreach (Control p in pages) { p.Visible = false; content.Controls.Add(p); }
            banner.SendToBack(); // encaixada antes das páginas: fica no topo
            built = true;
            RefreshUpdateUi();
            ApplyDevices(lastDevices);
            SetEmptyText(lastProblem);
            ShowPage(currentPage);
            SelectEffect(Target.Effect);
            ResumeLayout();
        }

        // Fechada a janela, as páginas (38 prévias, imagens, listas) são descartadas e a
        // memória volta para o Windows.
        void TearDownPages()
        {
            if (!built) return;
            built = false;
            animTimer.Stop();
            usageTimer.Stop();
            foreach (Control p in pages) { content.Controls.Remove(p); p.Dispose(); }
            updateLabel = null; updateButton = null;
            pages.Clear();
            cards.Clear();
            chips.Clear();
            deviceRows.Clear();
            preview = null; cardsFlow = null; search = null; layoutCanvas = null; deviceList = null;
            emptyCard = null; emptyText = null; profileList = null; paramsCard = null; editButton = null; emptyEffects = null; targetBox = null; startupToggle = null;
            LedPanel.ClearMasks();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using (Process me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, (IntPtr)(-1), (IntPtr)(-1));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        public void ShowWindow()
        {
            if (tray != null) tray.Visible = false;
            BuildPages();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (snapshotDir != null) StartSnapshot();
        }

        // Esconde a janela e mantém as luzes rodando, com um ícone perto do relógio.
        public void GoBackground(bool notify)
        {
            Hide();
            if (tray == null)
            {
                tray = new NotifyIcon();
                tray.Icon = appIcon;
                tray.Text = "ledz";
                tray.DoubleClick += delegate { ShowWindow(); };
                var menu = new ContextMenuStrip();
                menu.Renderer = new DarkRenderer();
                menu.Items.Add(L.T("Abrir o ledz"), null, delegate { ShowWindow(); });
                // Perfis: troca as luzes sem abrir a janela. A lista é lida ao abrir o menu.
                var profiles = new ToolStripMenuItem(L.T("Perfis"));
                profiles.DropDown.Renderer = new DarkRenderer();
                profiles.DropDownItems.Add("(nenhum)");
                menu.Items.Add(profiles);
                var lights = new ToolStripMenuItem(L.T("Apagar as luzes"));
                lights.Click += delegate { ToggleLightsOff(); };
                menu.Items.Add(lights);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(L.T("Sair"), null, delegate { ExitApp(); });
                menu.Opening += delegate
                {
                    profiles.DropDownItems.Clear();
                    foreach (string n in settings.ProfileNames())
                    {
                        string name = n;
                        profiles.DropDownItems.Add(name, null, delegate { UseProfile(name); });
                    }
                    if (profiles.DropDownItems.Count == 0) profiles.DropDownItems.Add(L.T("Nenhum perfil salvo")).Enabled = false;
                    lights.Text = LightsOff ? L.T("Acender as luzes") : L.T("Apagar as luzes");
                };
                tray.ContextMenuStrip = menu;
                tray.BalloonTipClicked += delegate { ShowWindow(); };
            }
            tray.Visible = true;
            if (notify)
                tray.ShowBalloonTip(3000, "ledz", L.T("As luzes continuam rodando. Clique duas vezes aqui para abrir de novo."), ToolTipIcon.Info);
            UpdateTimers();
            settings.Save();
            TearDownPages();
        }

        public void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && settings.CloseToBackground && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                GoBackground(true);
                return;
            }
            saveTimer.Stop();
            settings.Save();
            SystemEvents.PowerModeChanged -= OnPower;
            SystemEvents.SessionSwitch -= OnSession;
            if (IsHandleCreated) UnregisterHotKey(Handle, 1);
            rulesTimer.Stop();
            StopPhone();
            engine.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }

        // Depois de suspender, os aparelhos perdem o estado e precisam ser reabertos.
        void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) engine.Rescan();
        }

        void OnSession(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) engine.SetLocked(true);
            else if (e.Reason == SessionSwitchReason.SessionUnlock) engine.SetLocked(false);
        }

        protected override void OnVisibleChanged(EventArgs e) { UpdateTimers(); base.OnVisibleChanged(e); }
        protected override void OnResize(EventArgs e) { UpdateTimers(); base.OnResize(e); }

        // Prévia e medidor só rodam com a janela à vista; escondida, a interface não gasta nada.
        void UpdateTimers()
        {
            if (animTimer == null) return;
            bool shown = built && Visible && WindowState != FormWindowState.Minimized;
            animTimer.Enabled = shown && settings.AnimatePreviews;
            usageTimer.Enabled = shown;
            if (shown) { lastCpuAt = DateTime.MinValue; UpdateUsage(); }
        }

        void AnimateVisible()
        {
            if (!built) return;
            tick++;
            if (tick % 2 == 0) LightNav();
            if (currentPage == 0)
            {
                preview.Invalidate();
                // Miniaturas a meio ritmo, e só as que estão à vista.
                if (tick % 2 == 0)
                {
                    Rectangle view = cardsFlow.ClientRectangle;
                    foreach (EffectCard c in cards)
                        if (c.Visible && c.Info.Animated && view.IntersectsWith(c.Bounds)) c.Invalidate();
                }
            }
            else if (currentPage == 1) layoutCanvas.Invalidate();
            else if (currentPage == 2)
            {
                foreach (DeviceRow r in deviceRows) r.Invalidate();
            }
        }

        // O LED da página aberta no menu mostra a cor do meio do quadro.
        readonly byte[] navRgb = new byte[4];
        static readonly float[] navX = { 0.5f }, navY = { 0.5f };

        void LightNav()
        {
            Light l = settings.Main;
            Effects.RenderAs(Effects.Find(l.Effect) ?? Effects.Find("off"), l, Effects.Now, navX, navY, navRgb, 0, 7, l.Brightness / 100.0);
            navs[currentPage].Led = Color.FromArgb(Math.Max((byte)60, navRgb[0]), Math.Max((byte)60, navRgb[1]), Math.Max((byte)60, navRgb[2]));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (built && (keyData & Keys.Modifiers) == Keys.Control)
            {
                if (key >= Keys.D1 && key < Keys.D1 + pages.Count)
                {
                    ShowPage(key - Keys.D1);
                    navs[key - Keys.D1].Focus();
                    return true;
                }
                if (key == Keys.F)
                {
                    ShowPage(0);
                    search.Focus();
                    search.SelectAll();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnActivated(EventArgs e) { if (animTimer != null) animTimer.Interval = 33; base.OnActivated(e); }
        protected override void OnDeactivate(EventArgs e) { if (animTimer != null) animTimer.Interval = 66; base.OnDeactivate(e); }

        // Aviso do Windows de que algum aparelho foi ligado ou desligado.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0219 && engine != null) engine.DeviceEvent();
            if (m.Msg == 0x0312 && m.WParam == (IntPtr)1) ToggleLightsOff();
            base.WndProc(ref m);
        }

        void ShowPage(int index)
        {
            currentPage = index;
            if (!built) return;
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == index;
                navs[i].Selected = i == index;
            }
            LightNav();
            foreach (EffectCard c in cards) c.Invalidate();
            if (index == 4 && startupToggle != null) startupToggle.Checked = Installer.StartupEnabled;
        }

        Color statusColor = Theme.LedOff;

        void PaintSidebar(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Theme.DrawLogo(g, new RectangleF(20, 24, 32, 32));
            Theme.Draw(g, "ledz", Theme.Display(16), Theme.Text, new RectangleF(58, 26, 140, 28), false);
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, 20, sidebar.Height - 96, 188, sidebar.Height - 96);
            Theme.FillRound(g, statusColor, new RectangleF(25, sidebar.Height - 80, 10, 10), 2.5f);
        }

        static Label MakeLabel(string text, Font font, Color color)
        {
            var l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            l.AutoSize = false;
            l.UseMnemonic = false;
            return l;
        }

        void CheckUpdates(bool manual)
        {
            if (checking || downloading) return;
            checking = true;
            manualCheck = manual;
            if (updateButton != null) updateButton.Enabled = false;
            string source = settings.UpdateSource;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo found = null;
                string error = null;
                try { found = Updater.Find(source); }
                catch (Exception e) { error = e.Message; }
                try { BeginInvoke(new Action(delegate { UpdatesChecked(found, error); })); } catch { } // janela já fechada
            });
        }

        void UpdatesChecked(UpdateInfo found, string error)
        {
            checking = false;
            lastCheck = DateTime.Now;
            updateError = error;
            bool isNew = found != null && (pendingUpdate == null || found.Version > pendingUpdate.Version);
            pendingUpdate = found;
            if (isNew) bannerDismissed = false;
            // Com a janela fechada, avisa pela notificação do Windows (uma vez por versão).
            if (isNew && tray != null && tray.Visible)
                tray.ShowBalloonTip(8000, L.F("Nova versão do ledz: {0}", Updater.Show(found.Version)),
                    (found.Notes.Count > 0 ? found.Notes[0] + "\n" : "") + L.T("Clique aqui para abrir e atualizar."), ToolTipIcon.Info);
            RefreshUpdateUi();
        }

        void RefreshUpdateUi()
        {
            banner.Visible = built && pendingUpdate != null && !bannerDismissed;
            if (pendingUpdate != null)
                bannerText.Text = L.F("Nova versão {0} disponível", Updater.Show(pendingUpdate.Version)) +
                    (pendingUpdate.Notes.Count > 0 ? "\n" + string.Join(" · ", pendingUpdate.Notes) : "");
            if (updateLabel == null) return;
            string state = L.F("Versão {0} instalada. ", Updater.Show(Updater.Current));
            if (downloading) state += L.F("Baixando a versão {0}...", Updater.Show(pendingUpdate.Version));
            else if (checking) state += L.T("Procurando...");
            else if (pendingUpdate != null) state += L.F("A versão {0} está disponível.", Updater.Show(pendingUpdate.Version));
            else if (updateError != null) state += L.F("Não deu para verificar: {0}", updateError);
            else if (lastCheck != DateTime.MinValue) state += L.F("Você está na versão mais nova (verificado às {0}).", lastCheck.ToString("HH:mm"));
            updateLabel.Text = state;
            updateButton.Text = pendingUpdate != null ? L.F("Atualizar para {0}", Updater.Show(pendingUpdate.Version)) : L.T("Procurar agora");
            updateButton.Main = pendingUpdate != null;
            updateButton.Enabled = !checking && !downloading;
        }

        void DoUpdate()
        {
            if (downloading || checking) return;
            if (pendingUpdate == null) { CheckUpdates(true); return; }
            downloading = true;
            RefreshUpdateUi();
            UpdateInfo info = pendingUpdate;
            // Pela internet pode demorar: a janela continua a responder.
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] exe = null;
                string error = null;
                try { exe = Updater.Download(info); }
                catch (Exception e) { error = e.Message; }
                try { BeginInvoke(new Action(delegate { Downloaded(exe, error); })); } catch { } // janela já fechada
            });
        }

        void Downloaded(byte[] exe, string error)
        {
            downloading = false;
            RefreshUpdateUi();
            if (error != null) { MessageBox.Show(this, L.F("Não deu para atualizar: {0}", error), "ledz"); return; }
            saveTimer.Stop();
            settings.Save();
            try
            {
                Updater.Apply(exe,
                    "--config \"" + settings.FilePath + "\"" + (simulateMode ? " --simulate" : "") + (Visible ? "" : " --background"));
            }
            catch (Exception e)
            {
                MessageBox.Show(this, L.F("Não deu para atualizar: {0}", e.Message), "ledz");
                return;
            }
            ExitApp(); // a versão nova abre assim que esta fechar
        }

        // Perfil aplicado por uma regra de programa (null = nenhum) e os ajustes que vão ao motor.
        string autoProfile, autoProgram;
        Settings effective;
        readonly System.Windows.Forms.Timer rulesTimer = new System.Windows.Forms.Timer();
        bool hotkeyOk;

        Settings Effective()
        {
            if (autoProfile == null) return settings;
            if (effective == null)
            {
                effective = settings.Clone();
                try { effective.LoadProfile(autoProfile); } catch { }
            }
            return effective;
        }

        // A cada 5 s: horário noturno e regras de programa.
        void CheckRules()
        {
            engine.SetNightOff(settings.InNight(DateTime.Now.Hour));
            if (DateTime.UtcNow >= draftUntil) EndPhoneDraft();      // o telefone fechou a meio da edição
            if (settings.Phone && phone == null) UpdatePhone(); // logo depois de reabrir, a porta pode ainda estar ocupada
            string profile = null, program = null;
            if (settings.Rules.Count > 0)
            {
                HashSet<string> names = Engine.RunningNames();
                List<string> saved = settings.ProfileNames();
                foreach (string[] r in settings.Rules)
                    if (names.Contains(Settings.ProgramKey(r[0])) && saved.Contains(r[1])) { profile = r[1]; program = r[0]; break; }
            }
            if (profile == autoProfile) return;
            autoProfile = profile;
            autoProgram = program;
            effective = null;
            engine.Update(Effective());
            PhoneNews();
            if (built) FillProfiles();
        }

        // Ctrl+Alt+L, de qualquer programa.
        [System.Runtime.InteropServices.DllImport("user32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int key);
        [System.Runtime.InteropServices.DllImport("user32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool UnregisterHotKey(IntPtr h, int id);

        void UpdateHotkey()
        {
            if (!IsHandleCreated) return;
            UnregisterHotKey(Handle, 1);
            hotkeyOk = settings.HotkeyOn && RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000, (int)Keys.L); // Alt, Ctrl, sem repetir
        }

        // As luzes de antes de apagar pelo ícone, pelo atalho ou pelo telefone, com as de cada aparelho.
        Settings beforeOff;

        bool LightsOff { get { return settings.Main.Effect == "off" && settings.Overrides.Count == 0; } }

        void UseProfile(string name)
        {
            try { settings.LoadProfile(name); }
            catch (Exception e) { if (tray != null) tray.ShowBalloonTip(4000, "ledz", L.F("Não deu para usar o perfil: {0}", e.Message), ToolTipIcon.Warning); return; }
            beforeOff = null;
            if (built) ShowTarget();
            Changed();
        }

        void ToggleLightsOff()
        {
            if (!LightsOff)
            {
                beforeOff = settings.Clone();
                settings.Main.Effect = "off";
                settings.Overrides.Clear();
            }
            else if (beforeOff != null)
            {
                settings.Main = beforeOff.Main;
                settings.Overrides = beforeOff.Overrides;
                beforeOff = null;
            }
            else settings.Main.Effect = settings.Favorites.Find(delegate (string id) { return id != "off"; }) ?? "wave"; // o ledz reabriu apagado
            if (built) ShowTarget();
            Changed();
        }

        void ResetCycle()
        {
            nextCycle = settings.CycleMinutes > 0 ? DateTime.UtcNow.AddMinutes(settings.CycleMinutes) : DateTime.MaxValue;
        }

        // Próximo efeito: dos favoritos, se houver dois ou mais; senão, dos animados.
        void CycleEffect()
        {
            var pool = settings.Favorites.FindAll(delegate (string id) { return id != "off"; });
            if (pool.Count < 2)
            {
                pool.Clear();
                foreach (EffectInfo e in Effects.All) if (e.Animated && e.Category != Effects.LiveCat) pool.Add(e.Id);
            }
            int at = pool.IndexOf(settings.Main.Effect);
            settings.Main.Effect = pool[(at + 1) % pool.Count];
            if (built && (targetDevice == null || !settings.Overrides.ContainsKey(targetDevice))) ShowTarget();
            Changed();
            ResetCycle();
        }

        void InstallApp()
        {
            if (MessageBox.Show(this, L.T("Isto copia o ledz para a sua pasta de programas e cria atalhos na área de trabalho e no menu Iniciar.\n\n") +
                L.T("Depois, o ledz abre de novo já instalado. Continuar?"), L.T("Instalar o ledz"), MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            try
            {
                settings.Save();
                Installer.Install();
                Process.Start(Installer.TargetExe, "--wait " + Process.GetCurrentProcess().Id).Dispose();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, L.F("Não deu certo: {0}", e.Message), "ledz");
                return;
            }
            ExitApp();
        }

        void Changed()
        {
            effective = null;
            engine.Update(Effective());
            PhoneNews();
            saveTimer.Stop();
            saveTimer.Start();
        }

        // ------------------------------------------------------------ Efeitos

        Control BuildEffectsPage()
        {
            var page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;

            var title = new TitleBlock(L.T("Efeitos"), L.T("O efeito passa por todos os aparelhos, na posição que cada um tem no Layout"));

            var previewHolder = new Panel();
            previewHolder.Dock = DockStyle.Top;
            previewHolder.Height = 116;
            previewHolder.Padding = new Padding(0, 0, 0, 16);
            previewHolder.BackColor = Theme.Bg;
            preview = new PreviewBar(delegate { return Target; });
            preview.Dock = DockStyle.Fill;
            previewHolder.Controls.Add(preview);

            var right = new Panel();
            right.Dock = DockStyle.Right;
            right.Width = 304;
            right.Padding = new Padding(16, 0, 0, 0);
            right.BackColor = Theme.Bg;
            paramsCard = new CardPanel();
            paramsCard.Dock = DockStyle.Fill;
            right.Controls.Add(paramsCard);
            BuildParams();

            var filterRow = new Panel();
            filterRow.Dock = DockStyle.Top;
            filterRow.Height = 52;
            filterRow.BackColor = Theme.Bg;
            var filters = new FlowLayoutPanel();
            filters.WrapContents = false;
            filters.BackColor = Theme.Bg;
            var names = new List<string> { "Todos", "Favoritos", Effects.Mine };
            names.AddRange(Effects.Categories);
            foreach (string n in names)
            {
                string name = n;
                var chip = new Chip(L.T(name));
                chip.Selected = name == filter;
                chip.Click += delegate
                {
                    filter = name;
                    foreach (Chip other in chips) other.Selected = other == chip;
                    ApplyFilter();
                };
                chips.Add(chip);
                filters.Controls.Add(chip);
            }
            var searchField = new TextField("", 288, L.T("Buscar (Ctrl+F)"));
            searchField.BackColor = Theme.Bg;
            search = searchField.Box;
            search.TextChanged += delegate { ApplyFilter(); };
            filterRow.Controls.Add(searchField);
            filterRow.Controls.Add(filters);
            // Mesma largura dos ajustes logo abaixo; na janela estreita, o que sobrar dos filtros.
            filterRow.Resize += delegate
            {
                int w = Math.Max(110, Math.Min(288, filterRow.Width - chips[chips.Count - 1].Right - 12));
                searchField.SetBounds(filterRow.Width - w, 0, w, 36);
                filters.SetBounds(0, 0, Math.Max(10, filterRow.Width - w - 4), 40);
            };

            cardsFlow = new FlowLayoutPanel();
            cardsFlow.Dock = DockStyle.Fill;
            cardsFlow.AutoScroll = true;
            cardsFlow.BackColor = Theme.Bg;
            DarkScroll(cardsFlow);
            foreach (EffectInfo info in MyEffects.All) AddCard(info);
            foreach (EffectInfo info in Effects.All) AddCard(info);
            emptyEffects = MakeLabel("", Theme.Font(10), Theme.Muted);
            emptyEffects.Size = new Size(400, 60);
            emptyEffects.Margin = new Padding(0, 8, 0, 0);
            emptyEffects.Visible = false;
            cardsFlow.Controls.Add(emptyEffects);
            cardsFlow.Resize += delegate { SizeCards(); };

            // Filtros na largura toda; cartões e ajustes embaixo.
            page.Controls.Add(cardsFlow);
            page.Controls.Add(right);
            page.Controls.Add(filterRow);
            page.Controls.Add(previewHolder);
            page.Controls.Add(title);
            return page;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, int wParam, string lParam);

        void AddCard(EffectInfo info)
        {
            var card = new EffectCard(info, delegate { return Target; });
            card.Favorite = settings.Favorites.Contains(info.Id);
            card.Click += delegate { EditTarget(); SelectEffect(info.Id); Changed(); ResetCycle(); };
            card.FavoriteToggled += delegate
            {
                if (!settings.Favorites.Remove(info.Id)) settings.Favorites.Add(info.Id);
                card.Favorite = settings.Favorites.Contains(info.Id);
                Changed();
                if (filter == "Favoritos") ApplyFilter();
            };
            cards.Add(card);
            cardsFlow.Controls.Add(card);
        }

        // Refaz só os cartões dos efeitos da pessoa, que ficam no começo da lista.
        void RebuildMine()
        {
            cardsFlow.SuspendLayout();
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].Info.Edit != null)
                {
                    EffectCard old = cards[i];
                    cards.RemoveAt(i);
                    cardsFlow.Controls.Remove(old);
                    old.Dispose();
                }
            for (int i = 0; i < MyEffects.All.Count; i++)
            {
                AddCard(MyEffects.All[i]);
                cardsFlow.Controls.SetChildIndex(cards[cards.Count - 1], i);
            }
            cardsFlow.ResumeLayout();
            SizeCards();
            ApplyFilter();
        }

        // Num efeito do ledz, cria uma versão da pessoa; num dela, altera o próprio.
        void EditEffect()
        {
            EffectInfo before = Effects.Find(Target.Effect);
            if (before == null || before.Id == "off" || editing) return;
            bool isNew = before.Edit == null;
            EffectInfo draft = isNew ? MyEffects.Make(MyEffects.NewId(), before.Name + " 2", new EffectEdit { Base = before.Id }) : before;
            // Mostra o rascunho nas luzes sem tocar nos ajustes guardados.
            Action<EffectInfo> show = delegate (EffectInfo e)
            {
                Settings s = settings.Clone();
                if (targetDevice == null) { s.Overrides.Clear(); s.Main.Effect = e.Id; }
                else
                {
                    var l = new Light();
                    l.CopyFrom(settings.LightFor(targetDevice));
                    l.Effect = e.Id;
                    s.Overrides[targetDevice] = l;
                }
                engine.Update(s);
            };
            bool saved = false;
            editing = true;
            try
            {
                using (var dlg = new EditorDialog(draft, isNew, Target, show))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    if (dlg.DeleteAsked) saved = DeleteEffect(before);
                    else
                    {
                        MyEffects.Save(dlg.Result);
                        EditTarget();
                        Target.Effect = dlg.Result.Id;
                        saved = true;
                    }
                }
            }
            catch (Exception e) { MessageBox.Show(this, L.F("Não deu para guardar o efeito: {0}", e.Message), "ledz"); }
            finally
            {
                editing = false;
                // O rascunho de um efeito novo cancelado fica registrado até fechar o ledz: a transição
                // das luzes ainda o usa por um instante, e nenhum ajuste guardado o cita.
                if (!saved && !isNew) Effects.Register(before);
                if (saved && built) { RebuildMine(); ShowTarget(); }
                if (saved) Changed(); else engine.Update(Effective());
            }
        }

        // Quem usava o efeito apagado volta ao original dele.
        bool DeleteEffect(EffectInfo e)
        {
            MyEffects.Delete(e.Id);
            settings.Favorites.Remove(e.Id);
            if (settings.Main.Effect == e.Id) settings.Main.Effect = e.Root;
            foreach (Light l in settings.Overrides.Values) if (l.Effect == e.Id) l.Effect = e.Root;
            if (beforeOff != null)
            {
                if (beforeOff.Main.Effect == e.Id) beforeOff.Main.Effect = e.Root;
                foreach (Light l in beforeOff.Overrides.Values) if (l.Effect == e.Id) l.Effect = e.Root;
            }
            return true;
        }

        // Quantas colunas cabem, e cartões que ocupam a largura toda.
        void SizeCards()
        {
            // Reserva a barra de rolagem: sem isso, ela aparece e empurra um cartão para a linha de baixo.
            int w = cardsFlow.Width - SystemInformation.VerticalScrollBarWidth - 4;
            // Cada cartão ocupa a largura dele mais 12 px de margem à direita.
            int cols = Math.Max(1, w / (130 + 12));
            int cw = w / cols - 12 - 1;
            cardsFlow.SuspendLayout();
            foreach (EffectCard c in cards) c.SetWidth(cw);
            cardsFlow.ResumeLayout();
        }

        void ApplyFilter()
        {
            string q = search.Text.Trim();
            var cmp = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
            var opts = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
            int shown = 0;
            cardsFlow.SuspendLayout();
            foreach (EffectCard c in cards)
            {
                bool show = filter == "Todos" || (filter == "Favoritos" ? settings.Favorites.Contains(c.Info.Id) : c.Info.Category == filter);
                if (q.Length > 0) show &= cmp.IndexOf(c.Info.Name, q, opts) >= 0 || cmp.IndexOf(c.Info.Description, q, opts) >= 0;
                c.Visible = show;
                if (show) shown++;
            }
            emptyEffects.Visible = shown == 0;
            emptyEffects.Text = q.Length > 0 ? L.T("Nenhum efeito com esse nome aqui.") : filter == Effects.Mine
                ? L.T("Escolha um efeito em Todos e clique em Editar para criar o seu.") : L.T("Clique na estrela de um efeito para guardá-lo aqui.");
            cardsFlow.ResumeLayout();
            cardsFlow.AutoScrollPosition = Point.Empty; // lista nova começa do início
        }

        // Ajustar um aparelho específico cria uma luz própria para ele.
        void EditTarget()
        {
            // Ajustar "Todos" vale para tudo, inclusive quem tinha luz própria.
            if (targetDevice == null) { settings.Overrides.Clear(); return; }
            if (settings.Overrides.ContainsKey(targetDevice)) return;
            var l = new Light();
            l.CopyFrom(settings.Main);
            settings.Overrides[targetDevice] = l;
        }

        // Mostra na tela os ajustes da luz escolhida, sem alterá-los.
        void ShowTarget()
        {
            loading = true;
            swatch1.Color = Target.Color;
            swatch2.Color = Target.Color2;
            brightSlider.Value = Target.Brightness;
            speedSlider.Value = Target.Speed;
            reverse.Checked = Target.Reverse;
            brightLabel.Text = Target.Brightness + "%";
            speedLabel.Text = SpeedName(Target.Speed);
            SelectEffect(Target.Effect);
            loading = false;
            InvalidateCards();
        }

        void FillTargets(List<RgbDevice> list)
        {
            loading = true;
            targetBox.Items.Clear();
            targetBox.Items.Add(L.T("Todos os aparelhos"));
            foreach (RgbDevice d in list) targetBox.Items.Add(d.Name);
            int index = targetDevice == null ? 0 : targetBox.Items.IndexOf(targetDevice);
            if (index < 0) { index = 0; targetDevice = null; }
            targetBox.SelectedIndex = index;
            loading = false;
            ShowTarget();
        }

        void BuildParams()
        {
            targetBox = new DropButton();
            targetBox.AccessibleName = L.T("Aparelho ajustado");
            targetBox.BackColor = Theme.Card;
            targetBox.Items.Add(L.T("Todos os aparelhos"));
            targetBox.SelectedIndex = 0;
            targetBox.SelectedIndexChanged += delegate
            {
                if (loading) return;
                targetDevice = targetBox.SelectedIndex <= 0 ? null : (string)targetBox.SelectedItem;
                ShowTarget();
            };
            paramsCard.Controls.Add(targetBox);

            paramTitle = MakeLabel("", Theme.Display(15), Theme.Text);
            paramDesc = MakeLabel("", Theme.Font(9.5f), Theme.Muted);
            paramsCard.Controls.Add(paramTitle);
            paramsCard.Controls.Add(paramDesc);

            swatch1 = new ColorSwatch();
            swatch1.Color = Target.Color;
            swatch1.ColorChanged += delegate { EditTarget(); Target.Color = swatch1.Color; Changed(); InvalidateCards(); };
            swatch1.AccessibleName = L.T("Cor principal");
            rowColor = ParamRow(L.T("Cor principal"), swatch1, false);

            swatch2 = new ColorSwatch();
            swatch2.Color = Target.Color2;
            swatch2.ColorChanged += delegate { EditTarget(); Target.Color2 = swatch2.Color; Changed(); InvalidateCards(); };
            swatch2.AccessibleName = L.T("Segunda cor");
            rowColor2 = ParamRow(L.T("Segunda cor"), swatch2, false);
            color2Label = (Label)rowColor2.Controls[0];

            brightSlider = new Slider();
            brightSlider.Minimum = 10;
            brightSlider.Maximum = 100;
            brightSlider.Value = Target.Brightness;
            brightSlider.AccessibleName = L.T("Brilho");
            rowBright = ParamRow(L.T("Brilho"), brightSlider, true);
            brightLabel = (Label)rowBright.Controls[2];
            brightSlider.ValueChanged += delegate
            {
                if (!loading) { EditTarget(); Target.Brightness = brightSlider.Value; }
                brightLabel.Text = Target.Brightness + "%";
                Changed();
            };
            brightLabel.Text = Target.Brightness + "%";

            speedSlider = new Slider();
            speedSlider.Minimum = 1;
            speedSlider.Maximum = 5;
            speedSlider.Value = Target.Speed;
            speedSlider.AccessibleName = L.T("Velocidade");
            rowSpeed = ParamRow(L.T("Velocidade"), speedSlider, true);
            speedLabel = (Label)rowSpeed.Controls[2];
            speedSlider.ValueChanged += delegate
            {
                if (!loading) { EditTarget(); Target.Speed = speedSlider.Value; }
                speedLabel.Text = SpeedName(Target.Speed);
                Changed();
                InvalidateCards();
            };
            speedLabel.Text = SpeedName(Target.Speed);

            reverse = new Toggle();
            reverse.Checked = Target.Reverse;
            reverse.CheckedChanged += delegate
            {
                if (loading) return;
                EditTarget();
                Target.Reverse = reverse.Checked;
                Changed();
                InvalidateCards();
            };
            reverse.AccessibleName = L.T("Inverter direção");
            rowReverse = ParamRow(L.T("Inverter direção"), reverse, false);

            editButton = MakeButton(L.T("Editar"));
            editButton.AccessibleName = L.T("Editar efeito");
            editButton.Click += delegate { EditEffect(); };
            paramsCard.Controls.Add(editButton);
            DarkScroll(paramsCard);

            paramsCard.Resize += delegate { LayoutParams(); };
        }

        static string SpeedName(int v)
        {
            string[] n = { L.T("Muito lenta"), L.T("Lenta"), L.T("Normal"), L.T("Rápida"), L.T("Muito rápida") };
            return n[Math.Max(1, Math.Min(5, v)) - 1];
        }

        Control ParamRow(string label, Control control, bool stacked)
        {
            var row = new Panel();
            row.BackColor = Theme.Card;
            row.Height = stacked ? 52 : 36;
            var l = MakeLabel(label, Theme.Font(9.5f), Theme.Text);
            l.BackColor = Theme.Card;
            row.Controls.Add(l);
            control.BackColor = Theme.Card;
            row.Controls.Add(control);
            // Valor à direita do nome, só nos controles deslizantes.
            Label v = MakeLabel("", Theme.Display(10), Theme.Muted);
            v.BackColor = Theme.Card;
            v.TextAlign = ContentAlignment.TopRight;
            if (stacked) row.Controls.Add(v);
            row.Resize += delegate
            {
                if (stacked)
                {
                    l.SetBounds(6, 0, row.Width / 2 - 6, 22);
                    v.SetBounds(row.Width / 2, 1, row.Width / 2 - 6, 22);
                    control.SetBounds(0, 24, row.Width, 28);
                }
                else
                {
                    l.SetBounds(6, 8, row.Width - control.Width - 25, 22);
                    control.Location = new Point(row.Width - control.Width - 9, (row.Height - control.Height) / 2);
                }
            };
            paramsCard.Controls.Add(row);
            return row;
        }

        void LayoutParams()
        {
            EffectInfo info = Effects.Find(Target.Effect) ?? Effects.All[0];
            // Lê a visibilidade pelo efeito, e não por Control.Visible, que dá falso
            // enquanto a página está escondida.
            Control[] rows = { rowColor, rowColor2, rowBright, rowSpeed, rowReverse };
            bool[] show = { info.UsesColor, info.Color2Label != null, info.Id != "off", info.UsesSpeed, info.HasDirection };
            // Só rola se os ajustes não couberem: janela baixa com o aviso de versão nova.
            int need = 148;
            for (int i = 0; i < rows.Length; i++) if (show[i]) need += rows[i].Height + 4;
            bool scroll = need > paramsCard.Height, edit = info.Id != "off";
            if (!scroll) paramsCard.AutoScroll = false;
            int w = paramsCard.Width - 40 - (scroll ? SystemInformation.VerticalScrollBarWidth : 0), top = scroll ? paramsCard.AutoScrollPosition.Y : 0;
            targetBox.SetBounds(20, top + 20, w, 36);
            paramTitle.SetBounds(16, top + 70, w - (edit ? 80 : -4), 28);
            editButton.Visible = edit;
            editButton.SetBounds(20 + w - 72, top + 66, 72, 32);
            paramDesc.SetBounds(17, top + 102, w + 4, 36);
            int y = top + 148;
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].Visible = show[i];
                if (!show[i]) continue;
                rows[i].SetBounds(11, y, w + 18, rows[i].Height); // 9 px a mais de cada lado: a bola cabe nos extremos
                y += rows[i].Height + 4;
            }
            if (scroll) paramsCard.AutoScroll = true;
        }

        void SelectEffect(string id)
        {
            EffectInfo info = Effects.Find(id) ?? Effects.All[0];
            Target.Effect = info.Id;
            foreach (EffectCard c in cards) c.Selected = c.Info.Id == info.Id;
            paramTitle.Text = info.Name;
            paramDesc.Text = info.Description;
            if (info.Color2Label != null) color2Label.Text = info.Color2Label;
            LayoutParams();
            preview.Invalidate();
        }

        void InvalidateCards()
        {
            foreach (EffectCard c in cards) c.Invalidate();
            preview.Invalidate();
            foreach (DeviceRow r in deviceRows) r.Invalidate();
        }

        // ------------------------------------------------------------- Layout

        Control BuildLayoutPage()
        {
            var page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;
            var title = new TitleBlock("Layout", L.T("Ponha cada peça onde ela está no seu PC. Arraste para mover, puxe o canto para mudar o tamanho"));
            layoutCanvas = new LayoutCanvas(settings);
            layoutCanvas.PlacesChanged += Changed;
            page.Controls.Add(layoutCanvas);
            page.Controls.Add(new KeyHints("Enter", L.T("escolhe a peça"), L.T("Setas"), L.T("movem"), L.T("Ctrl + setas"), L.T("mudam o tamanho"), L.T("R ou duplo clique"), L.T("gira")));
            page.Controls.Add(title);
            return page;
        }

        // ------------------------------------------------------- Dispositivos

        Control BuildDevicesPage()
        {
            var page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;

            var title = new TitleBlock(L.T("Dispositivos"),
                L.T("Contar descobre quantos LEDs a fita tem. Testar acende o primeiro em verde e o último em vermelho"));

            deviceList = new FlowLayoutPanel();
            deviceList.Dock = DockStyle.Fill;
            deviceList.FlowDirection = FlowDirection.TopDown;
            deviceList.WrapContents = false;
            deviceList.AutoScroll = true;
            deviceList.BackColor = Theme.Bg;
            DarkScroll(deviceList);
            deviceList.Resize += delegate { SizeDeviceRows(); };

            emptyCard = new CardPanel();
            emptyCard.Size = new Size(560, 170);
            emptyCard.Tag = "fixo"; // FitRows não estica este
            emptyCard.Margin = new Padding(0);
            emptyText = MakeLabel("", Theme.Font(10), Theme.Muted);
            emptyText.BackColor = Theme.Card;
            emptyText.SetBounds(24, 22, 512, 80);
            emptyCard.Controls.Add(emptyText);
            UiButton retry = MakeButton(L.T("Tentar de novo"), true);
            retry.Location = new Point(24, 112);
            retry.Click += delegate { engine.Rescan(); };
            emptyCard.Controls.Add(retry);
            SetEmptyText(L.T("Procurando aparelhos..."));
            deviceList.Controls.Add(emptyCard);

            page.Controls.Add(deviceList);
            page.Controls.Add(title);
            return page;
        }

        void SetEmptyText(string status)
        {
            emptyText.Text = L.F("{0}\n\nO ledz conhece placas Gigabyte, ASUS e ASRock com luzes por USB e o teclado Wooting 80HE. Falta o seu? Conte em Configurações, Reportar um problema.", status);
        }

        void SizeDeviceRows()
        {
            FitRows(deviceList);
        }

        void OnDevices(List<RgbDevice> list)
        {
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(delegate
            {
                lastDevices = list;
                PhoneNews();
                ApplyDevices(list);
            }));
        }

        void ApplyDevices(List<RgbDevice> list)
        {
            if (!built) return;
            {
                deviceList.SuspendLayout();
                foreach (DeviceRow r in deviceRows) { deviceList.Controls.Remove(r); r.Dispose(); }
                deviceRows.Clear();
                foreach (RgbDevice d in list)
                {
                    var row = new DeviceRow(d, settings);
                    string name = d.Name;
                    bool trial = d.Experimental, asking = false;
                    row.Switch.CheckedChanged += delegate
                    {
                        if (trial)
                        {
                            if (asking) return;
                            asking = true;
                            if (row.Switch.Checked && !AcceptTrial(name)) { row.Switch.Checked = false; asking = false; return; }
                            asking = false;
                            settings.Allowed.Remove(name);
                            settings.Disabled.Remove(name);
                            if (row.Switch.Checked) settings.Allowed.Add(name);
                            Changed();
                            engine.Rescan(); // abre ou fecha a placa e refaz estas linhas
                            return;
                        }
                        if (row.Switch.Checked) settings.Disabled.Remove(name);
                        else if (!settings.Disabled.Contains(name)) settings.Disabled.Add(name);
                        row.Invalidate();
                        Changed();
                    };
                    row.ZoneTested += delegate (Zone z)
                    {
                        if (settings.IsEnabled(name)) engine.TestZone(name, z.Name);
                        else MessageBox.Show(this, L.F("Ligue o {0} antes de testar.", name), "ledz");
                    };
                    // Depois do clique: a contagem reabre a placa, e isso recria estas linhas.
                    row.ZoneCounted += delegate (Zone z) { BeginInvoke(new Action(delegate { CountLeds(name, z); })); };
                    row.ZoneResized += delegate (Zone z, int size)
                    {
                        settings.Sizes[name + "/" + z.Name] = size;
                        Changed();
                        // Espera a pessoa terminar de ajustar antes de reabrir o aparelho.
                        resizeTimer.Stop();
                        resizeTimer.Start();
                    };
                    deviceRows.Add(row);
                    deviceList.Controls.Add(row);
                }
                emptyCard.Visible = list.Count == 0;
                List<RgbDevice> ready = list.FindAll(delegate (RgbDevice d) { return !(d is WaitingDevice); });
                FillTargets(ready);
                layoutCanvas.SetDevices(ready);
                SizeDeviceRows();
                deviceList.ResumeLayout();
            }
        }

        // Ligar uma placa que ninguém testou é uma escolha da pessoa, com o risco à vista.
        bool AcceptTrial(string name)
        {
            return MessageBox.Show(this, L.F("O ledz ainda não foi testado na {0}.\n\nOs comandos seguem o OpenRGB, e o ledz não usa os que se sabe que gravam na placa. Mesmo assim, as luzes podem não funcionar ou ficar com cores erradas. Se isso acontecer, desligue aqui e reinicie o PC.\n\nFeche antes o programa de luzes do fabricante.\n\nQuer experimentar?", name),
                L.T("Placa em teste"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void OpenReport()
        {
            using (var dlg = new ReportDialog(Ledz.Report.Build(lastDevices, engine.LastError))) dlg.ShowDialog(this);
        }

        void CountLeds(string device, Zone zone)
        {
            if (!settings.IsEnabled(device)) { MessageBox.Show(this, L.F("Ligue o {0} antes de contar.", device), "ledz"); return; }
            resizeTimer.Stop();
            try
            {
                using (var dlg = new CountDialog(engine, device, zone.Name, zone.MaxLeds))
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        settings.Sizes[device + "/" + zone.Name] = dlg.Count;
                        Changed();
                    }
            }
            finally { engine.EndProbe(); }
        }

        void OnStatus(string text, bool connected)
        {
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(delegate
            {
                statusLabel.Text = text;
                statusColor = connected ? Theme.Good : Theme.Bad;
                sidebar.Invalidate();
                if (statusText != text || statusOk != connected) { statusText = text; statusOk = connected; PhoneNews(); }
                if (!connected) { lastProblem = text; if (built) SetEmptyText(text); }
                if (tray != null) tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
            }));
        }

        void UpdateUsage()
        {
            DateTime now = DateTime.UtcNow;
            TimeSpan cpu;
            long privateBytes;
            using (Process me = Process.GetCurrentProcess()) { cpu = me.TotalProcessorTime; privateBytes = me.PrivateMemorySize64; }
            string line = "";
            if (lastCpuAt != DateTime.MinValue)
            {
                double pct = (cpu - lastCpu).TotalMilliseconds / (now - lastCpuAt).TotalMilliseconds / Environment.ProcessorCount * 100;
                line += pct.ToString("0.0") + "% CPU · ";
            }
            line += (privateBytes / (1024 * 1024)) + " MB";
            lastCpu = cpu;
            lastCpuAt = now;

            usageLabel.Text = line;
        }

        // ------------------------------------------------------ Configurações

        Control BuildSettingsPage()
        {
            var page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;

            var title = new TitleBlock(L.T("Configurações"), L.T("Atualizações, início com o Windows, horários e desempenho"));

            var flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoScroll = true;
            flow.BackColor = Theme.Bg;
            DarkScroll(flow);
            flow.Resize += delegate { FitRows(flow); };
            flow.Controls.Add(SectionLabel(L.T("Aparelhos e atualizações")));

            var search = MakeButton(L.T("Procurar de novo"));
            search.Click += delegate { engine.Rescan(); };
            flow.Controls.Add(SettingRow(L.T("Procurar aparelhos"), L.T("O ledz já percebe sozinho quando um aparelho é ligado ou desligado."), search));

            updateButton = MakeButton(L.T("Procurar agora"));
            updateButton.Click += delegate { DoUpdate(); };
            Control updateRow = SettingRow(L.T("Atualizações"), "", updateButton);
            updateLabel = (Label)updateRow.Controls[1];
            flow.Controls.Add(updateRow);

            var auto = new Toggle();
            auto.Checked = settings.AutoUpdate;
            auto.CheckedChanged += delegate { settings.AutoUpdate = auto.Checked; Changed(); };
            flow.Controls.Add(SettingRow(L.T("Procurar atualizações sozinho"), L.T("Ao abrir e a cada 6 horas. Nada é instalado sem você clicar em Atualizar."), auto));

            var report = MakeButton(L.T("Abrir relatório"));
            report.Click += delegate { OpenReport(); };
            flow.Controls.Add(SettingRow(L.T("Reportar um problema"), L.T("Um erro, uma ideia ou uma placa que falta. Você vê o relatório antes, e nada é enviado sozinho."), report));

            flow.Controls.Add(SectionLabel(L.T("Telefone")));
            var code = MakeButton(L.T("Mostrar código"));
            code.Enabled = settings.Phone;
            code.Click += delegate { ShowPhoneCode(); };
            var phoneOn = new Toggle();
            phoneOn.Checked = settings.Phone;
            phoneOn.CheckedChanged += delegate
            {
                // Antes de abrir a porta, para a firewall do Windows não fazer a sua própria pergunta.
                if (phoneOn.Checked && !Firewall.Ready) Firewall.Allow();
                settings.Phone = code.Enabled = phoneOn.Checked;
                UpdatePhone();
                Changed();
                if (phoneOn.Checked) ShowPhoneCode();
            };
            flow.Controls.Add(SettingRow(L.T("Controlar pelo telefone"), L.T("Muda as luzes numa página no telefone, com o seu PC em 3D. Só funciona na rede da sua casa. Ao ligar, o Windows pede a sua autorização."), phoneOn));
            flow.Controls.Add(SettingRow(L.T("Ligar um telefone"), L.T("Mostra o código para ler com a câmera. Só é preciso uma vez em cada telefone."), code));

            flow.Controls.Add(SectionLabel(L.T("Janela")));
            var language = new DropButton();
            language.Items.Add("Português"); language.Items.Add("English");
            language.SelectedIndex = L.English ? 1 : 0;
            language.Size = new Size(144, 36);
            language.SelectedIndexChanged += delegate
            {
                bool en = language.SelectedIndex == 1;
                if (en == L.English) return;
                L.English = en;
                BeginInvoke(new Action(ApplyLanguage)); // depois do clique: esta lista é refeita
            };
            flow.Controls.Add(SettingRow(L.T("Idioma"), L.T("Language: escolha English para o ledz em inglês."), language));

            var background = new Toggle();
            background.Checked = settings.CloseToBackground;
            background.CheckedChanged += delegate { settings.CloseToBackground = background.Checked; Changed(); };
            flow.Controls.Add(SettingRow(L.T("Continuar rodando ao fechar"), L.T("Fechar a janela mantém os efeitos animados. Desligado, fechar encerra o app."), background));

            var startup = startupToggle = new Toggle();
            startup.Checked = Installer.StartupEnabled;
            startup.CheckedChanged += delegate { if (startup.Checked != Installer.StartupEnabled) Installer.SetStartup(startup.Checked, Application.ExecutablePath); };
            flow.Controls.Add(SettingRow(L.T("Iniciar com o Windows"), L.T("Abre o ledz sem janela quando você entra no Windows."), startup));

            flow.Controls.Add(SectionLabel(L.T("Quando as luzes apagam")));
            var lockOff = new Toggle();
            lockOff.Checked = settings.OffWhenLocked;
            lockOff.CheckedChanged += delegate { settings.OffWhenLocked = lockOff.Checked; Changed(); };
            flow.Controls.Add(SettingRow(L.T("Apagar ao bloquear o PC"), L.T("As luzes apagam com Windows + L e voltam quando você entra."), lockOff));

            var night = new Toggle();
            night.Checked = settings.NightOff;
            night.CheckedChanged += delegate { settings.NightOff = night.Checked; Changed(); CheckRules(); };
            flow.Controls.Add(SettingRow(L.T("Apagar à noite"), L.T("As luzes apagam no horário abaixo e voltam sozinhas depois."), night));

            var fromBox = new DropButton(); var toBox = new DropButton();
            fromBox.AccessibleName = L.T("Apagar a partir de"); toBox.AccessibleName = L.T("Acender às");
            for (int h = 0; h < 24; h++) { fromBox.Items.Add(h.ToString("00") + ":00"); toBox.Items.Add(h.ToString("00") + ":00"); }
            fromBox.SelectedIndex = settings.NightFrom; toBox.SelectedIndex = settings.NightTo;
            fromBox.SelectedIndexChanged += delegate { settings.NightFrom = fromBox.SelectedIndex; Changed(); CheckRules(); };
            toBox.SelectedIndexChanged += delegate { settings.NightTo = toBox.SelectedIndex; Changed(); CheckRules(); };
            var hours = new Panel();
            hours.Size = new Size(248, 36);
            var until = MakeLabel(L.T("até"), Theme.Font(10), Theme.Muted);
            fromBox.SetBounds(0, 0, 104, 36); until.SetBounds(110, 9, 30, 22); toBox.SetBounds(144, 0, 104, 36);
            foreach (Control c in new Control[] { fromBox, until, toBox }) { c.BackColor = Theme.Card; hours.Controls.Add(c); }
            flow.Controls.Add(SettingRow(L.T("Horário noturno"), L.T("Vale só com Apagar à noite ligado."), hours));

            var hotkey = new Toggle();
            hotkey.Checked = settings.HotkeyOn;
            hotkey.CheckedChanged += delegate
            {
                settings.HotkeyOn = hotkey.Checked;
                Changed();
                UpdateHotkey();
                if (hotkey.Checked && !hotkeyOk) MessageBox.Show(this, L.T("Outro programa já usa Ctrl+Alt+L, então o atalho não foi ativado."), "ledz");
            };
            flow.Controls.Add(SettingRow(L.T("Atalho Ctrl+Alt+L"), L.T("Apaga e acende as luzes de qualquer programa, mesmo com o ledz escondido."), hotkey));

            flow.Controls.Add(SectionLabel(L.T("Efeitos e desempenho")));
            var anim = new Toggle();
            anim.Checked = settings.AnimatePreviews;
            anim.CheckedChanged += delegate
            {
                settings.AnimatePreviews = anim.Checked;
                Changed();
                UpdateTimers();
            };
            flow.Controls.Add(SettingRow(L.T("Animar as prévias na janela"), L.T("Desligado, as prévias ficam paradas e a janela gasta menos. As luzes não mudam."), anim));

            var cycle = new Slider();
            int[] cycleValues = { 0, 1, 5, 15, 30 };
            cycle.Minimum = 0;
            cycle.Maximum = 4;
            cycle.AccessibleName = L.T("Trocar de efeito sozinho");
            cycle.Value = Math.Max(0, Array.IndexOf(cycleValues, settings.CycleMinutes));
            var cycleLabel = MakeLabel("", Theme.Display(10), Theme.Muted);
            var cycleBox = new Panel();
            cycleBox.Size = new Size(308, 30);
            cycleBox.BackColor = Theme.Card;
            cycle.SetBounds(0, 3, 200, 24);
            cycle.BackColor = Theme.Card;
            cycleLabel.TextAlign = ContentAlignment.TopRight;
            cycleLabel.SetBounds(208, 6, 103, 22);
            cycleLabel.BackColor = Theme.Card;
            cycleBox.Controls.Add(cycle);
            cycleBox.Controls.Add(cycleLabel);
            Action showCycle = delegate { cycleLabel.Text = settings.CycleMinutes == 0 ? L.T("Desligado") : L.F("A cada {0} min", settings.CycleMinutes); };
            showCycle();
            cycle.ValueChanged += delegate
            {
                settings.CycleMinutes = cycleValues[cycle.Value];
                showCycle();
                ResetCycle();
                Changed();
            };
            flow.Controls.Add(SettingRow(L.T("Trocar de efeito sozinho"), L.T("Passa pelos seus favoritos. Com menos de dois, passa pelos efeitos animados."), cycleBox));

            var fps = new Slider();
            fps.Minimum = 0;
            fps.Maximum = 2;
            fps.Value = settings.Fps == 15 ? 0 : settings.Fps == 60 ? 2 : 1;
            fps.Width = 200;
            fps.AccessibleName = L.T("Quadros por segundo");
            var fpsLabel = MakeLabel("", Theme.Display(10), Theme.Muted);
            var fpsBox = new Panel();
            fpsBox.Size = new Size(308, 30);
            fpsBox.BackColor = Theme.Card;
            fps.SetBounds(0, 3, 200, 24);
            fps.BackColor = Theme.Card;
            fpsLabel.TextAlign = ContentAlignment.TopRight;
            fpsLabel.SetBounds(208, 6, 103, 22);
            fpsLabel.BackColor = Theme.Card;
            fpsBox.Controls.Add(fps);
            fpsBox.Controls.Add(fpsLabel);
            int[] fpsValues = { 15, 30, 60 };
            fpsLabel.Text = settings.Fps + " fps";
            fps.ValueChanged += delegate
            {
                settings.Fps = fpsValues[fps.Value];
                fpsLabel.Text = settings.Fps + " fps";
                Changed();
            };
            flow.Controls.Add(SettingRow(L.T("Quadros por segundo"), L.T("Menos quadros gastam menos. 30 já fica suave."), fpsBox));

            // Quando o telefone muda um destes, a página acompanha.
            refreshSettings = delegate
            {
                lockOff.Checked = settings.OffWhenLocked;
                night.Checked = settings.NightOff;
                fromBox.SelectedIndex = settings.NightFrom;
                toBox.SelectedIndex = settings.NightTo;
                cycle.Value = Math.Max(0, Array.IndexOf(cycleValues, settings.CycleMinutes));
                fps.Value = Math.Max(0, Array.IndexOf(fpsValues, settings.Fps));
            };

            JoinRows(flow);
            page.Controls.Add(flow);
            page.Controls.Add(title);
            return page;
        }

        // ------------------------------------------------------------- Perfis

        Control BuildProfilesPage()
        {
            var page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;

            var title = new TitleBlock(L.T("Perfis"), L.T("Guarde as luzes de todos os aparelhos e troque com um clique"));

            profileList = new FlowLayoutPanel();
            profileList.Dock = DockStyle.Fill;
            profileList.FlowDirection = FlowDirection.TopDown;
            profileList.WrapContents = false;
            profileList.AutoScroll = true;
            profileList.BackColor = Theme.Bg;
            DarkScroll(profileList);
            profileList.Resize += delegate { FitRows(profileList); };

            var nameField = new TextField("", 180, L.T("Nome do perfil"));
            var name = nameField.Box;
            name.MaxLength = 40;
            var save = MakeButton(L.T("Salvar"), true);
            save.Width = 104;
            var box = new Panel();
            box.Size = new Size(292, 36);
            nameField.Location = new Point(0, 0);
            save.Location = new Point(188, 0);
            box.Controls.Add(nameField);
            box.Controls.Add(save);
            save.Click += delegate
            {
                string n = name.Text.Trim();
                if (!Settings.ValidProfileName(n))
                {
                    MessageBox.Show(this, L.T("Digite um nome sem caracteres como \\ / : * ? \" < > |"), "ledz");
                    return;
                }
                if (settings.ProfileNames().Exists(delegate (string p) { return string.Equals(p, n, StringComparison.OrdinalIgnoreCase); }) &&
                    MessageBox.Show(this, L.T("Já existe um perfil com esse nome. Substituir?"), "ledz", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if (!TryProfile(delegate { settings.SaveProfile(n); })) return;
                name.Text = "";
                FillProfiles();
            };
            profileList.Controls.Add(SettingRow(L.T("Salvar as luzes atuais"), L.T("Dê um nome, por exemplo Jogo ou Noite."), box));

            page.Controls.Add(profileList);
            page.Controls.Add(title);
            FillProfiles();
            return page;
        }

        bool TryProfile(Action action)
        {
            try { action(); return true; }
            catch (Exception e) { MessageBox.Show(this, L.F("Não deu certo: {0}", e.Message), "ledz"); return false; }
        }

        void FillProfiles()
        {
            profileList.SuspendLayout();
            while (profileList.Controls.Count > 1)
            {
                Control old = profileList.Controls[1];
                profileList.Controls.Remove(old);
                old.Dispose();
            }
            if (settings.ProfileNames().Count > 0) profileList.Controls.Add(SectionLabel(L.T("Perfis salvos")));
            foreach (string p in settings.ProfileNames())
            {
                string n = p;
                var use = MakeButton(L.T("Usar"));
                var del = MakeButton(L.T("Apagar"));
                use.Width = del.Width = 88;
                var box = new Panel();
                box.Size = new Size(184, 36);
                del.Location = new Point(96, 0);
                box.Controls.Add(use);
                box.Controls.Add(del);
                use.Click += delegate
                {
                    if (!TryProfile(delegate { settings.LoadProfile(n); })) return;
                    ShowTarget();
                    Changed();
                };
                del.Click += delegate
                {
                    if (MessageBox.Show(this, L.F("Apagar o perfil {0}?", n), "ledz", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    // Adiado: a linha do botão é destruída ao refazer a lista.
                    BeginInvoke(new Action(delegate { if (TryProfile(delegate { settings.DeleteProfile(n); })) FillProfiles(); }));
                };
                profileList.Controls.Add(SettingRow(n, n == autoProfile ? L.F("Em uso agora por causa do {0}", autoProgram) : "", box));
            }
            profileList.Controls.Add(SectionLabel(L.T("Troca automática")));
            AddRuleRows();
            JoinRows(profileList);
            FitRows(profileList);
            profileList.ResumeLayout();
        }

        // Regras: "quando este programa estiver aberto, usar este perfil".
        void AddRuleRows()
        {
            List<string> saved = settings.ProfileNames();
            var field = new TextField("", 128, L.T("ex.: valorant"));
            var pick = new DropButton();
            pick.AccessibleName = L.T("Perfil da regra");
            pick.Hint = L.T("Perfil");
            foreach (string p in saved) pick.Items.Add(p);
            if (saved.Count > 0) pick.SelectedIndex = 0;
            var add = MakeButton(L.T("Adicionar"));
            var box = new Panel();
            box.Size = new Size(352, 36);
            field.Location = new Point(0, 0);
            pick.SetBounds(136, 0, 120, 36);
            add.SetBounds(264, 0, 88, 36);
            pick.BackColor = Theme.Card;
            box.Controls.Add(field); box.Controls.Add(pick); box.Controls.Add(add);
            add.Click += delegate
            {
                string program = Settings.ProgramKey(field.Box.Text);
                if (program.Length == 0 || program.IndexOf(';') >= 0) { MessageBox.Show(this, L.T("Digite o nome do programa, por exemplo valorant ou chrome."), "ledz"); return; }
                if (pick.SelectedItem == null) { MessageBox.Show(this, L.T("Salve um perfil primeiro, lá em cima."), "ledz"); return; }
                settings.Rules.RemoveAll(delegate (string[] r) { return Settings.ProgramKey(r[0]) == program; });
                settings.Rules.Add(new[] { program, pick.SelectedItem });
                Changed();
                BeginInvoke(new Action(delegate { FillProfiles(); CheckRules(); }));
            };
            profileList.Controls.Add(SettingRow(L.T("Perfil por programa"),
                saved.Count == 0 ? L.T("Salve um perfil primeiro. Depois escolha o programa e o perfil.") : L.T("O nome do programa é o que aparece no Gerenciador de Tarefas."), box));

            foreach (string[] rule in settings.Rules)
            {
                string[] r = rule;
                var remove = MakeButton(L.T("Remover"));
                remove.Width = 88;
                remove.Click += delegate
                {
                    settings.Rules.Remove(r);
                    Changed();
                    BeginInvoke(new Action(delegate { FillProfiles(); CheckRules(); }));
                };
                bool on = autoProgram != null && Settings.ProgramKey(autoProgram) == Settings.ProgramKey(r[0]);
                string hint = !saved.Contains(r[1]) ? L.F("O perfil {0} não existe mais.", r[1]) : on ? L.T("Ativa agora.") : L.T("Esperando o programa abrir.");
                profileList.Controls.Add(SettingRow(L.F("{0} usa {1}", r[0], r[1]), hint, remove));
            }
        }

        // Linha de ajuste: nome e explicação à esquerda, controle à direita. A altura segue o texto.
        Control SettingRow(string title, string hint, Control control)
        {
            var row = new CardPanel();
            row.Size = new Size(820, 64);
            row.Margin = new Padding(0);
            var t = MakeLabel(title, Theme.Font(10), Theme.Text);
            t.BackColor = Theme.Card;
            t.AutoEllipsis = true;
            var h = MakeLabel(hint, Theme.Font(9), Theme.Muted);
            h.BackColor = Theme.Card;
            if (!(control is Button)) control.BackColor = Theme.Card;
            if (control.AccessibleName == null) control.AccessibleName = title;
            row.Controls.Add(t);
            row.Controls.Add(h);
            row.Controls.Add(control);
            Action place = delegate
            {
                int w = Math.Max(80, row.Width - control.Width - 60);
                int hh = h.Text.Length == 0 ? 0 : TextRenderer.MeasureText(h.Text, h.Font, new Size(w - 6, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;
                row.Height = Math.Max(64, hh == 0 ? 0 : 36 + hh + 12);
                t.SetBounds(17, hh == 0 ? 21 : 13, w, 22);
                h.SetBounds(17, 35, w, hh);
                control.Location = new Point(row.Width - control.Width - 20, (row.Height - control.Height) / 2);
            };
            row.Resize += delegate { place(); };
            h.TextChanged += delegate { place(); };
            place();
            return row;
        }

        static Label SectionLabel(string text)
        {
            Label l = MakeLabel(text, Theme.Font(9.5f), Theme.Muted);
            l.Height = 20;
            l.Margin = new Padding(0, 24, 0, 8);
            return l;
        }

        // Linhas seguidas viram um cartão só, com um fio entre elas.
        static void JoinRows(FlowLayoutPanel list)
        {
            for (int i = 0; i < list.Controls.Count; i++)
            {
                var row = list.Controls[i] as CardPanel;
                if (row == null) { if (i == 0) list.Controls[i].Margin = new Padding(0, 0, 0, 8); continue; }
                row.First = i == 0 || !(list.Controls[i - 1] is CardPanel);
                row.Last = i == list.Controls.Count - 1 || !(list.Controls[i + 1] is CardPanel);
                row.Invalidate();
            }
        }

        // O FlowLayoutPanel guarda a área de rolagem das larguras antigas e deixava barras
        // sem nada para rolar; desligar e ligar AutoScroll refaz a conta.
        static void FitRows(FlowLayoutPanel list)
        {
            int w = Math.Max(300, Math.Min(960, list.Width - SystemInformation.VerticalScrollBarWidth - 8));
            Point at = list.AutoScrollPosition;
            list.SuspendLayout();
            list.AutoScroll = false;
            foreach (Control c in list.Controls) if (c.Tag == null) c.Width = w;
            list.ResumeLayout();
            list.AutoScroll = true;
            list.AutoScrollPosition = new Point(0, -at.Y);
        }

        static UiButton MakeButton(string text) { return new UiButton(text, false); }
        static UiButton MakeButton(string text, bool main) { return new UiButton(text, main); }

        // ---- capturas de tela para teste (--snapshot pasta) ----

        void StartSnapshot()
        {
            var t = new System.Windows.Forms.Timer();
            t.Interval = 2500;
            t.Tick += delegate
            {
                t.Stop();
                Directory.CreateDirectory(snapshotDir);
                // Minimizada, a janela mede 0 x 0 e não há o que capturar.
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                try
                {
                for (int i = 0; i < pages.Count; i++)
                {
                    ShowPage(i);
                    Refresh();
                    // Captura a janela inteira e guarda só a parte de dentro, sem a moldura.
                    Point inside = PointToScreen(Point.Empty);
                    using (var all = new Bitmap(Width, Height))
                    using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height))
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        DrawToBitmap(all, new Rectangle(0, 0, Width, Height));
                        g.DrawImage(all, Left - inside.X, Top - inside.Y, Width, Height);
                        bmp.Save(Path.Combine(snapshotDir, "page" + i + ".png"));
                    }
                }
                }
                finally { ExitApp(); } // com erro também: senão o processo ficava aberto
            };
            t.Start();
        }
    }
}
