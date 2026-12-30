// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace Ledz
{
    // Uma iluminação: efeito e ajustes.
    sealed class Light
    {
        public string Effect = "wave";
        public Color Color = Color.FromArgb(0, 120, 255);
        public Color Color2 = Color.FromArgb(25, 0, 45);
        public int Brightness = 100;   // 10..100
        public int Speed = 3;          // 1..5
        public bool Reverse;

        public void CopyFrom(Light o)
        {
            Effect = o.Effect; Color = o.Color; Color2 = o.Color2; Brightness = o.Brightness; Speed = o.Speed;
            Reverse = o.Reverse;
        }

        static string Hex(Color c) { return string.Format("{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        static Color ParseColor(string v, Color fallback)
        {
            int n;
            if (v.Length != 6 || !int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return fallback;
            return Color.FromArgb((n >> 16) & 255, (n >> 8) & 255, n & 255);
        }

        public string Pack()
        {
            return Effect + ";" + Hex(Color) + ";" + Hex(Color2) + ";" + Brightness + ";" + (Reverse ? -Speed : Speed); // negativa = invertida
        }

        public void Unpack(string[] p)
        {
            int n;
            if (Effects.Find(p[0]) != null) Effect = p[0];
            Color = ParseColor(p[1], Color);
            Color2 = ParseColor(p[2], Color2);
            if (int.TryParse(p[3], out n)) Brightness = Math.Max(10, Math.Min(100, n));
            if (int.TryParse(p[4], out n))
            {
                Reverse = n < 0;
                Speed = Math.Max(1, Math.Min(5, Reverse ? -n : n));
            }
        }
    }

    sealed class Settings
    {
        public Light Main = new Light();
        public Dictionary<string, Light> Overrides = new Dictionary<string, Light>(); // por aparelho
        public Dictionary<string, int> Sizes = new Dictionary<string, int>();         // "aparelho/zona"
        public Dictionary<string, Place> Places = new Dictionary<string, Place>();    // "aparelho/zona"
        public List<string> Disabled = new List<string>();
        public List<string> Allowed = new List<string>();   // placas em teste que a pessoa aceitou ligar
        public int Fps = 30;           // 15, 30 ou 60
        public bool CloseToBackground = true;
        public bool OffWhenLocked;
        public bool AnimatePreviews = true;
        public bool AutoUpdate = true;
        public bool HotkeyOn = true;
        public bool NightOff;
        public int NightFrom = 23, NightTo = 8;   // horas cheias
        public List<string[]> Rules = new List<string[]>(); // { programa, perfil }
        public string UpdateSource;    // null = pasta padrão
        public int CycleMinutes;       // 0 = não troca sozinho
        public List<string> Favorites = new List<string>();
        public bool Phone;             // controle pelo telefone
        public string PhoneKey;        // chave que vai no código QR
        public string PhonePc;         // como a pessoa montou o PC em 3D (JSON numa linha, escrito pelo telefone)
        public string FilePath;

        string ProfileDir { get { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(FilePath)), "perfis"); } }

        public Settings Clone()
        {
            var c = (Settings)MemberwiseClone();
            c.Main = new Light();
            c.Main.CopyFrom(Main);
            c.Overrides = new Dictionary<string, Light>();
            foreach (var kv in Overrides)
            {
                var l = new Light();
                l.CopyFrom(kv.Value);
                c.Overrides[kv.Key] = l;
            }
            c.Sizes = new Dictionary<string, int>(Sizes);
            c.Places = new Dictionary<string, Place>();
            foreach (var kv in Places) c.Places[kv.Key] = kv.Value.Copy();
            c.Disabled = new List<string>(Disabled);
            c.Allowed = new List<string>(Allowed);
            c.Rules = new List<string[]>(Rules);
            return c;
        }

        // Dentro do horário noturno? O intervalo pode passar da meia-noite (23h às 8h).
        public bool InNight(int hour)
        {
            if (!NightOff || NightFrom == NightTo) return false;
            return NightFrom < NightTo ? hour >= NightFrom && hour < NightTo : hour >= NightFrom || hour < NightTo;
        }

        // Nome do programa como a regra compara: minúsculas, sem pasta e sem ".exe".
        public static string ProgramKey(string name)
        {
            name = name.Trim().Trim('"');
            int slash = name.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0) name = name.Substring(slash + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name.ToLowerInvariant();
        }

        public bool IsEnabled(string device) { return !Disabled.Contains(device); }

        public Light LightFor(string device)
        {
            Light l;
            return Overrides.TryGetValue(device, out l) ? l : Main;
        }

        public int ZoneSize(string device, string zone, int fallback)
        {
            int n;
            return Sizes.TryGetValue(device + "/" + zone, out n) ? Math.Max(0, n) : fallback;
        }

        public static string ZoneKey(RgbDevice d, Zone z) { return d.Name + "/" + z.Name; }

        // Posição escolhida ou, sem ela, uma posição inicial razoável.
        public Place PlaceFor(RgbDevice d, Zone z)
        {
            Place p;
            if (Places.TryGetValue(ZoneKey(d, z), out p)) return p;
            if (z.Matrix != null) return new Place(0.25f, 0.58f, 0.5f, 0.34f, false);
            if (z.LedCount == 1) return new Place(0.47f, 0.47f, 0.06f, 0.06f, false);
            return new Place(0.05f, 0.08f + 0.13f * d.Zones.IndexOf(z), 0.9f, 0.05f, false);
        }

        string PackPlaces()
        {
            var sb = new StringBuilder();
            foreach (var kv in Places)
            {
                Place p = kv.Value;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "place={0:0.####};{1:0.####};{2:0.####};{3:0.####};{4};{5}",
                    p.X, p.Y, p.W, p.H, p.Vertical ? 1 : 0, kv.Key));
            }
            return sb.ToString();
        }

        void ReadPlace(string value)
        {
            string[] p = value.Split(new[] { ';' }, 6);
            if (p.Length < 6) return;
            var f = new float[4];
            for (int i = 0; i < 4; i++)
                if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i]) || float.IsNaN(f[i])) return;
            var place = new Place(f[0], f[1], f[2], f[3], p[4] == "1");
            place.Clamp();
            Places[p[5]] = place;
        }

        // Muda quando algo visível muda.
        public string Key()
        {
            return PackLights() + PackPlaces() + string.Join("|", Disabled);
        }

        string PackLights()
        {
            var sb = new StringBuilder();
            sb.AppendLine("main=" + Main.Pack());
            foreach (var kv in Overrides) sb.AppendLine("device=" + kv.Value.Pack() + ";" + kv.Key);
            return sb.ToString();
        }

        void ReadLight(string key, string value)
        {
            if (key != "main" && key != "device") return;
            string[] p = value.Split(new[] { ';' }, 6);
            if (p.Length < (key == "main" ? 5 : 6)) return;
            var l = new Light();
            l.Unpack(p);
            if (key == "main") Main = l;
            else Overrides[p[5]] = l;
        }

        static IEnumerable<KeyValuePair<string, string>> ReadPairs(string path)
        {
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) yield return new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim().Replace(" (fitas)", " (ARGB)")); // nome até a 2.1.1
            }
        }

        public static Settings Load(string path)
        {
            var s = new Settings();
            s.FilePath = path;
            MyEffects.Load(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "efeitos")); // antes das luzes, que os citam
            if (!File.Exists(path)) return s;
            foreach (var kv in ReadPairs(path))
            {
                int n;
                s.ReadLight(kv.Key, kv.Value);
                if (kv.Key == "place") s.ReadPlace(kv.Value);
                if (kv.Key == "fps" && int.TryParse(kv.Value, out n) && (n == 15 || n == 30 || n == 60)) s.Fps = n;
                else if (kv.Key == "close_to_background") s.CloseToBackground = kv.Value != "0";
                else if (kv.Key == "cycle" && int.TryParse(kv.Value, out n) && n >= 0 && n <= 120) s.CycleMinutes = n;
                else if (kv.Key == "favorite" && Effects.Find(kv.Value) != null && !s.Favorites.Contains(kv.Value)) s.Favorites.Add(kv.Value);
                else if (kv.Key == "hotkey") s.HotkeyOn = kv.Value != "0";
                else if (kv.Key == "night") s.NightOff = kv.Value == "1";
                else if (kv.Key == "night_from" && int.TryParse(kv.Value, out n) && n >= 0 && n < 24) s.NightFrom = n;
                else if (kv.Key == "night_to" && int.TryParse(kv.Value, out n) && n >= 0 && n < 24) s.NightTo = n;
                else if (kv.Key == "rule")
                {
                    string[] p = kv.Value.Split(new[] { ';' }, 2);
                    if (p.Length == 2 && p[0].Length > 0 && p[1].Length > 0) s.Rules.Add(p);
                }
                else if (kv.Key == "phone") s.Phone = kv.Value == "1";
                else if (kv.Key == "phone_key" && PhoneServer.ValidKey(kv.Value)) s.PhoneKey = kv.Value;
                else if (kv.Key == "phone_pc" && kv.Value.Length > 1) s.PhonePc = kv.Value;
                else if (kv.Key == "auto_update") s.AutoUpdate = kv.Value != "0";
                else if (kv.Key == "update_source" && kv.Value.Length > 0) s.UpdateSource = kv.Value;
                else if (kv.Key == "animate_previews") s.AnimatePreviews = kv.Value != "0";
                else if (kv.Key == "off_when_locked") s.OffWhenLocked = kv.Value == "1";
                else if (kv.Key == "disabled") s.Disabled.Add(kv.Value);
                else if (kv.Key == "allowed") s.Allowed.Add(kv.Value);
                else if (kv.Key == "size")
                {
                    string[] p = kv.Value.Split(new[] { ';' }, 2);
                    if (p.Length == 2 && int.TryParse(p[0], out n)) s.Sizes[p[1]] = n;
                }
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath)));
                var sb = new StringBuilder(PackLights() + PackPlaces());
                sb.AppendLine("language=" + (L.English ? "en" : "pt"));
                sb.AppendLine("fps=" + Fps);
                sb.AppendLine("close_to_background=" + (CloseToBackground ? "1" : "0"));
                sb.AppendLine("off_when_locked=" + (OffWhenLocked ? "1" : "0"));
                sb.AppendLine("cycle=" + CycleMinutes);
                sb.AppendLine("animate_previews=" + (AnimatePreviews ? "1" : "0"));
                sb.AppendLine("auto_update=" + (AutoUpdate ? "1" : "0"));
                sb.AppendLine("hotkey=" + (HotkeyOn ? "1" : "0"));
                sb.AppendLine("night=" + (NightOff ? "1" : "0"));
                sb.AppendLine("night_from=" + NightFrom);
                sb.AppendLine("night_to=" + NightTo);
                sb.AppendLine("phone=" + (Phone ? "1" : "0"));
                if (PhoneKey != null) sb.AppendLine("phone_key=" + PhoneKey);
                if (PhonePc != null) sb.AppendLine("phone_pc=" + PhonePc);
                foreach (string[] r in Rules) sb.AppendLine("rule=" + r[0] + ";" + r[1]);
                if (UpdateSource != null) sb.AppendLine("update_source=" + UpdateSource);
                foreach (string f in Favorites) sb.AppendLine("favorite=" + f);
                foreach (string d in Disabled) sb.AppendLine("disabled=" + d);
                foreach (string d in Allowed) sb.AppendLine("allowed=" + d);
                foreach (var kv in Sizes) sb.AppendLine("size=" + kv.Value + ";" + kv.Key);
                // Se o PC desligar a meio, o arquivo antigo continua inteiro.
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch { }
        }

        // ---- perfis: guardam só as luzes, não os tamanhos nem as preferências ----

        public List<string> ProfileNames()
        {
            var list = new List<string>();
            if (Directory.Exists(ProfileDir))
                foreach (string f in Directory.GetFiles(ProfileDir, "*.ini")) list.Add(Path.GetFileNameWithoutExtension(f));
            list.Sort();
            return list;
        }

        public static bool ValidProfileName(string name)
        {
            return name.Length > 0 && name.Length <= 40 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.Trim('.', ' ') == name;
        }

        string ProfilePath(string name) { return Path.Combine(ProfileDir, name + ".ini"); }

        public void SaveProfile(string name)
        {
            Directory.CreateDirectory(ProfileDir);
            File.WriteAllText(ProfilePath(name), PackLights(), Encoding.UTF8);
        }

        public void LoadProfile(string name)
        {
            var pairs = new List<KeyValuePair<string, string>>(ReadPairs(ProfilePath(name)));
            Overrides.Clear();
            foreach (var kv in pairs) ReadLight(kv.Key, kv.Value);
        }

        public void DeleteProfile(string name) { File.Delete(ProfilePath(name)); }
    }
}
