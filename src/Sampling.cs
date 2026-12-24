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
    public class Sample { public double Cpu; public double Temp = double.NaN; public List<Load> Top = new List<Load>(); }

    public interface ISource { Sample Read(); }

    class WindowsSource : ISource
    {
        class P { public string Name; public long Time, Created; }
        Dictionary<int, P> prev = new Dictionary<int, P>(); long pIdle, pTotal; int size = 1 << 20;
        List<PerformanceCounter> zones; int tempTick; double temp = double.NaN;

        public Sample Read()
        {
            var s = new Sample(); long i, k, u; Native.GetSystemTimes(out i, out k, out u);
            long total = k + u, dt = total - pTotal, di = i - pIdle; bool first = pTotal == 0; pTotal = total; pIdle = i;
            var now = Processes();
            if (!first && dt > 0)
            {
                s.Cpu = Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
                var by = new Dictionary<string, Load>(StringComparer.OrdinalIgnoreCase); var best = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in now)
                {
                    P o; if (kv.Key == 0 || !prev.TryGetValue(kv.Key, out o) || o.Created != kv.Value.Created) continue;
                    double c = 100.0 * (kv.Value.Time - o.Time) / dt; if (c < 0.05) continue;
                    Load l; if (!by.TryGetValue(kv.Value.Name, out l)) { by[kv.Value.Name] = l = new Load { Name = kv.Value.Name }; best[l.Name] = -1; }
                    l.Cpu += c; if (c > best[l.Name]) { best[l.Name] = c; l.Pid = kv.Key; }
                }
                s.Top.AddRange(by.Values); s.Top.Sort((a, b) => b.Cpu.CompareTo(a.Cpu)); if (s.Top.Count > 5) s.Top.RemoveRange(5, s.Top.Count - 5);
                foreach (var l in s.Top) l.Path = l.Pid == 4 ? null : PathOf(l.Pid);
            }
            prev = now; s.Temp = Temperature(); return s;
        }

        // SystemProcessInformation (x64): works for every process without administrator rights
        Dictionary<int, P> Processes()
        {
            var d = new Dictionary<int, P>(); IntPtr b = IntPtr.Zero;
            try
            {
                for (int t = 0; t < 6; t++)
                {
                    b = Marshal.AllocHGlobal(size); int need; int rc = Native.NtQuerySystemInformation(5, b, size, out need);
                    if (rc == 0) break;
                    Marshal.FreeHGlobal(b); b = IntPtr.Zero;
                    if (rc != unchecked((int)0xC0000004)) return d;
                    size = Math.Max(size * 2, need + 65536);
                }
                if (b == IntPtr.Zero) return d;
                long at = b.ToInt64();
                while (true)
                {
                    IntPtr e = new IntPtr(at); int next = Marshal.ReadInt32(e, 0), pid = (int)Marshal.ReadInt64(e, 80);
                    int len = (ushort)Marshal.ReadInt16(e, 56); IntPtr nm = Marshal.ReadIntPtr(e, 64);
                    string name = pid == 4 ? "System" : (nm == IntPtr.Zero || len == 0 ? "?" : Marshal.PtrToStringUni(nm, len / 2));
                    d[pid] = new P { Name = name, Created = Marshal.ReadInt64(e, 32), Time = Marshal.ReadInt64(e, 40) + Marshal.ReadInt64(e, 48) };
                    if (next == 0) break; at += next;
                }
            }
            finally { if (b != IntPtr.Zero) Marshal.FreeHGlobal(b); }
            return d;
        }

        static string PathOf(int pid)
        {
            IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return KernelPath(pid);
            try { var sb = new StringBuilder(2048); int n = sb.Capacity; return Native.QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { Native.CloseHandle(h); }
        }

        // Protected processes (such as antivirus) cannot be opened, but Windows still reports their file path
        static string KernelPath(int pid)
        {
            const int max = 2048; IntPtr text = Marshal.AllocHGlobal(max), q = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt64(q, 0, pid); Marshal.WriteInt64(q, 8, 0); Marshal.WriteInt16(q, 10, max); Marshal.WriteIntPtr(q, 16, text); int n;
                if (Native.NtQuerySystemInformation(88, q, 24, out n) != 0) return null;
                int len = (ushort)Marshal.ReadInt16(q, 8); return len == 0 ? null : DosPath(Marshal.PtrToStringUni(text, len / 2));
            }
            finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(q); }
        }
        // \Device\HarddiskVolume3\... -> C:\...
        static string DosPath(string nt)
        {
            foreach (string d in Environment.GetLogicalDrives())
            {
                var sb = new StringBuilder(512); if (Native.QueryDosDevice(d.Substring(0, 2), sb, 512) == 0) continue; string dev = sb.ToString();
                if (dev.Length > 0 && nt.StartsWith(dev + "\\", StringComparison.OrdinalIgnoreCase)) return d.Substring(0, 2) + nt.Substring(dev.Length);
            }
            return null;
        }

        double Temperature()
        {
            if (tempTick++ % 5 != 0) return temp;
            try
            {
                if (zones == null)
                {
                    zones = new List<PerformanceCounter>();
                    foreach (var n in new PerformanceCounterCategory("Thermal Zone Information").GetInstanceNames())
                        zones.Add(new PerformanceCounter("Thermal Zone Information", "Temperature", n, true));
                }
                double m = double.NaN;
                foreach (var z in zones) { double c = z.NextValue() - 273.15; if (c > 28 && c < 115 && (double.IsNaN(m) || c > m)) m = c; }
                temp = m;
            }
            catch { if (zones == null) zones = new List<PerformanceCounter>(); temp = double.NaN; }
            return temp;
        }
    }

    class DemoSource : ISource
    {
        readonly string mode; public DemoSource(string m) { mode = m; }
        public Sample Read()
        {
            var s = new Sample { Cpu = mode == "calm" ? 7 : 46, Temp = mode == "calm" ? 48 : 81 };
            if (mode == "calm") s.Top.Add(new Load { Name = "chrome.exe", Cpu = 3 });
            else if (mode == "bad") s.Top.Add(new Load { Name = "net_updater64.exe", Cpu = 38 });
            else if (mode == "unsure") s.Top.Add(new Load { Name = "python.exe", Cpu = 36 });
            else s.Top.Add(new Load { Name = "ekrn.exe", Cpu = 38 });
            s.Top.Add(new Load { Name = "System", Cpu = 4 }); s.Top.Add(new Load { Name = "svchost.exe", Cpu = 2 });
            foreach (var l in s.Top) l.Path = l.Name == "svchost.exe" ? "C:\\Windows\\System32\\svchost.exe" : l.Name == "System" ? null : "C:\\Program Files\\x\\" + l.Name;
            return s;
        }
    }
}
