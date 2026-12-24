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
    // ---------- The widget ----------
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
        View view = new View(); Bitmap card; Mode mode = Mode.Tab;
        double temp = double.NaN, phase, open, angle, prevT, holdUntil; bool wantOpen, sticky, hover, pending, moved, muted; int cx; Point down; int downCx;
        DateTime lastAt = DateTime.UtcNow; bool notify = true; int sens = 20, same; string lastWho, lang = ""; Level iconLevel = (Level)(-1);
        ContextMenuStrip menu; ToolStripMenuItem mNotify, mStart, mPause; ToolStripMenuItem[] mSens; const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run", RunName = "FanWidget";

        public Widget(ISource src, bool isDemo)
        {
            source = src; demo = isDemo; using (var g = CreateGraphics()) S = g.DpiX / 96f; paint = new Painter(S);
            Text = L.T("FanWidget - מד המאוורר", "FanWidget"); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Cursor = Cursors.Hand;
            cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FanWidget", "settings2.txt");
            var a = Area; cx = a.Left + a.Width / 2; LoadCfg(); L.Use(lang); view = new View { Title = L.T("מתחיל למדוד", "Starting up"), Reason = L.T("עוד רגע יהיו נתונים.", "Data will appear in a moment.") }; gate.StartAt = sens; BuildMenu();
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Peek(8); }; SetIcon(); tray.Visible = true;
            ui.Interval = 2000; ui.Tick += delegate { Step(); }; anim.Interval = 15; anim.Tick += delegate { Animate(); };
            if (!demo) ThreadPool.QueueUserWorkItem(delegate { Judge.FindAntivirus(); });
            new Thread(Sampler) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start(); ui.Start();
        }
        static Rectangle Area { get { return Screen.PrimaryScreen.WorkingArea; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; return c; } }
        protected override void OnShown(EventArgs e) { base.OnShown(e); DrawTab(); if (!demo) { holdUntil = clock.Elapsed.TotalSeconds + 8; Drop(false); } }

        void Sampler() { while (!stop) { if (paused) { wake.WaitOne(); continue; } try { last = source.Read(); } catch { } wake.WaitOne(2000); } }

        // ---- Measuring ----
        void Step()
        {
            if (paused) return; Quiet(); var s = last; if (s == null) return; last = null;
            double dt = Math.Min(10, (DateTime.UtcNow - lastAt).TotalSeconds); lastAt = DateTime.UtcNow; if (demo) dt = 6;
            if (gate.Add(s.Cpu, dt)) pending = true;
            var names = new HashSet<string>(avg.Keys, StringComparer.OrdinalIgnoreCase); var cur = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in s.Top) { cur[l.Name] = l.Cpu; names.Add(l.Name); if (l.Path != null || !paths.ContainsKey(l.Name)) paths[l.Name] = l.Path; }
            foreach (var n in names) { double c, o; cur.TryGetValue(n, out c); avg.TryGetValue(n, out o); double z = avg.ContainsKey(n) ? o + (c - o) * Math.Min(1, dt / 8) : c; if (z < 0.1) avg.Remove(n); else avg[n] = z; }
            temp = s.Temp; Level was = view.Level; string who = Compose();
            if (sticky && view.Level != Level.Suspicious) { sticky = false; holdUntil = clock.Elapsed.TotalSeconds + 4; }
            if (card != null && mode != Mode.Tab) Rebuild(); if (mode == Mode.Tab && was != view.Level) DrawTab(); SetIcon();
            if (who == lastWho) same++; else { lastWho = who; same = 1; }
            // Also during ongoing load: alert if a different program becomes the main cause
            if (who != null && view.Level != Level.Checking && (pending || same >= 3 || view.Level == Level.Suspicious) && Alert(who)) pending = false;
        }
        // Builds the card from the current measurements, in the current language
        string Compose()
        {
            var v = new View(); var top = Ranked(); string who = null;
            foreach (var kv in top) { var d = Rule(kv.Key); v.Rows.Add(new Row { Name = d.Label, Cpu = kv.Value, Level = d.Level }); }
            v.Pills.Add(L.T("מעבד ", "CPU ") + Math.Round(gate.Smooth) + "%"); if (!double.IsNaN(temp)) v.Pills.Add(L.T("חום ", "Temp ") + Math.Round(temp) + "°");
            if (!gate.Active) { pending = false; v.Level = Level.Calm; v.Title = L.T("המחשב רגוע", "Your PC is calm"); v.Reason = L.T("אין עומס מיוחד. אם המאוורר עדיין עובד, הוא כנראה מקרר אחרי עומס קודם.", "No unusual load. If the fan is still running, it is probably cooling down after earlier load."); }
            else if (top.Count == 0) { v.Level = Level.Checking; v.Title = L.T("יש עומס", "CPU is busy"); v.Reason = L.T("מחפש מי גורם לו...", "Looking for the cause..."); }
            else
            {
                who = top[0].Key; var d = Rule(who); v.Level = d.Level; v.Title = d.Label; v.Reason = d.Reason;
                if (top[0].Value < gate.Smooth * 0.35 && d.Level != Level.Suspicious)
                {
                    v.Level = Level.Unsure; foreach (var r in v.Rows) if (r.Level == Level.Suspicious && r.Cpu > 1) v.Level = Level.Suspicious;
                    v.Title = L.T("כמה תוכנות יחד", "Several programs"); v.Reason = L.T("אין גורם אחד לעומס. לחץ כדי לראות את הרשימה.", "There is no single cause. Click to see the list.");
                }
                int min = (int)(gate.ActiveSeconds / 60); if (min >= 1) v.Pills.Add(min + L.T(" דק׳", " min"));
            }
            view = v; return who;
        }
        Verdict Rule(string n) { if (n.Equals("FanWidget.exe", StringComparison.OrdinalIgnoreCase)) return new Verdict { Level = Level.Expected, Label = testing ? L.T("בדיקת עומס", "Load test") : L.T("מד המאוורר", "FanWidget"), Reason = testing ? L.T("אתה הפעלת אותה. היא נעצרת לבד אחרי 30 שניות.", "You started it. It stops by itself after 30 seconds.") : L.T("התוכנה הזו עצמה.", "This program itself.") }; string p; paths.TryGetValue(n, out p); return Judge.Decide(n, p, demo ? new Sig(SigState.Valid, n == "ekrn.exe" ? "ESET" : "Google") : Signatures.Get(p), demo ? "C:\\Windows" : win); }
        List<KeyValuePair<string, double>> Ranked()
        {
            var l = new List<KeyValuePair<string, double>>(avg); l.RemoveAll(x => x.Value < 0.5); l.Sort((a, b) => b.Value.CompareTo(a.Value)); if (l.Count > 5) l.RemoveRange(5, l.Count - 5); return l;
        }

        // The widget hides completely during a full-screen film, game or presentation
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

        // Real load for 30 seconds on about two thirds of the CPU, stops by itself
        void LoadTest()
        {
            if (testing) return; testing = true; if (paused) Pause(false); told.Clear(); avg.Clear(); gate.Reset(); lastWho = null; var until = DateTime.UtcNow.AddSeconds(30); int n = Math.Max(1, Environment.ProcessorCount * 2 / 3), left = n;
            for (int i = 0; i < n; i++) new Thread(delegate() { double x = 1; while (!stop && !paused && DateTime.UtcNow < until) for (int k = 0; k < 200000; k++) x = Math.Sqrt(x + k); if (Interlocked.Decrement(ref left) == 0) testing = false; }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }
        void Pause(bool on)
        {
            paused = on; last = null; mPause.Text = on ? L.T("המשך לעבוד", "Resume") : L.T("עצור זמנית", "Pause"); avg.Clear(); gate.Reset(); pending = false; sticky = false;
            view = on ? PausedView() : new View { Title = L.T("ממשיך למדוד", "Measuring again"), Reason = L.T("עוד רגע יהיו נתונים.", "Data will appear in a moment.") };
            SetIcon(); if (mode != Mode.Tab) Rebuild(); else DrawTab(); lastAt = DateTime.UtcNow; if (!on) wake.Set(); Peek(4);
        }
        static View PausedView() { return new View { Level = Level.Paused, Title = L.T("המעקב נעצר", "Monitoring paused"), Reason = L.T("הווידג׳ט לא מודד ולא מתריע עכשיו. לחיצה ימנית ו\"המשך לעבוד\" תפעיל אותו שוב.", "FanWidget is not measuring or alerting now. Right-click and choose \"Resume\" to turn it back on.") }; }
        // "" follows the Windows display language, "he" and "en" override it
        void SetLang(string l)
        {
            lang = l; L.Use(l); SaveCfg(); if (paused) view = PausedView(); else Compose();
            // The click came from the old menu, so replace it only after the click is done
            BeginInvoke((Action)delegate { var old = menu; BuildMenu(); old.Dispose(); iconLevel = (Level)(-1); SetIcon(); if (mode != Mode.Tab) Rebuild(); Peek(6); });
        }
        public void Peek(double sec) { if (muted) return; holdUntil = clock.Elapsed.TotalSeconds + sec; Drop(false); }

        // ---- Motion ----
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
        // A fall with two small bounces at the end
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

        // ---- Mouse ----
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

        // ---- Tray, menu and settings ----
        ToolStripMenuItem Item(string t, Action a) { var m = new ToolStripMenuItem(t); m.Click += delegate { a(); }; return m; }
        void BuildMenu()
        {
            menu = new ContextMenuStrip { RightToLeft = L.Hebrew ? RightToLeft.Yes : RightToLeft.No, Font = new Font("Segoe UI", 10f), ShowImageMargin = true };
            mPause = Item(paused ? L.T("המשך לעבוד", "Resume") : L.T("עצור זמנית", "Pause"), delegate { Pause(!paused); });
            mNotify = Item(L.T("לרדת לבד כשיש עומס", "Drop down when busy"), delegate { notify = !notify; mNotify.Checked = notify; SaveCfg(); }); mNotify.Checked = notify;
            mStart = Item(L.T("הפעל עם Windows", "Start with Windows"), ToggleStart); mStart.Checked = StartOn();
            int[] v = { 35, 20, 12 }; string[] t = { L.T("רק עומס גבוה", "High load only"), L.T("רגיל", "Normal"), L.T("גם עומס קל", "Light load too") }; mSens = new ToolStripMenuItem[3]; var when = new ToolStripMenuItem(L.T("מתי להתריע", "When to alert"));
            for (int i = 0; i < 3; i++)
            {
                int val = v[i], at = i; mSens[i] = Item(t[i], delegate { sens = val; gate.StartAt = val; for (int q = 0; q < 3; q++) mSens[q].Checked = q == at; SaveCfg(); }); mSens[i].Checked = val == sens; when.DropDownItems.Add(mSens[i]);
            }
            var speak = new ToolStripMenuItem(L.Hebrew ? "שפה (Language)" : "Language (שפה)"); string[] codes = { "", "he", "en" }, names = { L.T("לפי Windows", "Same as Windows"), "עברית", "English" };
            for (int i = 0; i < 3; i++) { string c = codes[i]; var m = Item(names[i], delegate { SetLang(c); }); m.Checked = c == lang; speak.DropDownItems.Add(m); }
            menu.Items.AddRange(new ToolStripItem[] { Item(L.T("הצג עכשיו", "Show now"), delegate { Peek(8); }), Item(L.T("בדיקת עומס (30 שניות)", "Load test (30 seconds)"), LoadTest), mPause, new ToolStripSeparator(), mNotify, when, speak, mStart, new ToolStripSeparator(), Item(L.T("סגור לגמרי", "Exit"), Close) });
            tray.ContextMenuStrip = menu;
        }
        void SetIcon()
        {
            tray.Text = paused ? L.T("FanWidget - מושהה", "FanWidget - paused") : L.T("FanWidget - מעבד ", "FanWidget - CPU ") + Math.Round(gate.Smooth) + "%, " + View.Word(view.Level); if (iconLevel == view.Level) return; iconLevel = view.Level;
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
        void LoadCfg() { try { var p = File.ReadAllText(cfg).Split(new[] { ',' }); int x = int.Parse(p[0]), s = int.Parse(p[2]); notify = p[1] == "1"; if (s == 12 || s == 20 || s == 35) sens = s; if (x > Area.Left && x < Area.Right) cx = x; if (p.Length > 3 && (p[3] == "he" || p[3] == "en")) lang = p[3]; } catch { } }
        void SaveCfg() { if (demo) return; try { Directory.CreateDirectory(Path.GetDirectoryName(cfg)); File.WriteAllText(cfg, cx + "," + (notify ? "1" : "0") + "," + sens + "," + lang); } catch { } }
        protected override void OnFormClosed(FormClosedEventArgs e) { Hide(); stop = true; wake.Set(); ui.Stop(); anim.Stop(); tray.Visible = false; tray.Dispose(); base.OnFormClosed(e); }
    }
}
