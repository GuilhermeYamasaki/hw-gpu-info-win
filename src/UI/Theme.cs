using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace HwGpuMonitor
{
    internal static class Theme
    {
        public static readonly Color BgWindow = Color.FromArgb(0x14, 0x17, 0x1D);
        public static readonly Color BgCard = Color.FromArgb(0x1C, 0x21, 0x2B);
        public static readonly Color BgAltRow = Color.FromArgb(0x18, 0x1C, 0x24);
        public static readonly Color BgHeader = Color.FromArgb(0x16, 0x1A, 0x22);
        public static readonly Color Border = Color.FromArgb(0x2B, 0x32, 0x40);
        public static readonly Color BgSelect = Color.FromArgb(0x26, 0x32, 0x48);
        public static readonly Color TextPrimary = Color.FromArgb(0xE6, 0xED, 0xF3);
        public static readonly Color TextBright = Color.FromArgb(0xF0, 0xF6, 0xFC);
        public static readonly Color TextMuted = Color.FromArgb(0x8B, 0x94, 0x9E);
        public static readonly Color TextSub = Color.FromArgb(0x9B, 0xA6, 0xB2);
        public static readonly Color AccentBlue = Color.FromArgb(0x79, 0xC0, 0xFF);
        public static readonly Color Green = Color.FromArgb(0x5C, 0xE1, 0xA8);
        public static readonly Color Orange = Color.FromArgb(0xFF, 0xB8, 0x4D);
        public static readonly Color Red = Color.FromArgb(0xFF, 0x6B, 0x6B);
        public static readonly Color BtnBg = Color.FromArgb(0x26, 0x30, 0x42);
        public static readonly Color BtnHover = Color.FromArgb(0x31, 0x40, 0x59);
        public static readonly Color BtnBorder = Color.FromArgb(0x38, 0x46, 0x5F);
        public static readonly Color DangerBg = Color.FromArgb(0x4A, 0x19, 0x1C);
        public static readonly Color DangerFg = Color.FromArgb(0xFF, 0x7B, 0x72);
        public static readonly Color DangerBorder = Color.FromArgb(0x9E, 0x2A, 0x2B);
        public static readonly Color BannerBg = Color.FromArgb(0x18, 0x27, 0x38);
        public static readonly Color BannerBorder = Color.FromArgb(0x2C, 0x4C, 0x70);
        public static readonly Color BannerText = Color.FromArgb(0xA5, 0xD6, 0xFF);

        public static Color TempColor(double? temp)
        {
            if (!temp.HasValue) return TextSub;
            if (temp.Value >= 85.0) return Red;
            if (temp.Value >= 70.0) return Orange;
            return Green;
        }

        public static Color FpsColor(double? fps)
        {
            if (!fps.HasValue) return TextSub;
            int rounded = (int)Math.Round(fps.Value);
            if (rounded < 30) return Red;
            if (rounded < 60) return Orange;
            return Green;
        }

        public static string Fmt(double? val, string unit, int decimals)
        {
            if (!val.HasValue) return "—";
            string fmt = decimals == 0 ? "0" : "0." + new string('0', decimals);
            return val.Value.ToString(fmt, CultureInfo.InvariantCulture) + " " + unit;
        }

        public static string FmtStd(double? val, int decimals)
        {
            if (!val.HasValue) return "—";
            string fmt = decimals == 0 ? "0" : "0." + new string('0', decimals);
            return "±" + val.Value.ToString(fmt, CultureInfo.InvariantCulture);
        }

        public static string FmtDuration(int seconds)
        {
            if (seconds < 0) seconds = 0;
            int mins = seconds / 60;
            int secs = seconds % 60;
            int hours = mins / 60;
            mins %= 60;
            if (hours > 0) return string.Format("{0}h {1:00}m", hours, mins);
            return string.Format("{0}m {1:00}s", mins, secs);
        }

        public static GraphicsPath RoundedRect(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Form form)
        {
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(form.Handle, 20, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(form.Handle, 19, ref useDark, sizeof(int));
            }
            catch { }
        }

        public static void SafeSetClipboard(string text)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return;
                }
                catch
                {
                    Thread.Sleep(30);
                }
            }
        }

        public static void EnableDoubleBuffer(Control ctrl)
        {
            try
            {
                PropertyInfo prop = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (prop != null) prop.SetValue(ctrl, true, null);
            }
            catch { }
        }
    }
}
