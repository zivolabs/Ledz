// SPDX-License-Identifier: GPL-2.0-only
// Reportar um problema. O relatório é montado aqui, mostrado inteiro à pessoa e copiado para
// a área de transferência. O ledz não envia nada: quem publica é a pessoa, na página do GitHub.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Ledz
{
    static class Report
    {
        // Fabricantes de placas-mãe e aparelhos com luzes: só destes o relatório lista o USB.
        static readonly int[] Makers = { 0x048D, 0x0414, 0x0B05, 0x26CE, 0x1462, 0x0DB0, 0x31E3 };

        public static string Build(IList<RgbDevice> devices, string lastError)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ledz " + Updater.Show(Updater.Current));
            sb.AppendLine("Windows " + WindowsName());
            sb.AppendLine(L.F("Placa-mãe: {0}", (Board.Maker + " " + Board.Model(L.T("não informada"))).Trim()));
            sb.AppendLine();
            sb.AppendLine(L.T("Aparelhos no ledz:"));
            if (devices.Count == 0) sb.AppendLine(L.T("- nenhum"));
            foreach (RgbDevice d in devices)
            {
                var w = d as WaitingDevice;
                if (w != null)
                {
                    sb.AppendLine(L.F(w.Supported ? "- {0}: em teste, sem controle agora" : "- {0}: sem suporte", d.Name) + (w.Problem == null ? "" : " (" + w.Problem + ")"));
                    continue;
                }
                var zones = new List<string>();
                foreach (Zone z in d.Zones) zones.Add(L.T(z.Name) + " = " + z.LedCount);
                string name = d.Experimental ? L.F("{0} (em teste)", d.Name) : d.Name;
                sb.AppendLine("- " + (d.Failed ? L.F("{0} (parou de responder)", name) : name) + ": " + string.Join(", ", zones));
            }
            sb.AppendLine();
            sb.AppendLine(L.T("USB de luzes:"));
            int found = 0;
            foreach (HidInfo i in Hid.Enumerate(Makers))
            {
                // Teclas e mouse não interessam; a MSI usa uma página comum para as luzes.
                if (i.UsagePage < 0xFF00 && i.Vid != 0x1462 && i.Vid != 0x0DB0) continue;
                found++;
                sb.AppendLine(L.F("- {0:X4}:{1:X4} uso {2:X4}/{3:X2} tamanhos {4}/{5}/{6} {7}{8}", i.Vid, i.Pid, i.UsagePage, i.Usage,
                    i.InputLen, i.OutputLen, i.FeatureLen, i.Product.Trim(), i.Vid == 0x31E3 ? "" : i.Reports)); // o teclado já é conhecido
            }
            if (found == 0) sb.AppendLine(L.T("- nenhum"));
            string rivals = string.Join(", ", Engine.OpenRivals());
            sb.AppendLine();
            sb.AppendLine(L.F("Outros programas de luzes abertos: {0}", rivals.Length == 0 ? L.T("nenhum") : rivals));
            if (!string.IsNullOrEmpty(lastError)) sb.AppendLine(L.F("Último aviso: {0}", lastError));
            string log = LastErrors();
            sb.AppendLine(log.Length == 0 ? L.T("Erros anotados: nenhum") : L.F("Erros anotados:\r\n{0}", log));
            return Clean(sb.ToString());
        }

        static string WindowsName()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                if (k == null) return Environment.OSVersion.Version.ToString();
                int build;
                int.TryParse(Convert.ToString(k.GetValue("CurrentBuild")), out build);
                return (build >= 22000 ? "11" : "10") + " " + k.GetValue("DisplayVersion") + " (" + build + ")";
            }
        }

        // Os três últimos erros do arquivo de erros, encurtados.
        static string LastErrors()
        {
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ledz", "erros.log");
                if (!File.Exists(file)) return "";
                string[] parts = File.ReadAllText(file).Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
                var sb = new StringBuilder();
                for (int i = Math.Max(0, parts.Length - 3); i < parts.Length; i++)
                    sb.AppendLine((parts[i].Length > 1200 ? parts[i].Substring(0, 1200) + "..." : parts[i]).Trim().Replace("\n", "\r\n"));
                return sb.ToString().TrimEnd();
            }
            catch { return ""; }
        }

        // Tira o que identifica a pessoa: pasta pessoal, nome de usuário e nome do PC.
        public static string Clean(string text) { return Clean(text, Environment.UserName, Environment.MachineName); }

        public static string Clean(string text, string user, string machine)
        {
            text = Regex.Replace(text, @"[A-Za-z]:\\Users\\[^\\\r\n""]+", L.T("(pasta pessoal)"), RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"S-1-5-21-[\d-]+", L.T("(usuário)"));
            text = Hide(text, machine, "(PC)");
            return Hide(text, user, L.T("(usuário)"));
        }

        static string Hide(string text, string name, string with)
        {
            if (string.IsNullOrEmpty(name)) return text;
            return Regex.Replace(text, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", with, RegexOptions.IgnoreCase);
        }

        public static string Compose(string story, string report)
        {
            story = story.Trim();
            return L.F("### O que aconteceu\r\n{0}\r\n\r\n### Relatório do ledz\r\n```\r\n{1}\r\n```\r\n", story.Length == 0 ? L.T("(escreva aqui)") : story, report.Trim());
        }

        // O endereço leva só um texto fixo: o relatório vai pela área de transferência.
        public static string IssueUrl
        {
            get { return Updater.Repo == null ? null : Updater.Repo + "/issues/new?body=" + Uri.EscapeDataString(L.T("Cole aqui o relatório do ledz (Ctrl+V).")); }
        }
    }

    sealed class ReportDialog : Form
    {
        readonly TextBox story = new TextBox(), details = new TextBox();
        readonly Label done = new Label();

        public ReportDialog(string report)
        {
            Text = L.T("Reportar um problema");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 560);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;

            Caption(L.T("O que aconteceu, e o que você esperava?"), 24);
            Box(story, 48, 112, Theme.Font(10));
            story.AccessibleName = L.T("O que aconteceu");
            Caption(L.T("Isto vai junto. O seu nome de usuário e o nome do PC foram retirados"), 176);
            Box(details, 200, 248, Theme.Font(9));
            details.AccessibleName = L.T("Relatório");
            details.ReadOnly = true;
            details.Text = report;

            bool web = Report.IssueUrl != null;
            Caption(web
                ? L.T("O ledz não envia nada sozinho. No GitHub, cole com Ctrl+V. É preciso ter conta lá, e o que você publicar fica público")
                : L.T("O ledz não envia nada sozinho. O texto é copiado para você colar onde quiser"), 456);
            var line = new Panel();
            line.BackColor = Theme.Border;
            line.SetBounds(24, 488, 712, 1);
            Controls.Add(line);

            done.Font = Theme.Font(9);
            done.ForeColor = Theme.Good;
            done.SetBounds(21, 514, 240, 22);
            Controls.Add(done);

            var main = new UiButton(web ? L.T("Copiar e abrir o GitHub") : L.T("Copiar relatório"), true);
            main.SetBounds(web ? 560 : 592, 504, web ? 176 : 144, 36);
            main.Click += delegate { if (CopyAll() && web) Open(); };
            int left = main.Left;
            var close = new UiButton(L.T("Fechar"), false);
            close.DialogResult = DialogResult.Cancel;
            if (web)
            {
                var copy = new UiButton(L.T("Só copiar"), false);
                copy.SetBounds(left - 104, 504, 96, 36);
                copy.Click += delegate { CopyAll(); };
                left = copy.Left;
                close.SetBounds(left - 96, 504, 88, 36);
                Controls.Add(close); Controls.Add(copy);
            }
            else { close.SetBounds(left - 96, 504, 88, 36); Controls.Add(close); }
            Controls.Add(main);
            CancelButton = close;
        }

        void Caption(string text, int y)
        {
            var l = new Label();
            l.Text = text;
            l.Font = Theme.Font(9);
            l.ForeColor = Theme.Muted;
            l.UseMnemonic = false;
            l.SetBounds(21, y, 718, 20);
            Controls.Add(l);
        }

        void Box(TextBox t, int y, int h, Font font)
        {
            var frame = new Panel();
            frame.BackColor = Theme.Card;
            frame.SetBounds(24, y, 712, h);
            t.Multiline = true;
            t.BorderStyle = BorderStyle.None;
            t.BackColor = Theme.Card;
            t.ForeColor = Theme.Text;
            t.Font = font;
            if (t == details) t.ScrollBars = ScrollBars.Vertical;
            MainForm.DarkScroll(t);
            t.SetBounds(12, 12, 692, h - 24);
            frame.Controls.Add(t);
            Controls.Add(frame);
        }

        bool CopyAll()
        {
            try { Clipboard.SetText(Report.Compose(story.Text, details.Text)); }
            catch (Exception e) { MessageBox.Show(this, L.F("Não deu para copiar: {0}", e.Message), "ledz"); return false; }
            done.Text = L.T("Copiado");
            return true;
        }

        void Open()
        {
            try { using (Process.Start(Report.IssueUrl)) { } }
            catch (Exception e) { MessageBox.Show(this, L.F("Não deu para abrir o navegador: {0}", e.Message), "ledz"); }
        }
    }
}
