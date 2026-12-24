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
    public enum Level { Calm, Checking, Expected, Unsure, Suspicious, Paused }
    public enum SigState { Pending, Valid, None, Bad, Unreadable }

    public class Sig
    {
        public SigState State; public string Publisher = "";
        public Sig(SigState s, string p) { State = s; Publisher = p ?? ""; }
    }

    public class Load { public string Name; public string Path; public double Cpu; public int Pid; }

    public class Verdict { public Level Level; public string Label; public string Reason; }

    class Known
    {
        public string Label, Reason, Publisher; public bool Windows, Runner;
        public Known(string l, string r, string p) { Label = l; Reason = r; Publisher = p; }
    }

    // ---------- Verdict: is this load expected? ----------
    public static class Judge
    {
        static string AvLabel { get { return L.T("אנטי-וירוס", "Antivirus"); } }
        static string AvReason { get { return L.T("סריקת וירוסים מעמיסה על המעבד. זה יירגע כשהסריקה תסתיים.", "A virus scan is loading the CPU. It will calm down when the scan ends."); } }
        // Rebuilt when the interface language changes
        static Dictionary<string, Known> table; static bool tableHebrew;
        static Dictionary<string, Known> K { get { if (table == null || tableHebrew != L.Hebrew) { tableHebrew = L.Hebrew; table = Build(); } return table; } }
        // Folders of the antivirus registered on this PC, as reported by Windows
        public static volatile string[] AvFolders = new string[0];
        public static void FindAntivirus()
        {
            var l = new List<string>();
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("root\\SecurityCenter2", "SELECT * FROM AntiVirusProduct"))
                    foreach (System.Management.ManagementObject o in q.Get())
                        foreach (var f in new[] { "pathToSignedReportingExe", "pathToSignedProductExe" }) { string d = AvFolder(o[f] as string); if (d != null && !l.Contains(d)) l.Add(d); }
            }
            catch { }
            AvFolders = l.ToArray();
        }
        // Only a dedicated folder: not a root, not Windows and not Program Files itself
        public static string AvFolder(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null; exe = Environment.ExpandEnvironmentVariables(exe.Trim(new[] { '"' })); int i = exe.LastIndexOf('\\');
            if (i < 4 || exe[1] != ':') return null; string d = exe.Substring(0, i); string[] parts = d.Split(new[] { '\\' });
            return parts.Length >= 3 && !parts[1].Equals("Windows", StringComparison.OrdinalIgnoreCase) ? d : null;
        }
        static readonly string[] Unwanted = { "brightdata.exe", "net_updater64.exe", "net_updater32.exe", "luminati.exe", "xmrig.exe", "nbminer.exe", "t-rex.exe" };

        static Dictionary<string, Known> Build()
        {
            var d = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
            Action<string, string, string, string> a = (names, l, r, p) => { foreach (var n in names.Split(new[] { ' ' })) d[n] = new Known(l, r, p); };
            Action<string, string, string> w = (names, l, r) => { foreach (var n in names.Split(new[] { ' ' })) { d[n] = new Known(l, r, null); d[n].Windows = true; } };
            Action<string, string> run = (names, l) => { foreach (var n in names.Split(new[] { ' ' })) { d[n] = new Known(l, L.T("כלי שמריץ קוד אחר. אם אתה הפעלת אותו זה צפוי, ואם לא כדאי לבדוק.", "A tool that runs other code. Expected if you started it, worth checking if you didn't."), null); d[n].Runner = true; } };

            Action<string, string> av = (names, p) => a(names, AvLabel, AvReason, p);
            av("ekrn.exe egui.exe ecls.exe efwd.exe eguiproxy.exe", "ESET"); av("msmpeng.exe mpcmdrun.exe nissrv.exe", "Microsoft");
            av("avastsvc.exe avastui.exe aswidsagent.exe avgsvc.exe avgui.exe", ""); av("avp.exe avpui.exe", "Kaspersky"); av("bdservicehost.exe vsserv.exe bdagent.exe", "Bitdefender");
            av("mbamservice.exe malwarebytes.exe", "Malwarebytes"); av("mcshield.exe mfemms.exe", "McAfee"); av("nortonsecurity.exe nortonsvc.exe", ""); av("coreserviceshell.exe pccntmon.exe", "Trend");
            a("chrome.exe", "Google Chrome", L.T("דפדפן. סרטונים וריבוי לשוניות מעמיסים. סגירת לשוניות תעזור.", "A browser. Videos and many open tabs add load. Closing tabs helps."), "Google");
            a("msedge.exe msedgewebview2.exe", "Microsoft Edge", L.T("דפדפן, או רכיב שלו בתוך אפליקציה אחרת.", "A browser, or its engine inside another app."), "Microsoft");
            a("onedrive.exe", "OneDrive", L.T("מסנכרן קבצים. יירגע בסוף הסנכרון.", "Syncing files. It will calm down when the sync ends."), "Microsoft");
            a("icloudhome.exe iclouddrive.exe icloudphotos.exe icloudckks.exe applephotostreams.exe", "iCloud", L.T("מסנכרן קבצים ותמונות. יירגע בסוף הסנכרון.", "Syncing files and photos. It will calm down when the sync ends."), "Apple");
            a("nextcloud.exe", "Nextcloud", L.T("מסנכרן קבצים. יירגע בסוף הסנכרון.", "Syncing files. It will calm down when the sync ends."), "Nextcloud");
            a("ms-teams.exe teams.exe", "Microsoft Teams", L.T("שיחות וידאו מעמיסות על המעבד.", "Video calls load the CPU."), "Microsoft");
            a("zoom.exe", "Zoom", L.T("שיחות וידאו מעמיסות על המעבד.", "Video calls load the CPU."), "Zoom");
            a("claude.exe", "Claude", L.T("האפליקציה של Claude פעילה.", "The Claude app is running."), "Anthropic");
            a("devenv.exe msbuild.exe code.exe", "Visual Studio", L.T("בנייה וניתוח של קוד מעמיסים על המעבד.", "Building and analyzing code loads the CPU."), "Microsoft");
            a("pycharm64.exe", "PyCharm", L.T("אינדוקס והרצה של קוד מעמיסים על המעבד.", "Indexing and running code loads the CPU."), "JetBrains");
            a("vmware-vmx.exe", "VMware", L.T("מכונה וירטואלית פועלת.", "A virtual machine is running."), "");
            a("supportassistagent.exe dell.techhub.exe", "Dell SupportAssist", L.T("בדיקות ועדכונים של Dell.", "Dell checks and updates."), "Dell");
            w("vmmem vmmemwsl vmwp.exe", L.T("מכונה וירטואלית (WSL)", "Virtual machine (WSL)"), L.T("WSL או מכונה וירטואלית פועלים.", "WSL or a virtual machine is running."));
            w("tiworker.exe trustedinstaller.exe mousocoreworker.exe wuauclt.exe usoclient.exe", L.T("עדכון Windows", "Windows Update"), L.T("Windows מתקין או מנקה עדכונים. עדיף לתת לו לסיים.", "Windows is installing or cleaning up updates. Best to let it finish."));
            w("searchindexer.exe searchprotocolhost.exe searchfilterhost.exe", L.T("חיפוש Windows", "Windows Search"), L.T("Windows בונה אינדקס חיפוש. זה זמני.", "Windows is building its search index. This is temporary."));
            w("explorer.exe", L.T("סייר Windows", "Windows Explorer"), L.T("שולחן העבודה והתיקיות. עומס ממושך כאן אינו רגיל.", "The desktop and folders. Long-lasting load here is unusual."));
            w("svchost.exe", L.T("שירותי Windows", "Windows services"), L.T("שירות רקע של Windows, לרוב עדכון או תחזוקה.", "A Windows background service, usually updates or maintenance."));
            w("wmiprvse.exe", L.T("איסוף מידע של Windows", "Windows system queries"), L.T("תוכנה ביקשה מידע על המערכת. אמור להיות קצר.", "A program asked for system information. This should be brief."));
            w("dwm.exe", L.T("תצוגת Windows", "Windows display"), L.T("ציור החלונות על המסך.", "Drawing the windows on your screen."));
            w("system registry", L.T("ליבת Windows", "Windows kernel"), L.T("פעילות של Windows או של דרייבר.", "Activity by Windows or a driver."));
            d["Memory Compression"] = new Known(L.T("ליבת Windows", "Windows kernel"), L.T("ניהול הזיכרון של Windows.", "Windows memory management."), null) { Windows = true };
            w("compattelrunner.exe", L.T("איסוף נתונים של Windows", "Windows data collection"), L.T("משימת תחזוקה של Microsoft. זה זמני.", "A Microsoft maintenance task. This is temporary."));
            run("python.exe pythonw.exe py.exe", "Python");
            run("node.exe", "Node.js");
            run("java.exe javaw.exe", "Java");
            run("powershell.exe pwsh.exe cmd.exe wscript.exe cscript.exe mshta.exe rundll32.exe", L.T("סקריפט או פקודה", "Script or command"));
            return d;
        }

        static bool In(string path, string folder)
        {
            return path != null && folder != null && folder.Length > 0 && path.StartsWith(folder.TrimEnd(new[] { '\\' }) + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static Verdict Decide(string name, string path, Sig sig, string winDir)
        {
            Known k; K.TryGetValue(name, out k);
            string label = k != null ? k.Label : Pretty(name);
            if (Array.IndexOf(Unwanted, name.ToLowerInvariant()) >= 0)
                return V(Level.Suspicious, label, L.T("תוכנה שידועה כלא רצויה. מומלץ להריץ סריקת אנטי-וירוס ולהסיר אותה.", "Known unwanted software. Run an antivirus scan and remove it."));
            // Kernel processes that have no file
            if (k != null && k.Windows && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return V(path == null || In(path, winDir) ? Level.Expected : Level.Unsure, label, k.Reason);
            if (sig.State == SigState.Pending) return V(Level.Checking, label, L.T("בודק מי יצר את התוכנה...", "Checking who made this program..."));
            if (path == null || sig.State == SigState.Unreadable)
                return V(Level.Unsure, label, L.T("Windows לא נתן גישה לקובץ, ולכן אי אפשר לאמת אותו.", "Windows blocked access to the file, so it can't be verified."));
            if (sig.State == SigState.Bad)
                return V(Level.Suspicious, label, L.T("החתימה הדיגיטלית של הקובץ אינה תקינה. מומלץ להריץ סריקת אנטי-וירוס.", "The file's digital signature is not valid. Run an antivirus scan."));
            if (k != null && k.Windows)
            {
                if (!In(path, winDir)) return V(Level.Suspicious, label, L.T("משתמש בשם של רכיב Windows, אבל לא נמצא בתיקיית Windows. מומלץ להריץ סריקת אנטי-וירוס.", "Uses the name of a Windows component but isn't in the Windows folder. Run an antivirus scan."));
                return sig.State == SigState.Valid ? V(Level.Expected, label, k.Reason) : V(Level.Unsure, label, L.T("נראה כמו רכיב Windows, אבל לא הצלחתי לאמת אותו.", "Looks like a Windows component, but it couldn't be verified."));
            }
            if (k != null && k.Runner) return V(Level.Unsure, label, k.Reason);
            if (sig.State == SigState.Valid)
            {
                if (k == null) foreach (var d in AvFolders) if (In(path, d)) return V(Level.Expected, AvLabel, AvReason);
                if (k != null)
                {
                    if (k.Publisher.Length > 0 && sig.Publisher.IndexOf(k.Publisher, StringComparison.OrdinalIgnoreCase) < 0)
                        return V(Level.Unsure, label, L.T("חתום בידי ", "Signed by ") + (sig.Publisher.Length > 0 ? sig.Publisher : L.T("יצרן לא ידוע", "an unknown publisher")) + L.T(", ולא בידי היצרן הצפוי. כדאי לבדוק.", ", not by the expected publisher. Worth checking."));
                    return V(Level.Expected, label, k.Reason);
                }
                return V(Level.Unsure, label, L.T("חתום בידי ", "Signed by ") + (sig.Publisher.Length > 0 ? sig.Publisher : L.T("יצרן לא ידוע", "an unknown publisher")) + L.T(". צפוי אם אתה משתמש בתוכנה הזו עכשיו.", ". Expected if you are using this program now."));
            }
            string lower = path.ToLowerInvariant();
            if (lower.Contains("\\temp\\") || lower.Contains("\\downloads\\"))
                return V(Level.Suspicious, label, L.T("קובץ לא חתום שרץ מתיקיית הורדות או קבצים זמניים. אם לא הפעלת אותו, הרץ סריקת אנטי-וירוס.", "An unsigned file running from a downloads or temporary folder. If you didn't start it, run an antivirus scan."));
            return V(Level.Unsure, label, L.T("אין חתימה של יצרן. זה נפוץ בתוכנות קטנות, אבל אם אתה לא מכיר אותה, כדאי לבדוק.", "No publisher signature. Common for small programs, but check it if you don't recognize it."));
        }

        static string Pretty(string n) { return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        static Verdict V(Level l, string label, string r) { return new Verdict { Level = l, Label = label, Reason = r }; }
    }
}
