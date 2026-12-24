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

    // ---------- החלטה: האם העומס צפוי ----------
    public static class Judge
    {
        const string AvLabel = "אנטי-וירוס", AvReason = "סריקת וירוסים מעמיסה על המעבד. זה יירגע כשהסריקה תסתיים.";
        static readonly Dictionary<string, Known> K = Build();
        // תיקיות האנטי-וירוס שרשום במחשב הזה, כפי ש-Windows מדווח עליהן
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
        // רק תיקייה ייעודית: לא שורש, לא Windows ולא Program Files עצמה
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
            Action<string, string> run = (names, l) => { foreach (var n in names.Split(new[] { ' ' })) { d[n] = new Known(l, "כלי שמריץ קוד אחר. אם אתה הפעלת אותו זה צפוי, ואם לא כדאי לבדוק.", null); d[n].Runner = true; } };

            Action<string, string> av = (names, p) => a(names, AvLabel, AvReason, p);
            av("ekrn.exe egui.exe ecls.exe efwd.exe eguiproxy.exe", "ESET"); av("msmpeng.exe mpcmdrun.exe nissrv.exe", "Microsoft");
            av("avastsvc.exe avastui.exe aswidsagent.exe avgsvc.exe avgui.exe", ""); av("avp.exe avpui.exe", "Kaspersky"); av("bdservicehost.exe vsserv.exe bdagent.exe", "Bitdefender");
            av("mbamservice.exe malwarebytes.exe", "Malwarebytes"); av("mcshield.exe mfemms.exe", "McAfee"); av("nortonsecurity.exe nortonsvc.exe", ""); av("coreserviceshell.exe pccntmon.exe", "Trend");
            a("chrome.exe", "Google Chrome", "דפדפן. סרטונים וריבוי לשוניות מעמיסים. סגירת לשוניות תעזור.", "Google");
            a("msedge.exe msedgewebview2.exe", "Microsoft Edge", "דפדפן, או רכיב שלו בתוך אפליקציה אחרת.", "Microsoft");
            a("onedrive.exe", "OneDrive", "מסנכרן קבצים. יירגע בסוף הסנכרון.", "Microsoft");
            a("icloudhome.exe iclouddrive.exe icloudphotos.exe icloudckks.exe applephotostreams.exe", "iCloud", "מסנכרן קבצים ותמונות. יירגע בסוף הסנכרון.", "Apple");
            a("nextcloud.exe", "Nextcloud", "מסנכרן קבצים. יירגע בסוף הסנכרון.", "Nextcloud");
            a("ms-teams.exe teams.exe", "Microsoft Teams", "שיחות וידאו מעמיסות על המעבד.", "Microsoft");
            a("zoom.exe", "Zoom", "שיחות וידאו מעמיסות על המעבד.", "Zoom");
            a("claude.exe", "Claude", "האפליקציה של Claude פעילה.", "Anthropic");
            a("devenv.exe msbuild.exe code.exe", "Visual Studio", "בנייה וניתוח של קוד מעמיסים על המעבד.", "Microsoft");
            a("pycharm64.exe", "PyCharm", "אינדוקס והרצה של קוד מעמיסים על המעבד.", "JetBrains");
            a("vmware-vmx.exe", "VMware", "מכונה וירטואלית פועלת.", "");
            a("supportassistagent.exe dell.techhub.exe", "Dell SupportAssist", "בדיקות ועדכונים של Dell.", "Dell");
            w("vmmem vmmemwsl vmwp.exe", "מכונה וירטואלית (WSL)", "WSL או מכונה וירטואלית פועלים.");
            w("tiworker.exe trustedinstaller.exe mousocoreworker.exe wuauclt.exe usoclient.exe", "עדכון Windows", "Windows מתקין או מנקה עדכונים. עדיף לתת לו לסיים.");
            w("searchindexer.exe searchprotocolhost.exe searchfilterhost.exe", "חיפוש Windows", "Windows בונה אינדקס חיפוש. זה זמני.");
            w("explorer.exe", "סייר Windows", "שולחן העבודה והתיקיות. עומס ממושך כאן אינו רגיל.");
            w("svchost.exe", "שירותי Windows", "שירות רקע של Windows, לרוב עדכון או תחזוקה.");
            w("wmiprvse.exe", "איסוף מידע של Windows", "תוכנה ביקשה מידע על המערכת. אמור להיות קצר.");
            w("dwm.exe", "תצוגת Windows", "ציור החלונות על המסך.");
            w("system registry", "ליבת Windows", "פעילות של Windows או של דרייבר.");
            d["Memory Compression"] = new Known("ליבת Windows", "ניהול הזיכרון של Windows.", null) { Windows = true };
            w("compattelrunner.exe", "איסוף נתונים של Windows", "משימת תחזוקה של Microsoft. זה זמני.");
            run("python.exe pythonw.exe py.exe", "Python");
            run("node.exe", "Node.js");
            run("java.exe javaw.exe", "Java");
            run("powershell.exe pwsh.exe cmd.exe wscript.exe cscript.exe mshta.exe rundll32.exe", "סקריפט או פקודה");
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
                return V(Level.Suspicious, label, "תוכנה שידועה כלא רצויה. מומלץ להריץ סריקת אנטי-וירוס ולהסיר אותה.");
            // תהליכי ליבה ללא קובץ
            if (k != null && k.Windows && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return V(path == null || In(path, winDir) ? Level.Expected : Level.Unsure, label, k.Reason);
            if (sig.State == SigState.Pending) return V(Level.Checking, label, "בודק מי יצר את התוכנה...");
            if (path == null || sig.State == SigState.Unreadable)
                return V(Level.Unsure, label, "Windows לא נתן גישה לקובץ, ולכן אי אפשר לאמת אותו.");
            if (sig.State == SigState.Bad)
                return V(Level.Suspicious, label, "החתימה הדיגיטלית של הקובץ אינה תקינה. מומלץ להריץ סריקת אנטי-וירוס.");
            if (k != null && k.Windows)
            {
                if (!In(path, winDir)) return V(Level.Suspicious, label, "משתמש בשם של רכיב Windows, אבל לא נמצא בתיקיית Windows. מומלץ להריץ סריקת אנטי-וירוס.");
                return sig.State == SigState.Valid ? V(Level.Expected, label, k.Reason) : V(Level.Unsure, label, "נראה כמו רכיב Windows, אבל לא הצלחתי לאמת אותו.");
            }
            if (k != null && k.Runner) return V(Level.Unsure, label, k.Reason);
            if (sig.State == SigState.Valid)
            {
                if (k == null) foreach (var d in AvFolders) if (In(path, d)) return V(Level.Expected, AvLabel, AvReason);
                if (k != null)
                {
                    if (k.Publisher.Length > 0 && sig.Publisher.IndexOf(k.Publisher, StringComparison.OrdinalIgnoreCase) < 0)
                        return V(Level.Unsure, label, "חתום בידי " + sig.Publisher + ", ולא בידי היצרן הצפוי. כדאי לבדוק.");
                    return V(Level.Expected, label, k.Reason);
                }
                return V(Level.Unsure, label, "חתום בידי " + sig.Publisher + ". צפוי אם אתה משתמש בתוכנה הזו עכשיו.");
            }
            string lower = path.ToLowerInvariant();
            if (lower.Contains("\\temp\\") || lower.Contains("\\downloads\\"))
                return V(Level.Suspicious, label, "קובץ לא חתום שרץ מתיקיית הורדות או קבצים זמניים. אם לא הפעלת אותו, הרץ סריקת אנטי-וירוס.");
            return V(Level.Unsure, label, "אין חתימה של יצרן. זה נפוץ בתוכנות קטנות, אבל אם אתה לא מכיר אותה, כדאי לבדוק.");
        }

        static string Pretty(string n) { return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        static Verdict V(Level l, string label, string r) { return new Verdict { Level = l, Label = label, Reason = r }; }
    }
}
