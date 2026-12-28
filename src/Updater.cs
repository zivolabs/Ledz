// SPDX-License-Identifier: GPL-2.0-only
// Atualização sem reinstalar. O canal é a última versão publicada no GitHub ou uma
// pasta, com dois arquivos: versao.txt e ledz.exe. versao.txt tem linhas "chave=valor":
//   versao=1.5.1
//   sha256=<64 caracteres hexadecimais do ledz.exe>
//   novidade=<uma linha por novidade>
// O programa novo só é aceito se o SHA-256 bater com o anunciado.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace Ledz
{
    sealed class UpdateInfo
    {
        public Version Version;
        public string Sha256;
        public List<string> Notes = new List<string>();
        public string Source;        // de onde veio
    }

    static class Updater
    {
        // Conta do GitHub onde o ledz é publicado. Quem fizer a sua versão deve trocar; vazia: só o canal local.
        public static string Owner = "zivolabs";
        public static string Repo { get { return Owner.Length == 0 ? null : "https://github.com/" + Owner + "/ledz"; } }

        // Pasta local, para testar uma versão antes de publicar.
        public static string DefaultSource
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ledz", "atualizacoes"); }
        }

        public static Version Current { get { return typeof(Updater).Assembly.GetName().Version; } }

        // Versão em texto curto: 1.5 ou 1.5.1.
        public static string Show(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }

        static bool IsWeb(string source)
        {
            Uri u;
            if (!Uri.TryCreate(source, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) return false;
            // Sem https, alguém na rede poderia trocar o programa e o SHA-256 juntos.
            if (u.Scheme == "http" && !u.IsLoopback) throw new InvalidDataException(L.T("o endereço das atualizações tem de ser https"));
            return true;
        }

        static byte[] Fetch(string source, string name)
        {
            if (!IsWeb(source)) return File.ReadAllBytes(Path.Combine(source, name));
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient())
            {
                web.Headers[HttpRequestHeader.CacheControl] = "no-cache";
                try { return web.DownloadData(new Uri(new Uri(source.TrimEnd('/') + "/"), name)); }
                catch (WebException e) { throw new IOException(Explain(e), e); }
            }
        }

        static string Explain(WebException e)
        {
            var r = e.Response as HttpWebResponse;
            if (r != null) return r.StatusCode == HttpStatusCode.NotFound ? L.T("ainda não há versão publicada na internet") : L.F("a página de versões respondeu com o erro {0}", (int)r.StatusCode);
            if (e.Status == WebExceptionStatus.TrustFailure || e.Status == WebExceptionStatus.SecureChannelFailure) return L.T("a ligação à página de versões não é segura");
            return L.T("sem ligação à internet");
        }

        // Procura em todos os canais e devolve a versão mais nova. Um canal que falha não
        // esconde o que o outro encontrou.
        public static UpdateInfo Find(string custom)
        {
            var sources = new List<string>();
            if (custom != null) sources.Add(custom);
            else
            {
                if (Repo != null) sources.Add(Repo + "/releases/latest/download");
                sources.Add(DefaultSource);
            }
            return Find(sources);
        }

        public static UpdateInfo Find(List<string> sources)
        {
            UpdateInfo best = null;
            Exception error = null;
            foreach (string source in sources)
                try
                {
                    UpdateInfo u = Check(source);
                    if (u != null && (best == null || u.Version > best.Version)) best = u;
                }
                catch (Exception e) { error = e; }
            if (best == null && error != null) throw new IOException(error.Message, error);
            return best;
        }

        // Devolve a versão do canal se for mais nova que esta, ou null. Erros sobem como exceção.
        public static UpdateInfo Check(string source)
        {
            if (!IsWeb(source) && !File.Exists(Path.Combine(source, "versao.txt"))) return null; // canal ainda vazio
            var info = Parse(Encoding.UTF8.GetString(Fetch(source, "versao.txt")));
            info.Source = source;
            return info.Version > Current ? info : null;
        }

        public static UpdateInfo Parse(string text)
        {
            var info = new UpdateInfo();
            var english = new List<string>();
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim().TrimStart('\uFEFF'), v = raw.Substring(eq + 1).Trim();
                if (k == "versao") Version.TryParse(v, out info.Version);
                else if (k == "sha256") info.Sha256 = v.ToLowerInvariant();
                else if (k == "novidade" && v.Length > 0) info.Notes.Add(v);
                else if (k == "news" && v.Length > 0) english.Add(v);
            }
            if (L.English && english.Count > 0) info.Notes = english;
            if (info.Version == null) throw new InvalidDataException(L.T("versao.txt sem versão válida"));
            if (info.Sha256 == null || info.Sha256.Length != 64) throw new InvalidDataException(L.T("versao.txt sem sha256 válido"));
            return info;
        }

        static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var sb = new StringBuilder(64);
                foreach (byte b in sha.ComputeHash(data)) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // Baixa o programa novo e confere o SHA-256. Pode demorar: não chamar na thread da janela.
        public static byte[] Download(UpdateInfo info)
        {
            byte[] exe = Fetch(info.Source, "ledz.exe");
            if (Hash(exe) != info.Sha256) throw new InvalidDataException(L.T("o arquivo baixado não confere com o anunciado (SHA-256)"));
            return exe;
        }

        // Troca o programa e abre a versão nova, que espera esta fechar. Quem chama
        // deve encerrar o app logo em seguida.
        public static void Apply(byte[] exe, string restartArgs)
        {
            string path = Application.ExecutablePath, old = path + ".old";
            if (File.Exists(old)) File.Delete(old);
            // O Windows deixa renomear um programa aberto, mas não sobrescrever.
            File.Move(path, old);
            try { File.WriteAllBytes(path, exe); }
            catch
            {
                if (File.Exists(path)) File.Delete(path);
                File.Move(old, path);
                throw;
            }
            using (Process me = Process.GetCurrentProcess())
                Process.Start(path, "--wait " + me.Id + " " + restartArgs).Dispose();
        }

        // Apaga a cópia antiga deixada pela última atualização.
        public static void CleanupOld()
        {
            try
            {
                string old = Application.ExecutablePath + ".old";
                if (File.Exists(old)) File.Delete(old);
            }
            catch { } // ainda em uso: fica para a próxima vez
        }
    }
}
