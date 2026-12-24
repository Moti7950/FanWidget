using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FanWidget
{
    // ---------- Reading data from Windows ----------
    static class Native
    {
        [DllImport("ntdll.dll")] public static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int QueryDosDevice(string d, StringBuilder sb, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        // Only an active, borderless, non-transparent window covering the whole primary screen counts as full screen
        public static bool FullScreen(IntPtr self)
        {
            IntPtr h = GetForegroundWindow(); if (h == IntPtr.Zero || h == self || h == GetShellWindow()) return false;
            var c = new StringBuilder(64); GetClassName(h, c, 64); string n = c.ToString(); if (n == "Progman" || n == "WorkerW" || n.StartsWith("Shell_") || n.StartsWith("Windows.UI") || n.StartsWith("XamlExplorer")) return false;
            if ((GetWindowLong(h, -16) & 0xC00000) == 0xC00000 || (GetWindowLong(h, -20) & (0x80000 | 0x20 | 0x80 | 0x08000000)) != 0) return false;
            RECT r; if (!GetWindowRect(h, out r)) return false; var b = Screen.PrimaryScreen.Bounds; return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
        }

        [StructLayout(LayoutKind.Sequential)] public struct FileInfoW { public int cb; public IntPtr path; public IntPtr file; public IntPtr subject; }
        [StructLayout(LayoutKind.Sequential)]
        public struct TrustData
        {
            public int cb; public IntPtr policy, sip; public int ui, revoke, union; public IntPtr info;
            public int state; public IntPtr stateData, url; public int flags, context; public IntPtr sigSettings;
        }
        [DllImport("wintrust.dll")] public static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CryptCATAdminAcquireContext2(out IntPtr ctx, IntPtr sub, string alg, IntPtr pol, int flags);
        [DllImport("wintrust.dll", SetLastError = true)]
        public static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr ctx, IntPtr file, ref int cb, byte[] hash, int flags);
        [DllImport("wintrust.dll", SetLastError = true)]
        public static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr ctx, byte[] hash, int cb, int flags, IntPtr prev);
        [DllImport("wintrust.dll")] public static extern bool CryptCATAdminReleaseCatalogContext(IntPtr ctx, IntPtr cat, int flags);
        [DllImport("wintrust.dll")] public static extern bool CryptCATAdminReleaseContext(IntPtr ctx, int flags);
    }
}
