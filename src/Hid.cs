// SPDX-License-Identifier: GPL-2.0-only
// Acesso USB HID pelas APIs do próprio Windows (hid.dll e setupapi.dll).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Ledz
{
    sealed class HidInfo
    {
        public string Path;
        public int Vid, Pid, UsagePage, Usage;
        public int InputLen, OutputLen, FeatureLen;
        public string Product = "";
        public string Reports = ""; // resumo dos relatórios, só para diagnóstico
    }

    static class Hid
    {
        // Lista as interfaces HID presentes cujo fabricante está em vids.
        public static List<HidInfo> Enumerate(params int[] vids)
        {
            var result = new List<HidInfo>();
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12); // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1)) return result;
            try
            {
                var iface = new Native.InterfaceData();
                iface.Size = Marshal.SizeOf(typeof(Native.InterfaceData));
                for (int i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref iface); i++)
                {
                    string path = GetPath(set, ref iface);
                    // Filtra pelo caminho para não abrir aparelhos que não interessam.
                    if (path == null || !Matches(path, vids)) continue;
                    HidInfo info = Describe(path);
                    if (info != null) result.Add(info);
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return result;
        }

        static bool Matches(string path, int[] vids)
        {
            string p = path.ToLowerInvariant();
            foreach (int v in vids)
                if (p.Contains("vid_" + v.ToString("x4", CultureInfo.InvariantCulture))) return true;
            return false;
        }

        static string GetPath(IntPtr set, ref Native.InterfaceData iface)
        {
            int needed;
            Native.SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out needed, IntPtr.Zero);
            if (needed <= 0) return null;
            IntPtr buf = Marshal.AllocHGlobal(needed);
            try
            {
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref iface, buf, needed, out needed, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        static HidInfo Describe(string path)
        {
            using (SafeFileHandle h = Native.CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var attr = new Native.Attributes();
                attr.Size = Marshal.SizeOf(typeof(Native.Attributes));
                if (!Native.HidD_GetAttributes(h, ref attr)) return null;
                IntPtr pre;
                if (!Native.HidD_GetPreparsedData(h, out pre)) return null;
                try
                {
                    var caps = new ushort[32];
                    if (Native.HidP_GetCaps(pre, caps) != Native.HIDP_SUCCESS) return null;
                    var info = new HidInfo();
                    info.Path = path;
                    info.Vid = attr.Vid;
                    info.Pid = attr.Pid;
                    info.Usage = caps[0];
                    info.UsagePage = caps[1];
                    info.InputLen = caps[2];
                    info.OutputLen = caps[3];
                    info.FeatureLen = caps[4];
                    var name = new byte[256];
                    if (Native.HidD_GetProductString(h, name, name.Length))
                    {
                        string s = Encoding.Unicode.GetString(name);
                        int end = s.IndexOf('\0');
                        info.Product = end >= 0 ? s.Substring(0, end) : s;
                    }
                    info.Reports = ValueCaps(pre, 1, "out") + ValueCaps(pre, 2, "feat");
                    return info;
                }
                finally { Native.HidD_FreePreparsedData(pre); }
            }
        }

        static string ValueCaps(IntPtr pre, int type, string label)
        {
            const int Size = 72;
            ushort count = 64;
            var buf = new byte[Size * count];
            if (Native.HidP_GetValueCaps(type, buf, ref count, pre) != Native.HIDP_SUCCESS) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
                sb.AppendFormat(" {0}[id={1} bits={2} n={3}]", label, buf[i * Size + 2],
                    BitConverter.ToUInt16(buf, i * Size + 18), BitConverter.ToUInt16(buf, i * Size + 20));
            return sb.ToString();
        }
    }

    // O que os aparelhos precisam de uma ligação USB. Os testes usam uma ligação de mentira.
    interface IHidPort : IDisposable
    {
        void SetFeature(byte[] report);
        void GetFeature(byte[] report);
        void Write(byte[] report, int timeoutMs);
        int Read(byte[] report, int timeoutMs);
    }

    // Uma interface HID aberta para leitura e escrita, com limite de tempo.
    sealed class HidHandle : IHidPort
    {
        readonly SafeFileHandle handle;
        // Memória e evento reaproveitados em toda escrita e leitura, em vez de criados a cada
        // pacote (a placa recebe centenas por segundo).
        readonly object gate = new object();
        IntPtr ov, ev, buf;
        int bufSize;
        bool disposed;

        public HidHandle(string path)
        {
            handle = Native.CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); // OVERLAPPED
            // Erro lido antes de qualquer outra chamada, que o apagaria.
            if (handle.IsInvalid) { int err = Marshal.GetLastWin32Error(); handle.Dispose(); throw new IOException(new Win32Exception(err).Message); }
            // Só depois de o aparelho abrir: se falhasse antes, a memória e o evento ficavam
            // perdidos a cada nova tentativa.
            ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
            if (ev == IntPtr.Zero) { int err = Marshal.GetLastWin32Error(); handle.Dispose(); throw new IOException(new Win32Exception(err).Message); }
            ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(System.Threading.NativeOverlapped)));
        }

        public void SetFeature(byte[] report)
        {
            if (!Native.HidD_SetFeature(handle, report, report.Length)) Fail("SetFeature");
        }

        public void GetFeature(byte[] report)
        {
            if (!Native.HidD_GetFeature(handle, report, report.Length)) Fail("GetFeature");
        }

        public void Write(byte[] report, int timeoutMs)
        {
            if (Transfer(report, true, timeoutMs) < 0) throw new IOException(L.T("Tempo esgotado ao escrever"));
        }

        // Devolve o número de bytes lidos, ou -1 se nada chegou no prazo.
        public int Read(byte[] report, int timeoutMs) { return Transfer(report, false, timeoutMs); }

        int Transfer(byte[] data, bool write, int timeoutMs)
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("HidHandle");
                if (bufSize < data.Length)
                {
                    if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                    buf = Marshal.AllocHGlobal(data.Length);
                    bufSize = data.Length;
                }
                var o = new System.Threading.NativeOverlapped();
                o.EventHandle = ev;
                Marshal.StructureToPtr(o, ov, false);
                if (write) Marshal.Copy(data, 0, buf, data.Length);

                bool ok = write
                    ? Native.WriteFile(handle, buf, data.Length, IntPtr.Zero, ov)
                    : Native.ReadFile(handle, buf, data.Length, IntPtr.Zero, ov);
                int n;
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 997) throw new IOException(new Win32Exception(err).Message); // ERROR_IO_PENDING
                    if (Native.WaitForSingleObject(ev, timeoutMs) != 0)
                    {
                        // Cancela e espera terminar: a memória só pode ser liberada depois disso.
                        Native.CancelIoEx(handle, ov);
                        if (!Native.GetOverlappedResult(handle, ov, out n, true)) return -1;
                        if (!write) Marshal.Copy(buf, data, 0, Math.Min(n, data.Length));
                        return n;
                    }
                }
                if (!Native.GetOverlappedResult(handle, ov, out n, true))
                    throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
                if (!write) Marshal.Copy(buf, data, 0, Math.Min(n, data.Length));
                return n;
            }
        }

        static void Fail(string what)
        {
            throw new IOException(what + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public void Dispose()
        {
            // Fechar duas vezes liberaria a mesma memória duas vezes (corrompe o processo).
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                handle.Dispose();
                if (buf != IntPtr.Zero) { Marshal.FreeHGlobal(buf); buf = IntPtr.Zero; }
                if (ov != IntPtr.Zero) { Marshal.FreeHGlobal(ov); ov = IntPtr.Zero; }
                if (ev != IntPtr.Zero) { Native.CloseHandle(ev); ev = IntPtr.Zero; }
            }
        }
    }

    static class Native
    {
        public const int HIDP_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        public struct Attributes { public int Size; public ushort Vid, Pid, Version; }

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
        [DllImport("hid.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool HidD_GetFeature(SafeFileHandle h, [In, Out] byte[] buf, int len);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);
        [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort count, IntPtr data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, int index, ref InterfaceData data);
        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int needed, IntPtr dev);
        [DllImport("setupapi.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string name, uint access, int share, IntPtr sec, int mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool WriteFile(SafeFileHandle h, IntPtr buf, int len, IntPtr written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool ReadFile(SafeFileHandle h, IntPtr buf, int len, IntPtr read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int n, [MarshalAs(UnmanagedType.Bool)] bool wait);
        [DllImport("kernel32.dll", SetLastError = true)] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateEventW", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr sec, [MarshalAs(UnmanagedType.Bool)] bool manual, [MarshalAs(UnmanagedType.Bool)] bool initial, string name);
        [DllImport("kernel32.dll")] public static extern int WaitForSingleObject(IntPtr h, int ms);
        [DllImport("kernel32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] public static extern bool CloseHandle(IntPtr h);
    }
}
