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
    // ---------- Drawing ----------
    public class Row { public string Name; public double Cpu; public Level Level; }
    public class View
    {
        public Level Level; public string Title = "", Reason = ""; public List<string> Pills = new List<string>(); public List<Row> Rows = new List<Row>();
        public static string Word(Level l) { return l == Level.Expected ? L.T("העומס צפוי", "Expected load") : l == Level.Unsure ? L.T("כדאי לשים לב", "Worth a look") : l == Level.Suspicious ? L.T("חשוד", "Suspicious") : l == Level.Checking ? L.T("בודק", "Checking") : l == Level.Paused ? L.T("מושהה", "Paused") : L.T("הכול רגוע", "All calm"); }
        public static Color Tint(Level l)
        {
            return l == Level.Suspicious ? Color.FromArgb(255, 107, 107) : l == Level.Unsure ? Color.FromArgb(255, 193, 94) : l == Level.Checking || l == Level.Paused ? Color.FromArgb(142, 160, 190) : Color.FromArgb(94, 214, 168);
        }
    }

    public class Painter
    {
        public const int W = 372, Pad = 24, FanY = 84, FanR = 56; readonly float S;
        readonly Font chip, title, text, small; readonly StringFormat centerRtl, centerLtr, startRtl, startLtr, endLtr;
        // Text direction follows the interface language
        StringFormat center { get { return L.Hebrew ? centerRtl : centerLtr; } }
        public Painter(float scale)
        {
            S = scale; string f = "Segoe UI", b = "Segoe UI Semibold";
            chip = new Font(b, 12.5f, FontStyle.Regular, GraphicsUnit.Pixel); title = new Font(b, 19, FontStyle.Regular, GraphicsUnit.Pixel);
            text = new Font(f, 14, FontStyle.Regular, GraphicsUnit.Pixel); small = new Font(f, 13, FontStyle.Regular, GraphicsUnit.Pixel);
            centerLtr = new StringFormat { Alignment = StringAlignment.Center };
            centerRtl = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Center };
            startRtl = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            startLtr = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            endLtr = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        }
        public int Px(double v) { return (int)Math.Ceiling(v * S); }

        Graphics Begin(Bitmap b)
        {
            var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.ScaleTransform(S, S); return g;
        }
        static float TextH(Graphics g, string t, Font f, float w, StringFormat sf) { return string.IsNullOrEmpty(t) ? 0 : g.MeasureString(t, f, new SizeF(w, 400), sf).Height; }

        const float CardL = Pad, CardW = W - 2 * Pad, TextL = Pad + 22, TextW = CardW - 44;

        public float Height(View v, double open)
        {
            using (var b = new Bitmap(1, 1)) using (var g = Begin(b))
                return FanY + FanR + 12 + 24 + 10 + TextH(g, v.Title, title, TextW, center) + 3 + TextH(g, v.Reason, text, TextW, center) + 12 + 26 + (float)open * RowsH(v) + 30 + Pad;
        }
        static float RowsH(View v) { return v.Rows.Count == 0 ? 0 : 14 + v.Rows.Count * 30; }

        // Everything that does not move. Cached instead of being redrawn every frame.
        public Bitmap Card(View v, double open)
        {
            float h = Height(v, open); var bmp = new Bitmap(Px(W), Px(h), PixelFormat.Format32bppArgb); Color tint = View.Tint(v.Level);
            using (var g = Begin(bmp))
            {
                float top = FanY, bot = h - Pad;
                for (int i = 14; i > 0; i--) using (var p = Rounded(CardL - i, top - i + 7, CardW + 2 * i, bot - top + 2 * i, 24 + i)) using (var b = new SolidBrush(Color.FromArgb(5, 0, 0, 0))) g.FillPath(b, p);
                var r = new RectangleF(CardL, top, CardW, bot - top);
                using (var p = Rounded(r.X, r.Y, r.Width, r.Height, 24))
                {
                    using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(250, 44, 49, 63), Color.FromArgb(250, 24, 27, 36), 90f)) g.FillPath(b, p);
                    // Glow in the status colour behind the fan
                    var st = g.Save(); g.SetClip(p); Glow(g, W / 2f, top, 150, Color.FromArgb(70, tint)); g.Restore(st);
                    using (var pen = new Pen(Color.FromArgb(38, 255, 255, 255), 1)) g.DrawPath(pen, p);
                }
                float y = FanY + FanR + 12; string word = View.Word(v.Level);
                float cw = g.MeasureString(word, chip).Width + 24; Pill(g, W / 2f - cw / 2, y, cw, 24, Color.FromArgb(44, tint)); Text(g, word, chip, tint, W / 2f - cw / 2, y + 3.5f, cw, 20, center); y += 34;
                float th = TextH(g, v.Title, title, TextW, center); Text(g, v.Title, title, Color.FromArgb(247, 249, 252), TextL, y, TextW, th + 2, center); y += th + 3;
                th = TextH(g, v.Reason, text, TextW, center); Text(g, v.Reason, text, Color.FromArgb(186, 193, 208), TextL, y, TextW, th + 2, center); y += th + 12;
                float total = -8; var ws = new List<float>(); foreach (var s in v.Pills) { float w = g.MeasureString(s, small).Width + 20; ws.Add(w); total += w + 8; }
                float x = L.Hebrew ? W / 2f + total / 2 : W / 2f - total / 2; for (int i = 0; i < ws.Count; i++) { if (L.Hebrew) x -= ws[i]; Pill(g, x, y, ws[i], 26, Color.FromArgb(20, 255, 255, 255)); Text(g, v.Pills[i], small, Color.FromArgb(214, 219, 230), x, y + 4, ws[i], 20, center); x += L.Hebrew ? -8 : ws[i] + 8; }
                y += 26;
                if (open > 0 && v.Rows.Count > 0)
                {
                    var st = g.Save(); g.SetClip(new RectangleF(CardL, y, CardW, (float)open * RowsH(v))); y += 14; int a = (int)(255 * open);
                    double max = 1; foreach (var q in v.Rows) max = Math.Max(max, q.Cpu);
                    foreach (var q in v.Rows)
                    {
                        Color c = View.Tint(q.Level); float full = TextW - 48, bx = L.Hebrew ? TextL + 48 : TextL, px = L.Hebrew ? TextL : TextL + full;
                        Text(g, q.Name, small, Color.FromArgb(a, 230, 234, 242), bx, y - 1, full, 20, L.Hebrew ? startRtl : startLtr); Text(g, Math.Round(q.Cpu) + "%", small, Color.FromArgb(a, 160, 168, 184), px + (L.Hebrew ? 0 : 2), y - 1, 46, 20, L.Hebrew ? startLtr : endLtr);
                        Pill(g, bx, y + 21, full, 3, Color.FromArgb(a * 22 / 255, 255, 255, 255)); float bw = Math.Max(3, (float)(full * q.Cpu / max)); Pill(g, L.Hebrew ? bx + full - bw : bx, y + 21, bw, 3, Color.FromArgb(a, c)); y += 30;
                    }
                    g.Restore(st);
                }
                Chevron(g, W / 2f, bot - 15, 7, true, Color.FromArgb(150, 200, 208, 222));
            }
            return bmp;
        }

        // The fan itself, hanging on a rod from the top edge
        public void Fan(Graphics g, double angle, double blur, Level level, float dy)
        {
            Color tint = View.Tint(level); float cx = W / 2f, cy = FanY + dy, R = FanR;
            using (var b = new LinearGradientBrush(new RectangleF(cx - 3, 0, 6, 10), Color.FromArgb(120, 128, 146), Color.FromArgb(66, 72, 88), 0f)) g.FillRectangle(b, cx - 2.5f, -10, 5, Math.Max(0, cy - R + 14));
            for (int i = 7; i > 0; i--) using (var b = new SolidBrush(Color.FromArgb(9, 0, 0, 0))) g.FillEllipse(b, cx - R - i, cy - R - i + 4, 2 * (R + i), 2 * (R + i));
            using (var b = new LinearGradientBrush(new RectangleF(cx - R - 1, cy - R - 1, 2 * R + 2, 2 * R + 2), Color.FromArgb(88, 97, 120), Color.FromArgb(34, 38, 50), 60f)) g.FillEllipse(b, cx - R, cy - R, 2 * R, 2 * R);
            float r1 = R - 4; using (var b = new SolidBrush(Color.FromArgb(18, 21, 29))) g.FillEllipse(b, cx - r1, cy - r1, 2 * r1, 2 * r1);
            using (var pen = new Pen(Color.FromArgb(235, tint), 2)) g.DrawEllipse(pen, cx - r1, cy - r1, 2 * r1, 2 * r1);
            int ghosts = blur < 3 ? 1 : 3;
            for (int k = ghosts - 1; k >= 0; k--)
            {
                int a = ghosts == 1 ? 245 : (k == 0 ? 225 : 48); var st = g.Save(); g.TranslateTransform(cx, cy); g.RotateTransform((float)(angle - blur * k / ghosts));
                using (var p = Blade(r1 - 4)) using (var b = new LinearGradientBrush(new RectangleF(-r1, -r1, 2 * r1, 2 * r1), Color.FromArgb(a, Mix(tint, Color.White, .45)), Color.FromArgb(a, tint), 45f))
                    for (int i = 0; i < 5; i++) { g.FillPath(b, p); g.RotateTransform(72); }
                g.Restore(st);
            }
            using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1)) for (float q = 20; q < r1 - 3; q += 10) g.DrawEllipse(pen, cx - q, cy - q, 2 * q, 2 * q);
            using (var b = new LinearGradientBrush(new RectangleF(cx - 12, cy - 12, 24, 24), Color.FromArgb(250, 252, 255), Color.FromArgb(150, 160, 182), 60f)) g.FillEllipse(b, cx - 11, cy - 11, 22, 22);
            using (var b = new SolidBrush(Color.FromArgb(40, 45, 58))) g.FillEllipse(b, cx - 4, cy - 4, 8, 8);
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1.4f)) g.DrawArc(pen, cx - R + 1.5f, cy - R + 1.5f, 2 * R - 3, 2 * R - 3, 200, 110);
        }

        static GraphicsPath Blade(float r)
        {
            float k = r / 36; var p = new GraphicsPath(); p.AddBezier(-3 * k, -5 * k, -12 * k, -r * .45f, -11 * k, -r * .86f, 0, -r); p.AddBezier(0, -r, 12 * k, -r * .95f, 17 * k, -r * .58f, 5 * k, -5 * k); p.CloseFigure(); return p;
        }

        // fan: fan position (0 hidden, 1 down). body: how much of the card has opened
        public Bitmap Frame(Bitmap card, double angle, double blur, Level level, double fan, double body)
        {
            var bmp = new Bitmap(card.Width, card.Height, PixelFormat.Format32bppArgb); float off = (float)((fan - 1) * (FanY + FanR + 12));
            using (var g = Begin(bmp))
            {
                if (body > 0)
                {
                    var st = g.Save(); g.ResetTransform(); g.PixelOffsetMode = PixelOffsetMode.Default;
                    if (body >= 1) g.DrawImageUnscaled(card, 0, 0);
                    else using (var at = new ImageAttributes())
                    {
                        at.SetColorMatrix(new ColorMatrix { Matrix33 = (float)Math.Min(1, body * 1.4) }); int up = (int)((1 - body) * card.Height * .45);
                        g.SetClip(new Rectangle(0, (int)((FanY - 16) * S), bmp.Width, bmp.Height)); g.DrawImage(card, new Rectangle(0, -up, card.Width, card.Height), 0, 0, card.Width, card.Height, GraphicsUnit.Pixel, at);
                    }
                    g.Restore(st);
                }
                Fan(g, angle, blur, level, off);
            }
            return bmp;
        }

        // The small tab that stays at the screen edge
        public const int TabW = 64, TabH = 24;
        public Bitmap Tab(Level level, bool hover)
        {
            var bmp = new Bitmap(Px(TabW), Px(TabH), PixelFormat.Format32bppArgb); Color tint = View.Tint(level);
            using (var g = Begin(bmp))
            {
                float h = hover ? 19 : 14, w = hover ? 52 : 44, x = (TabW - w) / 2;
                for (int i = 4; i > 0; i--) using (var p = Rounded(x - i, -30, w + 2 * i, 30 + h + i, 9 + i)) using (var b = new SolidBrush(Color.FromArgb(16, 0, 0, 0))) g.FillPath(b, p);
                using (var p = Rounded(x, -30, w, 30 + h, 9)) { using (var b = new SolidBrush(Color.FromArgb(240, 32, 36, 47))) g.FillPath(b, p); using (var pen = new Pen(Color.FromArgb(46, 255, 255, 255), 1)) g.DrawPath(pen, p); }
                Chevron(g, TabW / 2f, h / 2 + .5f, hover ? 6 : 5, false, tint);
            }
            return bmp;
        }

        public static void TrayFan(Graphics g, Level l)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TranslateTransform(16, 16); using (var b = new SolidBrush(View.Tint(l))) using (var p = Blade(15)) for (int i = 0; i < 5; i++) { g.FillPath(b, p); g.RotateTransform(72); }
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, -4, -4, 8, 8);
        }

        static void Chevron(Graphics g, float x, float y, float s, bool up, Color c)
        {
            float d = up ? s / 2 : -s / 2; using (var pen = new Pen(c, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(pen, new[] { new PointF(x - s, y + d), new PointF(x, y - d), new PointF(x + s, y + d) });
        }
        static void Glow(Graphics g, float x, float y, float r, Color c)
        {
            using (var p = new GraphicsPath()) { p.AddEllipse(x - r, y - r, 2 * r, 2 * r); using (var b = new PathGradientBrush(p) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(b, p); }
        }
        static void Pill(Graphics g, float x, float y, float w, float h, Color c) { using (var p = Rounded(x, y, w, h, h / 2)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        static void Text(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, StringFormat sf) { using (var b = new SolidBrush(c)) g.DrawString(s, f, b, new RectangleF(x, y, w, h), sf); }
        static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath(); float d = Math.Min(2 * r, Math.Min(w, h)); p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
    }
}
