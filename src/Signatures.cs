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
    static class Signatures
    {
        static readonly Dictionary<string, Sig> cache = new Dictionary<string, Sig>(StringComparer.OrdinalIgnoreCase);
        public static Sig Get(string path)
        {
            if (path == null) return new Sig(SigState.Unreadable, "");
            lock (cache)
            {
                Sig s; if (cache.TryGetValue(path, out s)) return s;
                s = cache[path] = new Sig(SigState.Pending, "");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Sig r; try { r = Check(path); } catch { r = new Sig(SigState.Unreadable, ""); }
                    lock (cache) cache[path] = r;
                });
                return s;
            }
        }

        static Sig Check(string path)
        {
            if (!File.Exists(path)) return new Sig(SigState.Unreadable, "");
            int rc = Embedded(path);
            if (rc == 0) return new Sig(SigState.Valid, Publisher(path));
            if (InCatalog(path)) return new Sig(SigState.Valid, "Microsoft Windows");
            uint u = unchecked((uint)rc);
            if (u == 0x80096010) return new Sig(SigState.Bad, "");          // the file was changed after signing
            if (u == 0x800B0100 || u == 0x800B0003 || u == 0x800B0001)
            {
                string store = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? "C:\\Program Files", "WindowsApps") + "\\";
                // Store apps are signed as a whole package, not file by file
                if (path.StartsWith(store, StringComparison.OrdinalIgnoreCase)) return new Sig(SigState.Valid, "Microsoft Store");
            }
            return new Sig(SigState.None, "");
        }

        static string Publisher(string path)
        {
            try { return new X509Certificate2(X509Certificate.CreateFromSignedFile(path)).GetNameInfo(X509NameType.SimpleName, false); }
            catch { return ""; }
        }

        static int Embedded(string path)
        {
            var fi = new Native.FileInfoW(); fi.cb = Marshal.SizeOf(typeof(Native.FileInfoW));
            IntPtr p = Marshal.StringToCoTaskMemUni(path), pf = Marshal.AllocHGlobal(fi.cb);
            try
            {
                fi.path = p; Marshal.StructureToPtr(fi, pf, false);
                var td = new Native.TrustData();
                td.cb = Marshal.SizeOf(typeof(Native.TrustData)); td.ui = 2; td.union = 1; td.info = pf; td.state = 1; td.flags = 0x1000;
                var g = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                int rc = Native.WinVerifyTrust(new IntPtr(-1), ref g, ref td);
                td.state = 2; Native.WinVerifyTrust(new IntPtr(-1), ref g, ref td);
                return rc;
            }
            finally { Marshal.FreeHGlobal(pf); Marshal.FreeCoTaskMem(p); }
        }

        static bool InCatalog(string path)
        {
            foreach (string alg in new[] { "SHA256", "SHA1" })
            {
                IntPtr ctx; if (!Native.CryptCATAdminAcquireContext2(out ctx, IntPtr.Zero, alg, IntPtr.Zero, 0)) continue;
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        int cb = 64; var h = new byte[64];
                        if (!Native.CryptCATAdminCalcHashFromFileHandle2(ctx, fs.SafeFileHandle.DangerousGetHandle(), ref cb, h, 0)) continue;
                        IntPtr cat = Native.CryptCATAdminEnumCatalogFromHash(ctx, h, cb, 0, IntPtr.Zero);
                        if (cat != IntPtr.Zero) { Native.CryptCATAdminReleaseCatalogContext(ctx, cat, 0); return true; }
                    }
                }
                catch { }
                finally { Native.CryptCATAdminReleaseContext(ctx, 0); }
            }
            return false;
        }
    }
}
