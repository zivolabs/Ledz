// SPDX-License-Identifier: GPL-2.0-only
// A firewall do Windows não deixa o telefone chegar ao ledz sem uma regra. Criá-la exige um
// administrador: o ledz abre uma segunda cópia só para isso, com a pergunta do Windows, e ela fecha.
// A regra vale só para este ledz.exe, nesta porta e para aparelhos da mesma rede. Vale também em
// redes marcadas como públicas, porque é assim que o Windows marca muitas redes de casa.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Ledz
{
    static class Firewall
    {
        const string Rules = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";

        static string Exe { get { return typeof(Firewall).Assembly.Location; } }

        // Há a nossa regra e nenhuma que bloqueie este programa? Só lê o registro, sem abrir processos.
        public static bool Ready
        {
            get
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Rules))
                {
                    if (k == null) return true;     // sem a firewall do Windows
                    bool ours = false;
                    foreach (string name in k.GetValueNames())
                    {
                        string app = null, rule = k.GetValue(name) as string;
                        if (rule == null) continue;
                        string all = "|" + rule + "|";
                        if (all.IndexOf("|Active=TRUE|", StringComparison.OrdinalIgnoreCase) < 0 || all.IndexOf("|Dir=In|", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        foreach (string part in rule.Split('|')) if (part.StartsWith("App=", StringComparison.OrdinalIgnoreCase)) app = Environment.ExpandEnvironmentVariables(part.Substring(4));
                        if (!string.Equals(app, Exe, StringComparison.OrdinalIgnoreCase)) continue;
                        if (all.IndexOf("|Action=Block|", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                        if (all.IndexOf("|LPort=" + PhoneServer.Port + "|", StringComparison.OrdinalIgnoreCase) >= 0) ours = true;
                    }
                    return ours;
                }
            }
        }

        // Pede ao Windows para abrir a cópia de administrador. Falso se a pessoa disser que não.
        public static bool Allow()
        {
            var psi = new ProcessStartInfo(Exe, "--firewall");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            try { using (Process p = Process.Start(psi)) p.WaitForExit(20000); }
            catch (Win32Exception) { return false; }
            return Ready;
        }

        // Na cópia de administrador. Tira primeiro as regras deste ledz.exe: recusar a pergunta da
        // firewall cria uma que bloqueia, e essa ganha sempre à que permite.
        public static int Write()
        {
            Netsh("delete rule name=all dir=in program=\"" + Exe + "\"");   // falha se não houver nenhuma
            return Netsh("add rule name=\"ledz (telefone)\" dir=in action=allow protocol=TCP localport=" + PhoneServer.Port + " remoteip=LocalSubnet profile=any program=\"" + Exe + "\"");
        }

        static int Netsh(string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
        }
    }
}
