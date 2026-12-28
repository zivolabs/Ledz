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
            sb.AppendLine("Placa-mãe: " + (Board.Maker + " " + Board.Model("não informada")).Trim());
            sb.AppendLine();
            sb.AppendLine("Aparelhos no ledz:");
            if (devices.Count == 0) sb.AppendLine("- nenhum");
            foreach (RgbDevice d in devices)
            {
                var w = d as WaitingDevice;
                if (w != null)
                {
                    sb.AppendLine("- " + d.Name + ": " + (w.Supported ? "em teste, sem controle agora" : "sem suporte") + (w.Problem == null ? "" : " (" + w.Problem + ")"));
                    continue;
                }
                var zones = new List<string>();
                foreach (Zone z in d.Zones) zones.Add(z.Name + " = " + z.LedCount);
                sb.AppendLine("- " + d.Name + (d.Experimental ? " (em teste)" : "") + (d.Failed ? " (parou de responder)" : "") + ": " + string.Join(", ", zones));
            }
            sb.AppendLine();
            sb.AppendLine("USB de luzes:");
            int found = 0;
            foreach (HidInfo i in Hid.Enumerate(Makers))
            {
                // Teclas e mouse não interessam; a MSI usa uma página comum para as luzes.
                if (i.UsagePage < 0xFF00 && i.Vid != 0x1462 && i.Vid != 0x0DB0) continue;
                found++;
                sb.AppendLine(string.Format("- {0:X4}:{1:X4} uso {2:X4}/{3:X2} tamanhos {4}/{5}/{6} {7}{8}", i.Vid, i.Pid, i.UsagePage, i.Usage,
                    i.InputLen, i.OutputLen, i.FeatureLen, i.Product.Trim(), i.Vid == 0x31E3 ? "" : i.Reports)); // o teclado já é conhecido
            }
            if (found == 0) sb.AppendLine("- nenhum");
            string rivals = string.Join(", ", Engine.OpenRivals());
            sb.AppendLine();
            sb.AppendLine("Outros programas de luzes abertos: " + (rivals.Length == 0 ? "nenhum" : rivals));
            if (!string.IsNullOrEmpty(lastError)) sb.AppendLine("Último aviso: " + lastError);
            string log = LastErrors();
            sb.AppendLine(log.Length == 0 ? "Erros anotados: nenhum" : "Erros anotados:\r\n" + log);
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
            text = Regex.Replace(text, @"[A-Za-z]:\\Users\\[^\\\r\n""]+", "(pasta pessoal)", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"S-1-5-21-[\d-]+", "(usuário)");
            text = Hide(text, machine, "(PC)");
            return Hide(text, user, "(usuário)");
        }

        static string Hide(string text, string name, string with)
        {
            if (string.IsNullOrEmpty(name)) return text;
            return Regex.Replace(text, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", with, RegexOptions.IgnoreCase);
        }

        public static string Compose(string story, string report)
        {
            story = story.Trim();
            return "### O que aconteceu\r\n" + (story.Length == 0 ? "(escreva aqui)" : story) + "\r\n\r\n### Relatório do ledz\r\n```\r\n" + report.Trim() + "\r\n```\r\n";
        }

        // O endereço leva só um texto fixo: o relatório vai pela área de transferência.
        public static string IssueUrl
        {
            get { return Updater.Repo == null ? null : Updater.Repo + "/issues/new?body=" + Uri.EscapeDataString("Cole aqui o relatório do ledz (Ctrl+V)."); }
        }
    }

    sealed class ReportDialog : Form
    {
        readonly TextBox story = new TextBox(), details = new TextBox();
        readonly Label done = new Label();

        public ReportDialog(string report)
        {
            Text = "Reportar um problema";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 560);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;

            Caption("O que aconteceu, e o que você esperava?", 24);
            Box(story, 48, 112, Theme.Font(10));
            story.AccessibleName = "O que aconteceu";
            Caption("Isto vai junto. O seu nome de usuário e o nome do PC foram retirados", 176);
            Box(details, 200, 248, Theme.Font(9));
            details.AccessibleName = "Relatório";
            details.ReadOnly = true;
            details.Text = report;

            bool web = Report.IssueUrl != null;
            Caption(web
                ? "O ledz não envia nada sozinho. No GitHub, cole com Ctrl+V. É preciso ter conta lá, e o que você publicar fica público"
                : "O ledz não envia nada sozinho. O texto é copiado para você colar onde quiser", 456);
            var line = new Panel();
            line.BackColor = Theme.Border;
            line.SetBounds(24, 488, 712, 1);
            Controls.Add(line);

            done.Font = Theme.Font(9);
            done.ForeColor = Theme.Good;
            done.SetBounds(21, 514, 240, 22);
            Controls.Add(done);

            var main = new UiButton(web ? "Copiar e abrir o GitHub" : "Copiar relatório", true);
            main.SetBounds(web ? 560 : 592, 504, web ? 176 : 144, 36);
            main.Click += delegate { if (CopyAll() && web) Open(); };
            int left = main.Left;
            var close = new UiButton("Fechar", false);
            close.DialogResult = DialogResult.Cancel;
            if (web)
            {
                var copy = new UiButton("Só copiar", false);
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
            catch (Exception e) { MessageBox.Show(this, "Não deu para copiar: " + e.Message, "ledz"); return false; }
            done.Text = "Copiado";
            return true;
        }

        void Open()
        {
            try { using (Process.Start(Report.IssueUrl)) { } }
            catch (Exception e) { MessageBox.Show(this, "Não deu para abrir o navegador: " + e.Message, "ledz"); }
        }
    }
}
