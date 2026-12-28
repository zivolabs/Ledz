// SPDX-License-Identifier: GPL-2.0-only
// Instalação por usuário, sem pedir administrador: copia o programa, cria
// atalhos e aparece em "Aplicativos instalados" do Windows.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Ledz
{
    static class Installer
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ledz";

        static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

        static string TargetDir { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", "ledz"); } }
        public static string TargetExe { get { return Path.Combine(TargetDir, "ledz.exe"); } }

        static string[] Shortcuts()
        {
            return new[]
            {
                Path.Combine(Folder(Environment.SpecialFolder.DesktopDirectory), "ledz.lnk"),
                Path.Combine(Folder(Environment.SpecialFolder.Programs), "ledz.lnk")
            };
        }

        // Versão da cópia instalada, ou null se não houver.
        public static Version InstalledVersion()
        {
            try { return File.Exists(TargetExe) ? AssemblyName.GetAssemblyName(TargetExe).Version : null; }
            catch { return null; }
        }

        public static bool RunningInstalled
        {
            get { return string.Equals(Application.ExecutablePath, TargetExe, StringComparison.OrdinalIgnoreCase); }
        }

        // Versões até a 1.2.1 usavam a chave Run. Neste Windows (build 26300) ela foi
        // ignorada mesmo com a aprovação do Gerenciador de Tarefas, sem nenhum erro
        // registrado. A tarefa agendada no logon funcionou e registra cada execução.
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string TaskName = "ledz";

        static int Schtasks(string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 && args.StartsWith("/Create")) throw new InvalidOperationException(err.Trim());
                return p.ExitCode;
            }
        }

        public static bool StartupEnabled { get { return Schtasks("/Query /TN \"" + TaskName + "\"") == 0; } }

        public static void SetStartup(bool on, string exe)
        {
            // Limpa o método antigo, para o ledz não abrir duas vezes.
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) k.DeleteValue("ledz", false);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ApprovedKey)) k.DeleteValue("ledz", false);

            if (!on)
            {
                if (StartupEnabled) Schtasks("/Delete /TN \"" + TaskName + "\" /F");
                return;
            }
            string user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>" + Escape(L.T("Abre o ledz sem janela quando você entra no Windows.")) + "</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Escape(user) + "</UserId><Delay>PT3S</Delay></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + Escape(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + Escape(exe) + "</Command><Arguments>--background</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string file = Path.Combine(Path.GetTempPath(), "ledz-tarefa-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
                Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + file + "\" /F");
            }
            finally { File.Delete(file); }
        }

        static string Escape(string s) { return System.Security.SecurityElement.Escape(s); }

        // Copia o programa e cria os atalhos indicados.
        public static void CopyTo(string source, string exe, string[] shortcuts)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            File.Copy(source, exe, true);
            foreach (string link in shortcuts) CreateShortcut(link, exe);
        }

        public static void Install()
        {
            CopyTo(Application.ExecutablePath, TargetExe, Shortcuts());
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "ledz");
                k.SetValue("DisplayVersion", Application.ProductVersion);
                k.SetValue("Publisher", "ledz");
                k.SetValue("DisplayIcon", TargetExe);
                k.SetValue("InstallLocation", TargetDir);
                k.SetValue("UninstallString", "\"" + TargetExe + "\" --uninstall");
                k.SetValue("NoModify", 1);
                k.SetValue("NoRepair", 1);
            }
            // Quem tinha a opção ligada pelo método antigo (chave Run) passa para a tarefa.
            bool oldRun;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) oldRun = k != null && k.GetValue("ledz") != null;
            if (oldRun || StartupEnabled) SetStartup(true, TargetExe);
        }

        // Remove só o que a instalação criou. Os ajustes em %APPDATA%\ledz ficam.
        public static void Uninstall()
        {
            foreach (string link in Shortcuts()) if (File.Exists(link)) File.Delete(link);
            SetStartup(false, null);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }

        // Chamar por último, logo antes de encerrar.
        public static void DeleteExe()
        {
            if (!File.Exists(TargetExe)) return;

            // Um programa aberto não pode apagar a si mesmo: o cmd espera e apaga este
            // arquivo. O rd sem /s só remove a pasta se ela ficar vazia.
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /c ping -n 4 127.0.0.1 >nul & del /q \"" + TargetExe + "\" & rd \"" + TargetDir + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Environment.SystemDirectory;
            Process.Start(psi).Dispose();
        }

        static void CreateShortcut(string link, string exe)
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell", true);
            object shell = Activator.CreateInstance(type), item = null;
            try
            {
                item = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                Type t = item.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, item, new object[] { exe });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, item, new object[] { Path.GetDirectoryName(exe) });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, item, new object[] { L.T("Luzes RGB sincronizadas") });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, item, null);
            }
            finally
            {
                if (item != null) Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(shell);
            }
        }
    }
}
