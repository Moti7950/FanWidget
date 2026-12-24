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
    // ---------- הווידג'ט ----------
    class Widget : Form
    {
        enum Mode { Tab, Dropping, Shown, Rising }
        readonly ISource source; readonly bool demo; readonly LoadGate gate = new LoadGate(); readonly Painter paint; readonly float S;
        readonly NotifyIcon tray = new NotifyIcon(); readonly System.Windows.Forms.Timer ui = new System.Windows.Forms.Timer(), anim = new System.Windows.Forms.Timer();
        readonly Dictionary<string, DateTime> told = new Dictionary<string, DateTime>(); readonly Stopwatch clock = Stopwatch.StartNew();
        readonly string cfg, win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        volatile Sample last; volatile bool stop, paused, testing; readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<string, double> avg = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        View view = new View { Title = "מתחיל למדוד", Reason = "עוד רגע יהיו נתונים." }; Bitmap card; Mode mode = Mode.Tab;
        double phase, open, angle, prevT, holdUntil; bool wantOpen, sticky, hover, pending, moved, muted; int cx; Point down; int downCx;
        DateTime lastAt = DateTime.UtcNow; bool notify = true; int sens = 20, same; string lastWho; Level iconLevel = (Level)(-1);
        ContextMenuStrip menu; ToolStripMenuItem mNotify, mStart, mPause; ToolStripMenuItem[] mSens; const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run", RunName = "FanWidget";

        public Widget(ISource src, bool isDemo)
        {
            source = src; demo = isDemo; using (var g = CreateGraphics()) S = g.DpiX / 96f; paint = new Painter(S);
            Text = "FanWidget - מד המאוורר"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Cursor = Cursors.Hand;
            cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FanWidget", "settings2.txt");
            var a = Area; cx = a.Left + a.Width / 2; LoadCfg(); gate.StartAt = sens; BuildMenu();
            ui.Interval = 2000; ui.Tick += delegate { Step(); }; anim.Interval = 15; anim.Tick += delegate { Animate(); };
            if (!demo) ThreadPool.QueueUserWorkItem(delegate { Judge.FindAntivirus(); });
            new Thread(Sampler) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); ui.Start();
        }
        static Rectangle Area { get { return Screen.PrimaryScreen.WorkingArea; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; return c; } }
        protected override void OnShown(EventArgs e) { base.OnShown(e); DrawTab(); if (!demo) { holdUntil = clock.Elapsed.TotalSeconds + 8; Drop(false); } }

        void Sampler() { while (!stop) { if (paused) { wake.WaitOne(); continue; } try { last = source.Read(); } catch { } wake.WaitOne(2000); } }

        // ---- מדידה ----
        void Step()
        {
            if (paused) return; Quiet(); var s = last; if (s == null) return; last = null;
            double dt = Math.Min(10, (DateTime.UtcNow - lastAt).TotalSeconds); lastAt = DateTime.UtcNow; if (demo) dt = 6;
            if (gate.Add(s.Cpu, dt)) pending = true;
            var names = new HashSet<string>(avg.Keys, StringComparer.OrdinalIgnoreCase); var cur = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in s.Top) { cur[l.Name] = l.Cpu; names.Add(l.Name); if (l.Path != null || !paths.ContainsKey(l.Name)) paths[l.Name] = l.Path; }
            foreach (var n in names) { double c, o; cur.TryGetValue(n, out c); avg.TryGetValue(n, out o); double z = avg.ContainsKey(n) ? o + (c - o) * Math.Min(1, dt / 8) : c; if (z < 0.1) avg.Remove(n); else avg[n] = z; }
            var v = new View(); var top = Ranked(); Level was = view.Level; string who = null;
            foreach (var kv in top) { var d = Rule(kv.Key); v.Rows.Add(new Row { Name = d.Label, Cpu = kv.Value, Level = d.Level }); }
            v.Pills.Add("מעבד " + Math.Round(gate.Smooth) + "%"); if (!double.IsNaN(s.Temp)) v.Pills.Add("חום " + Math.Round(s.Temp) + "°");
            if (!gate.Active) { pending = false; v.Level = Level.Calm; v.Title = "המחשב רגוע"; v.Reason = "אין עומס מיוחד. אם המאוורר עדיין עובד, הוא כנראה מקרר אחרי עומס קודם."; }
            else if (top.Count == 0) { v.Level = Level.Checking; v.Title = "יש עומס"; v.Reason = "מחפש מי גורם לו..."; }
            else
            {
                who = top[0].Key; var d = Rule(who); v.Level = d.Level; v.Title = d.Label; v.Reason = d.Reason;
                if (top[0].Value < gate.Smooth * 0.35 && d.Level != Level.Suspicious)
                {
                    v.Level = Level.Unsure; foreach (var r in v.Rows) if (r.Level == Level.Suspicious && r.Cpu > 1) v.Level = Level.Suspicious;
                    v.Title = "כמה תוכנות יחד"; v.Reason = "אין גורם אחד לעומס. לחץ כדי לראות את הרשימה.";
                }
                int min = (int)(gate.ActiveSeconds / 60); if (min >= 1) v.Pills.Add(min + " דק׳");
            }
            if (sticky && v.Level != Level.Suspicious) { sticky = false; holdUntil = clock.Elapsed.TotalSeconds + 4; }
            view = v; if (card != null && mode != Mode.Tab) Rebuild(); if (mode == Mode.Tab && was != v.Level) DrawTab(); SetIcon();
            if (who == lastWho) same++; else { lastWho = who; same = 1; }
            // גם כשהעומס כבר נמשך: אם תוכנה אחרת הפכה לגורם העיקרי, מתריעים עליה
            if (who != null && v.Level != Level.Checking && (pending || same >= 3 || v.Level == Level.Suspicious) && Alert(who)) pending = false;
        }
        Verdict Rule(string n) { if (n.Equals("FanWidget.exe", StringComparison.OrdinalIgnoreCase)) return new Verdict { Level = Level.Expected, Label = testing ? "בדיקת עומס" : "מד המאוורר", Reason = testing ? "אתה הפעלת אותה. היא נעצרת לבד אחרי 30 שניות." : "התוכנה הזו עצמה." }; string p; paths.TryGetValue(n, out p); return Judge.Decide(n, p, demo ? new Sig(SigState.Valid, n == "ekrn.exe" ? "ESET" : "Google") : Signatures.Get(p), demo ? "C:\\Windows" : win); }
        List<KeyValuePair<string, double>> Ranked()
        {
            var l = new List<KeyValuePair<string, double>>(avg); l.RemoveAll(x => x.Value < 0.5); l.Sort((a, b) => b.Value.CompareTo(a.Value)); if (l.Count > 5) l.RemoveRange(5, l.Count - 5); return l;
        }

        // בזמן סרט, משחק או מצגת במסך מלא הווידג'ט נעלם לגמרי
        void Quiet()
        {
            bool full = false; try { full = Native.FullScreen(Handle); } catch { }
            if (full == muted) return; muted = full; if (full) { mode = Mode.Tab; anim.Stop(); Hide(); } else { Show(); TopMost = true; DrawTab(); }
        }
        bool Alert(string who)
        {
            DateTime d; if (!notify || (told.TryGetValue(who, out d) && (DateTime.UtcNow - d).TotalMinutes < 15)) return true;
            if (muted) return false; told[who] = DateTime.UtcNow; holdUntil = clock.Elapsed.TotalSeconds + 9; Drop(view.Level == Level.Suspicious); return true;
        }

        // עומס אמיתי ל-30 שניות, על כשני שלישים מהמעבד, ונעצר לבד
        void LoadTest()
        {
            if (testing) return; testing = true; if (paused) Pause(false); told.Clear(); avg.Clear(); gate.Reset(); lastWho = null; var until = DateTime.UtcNow.AddSeconds(30); int n = Math.Max(1, Environment.ProcessorCount * 2 / 3), left = n;
            for (int i = 0; i < n; i++) new Thread(delegate() { double x = 1; while (!stop && !paused && DateTime.UtcNow < until) for (int k = 0; k < 200000; k++) x = Math.Sqrt(x + k); if (Interlocked.Decrement(ref left) == 0) testing = false; }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }
        void Pause(bool on)
        {
            paused = on; last = null; mPause.Text = on ? "המשך לעבוד" : "עצור זמנית"; avg.Clear(); gate.Reset(); pending = false; sticky = false;
            view = on ? new View { Level = Level.Paused, Title = "המעקב נעצר", Reason = "הווידג׳ט לא מודד ולא מתריע עכשיו. לחיצה ימנית ו\"המשך לעבוד\" תפעיל אותו שוב." } : new View { Title = "ממשיך למדוד", Reason = "עוד רגע יהיו נתונים." };
            SetIcon(); if (mode != Mode.Tab) Rebuild(); else DrawTab(); lastAt = DateTime.UtcNow; if (!on) wake.Set(); Peek(4);
        }
        public void Peek(double sec) { if (muted) return; holdUntil = clock.Elapsed.TotalSeconds + sec; Drop(false); }

        // ---- תנועה ----
        void Drop(bool keep)
        {
            sticky = keep; if (mode == Mode.Shown || mode == Mode.Dropping) return; if (mode == Mode.Tab) { open = 0; wantOpen = false; phase = 0; } else phase = 0.62;
            mode = Mode.Dropping; TopMost = true; prevT = clock.Elapsed.TotalSeconds; Rebuild(); anim.Start(); Animate();
        }
        void Rise() { if (mode == Mode.Tab || mode == Mode.Rising) return; mode = Mode.Rising; phase = 0; sticky = false; }
        void Rebuild() { var o = card; card = paint.Card(view, open * open * (3 - 2 * open)); if (o != null) o.Dispose(); }

        void Animate()
        {
            double t = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, t - prevT); prevT = t; double fan = 1, body = 1;
            if (mode == Mode.Dropping) { phase += dt / 1.25; if (phase >= 1) mode = Mode.Shown; else { fan = Bounce(phase / 0.62); double q = Math.Max(0, (phase - 0.5) / 0.5); body = 1 - Math.Pow(1 - q, 3); } }
            else if (mode == Mode.Rising) { phase += dt / 0.5; if (phase >= 1) { mode = Mode.Tab; anim.Stop(); DrawTab(); return; } body = Math.Max(0, 1 - phase / 0.5); body = body * body; double q = Math.Max(0, (phase - 0.4) / 0.6); fan = 1 - q * q; }
            else if (mode == Mode.Shown && !sticky && !wantOpen) { if (Bounds.Contains(Cursor.Position) || menu.Visible) holdUntil = Math.Max(holdUntil, t + 2.5); else if (t > holdUntil) Rise(); }
            double target = wantOpen ? 1 : 0; if (open != target) { open = target > open ? Math.Min(1, open + dt / 0.2) : Math.Max(0, open - dt / 0.2); Rebuild(); }
            double speed = view.Level == Level.Paused ? 0 : view.Level == Level.Calm ? 140 : 380 + 4 * gate.Smooth; angle = (angle + speed * dt) % 360;
            using (var f = paint.Frame(card, angle, speed * 0.03, view.Level, fan, body)) Put(f);
        }
        // נפילה עם שתי קפיצות קטנות בסוף
        static double Bounce(double t)
        {
            if (t >= 1) return 1; const double n = 7.5625, d = 2.75; double v = t < 1 / d ? n * t * t : t < 2 / d ? n * (t -= 1.5 / d) * t + .75 : t < 2.5 / d ? n * (t -= 2.25 / d) * t + .9375 : n * (t -= 2.625 / d) * t + .984375;
            return v;
        }
        void Put(Bitmap b)
        {
            var a = Area; int x = Math.Max(a.Left, Math.Min(cx - b.Width / 2, a.Right - b.Width)); if (Bounds != new Rectangle(x, a.Top, b.Width, b.Height)) SetBounds(x, a.Top, b.Width, b.Height);
            Layer.Show(Handle, b, x, a.Top);
        }
        void DrawTab() { if (muted || mode != Mode.Tab) return; using (var b = paint.Tab(view.Level, hover)) Put(b); }

        // ---- עכבר ----
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; DrawTab(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; DrawTab(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = Cursor.Position; downCx = cx; moved = false; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (e.Button != MouseButtons.Left) return; int d = Cursor.Position.X - down.X; if (!moved && Math.Abs(d) < 6) return;
            moved = true; var a = Area; int m = paint.Px(Painter.W / 2.0); cx = Math.Max(a.Left + m, Math.Min(downCx + d, a.Right - m)); DrawTab();
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (e.Button == MouseButtons.Right) { Native.SetForegroundWindow(menu.Handle); menu.Show(Cursor.Position); return; } if (e.Button != MouseButtons.Left) return;
            if (moved) { moved = false; SaveCfg(); return; }
            if (mode == Mode.Tab) { holdUntil = clock.Elapsed.TotalSeconds + 8; Drop(false); return; }
            float y = e.Y / S; if (y > Height / S - Painter.Pad - 32 || y < Painter.FanY + Painter.FanR) Rise(); else { wantOpen = !wantOpen; sticky = false; holdUntil = clock.Elapsed.TotalSeconds + 5; }
        }

        // ---- מגש, תפריט והגדרות ----
        ToolStripMenuItem Item(string t, Action a) { var m = new ToolStripMenuItem(t); m.Click += delegate { a(); }; return m; }
        void BuildMenu()
        {
            menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes, Font = new Font("Segoe UI", 10f), ShowImageMargin = true };
            mPause = Item("עצור זמנית", delegate { Pause(!paused); });
            mNotify = Item("לרדת לבד כשיש עומס", delegate { notify = !notify; mNotify.Checked = notify; SaveCfg(); }); mNotify.Checked = notify;
            mStart = Item("הפעל עם Windows", ToggleStart); mStart.Checked = StartOn();
            int[] v = { 35, 20, 12 }; string[] t = { "רק עומס גבוה", "רגיל", "גם עומס קל" }; mSens = new ToolStripMenuItem[3]; var when = new ToolStripMenuItem("מתי להתריע");
            for (int i = 0; i < 3; i++)
            {
                int val = v[i], at = i; mSens[i] = Item(t[i], delegate { sens = val; gate.StartAt = val; for (int q = 0; q < 3; q++) mSens[q].Checked = q == at; SaveCfg(); }); mSens[i].Checked = val == sens; when.DropDownItems.Add(mSens[i]);
            }
            menu.Items.AddRange(new ToolStripItem[] { Item("הצג עכשיו", delegate { Peek(8); }), Item("בדיקת עומס (30 שניות)", LoadTest), mPause, new ToolStripSeparator(), mNotify, when, mStart, new ToolStripSeparator(), Item("סגור לגמרי", Close) });
            tray.ContextMenuStrip = menu; tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Peek(8); }; SetIcon(); tray.Visible = true;
        }
        void SetIcon()
        {
            tray.Text = paused ? "FanWidget - מושהה" : "FanWidget - מעבד " + Math.Round(gate.Smooth) + "%, " + View.Word(view.Level); if (iconLevel == view.Level) return; iconLevel = view.Level;
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp)) Painter.TrayFan(g, view.Level);
                IntPtr h = bmp.GetHicon(); var old = tray.Icon; tray.Icon = (Icon)Icon.FromHandle(h).Clone(); if (old != null) old.Dispose(); try { Native.DestroyIcon(h); } catch { }
            }
        }
        bool StartOn() { try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; } catch { return false; } }
        void ToggleStart()
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true)) { if (StartOn()) k.DeleteValue(RunName, false); else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\""); } } catch { }
            mStart.Checked = StartOn();
        }
        void LoadCfg() { try { var p = File.ReadAllText(cfg).Split(new[] { ',' }); int x = int.Parse(p[0]), s = int.Parse(p[2]); notify = p[1] == "1"; if (s == 12 || s == 20 || s == 35) sens = s; if (x > Area.Left && x < Area.Right) cx = x; } catch { } }
        void SaveCfg() { if (demo) return; try { Directory.CreateDirectory(Path.GetDirectoryName(cfg)); File.WriteAllText(cfg, cx + "," + (notify ? "1" : "0") + "," + sens); } catch { } }
        protected override void OnFormClosed(FormClosedEventArgs e) { Hide(); stop = true; wake.Set(); ui.Stop(); anim.Stop(); tray.Visible = false; tray.Dispose(); base.OnFormClosed(e); }
    }
}
