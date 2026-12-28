// SPDX-License-Identifier: GPL-2.0-only
// Assistente que descobre quantos LEDs há numa fita: acende um LED vermelho e
// pergunta se a pessoa o vê, cortando as possibilidades ao meio a cada resposta.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Ledz
{
    // Só a conta, sem janela nem aparelho.
    sealed class LedCounter
    {
        public const int All = -1;          // fita inteira vermelha: há alguma coisa ligada?
        readonly int max;
        readonly Stack<int[]> history = new Stack<int[]>();
        int lo, hi;                         // a resposta está entre lo e hi

        public LedCounter(int max) { this.max = max; hi = max; }

        public bool Done { get { return lo == hi; } }
        public int Count { get { return lo; } }
        public bool CanGoBack { get { return history.Count > 0; } }
        public int Step { get { return history.Count + 1; } }

        // LED a acender agora, contando a partir de 1, ou All.
        public int Led { get { return lo == 0 ? All : (lo + hi + 1) / 2; } }

        public void Answer(bool visible)
        {
            if (Done) return;
            int led = Led;
            history.Push(new[] { lo, hi });
            if (led == All) { if (visible) lo = 1; else hi = 0; }
            else if (visible) lo = led;
            else hi = led - 1;
        }

        public void Back()
        {
            if (history.Count == 0) return;
            int[] was = history.Pop();
            lo = was[0]; hi = was[1];
        }
    }

    sealed class CountDialog : Form
    {
        readonly Engine engine;
        readonly string device, zone;
        readonly int max;
        readonly LedCounter counter;
        readonly Label step = new Label(), question = new Label(), help = new Label();
        readonly UiButton yes, no, back, less, more, save, cancel;
        readonly Timer poll = new Timer();
        object shown;                       // pedido atual feito ao motor
        DateTime askedAt;
        bool result;
        public int Count;                   // resposta final

        public CountDialog(Engine engine, string device, string zone, int max)
        {
            this.engine = engine; this.device = device; this.zone = zone; this.max = max;
            counter = new LedCounter(max);
            Text = L.F("Contar os LEDs de {0}", L.T(zone));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(480, 268);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;

            Place(step, Theme.Font(9), Theme.Muted, 20, 20);
            Place(question, Theme.Display(16), Theme.Text, 44, 32);
            Place(help, Theme.Font(10), Theme.Muted, 84, 100);

            yes = Add(L.T("Sim, vejo"), true, 24, 200, 120);
            no = Add(L.T("Não vejo"), false, 152, 200, 120);
            back = Add(L.T("Voltar"), false, 296, 200, 72);
            cancel = Add(L.T("Cancelar"), false, 376, 200, 80);
            less = Add("−", false, 24, 200, 40);
            more = Add("+", false, 72, 200, 40);
            save = Add(L.T("Salvar"), true, 120, 200, 120);
            less.AccessibleName = L.T("Um LED a menos");
            more.AccessibleName = L.T("Um LED a mais");

            yes.Click += delegate { Answer(true); };
            no.Click += delegate { Answer(false); };
            back.Click += delegate { counter.Back(); result = false; Ask(); };
            less.Click += delegate { Count = Math.Max(0, Count - 1); ShowResult(); };
            more.Click += delegate { Count = Math.Min(max, Count + 1); ShowResult(); };
            save.Click += delegate { DialogResult = DialogResult.OK; };
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;

            poll.Interval = 100;
            poll.Tick += delegate { Poll(); };
        }

        void Place(Label l, Font font, Color color, int top, int height)
        {
            l.Font = font; l.ForeColor = color; l.UseMnemonic = false;
            l.SetBounds(22, top, 436, height);
            Controls.Add(l);
        }

        UiButton Add(string text, bool main, int x, int y, int width)
        {
            var b = new UiButton(text, main);
            b.SetBounds(x, y, width, 40);
            Controls.Add(b);
            return b;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Ask(); poll.Start(); }

        protected override void OnFormClosed(FormClosedEventArgs e) { poll.Stop(); base.OnFormClosed(e); }

        protected override void Dispose(bool disposing) { if (disposing) poll.Dispose(); base.Dispose(disposing); }

        void Answer(bool visible)
        {
            counter.Answer(visible);
            if (counter.Done) { result = true; Count = counter.Count; ShowResult(); }
            else Ask();
        }

        void Light(int led)
        {
            shown = engine.ProbeZone(device, zone, led);
            askedAt = DateTime.UtcNow;
            Poll();
        }

        void Ask()
        {
            bool all = counter.Led == LedCounter.All;
            step.Text = L.F("Pergunta {0} (no máximo 9)", counter.Step);
            question.Text = all ? L.T("Vê luzes vermelhas?") : L.T("Vê uma luz vermelha?");
            help.Text = all
                ? L.F("Olhe para o que está ligado em {0}. Se nada acendeu, responda \"Não vejo\".", L.T(zone))
                : L.T("É uma só, no fim das azuis. Se só houver azuis, responda \"Não vejo\".");
            Light(counter.Led);
        }

        void ShowResult()
        {
            step.Text = L.T("Resultado");
            question.Text = Count == 0 ? L.F("Nada ligado em {0}", L.T(zone)) : Count == 1 ? "1 LED" : Count + " LEDs";
            help.Text = Count == 0
                ? L.T("Salvar com 0 deixa de mandar cores para esta saída. Se há algo ligado aqui, use Voltar.")
                : L.T("O vermelho deve ser o último LED da fita. Se não for, acerte com − e +.");
            Light(Count == 0 ? LedCounter.All : Count);
        }

        // Só deixa responder depois de a luz ter mesmo ido para a placa. Sem isto, uma placa
        // que parou de responder pareceria uma fita vazia.
        void Poll()
        {
            bool ready = engine.ProbeReady(shown);
            yes.Visible = no.Visible = !result;
            less.Visible = more.Visible = save.Visible = result;
            back.Visible = counter.CanGoBack;
            yes.Enabled = no.Enabled = save.Enabled = less.Enabled = more.Enabled = ready;
            if (!ready && (DateTime.UtcNow - askedAt).TotalSeconds > 8)
                help.Text = L.T("A placa não respondeu. Feche outros programas de RGB, cancele e tente de novo.");
        }
    }
}
