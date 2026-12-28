// SPDX-License-Identifier: GPL-2.0-only
// Janela de edição de um efeito. Cada mudança aparece na prévia e nas luzes de verdade;
// só fica guardada em Salvar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Ledz
{
    // Uma paleta pronta: clique para usar.
    sealed class PaletteStrip : PaintedControl
    {
        public readonly Color[] Colors;

        public PaletteStrip(string name, params int[] rgb)
        {
            Colors = new Color[rgb.Length];
            for (int i = 0; i < rgb.Length; i++) Colors[i] = Color.FromArgb(rgb[i] >> 16 & 255, rgb[i] >> 8 & 255, rgb[i] & 255);
            Text = name;
            Size = new Size(108, 52);
            Cursor = Cursors.Hand;
            Focusable(AccessibleRole.PushButton);
            AccessibleName = L.F("Paleta {0}", name);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, Hover ? Theme.CardHover : Theme.Card, r, 8);
            float w = (Width - 16f) / Colors.Length;
            for (int i = 0; i < Colors.Length; i++) Theme.FillRound(g, Colors[i], new RectangleF(8 + i * w, 8, w - 3, 12), 3);
            Theme.Draw(g, Text, Theme.Font(9), Hover ? Theme.Text : Theme.Muted, new RectangleF(5, 27, Width - 8, 18), false);
            DrawFocus(g, r, 8);
        }
    }

    sealed class EditorDialog : Form
    {
        readonly string id;
        readonly EffectEdit edit;
        readonly Light look = new Light();
        readonly Action<EffectInfo> preview;       // mostra o rascunho nas luzes
        readonly PreviewBar bar;
        readonly Timer anim = new Timer();
        readonly TextField name;
        readonly DropButton motion = new DropButton();
        readonly List<string> motionIds = new List<string>();
        readonly Slider size = new Slider(), angle = new Slider(), hue = new Slider(), sat = new Slider();
        readonly Label sizeValue, angleValue, hueValue, satValue;
        readonly Toggle mirror = new Toggle();
        readonly Chip own = new Chip(L.T("Do efeito")), mine = new Chip(L.T("Minhas cores"));
        readonly Panel hueRow = new Panel(), paletteRow = new Panel(), satRow = new Panel();
        readonly List<ColorSwatch> swatches = new List<ColorSwatch>();
        readonly UiButton more = new UiButton("+", false), less = new UiButton("−", false);
        // Guardadas ao voltar para "Do efeito", para não perder o que a pessoa escolheu.
        List<Color> lastColors = new List<Color> { Color.FromArgb(255, 60, 0), Color.FromArgb(255, 0, 130), Color.FromArgb(60, 0, 255) };
        bool filling;

        public EffectInfo Result { get; private set; }
        public bool DeleteAsked { get; private set; }

        public EditorDialog(EffectInfo draft, bool isNew, Light light, Action<EffectInfo> preview)
        {
            id = draft.Id;
            edit = draft.Edit.Copy();
            look.CopyFrom(light);
            look.Effect = id;
            Result = draft;
            this.preview = preview;

            Text = isNew ? L.F("Criar um efeito a partir de {0}", Effects.Find(edit.Base).Name) : L.F("Editar {0}", draft.Name);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 572);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            KeyPreview = true;

            bar = new PreviewBar(delegate { return look; });
            bar.SetBounds(24, 24, 712, 116);
            Controls.Add(bar);

            // Esquerda: nome e movimento
            Caption(L.T("Nome"), 24, 160);
            name = new TextField(draft.Name, 344, L.T("Nome do efeito"));
            name.BackColor = Theme.Bg;
            name.Location = new Point(24, 184);
            name.Box.MaxLength = 40;
            Controls.Add(name);

            Caption(L.T("Movimento"), 24, 236);
            motion.AccessibleName = L.T("Movimento");
            foreach (EffectInfo e in Effects.All)
                if (e.Id != "off") { motion.Items.Add(e.Name); motionIds.Add(e.Id); }
            motion.SetBounds(24, 260, 344, 36);
            motion.BackColor = Theme.Bg;
            Controls.Add(motion);

            sizeValue = SliderRow(this, L.T("Tamanho"), size, 5, 60, 24, 312, 344);          // passos de 5%
            angleValue = SliderRow(this, L.T("Direção"), angle, 0, 23, 24, 372, 344);         // passos de 15 graus
            Label m = Caption(L.T("Espelhar a partir do centro"), 24, 442);
            m.ForeColor = Theme.Text;
            mirror.BackColor = Theme.Bg;
            mirror.AccessibleName = m.Text;
            mirror.Location = new Point(368 - mirror.Width, 433);
            Controls.Add(mirror);

            // Direita: cores
            Caption(L.T("Cores"), 392, 160);
            own.BackColor = mine.BackColor = Theme.Bg;
            own.Location = new Point(392, 186);
            mine.Location = new Point(own.Right + 4, 186);
            Controls.Add(own); Controls.Add(mine);

            paletteRow.SetBounds(392, 236, 344, 176);
            for (int i = 0; i < EffectEdit.MaxColors; i++)
            {
                int k = i;
                var s = new ColorSwatch();
                s.Size = new Size(38, 36);
                s.Location = new Point(i * 42, 0);
                s.AccessibleName = L.F("Cor {0}", i + 1);
                s.ColorChanged += delegate { edit.Colors[k] = s.Color; Apply(); };
                swatches.Add(s);
                paletteRow.Controls.Add(s);
            }
            less.SetBounds(264, 0, 36, 36); less.AccessibleName = L.T("Tirar a última cor");
            more.SetBounds(308, 0, 36, 36); more.AccessibleName = L.T("Juntar uma cor");
            less.Click += delegate { if (edit.Colors.Count > 1) { edit.Colors.RemoveAt(edit.Colors.Count - 1); FillColors(); Apply(); } };
            more.Click += delegate { if (edit.Colors.Count < EffectEdit.MaxColors) { edit.Colors.Add(edit.Colors[edit.Colors.Count - 1]); FillColors(); Apply(); } };
            paletteRow.Controls.Add(less); paletteRow.Controls.Add(more);
            var ready = new[]
            {
                new PaletteStrip(L.T("Brasa"), 0x3C0000, 0xFF2A00, 0xFF9A00, 0xFFE070), new PaletteStrip(L.T("Gelo"), 0x001E78, 0x0078FF, 0x50DCFF, 0xF0FFFF),
                new PaletteStrip(L.T("Floresta"), 0x003214, 0x00A03C, 0x96E628, 0xF0D250), new PaletteStrip(L.T("Noite"), 0x0A0050, 0x5000C8, 0xDC28B4, 0xFFAAC8),
                new PaletteStrip(L.T("Coral"), 0xFF3250, 0xFF7850, 0xFFC878, 0x00B4AA), new PaletteStrip(L.T("Arcade"), 0xFF0050, 0xFFE600, 0x00E678, 0x0050FF)
            };
            for (int i = 0; i < ready.Length; i++)
            {
                PaletteStrip p = ready[i];
                p.Location = new Point(i % 3 * 118, 56 + i / 3 * 60);
                p.Click += delegate { edit.Colors.Clear(); edit.Colors.AddRange(p.Colors); FillColors(); Apply(); };
                paletteRow.Controls.Add(p);
            }
            Controls.Add(paletteRow);

            hueRow.SetBounds(383, 236, 362, 56);
            hueValue = SliderRow(hueRow, L.T("Mudar o tom"), hue, 0, 23, 9, 0, 344);
            Controls.Add(hueRow);
            satRow.SetBounds(383, 432, 362, 56);
            satValue = SliderRow(satRow, L.T("Intensidade das cores"), sat, 0, 20, 9, 0, 344);
            Controls.Add(satRow);

            var line = new Panel();
            line.BackColor = Theme.Border;
            line.SetBounds(24, 496, 712, 1);
            Controls.Add(line);

            var save = new UiButton(L.T("Salvar"), true);
            save.SetBounds(632, 516, 104, 36);
            save.Click += delegate { Accept(); };
            var cancel = new UiButton(L.T("Cancelar"), false);
            cancel.SetBounds(520, 516, 104, 36);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel); Controls.Add(save);
            AcceptButton = save;
            CancelButton = cancel;
            if (isNew)
            {
                Label note = Caption(L.T("O efeito original continua como está"), 24, 526);
                note.Width = 400;
            }
            else
            {
                var del = new UiButton(L.T("Apagar efeito"), false);
                del.SetBounds(24, 516, 120, 36);
                del.Click += delegate
                {
                    if (MessageBox.Show(this, L.F("Apagar o efeito {0}? Não dá para desfazer.\n\nPerfis salvos que usam este efeito passam a mostrar a Onda arco-íris.", draft.Name),
                        "ledz", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    DeleteAsked = true;
                    DialogResult = DialogResult.OK;
                };
                Controls.Add(del);
            }

            motion.SelectedIndexChanged += delegate { if (!filling) { edit.Base = motionIds[motion.SelectedIndex]; Apply(); } };
            size.ValueChanged += delegate { edit.Size = size.Value * 5; Changed(); };
            angle.ValueChanged += delegate { edit.Angle = angle.Value * 15; Changed(); };
            hue.ValueChanged += delegate { edit.Hue = hue.Value * 15; Changed(); };
            sat.ValueChanged += delegate { edit.Saturation = sat.Value * 5; Changed(); };
            mirror.CheckedChanged += delegate { edit.Mirror = mirror.Checked; Changed(); };
            own.Click += delegate { if (edit.HasPalette) { lastColors = new List<Color>(edit.Colors); edit.Colors.Clear(); FillColors(); Apply(); } };
            mine.Click += delegate { if (!edit.HasPalette) { edit.Colors.AddRange(lastColors); FillColors(); Apply(); } };

            filling = true;
            motion.SelectedIndex = motionIds.IndexOf(edit.Base);
            size.Value = edit.Size / 5; angle.Value = edit.Angle / 15; hue.Value = edit.Hue / 15; sat.Value = edit.Saturation / 5; mirror.Checked = edit.Mirror;
            filling = false;
            FillColors();
            ShowValues();

            anim.Interval = 33;
            anim.Tick += delegate { bar.Invalidate(); };
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Apply(); anim.Start(); name.Box.Focus(); name.Box.SelectAll(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { anim.Stop(); base.OnFormClosed(e); }
        protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            try { DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
        }

        static Label NewLabel(string text, Font font, Color color)
        {
            var l = new Label();
            l.Text = text; l.Font = font; l.ForeColor = color; l.UseMnemonic = false;
            return l;
        }

        Label Caption(string text, int x, int y)
        {
            Label l = NewLabel(text, Theme.Font(9.5f), Theme.Muted);
            l.SetBounds(x - 3, y, 260, 20);
            Controls.Add(l);
            return l;
        }

        // Nome à esquerda, valor à direita e o controle embaixo. A bola passa 9 px das pontas.
        static Label SliderRow(Control parent, string text, Slider s, int min, int max, int x, int y, int w)
        {
            Label l = NewLabel(text, Theme.Font(9.5f), Theme.Text), v = NewLabel("", Theme.Display(10), Theme.Muted);
            l.SetBounds(x - 3, y, w - 90, 20);
            v.SetBounds(x + w - 87, y + 1, 90, 20);
            v.TextAlign = ContentAlignment.TopRight;
            s.Minimum = min; s.Maximum = max;
            s.AccessibleName = text;
            s.BackColor = Theme.Bg;
            s.SetBounds(x - 9, y + 23, w + 18, 26);
            parent.Controls.Add(l); parent.Controls.Add(v); parent.Controls.Add(s);
            return v;
        }

        void ShowValues()
        {
            sizeValue.Text = edit.Size + "%";
            angleValue.Text = edit.Angle + "°";
            hueValue.Text = edit.Hue == 0 ? "Original" : edit.Hue + "°";
            satValue.Text = edit.Saturation + "%";
        }

        void Changed() { if (filling) return; ShowValues(); Apply(); }

        void FillColors()
        {
            bool palette = edit.HasPalette;
            own.Selected = !palette; mine.Selected = palette;
            hueRow.Visible = !palette; paletteRow.Visible = palette;
            satRow.Top = palette ? 432 : 312;               // alinhada com Tamanho quando não há paleta
            for (int i = 0; i < swatches.Count; i++)
            {
                swatches[i].Visible = i < edit.Colors.Count;
                if (i < edit.Colors.Count) swatches[i].Color = edit.Colors[i];
            }
            less.Enabled = edit.Colors.Count > 1;
            more.Enabled = edit.Colors.Count < EffectEdit.MaxColors;
        }

        void Apply()
        {
            Result = MyEffects.Make(id, name.Box.Text, edit.Copy());
            Effects.Register(Result);
            bar.Invalidate();
            preview(Result);
        }

        void Accept()
        {
            if (MyEffects.CleanName(name.Box.Text).Length == 0)
            {
                MessageBox.Show(this, L.T("Dê um nome ao efeito."), "ledz");
                name.Box.Focus();
                return;
            }
            Result = MyEffects.Make(id, name.Box.Text, edit.Copy());
            DialogResult = DialogResult.OK;
        }
    }
}
