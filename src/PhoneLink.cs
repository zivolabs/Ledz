// SPDX-License-Identifier: GPL-2.0-only
// O lado da janela no controle pelo telefone: responde aos pedidos e mostra o código QR.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace Ledz
{
    partial class MainForm
    {
        PhoneServer phone;
        string phoneProblem;            // por que não ligou, ou null
        Action refreshSettings;         // passa os ajustes para a página Configurações, se já existir
        DateTime draftUntil = DateTime.MaxValue;   // até quando as luzes mostram o rascunho do telefone
        const string Draft = "rascunho";
        string statusText = "";
        bool statusOk;

        // Liga ou desliga conforme o ajuste. Desligado, não há porta aberta nem thread.
        void UpdatePhone()
        {
            phoneProblem = null;
            if (!settings.Phone) { StopPhone(); return; }
            if (phone != null) return;
            if (!PhoneServer.ValidKey(settings.PhoneKey)) { settings.PhoneKey = PhoneServer.NewKey(); settings.Save(); }
            var p = new PhoneServer(settings.PhoneKey, PhoneCall);
            try { p.Start(); phone = p; }
            catch (SocketException e) { phoneProblem = e.Message; }
        }

        // Algo que o telefone mostra mudou.
        void PhoneNews() { if (phone != null) phone.Notify(); }

        void StopPhone()
        {
            if (phone != null) phone.Stop();
            phone = null;
        }

        // Fora da thread da janela: os ajustes só são lidos e mudados nela.
        string PhoneCall(string what, string body)
        {
            return (string)Invoke(new Func<string>(delegate { return PhoneAnswer(what, body); }));
        }

        static bool IsKeyboard(RgbDevice d)
        {
            foreach (Zone z in d.Zones) if (z.Matrix != null) return true;
            return false;
        }

        // Aparelhos que o ledz controla agora: teclados, ou o resto (placa-mãe e fitas).
        List<string> PhoneDevices(bool keyboards)
        {
            var list = new List<string>();
            foreach (RgbDevice d in lastDevices)
                if (!(d is WaitingDevice) && settings.IsEnabled(d.Name) && IsKeyboard(d) == keyboards) list.Add(d.Name);
            return list;
        }

        string PhoneAnswer(string what, string body)
        {
            if (what == "GET /api/info") return PhoneInfo();
            if (what == "GET /api/state") return PhoneState();
            if (what == "POST /api/off")
            {
                if (body != "0" && body != "1") return null;
                if (LightsOff != (body == "1")) ToggleLightsOff();
                return PhoneState();
            }
            if (what == "POST /api/light") return PhoneLight(body) ? PhoneState() : null;
            if (what == "POST /api/fav")
            {
                // Uma linha por favorito, na ordem.
                var favs = new List<string>();
                foreach (string id in body.Split('\n')) if (Effects.Find(id) != null && !favs.Contains(id)) favs.Add(id);
                settings.Favorites = favs;
                Changed();
                return PhoneState();
            }
            if (what == "POST /api/pc")
            {
                // Como a pessoa montou o PC em 3D. O ledz só guarda, numa linha.
                if (body.Length > 1500 || body.Length < 2 || body[0] != '{') return null;
                foreach (char c in body) if (c < ' ') return null;
                settings.PhonePc = body;
                Changed();
                return PhoneState();
            }
            if (what == "POST /api/cfg") return PhoneSetting(body) ? PhoneState() : null;
            if (what == "POST /api/try") return PhoneTry(body) ? "{}" : null;
            if (what == "POST /api/edit") return PhoneEdit(body);
            if (what == "POST /api/del")
            {
                EffectInfo e = Effects.Find(body);
                if (editing || e == null || e.Edit == null || !MyEffects.All.Contains(e)) return null;
                DeleteEffect(e);
                EndPhoneDraft();
                if (built) { RebuildMine(); ShowTarget(); }
                Changed();
                return PhoneState();
            }
            return null;
        }

        // Uma linha "chave=valor". Só o que faz sentido mudar de longe.
        bool PhoneSetting(string body)
        {
            string[] p = body.Split('=');
            int n;
            if (p.Length != 2 || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out n)) return false;
            if (p[0] == "cycle" && Array.IndexOf(new[] { 0, 1, 5, 15, 30 }, n) >= 0) { settings.CycleMinutes = n; ResetCycle(); }
            else if (p[0] == "fps" && (n == 15 || n == 30 || n == 60)) settings.Fps = n;
            else if (p[0] == "lock" && n < 2) settings.OffWhenLocked = n == 1;
            else if (p[0] == "night" && n < 2) settings.NightOff = n == 1;
            else if (p[0] == "from" && n < 24) settings.NightFrom = n;
            else if (p[0] == "to" && n < 24) settings.NightTo = n;
            else return false;
            if (refreshSettings != null) refreshSettings();
            Changed();
            CheckRules();
            return true;
        }

        // Guarda um efeito da pessoa. Na primeira linha, qual (vazia = novo); depois, as linhas do arquivo dele.
        string PhoneEdit(string body)
        {
            string[] lines = body.Split('\n');
            string id = lines[0];
            EffectInfo old = Effects.Find(id);
            if (editing || (id.Length > 0 && (old == null || !MyEffects.All.Contains(old))) || (id.Length == 0 && MyEffects.All.Count >= 200)) return null;
            EffectInfo e = MyEffects.Read(id.Length > 0 ? id : MyEffects.NewId(), lines);
            if (e == null) return null;
            MyEffects.Save(e);
            EndPhoneDraft();
            if (built) { RebuildMine(); ShowTarget(); }
            Changed();
            return "{\"id\":" + Json.Text(e.Id) + "}";
        }

        // Mostra nas luzes o efeito que está a ser editado no telefone, sem o guardar. Linhas: alvo,
        // luz e o arquivo do efeito. Vazio termina; sem notícias do telefone, termina sozinho.
        bool PhoneTry(string body)
        {
            if (editing) return false;
            if (body.Length == 0) { EndPhoneDraft(); return true; }
            string[] lines = body.Split('\n');
            if (lines.Length < 3 || lines[1].Split(';').Length != 5) return false;
            EffectInfo e = MyEffects.Read(Draft, lines);
            if (e == null) return false;
            var l = new Light();
            l.Unpack(lines[1].Split(';'));
            l.Effect = Draft;
            Settings s = settings.Clone();
            if (lines[0] == "all") { s.Overrides.Clear(); s.Main = l; }
            else if (lines[0] == "pc" || lines[0] == "kb") foreach (string name in PhoneDevices(lines[0] == "kb")) s.Overrides[name] = l;
            else return false;
            Effects.Register(e);
            engine.Update(s);
            draftUntil = DateTime.UtcNow.AddSeconds(25);
            return true;
        }

        // O rascunho continua registrado: a transição das luzes ainda o usa por um instante.
        void EndPhoneDraft()
        {
            if (draftUntil == DateTime.MaxValue) return;
            draftUntil = DateTime.MaxValue;
            engine.Update(Effective());
        }

        // "all", "pc" ou "kb" na primeira linha; na segunda, a luz como nos ajustes.
        bool PhoneLight(string body)
        {
            string[] p = body.Split('\n');
            if (p.Length != 2) return false;
            string[] v = p[1].Split(';');
            if (v.Length != 5 || Effects.Find(v[0]) == null) return false;
            var l = new Light();
            l.Unpack(v);
            beforeOff = null;
            if (p[0] == "all") { settings.Overrides.Clear(); settings.Main = l; }
            else if (p[0] == "pc" || p[0] == "kb")
            {
                foreach (string name in PhoneDevices(p[0] == "kb"))
                {
                    var own = new Light();
                    own.CopyFrom(l);
                    settings.Overrides[name] = own;
                }
            }
            else return false;
            if (built) ShowTarget();
            Changed();
            return true;
        }

        static void PackLight(StringBuilder sb, string name, Light l)
        {
            sb.Append(sb[sb.Length - 1] == '{' ? "" : ",").Append(Json.Text(name)).Append(":").Append(Json.Text(l.Pack()));
        }

        string PhoneState()
        {
            Settings s = LightsOff && beforeOff != null ? beforeOff : settings;  // apagado, mostra o que volta ao acender
            List<string> pc = PhoneDevices(false), kb = PhoneDevices(true);
            var sb = new StringBuilder("{\"lights\":{");
            PackLight(sb, "all", s.Main);
            if (pc.Count > 0 && s.Overrides.ContainsKey(pc[0])) PackLight(sb, "pc", s.Overrides[pc[0]]);
            if (kb.Count > 0 && s.Overrides.ContainsKey(kb[0])) PackLight(sb, "kb", s.Overrides[kb[0]]);
            sb.Append("},\"off\":").Append(LightsOff ? "true" : "false");
            sb.Append(",\"has\":[").Append(pc.Count > 0 ? "\"pc\"" : "").Append(pc.Count > 0 && kb.Count > 0 ? "," : "").Append(kb.Count > 0 ? "\"kb\"" : "").Append("]");
            sb.Append(",\"favs\":[");
            for (int i = 0; i < settings.Favorites.Count; i++) sb.Append(i == 0 ? "" : ",").Append(Json.Text(settings.Favorites[i]));
            sb.Append("],\"ok\":").Append(statusOk ? "true" : "false").Append(",\"status\":").Append(Json.Text(statusText));
            sb.Append(",\"rule\":").Append(Json.Text(autoProfile));
            sb.Append(",\"night\":").Append(settings.InNight(DateTime.Now.Hour) ? "true" : "false");
            sb.Append(",\"pc\":").Append(Json.Text(settings.PhonePc));
            sb.AppendFormat(CultureInfo.InvariantCulture, ",\"mine\":{0},\"cfg\":{{\"cycle\":{1},\"fps\":{2},\"lock\":{3},\"night\":{4},\"from\":{5},\"to\":{6}}}", MyEffects.Version,
                settings.CycleMinutes, settings.Fps, settings.OffWhenLocked ? 1 : 0, settings.NightOff ? 1 : 0, settings.NightFrom, settings.NightTo);
            sb.Append(",\"rev\":\"").Append(phone == null ? "" : phone.Rev).Append("\",\"build\":\"").Append(PhoneServer.Build);
            sb.Append("\",\"lang\":\"").Append(L.English ? "en" : "pt").Append("\"}");
            return sb.ToString();
        }

        // O que quase nunca muda: peças do PC e nomes dos efeitos na língua do ledz.
        string PhoneInfo()
        {
            string board = "", card = "";
            int sticks = 0;
            try { board = Hardware.Motherboard; card = Hardware.Gpu; sticks = Hardware.MemorySticks; }
            catch (Exception e) { if (!(e is EntryPointNotFoundException || e is DllNotFoundException || e is System.Security.SecurityException || e is UnauthorizedAccessException)) throw; }
            List<string> kb = PhoneDevices(true);
            var sb = new StringBuilder("{\"version\":" + Json.Text(Updater.Show(Updater.Current)));
            sb.Append(",\"hw\":{\"gpu\":").Append(Json.Text(card)).Append(",\"placa\":").Append(Json.Text(board));
            sb.Append(",\"mem\":").Append(sticks.ToString(CultureInfo.InvariantCulture)).Append(",\"teclado\":").Append(Json.Text(kb.Count > 0 ? kb[0] : ""));
            sb.Append("},\"effects\":[");
            bool first = true;
            var all = new List<EffectInfo>(MyEffects.All);
            all.AddRange(Effects.All);
            foreach (EffectInfo e in all)
            {
                sb.Append(first ? "{" : ",{").Append("\"id\":").Append(Json.Text(e.Id)).Append(",\"name\":").Append(Json.Text(e.Name));
                sb.Append(",\"desc\":").Append(Json.Text(e.Description)).Append(",\"c2\":").Append(Json.Text(e.Color2Label));
                if (e.Edit != null) sb.AppendFormat(CultureInfo.InvariantCulture, ",\"base\":{0},\"edit\":\"{1};{2};{3};{4};{5};{6}\"", Json.Text(e.Edit.Base), e.Edit.ColorText, e.Edit.Size, e.Edit.Angle, e.Edit.Hue, e.Edit.Saturation, e.Edit.Mirror ? 1 : 0);
                sb.Append("}");
                first = false;
            }
            return sb.Append("]}").ToString();
        }

        void ShowPhoneCode()
        {
            using (var d = new PhoneDialog(PhoneServer.LocalAddress(), settings.PhoneKey, phoneProblem, delegate
            {
                settings.PhoneKey = PhoneServer.NewKey();
                if (phone != null) phone.ChangeKey(settings.PhoneKey);
                settings.Save();
                return settings.PhoneKey;
            })) d.ShowDialog(this);
        }
    }

    // O código para ler com a câmera do telefone. Só é preciso uma vez.
    sealed class PhoneDialog : Form
    {
        bool[,] code;
        readonly string address;

        static string Link(string address, string key) { return "http://" + address + ":" + PhoneServer.Port + "/#" + key; }

        public PhoneDialog(string address, string key, string problem, Func<string> newKey)
        {
            this.address = address;
            Text = L.T("Ligar um telefone");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(664, 372);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            DoubleBuffered = true;

            var close = new UiButton(L.T("Fechar"), true);
            close.DialogResult = DialogResult.Cancel;
            close.SetBounds(552, 316, 88, 36);
            Controls.Add(close);
            CancelButton = close;

            if (problem != null || address == null)
            {
                Line(problem != null ? L.F("O controle pelo telefone não ligou: {0}", problem) : L.T("O PC não está ligado a nenhuma rede. Ligue-o ao Wi-Fi ou ao cabo e abra esta janela de novo."), 24, 24, 616, 80, Theme.Font(10), Theme.Text);
                return;
            }
            code = Qr.Make(Link(address, key));
            Line(L.T("Leia com a câmera do telefone"), 348, 24, 292, 26, Theme.Display(13), Theme.Text);
            Line(L.T("O telefone precisa estar no mesmo Wi-Fi do PC. Só é preciso ler uma vez: a página mostra como ficar com o ledz no telefone."), 348, 58, 292, 76, Theme.Font(10), Theme.Muted);
            string care = L.T("Quem ler este código pode mudar as suas luzes.");
            bool ready = Firewall.Ready;
            Label note = Line(ready ? care : L.T("O Windows ainda não deixa o telefone chegar ao ledz. Clique em Permitir e confirme."), 348, 140, 292, 60, Theme.Font(10), ready ? Theme.Muted : Theme.Text);
            Label done = Line("", 348, ready ? 256 : 300, ready ? 292 : 196, ready ? 40 : 60, Theme.Font(9), Theme.Good);
            var other = new UiButton(L.T("Desligar os telefones"), false);
            other.SetBounds(351, ready ? 210 : 256, 180, 36);
            if (!ready)
            {
                var allow = new UiButton(L.T("Permitir"), true);
                allow.SetBounds(351, 210, 180, 36);
                allow.Click += delegate
                {
                    if (!Firewall.Allow()) return;
                    note.Text = care;
                    note.ForeColor = Theme.Muted;
                    allow.Visible = false;
                };
                Controls.Add(allow);
            }
            other.Click += delegate
            {
                code = Qr.Make(Link(this.address, newKey()));
                done.Text = L.T("Código novo. Os telefones ligados antes precisam ler este.");
                Invalidate();
            };
            Controls.Add(other);
        }

        Label Line(string text, int x, int y, int w, int h, Font font, Color color)
        {
            var l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.UseMnemonic = false;
            l.SetBounds(x, y, w, h);
            Controls.Add(l);
            return l;
        }

        // Claro com quadrados escuros, com a margem de 4 que os leitores pedem.
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (code == null) return;
            int side = 300 * ClientSize.Width / 664, step = side / (Qr.Size + 8), all = step * (Qr.Size + 8), at = 24 * ClientSize.Width / 664;
            e.Graphics.FillRectangle(Brushes.White, at, at, all, all);
            for (int y = 0; y < Qr.Size; y++)
                for (int x = 0; x < Qr.Size; x++)
                    if (code[y, x]) e.Graphics.FillRectangle(Brushes.Black, at + (x + 4) * step, at + (y + 4) * step, step, step);
        }
    }
}
