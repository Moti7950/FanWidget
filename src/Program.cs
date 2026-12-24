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
    static class Program
    {
        // Errors are never swallowed: logged to a file and shown once
        static int reported;
        static void Report(object ex)
        {
            if (Interlocked.Exchange(ref reported, 1) == 1) return; string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FanWidget-error.txt");
            try { File.WriteAllText(f, DateTime.Now + "\r\n" + Environment.OSVersion + " / " + Environment.Version + "\r\n" + ex); } catch { }
            MessageBox.Show(L.T("התוכנה נתקלה בתקלה. הפרטים נשמרו בקובץ:\n", "FanWidget ran into a problem. Details were saved to:\n") + f + "\n\n" + ex, "FanWidget", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        [STAThread]
        static void Main(string[] a)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            bool demo = a.Length > 1 && a[0] == "--demo", quit = a.Length > 0 && a[0] == "--quit", fresh; string id = demo ? "FanWidgetDemo" : "FanWidget_Local";
            using (var m = new Mutex(true, id, out fresh)) using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, id + "_Show")) using (var bye = new EventWaitHandle(false, EventResetMode.AutoReset, id + "_Quit"))
            {
                // A second launch does not start another copy, it drops the widget that is already running
                if (!fresh) { if (quit) bye.Set(); else show.Set(); return; } if (quit) return;
                AppDomain.CurrentDomain.UnhandledException += (o, e) => Report(e.ExceptionObject);
                Application.ThreadException += (o, e) => Report(e.Exception);
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var w = new Widget(demo ? (ISource)new DemoSource(a[1]) : new WindowsSource(), demo);
                var t = new Thread(delegate()
                {
                    while (true) { int k = WaitHandle.WaitAny(new WaitHandle[] { show, bye }); try { if (k == 0) w.BeginInvoke((Action)delegate { w.Peek(8); }); else { w.BeginInvoke((Action)w.Close); return; } } catch { return; } }
                }) { IsBackground = true }; t.Start();
                Application.Run(w);
                Process.GetCurrentProcess().Kill();
            }
        }
    }
}
