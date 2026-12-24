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
    // ---------- מתי העומס נחשב "נמשך" ----------
    public class LoadGate
    {
        public double StartAt = 20; double ema = -1, above, below;
        public bool Active; public double Smooth { get { return Math.Max(0, ema); } }
        public double ActiveSeconds; public void Reset() { ema = -1; above = below = 0; Active = false; }
        // מחזיר true ברגע שהעומס מתחיל
        public bool Add(double cpu, double dt)
        {
            ema = ema < 0 ? cpu : ema + (cpu - ema) * Math.Min(1, dt / 8.0);
            if (!Active)
            {
                above = ema >= StartAt ? above + dt : 0;
                if (above >= 12) { Active = true; ActiveSeconds = 0; below = 0; return true; }
            }
            else
            {
                ActiveSeconds += dt;
                below = ema < StartAt * 0.65 ? below + dt : 0;
                if (below >= 15) { Active = false; above = 0; }
            }
            return false;
        }
    }
}
