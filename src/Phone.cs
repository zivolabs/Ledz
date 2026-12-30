// SPDX-License-Identifier: GPL-2.0-only
// Controle pelo telefone: uma página servida pelo próprio ledz na rede de casa. Vem desligado.
//
// Quem pode mandar: só quem tem a chave, que vai no código QR. Ela fica depois do # do
// endereço, por isso o navegador não a envia ao pedir a página; vai num cabeçalho próprio, que
// outro site não consegue imitar. Endereços de fora da rede local são recusados.
// O tráfego não é cifrado: quem já está na mesma rede poderia ler a chave. O que ela permite é
// só mudar as luzes e ver o nome das peças.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Ledz
{
    sealed class PhoneServer
    {
        public const int Port = 47810;
        const int MaxHead = 8192, MaxBody = 4096, MaxOpen = 12;

        // (caminho, corpo) => JSON, ou null se o pedido não existir. Chamado fora da thread da janela.
        readonly Func<string, string, string> api;
        readonly string tag;
        volatile string key;
        TcpListener listener;
        int open;

        // Conta as mudanças, para o telefone saber delas na hora em vez de perguntar sempre.
        readonly object news = new object();
        readonly string boot = NewKey().Substring(0, 8);
        int changes;
        public string Rev { get { return boot + "-" + changes.ToString(System.Globalization.CultureInfo.InvariantCulture); } }
        public void Notify() { lock (news) { changes++; Monitor.PulseAll(news); } }

        const int Models = 3;            // linha de /pc.bin em Files, a única que se pede aos bocados
        const string Apk = "fone.apk";   // a aplicação do Android; é a única sem gzip por cima

        // Caminho, recurso dentro do ledz.exe (comprimido com gzip) e tipo.
        static readonly string[,] Files =
        {
            { "/", "fone.html", "text/html; charset=utf-8" },
            { "/three.min.js", "fone.three.js", "text/javascript; charset=utf-8" },
            { "/pc.js", "fone.pc.js", "text/javascript; charset=utf-8" },
            { "/pc.bin", "fone.pc.bin", "application/octet-stream" },
            { "/fotos.js", "fone.fotos.js", "text/javascript; charset=utf-8" },
            { "/letra.woff2", "fone.woff2", "font/woff2" },
            { "/icone.png", "fone.png", "image/png" },
            { "/ledz.apk", Apk, "application/vnd.android.package-archive" },
        };

        public PhoneServer(string key, Func<string, string, string> api)
        {
            this.key = key;
            this.api = api;
            tag = "\"" + Build + "\"";
        }

        // Muda a cada compilação: o navegador e a página aberta sabem assim que há uma página nova.
        public static string Build { get { return Assembly.GetExecutingAssembly().ManifestModule.ModuleVersionId.ToString("N"); } }

        public static string NewKey()
        {
            var b = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public static bool ValidKey(string k)
        {
            if (k == null || k.Length != 32) return false;
            foreach (char c in k) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        public static string Proof(string key, string number)
        {
            using (var h = new HMACSHA256(Encoding.ASCII.GetBytes(key)))
                return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(number))).Replace("-", "").ToLowerInvariant();
        }

        public void ChangeKey(string k)
        {
            key = k;
            Notify();
        }

        public void Start()
        {
            var l = new TcpListener(IPAddress.Any, Port);
            l.Start(8);
            listener = l;
            var t = new Thread(delegate () { Accept(l); });
            t.IsBackground = true;
            t.Name = "telefone";
            t.Start();
        }

        public void Stop()
        {
            TcpListener l = listener;
            listener = null;
            if (l != null) l.Stop();
            Notify();   // solta os telefones que estavam à espera
        }

        void Accept(TcpListener l)
        {
            while (listener == l)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); }
                catch (SocketException) { if (listener == l) Thread.Sleep(200); continue; }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; }
                bool ok = Interlocked.Increment(ref open) <= MaxOpen;
                try { ok = ok && IsLocal(((IPEndPoint)c.Client.RemoteEndPoint).Address); }
                catch (SocketException) { ok = false; }        // já desistiu
                if (!ok)
                {
                    Interlocked.Decrement(ref open);
                    c.Close();
                    continue;
                }
                // Thread própria e pequena: um telefone à espera de novidades prenderia uma das partilhadas.
                var t = new Thread(delegate ()
                {
                    try { using (c) Serve(c); }
                    // Qualquer aparelho da rede pode mandar um pedido estragado, ou desistir a meio.
                    // Fora daqui, o erro fecharia o ledz inteiro.
                    catch (Exception) { }
                    finally { Interlocked.Decrement(ref open); }
                }, 256 * 1024);
                t.IsBackground = true;
                try { t.Start(); }
                catch (OutOfMemoryException) { Interlocked.Decrement(ref open); c.Close(); }
            }
        }

        // 10/8, 172.16/12, 192.168/16, 169.254/16 e o próprio PC.
        public static bool IsLocal(IPAddress a)
        {
            if (IPAddress.IsLoopback(a)) return true;
            byte[] b = a.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254);
        }

        static bool Same(string a, string b)
        {
            if (a == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 8000;
            c.NoDelay = true;
            NetworkStream s = c.GetStream();
            var buf = new byte[MaxHead];
            int have = 0, end = -1;
            DateTime limit = DateTime.UtcNow.AddSeconds(10);   // quem manda uma letra de cada vez não prende a ligação
            while (end < 0)
            {
                if (have == buf.Length || DateTime.UtcNow > limit) return;
                int n = s.Read(buf, have, buf.Length - have);
                if (n <= 0) return;
                have += n;
                for (int i = 3; i < have && end < 0; i++)
                    if (buf[i - 3] == 13 && buf[i - 2] == 10 && buf[i - 1] == 13 && buf[i] == 10) end = i + 1;
            }
            string[] head = Encoding.ASCII.GetString(buf, 0, end).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (head.Length == 0) return;
            string[] first = head[0].Split(' ');
            if (first.Length != 3) return;
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < head.Length; i++)
            {
                int colon = head[i].IndexOf(':');
                if (colon > 0) h[head[i].Substring(0, colon)] = head[i].Substring(colon + 1).Trim();
            }
            string[] ask = first[1].Split('?');
            string method = first[0], path = ask[0], v;

            // A aplicação do telefone procura o PC na rede e, antes de lhe mandar a chave, pede
            // uma prova de que ele já a conhece.
            if (path == "/ola")
            {
                if (method == "GET" && ask.Length == 2 && ValidKey(ask[1])) Reply(s, "200 OK", "text/plain", Encoding.ASCII.GetBytes(Proof(key, ask[1])), "");
                else Reply(s, "400 Bad Request", "text/plain", new byte[0], "");
                return;
            }

            if (!path.StartsWith("/api/"))
            {
                if (method != "GET") { Reply(s, "405 Method Not Allowed", "text/plain", new byte[0], ""); return; }
                // Pedida pela página já ligada, a aplicação leva dentro a ligação a este PC.
                if (path == "/ledz.apk" && ask.Length == 2 && Same(ask[1], key))
                {
                    byte[] app = WithLink(((IPEndPoint)c.Client.LocalEndPoint).Address + "/" + key);
                    if (app != null) { Reply(s, "200 OK", "application/vnd.android.package-archive", app, "Content-Disposition: attachment; filename=\"ledz.apk\"\r\n"); return; }
                }
                for (int i = 0; i < Files.GetLength(0); i++)
                    if (Files[i, 0] == path) { SendFile(s, Files[i, 1], Files[i, 2], h.TryGetValue("If-None-Match", out v) && v == tag, i == Models && ask.Length == 2 ? ask[1] : null); return; }
                Reply(s, "404 Not Found", "text/plain", new byte[0], "");
                return;
            }

            h.TryGetValue("X-Ledz", out v);
            if (!Same(v, key)) { Reply(s, "401 Unauthorized", "text/plain", new byte[0], ""); return; }
            int len = 0;
            if (h.TryGetValue("Content-Length", out v) && (!int.TryParse(v, out len) || len < 0 || len > MaxBody))
            {
                Reply(s, "413 Payload Too Large", "text/plain", new byte[0], "");
                return;
            }
            if (method != "POST") len = 0;
            var body = new byte[len];
            int got = Math.Min(len, have - end);
            Buffer.BlockCopy(buf, end, body, 0, got);
            while (got < len)
            {
                if (DateTime.UtcNow > limit) return;
                int n = s.Read(body, got, len - got);
                if (n <= 0) return;
                got += n;
            }
            string json;
            if (path == "/api/wait" && method == "GET")
            {
                // Responde quando algo mudar ou ao fim de 8 s; antes, se o telefone desistir.
                string seen = ask.Length == 2 ? ask[1] : "", mine = key;
                for (int i = 0; i < 8; i++)
                {
                    lock (news) { if (Rev != seen || listener == null) break; Monitor.Wait(news, 1000); if (Rev != seen) break; }
                    if (c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0) return;
                }
                if (mine != key) { Reply(s, "401 Unauthorized", "text/plain", new byte[0], ""); return; }
                path = "/api/state";
            }
            try { json = api(method + " " + path, Encoding.UTF8.GetString(body)); }
            catch (Exception) { Reply(s, "503 Service Unavailable", "text/plain", new byte[0], ""); return; } // a janela está fechando
            if (json == null) Reply(s, "400 Bad Request", "text/plain", new byte[0], "");
            else Reply(s, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), "");
        }

        const string Common = "Connection: close\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\n" +
            "Content-Security-Policy: default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'\r\n";

        static void Reply(Stream s, string status, string type, byte[] body, string extra)
        {
            byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\n" + Common + extra + "\r\n");
            s.Write(head, 0, head.Length);
            s.Write(body, 0, body.Length);
        }

        // Já vem comprimido de dentro do ledz.exe: é só copiar, sem guardar nada na memória.
        // piece = "início-tamanho": só esse bocado, que é um gzip completo (ver fone/modelos/comprimir.py).
        void SendFile(Stream s, string name, string type, bool same, string piece)
        {
            using (Stream r = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (r == null) { Reply(s, "404 Not Found", "text/plain", new byte[0], ""); return; }
                int from = 0, count = (int)r.Length, dash = piece == null ? 0 : piece.IndexOf('-');
                if (piece != null && (dash < 1 || !Digits(piece.Substring(0, dash), out from) || !Digits(piece.Substring(dash + 1), out count) ||
                    count < 1 || from > r.Length || count > r.Length - from)) { Reply(s, "404 Not Found", "text/plain", new byte[0], ""); return; }
                byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + (same ? "304 Not Modified" : "200 OK\r\n" + (name == Apk ? "Content-Disposition: attachment; filename=\"ledz.apk\"" : "Content-Encoding: gzip") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + count) +
                    "\r\nCache-Control: no-cache\r\nETag: " + tag + "\r\n" + Common + "\r\n");
                s.Write(head, 0, head.Length);
                if (same) return;
                r.Position = from;
                var buffer = new byte[Math.Min(count, 16384)];
                for (int n; count > 0 && (n = r.Read(buffer, 0, Math.Min(count, buffer.Length))) > 0; count -= n) s.Write(buffer, 0, n);
            }
        }

        static bool Digits(string t, out int n)
        {
            return int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n);
        }

        // O bloco de assinaturas do APK aceita dados extra sem estragar a assinatura: é ali que vai
        // a ligação, e a aplicação lê-a de si mesma ao abrir. Null se o arquivo não for o esperado.
        const int LinkId = 0x7A64656C;   // "ledz"
        static byte[] WithLink(string link)
        {
            byte[] a;
            using (Stream r = Assembly.GetExecutingAssembly().GetManifestResourceStream(Apk))
            {
                if (r == null) return null;
                using (var m = new MemoryStream((int)r.Length)) { r.CopyTo(m); a = m.ToArray(); }
            }
            int end = a.Length - 22;
            while (end >= 0 && BitConverter.ToInt32(a, end) != 0x06054B50) end--;
            if (end < 0) return null;
            int dir = BitConverter.ToInt32(a, end + 16);
            if (dir < 32 || dir > end || Encoding.ASCII.GetString(a, dir - 16, 16) != "APK Sig Block 42") return null;
            long size = BitConverter.ToInt64(a, dir - 24);
            if (size < 24 || size + 8 > dir) return null;
            byte[] text = Encoding.ASCII.GetBytes(link);
            int more = 12 + text.Length, at = dir - 24, start = (int)(dir - size - 8);
            var o = new byte[a.Length + more];
            Buffer.BlockCopy(a, 0, o, 0, at);
            BitConverter.GetBytes((long)(4 + text.Length)).CopyTo(o, at);
            BitConverter.GetBytes(LinkId).CopyTo(o, at + 8);
            text.CopyTo(o, at + 12);
            Buffer.BlockCopy(a, at, o, at + more, a.Length - at);
            BitConverter.GetBytes(size + more).CopyTo(o, start);
            BitConverter.GetBytes(size + more).CopyTo(o, at + more);
            BitConverter.GetBytes(dir + more).CopyTo(o, end + more + 16);
            return o;
        }

        // Endereço do PC na rede de casa: a placa ligada que tem saída para o roteador.
        public static string LocalAddress()
        {
            string best = null;
            int rank = 0;
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                bool gate = false;
                foreach (GatewayIPAddressInformation g in p.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) gate = true;
                bool real = n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet;
                int r = (gate ? 2 : 0) + (real ? 1 : 0) + 1;
                if (r <= rank) continue;
                foreach (UnicastIPAddressInformation a in p.UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsLocal(a.Address)) { best = a.Address.ToString(); rank = r; break; }
            }
            return best;
        }
    }

    // Só o bastante de JSON para responder ao telefone.
    static class Json
    {
        public static string Text(string v)
        {
            if (v == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in v)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ' || c == '\u2028' || c == '\u2029' || c == '<') sb.AppendFormat("\\u{0:x4}", (int)c);
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
