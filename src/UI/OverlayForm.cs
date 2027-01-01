using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HwGpuMonitor
{
    internal enum OverlayCorner
    {
        TopLeft = 0,
        TopRight = 1,
        BottomRight = 2,
        BottomLeft = 3
    }

    internal sealed class OverlayForm : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const int WM_NCHITTEST = 0x0084;
        private const int HTTRANSPARENT = -1;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private const int CardWidth = 368;
        private const int CardHeight = 256;
        private const int ScreenMargin = 16;

        private OverlayCorner _corner = OverlayCorner.TopRight;
        private GpuSnapshot _snap;
        private Dictionary<string, MetricStats> _stats;
        private FanStatus _fanStatus;
        private string _sessionName;
        private int _sessionDurationSec;
        private bool _isGameSession;
        private string _gpuShortName = "GPU";

        public OverlayCorner Corner
        {
            get { return _corner; }
            set
            {
                _corner = value;
                Reposition();
                Invalidate();
            }
        }

        public OverlayForm(string gpuName)
        {
            _gpuShortName = ShortenGpuName(gpuName);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Size = new Size(CardWidth, CardHeight);
            BackColor = Color.FromArgb(0x12, 0x15, 0x1B);
            Opacity = 0.88;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            UpdateRoundedRegion();
            Reposition();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                m.Result = (IntPtr)HTTRANSPARENT;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRoundedRegion();
        }

        private void UpdateRoundedRegion()
        {
            using (var path = Theme.RoundedRect(new Rectangle(0, 0, Width, Height), 10))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        private static string ShortenGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "GPU";
            string s = name.Replace("AMD Radeon ", "").Replace("(TM)", "").Replace("Graphics", "").Trim();
            if (s.Length > 22) s = s.Substring(0, 22).Trim();
            return string.IsNullOrEmpty(s) ? "GPU" : s;
        }

        public void ShowOverlay()
        {
            Reposition();
            if (!Visible)
                Show();
            EnsureTopMost();
            Invalidate();
        }

        public void HideOverlay()
        {
            if (Visible)
                Hide();
        }

        public void CycleCorner()
        {
            _corner = (OverlayCorner)(((int)_corner + 1) % 4);
            Reposition();
            EnsureTopMost();
            Invalidate();
        }

        public void EnsureTopMost()
        {
            if (IsDisposed || !IsHandleCreated) return;
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public void Reposition()
        {
            Rectangle area = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1920, 1080);
            int x, y;
            switch (_corner)
            {
                case OverlayCorner.TopLeft:
                    x = area.Left + ScreenMargin;
                    y = area.Top + ScreenMargin;
                    break;
                case OverlayCorner.BottomRight:
                    x = area.Right - Width - ScreenMargin;
                    y = area.Bottom - Height - ScreenMargin;
                    break;
                case OverlayCorner.BottomLeft:
                    x = area.Left + ScreenMargin;
                    y = area.Bottom - Height - ScreenMargin;
                    break;
                case OverlayCorner.TopRight:
                default:
                    x = area.Right - Width - ScreenMargin;
                    y = area.Top + ScreenMargin;
                    break;
            }
            Location = new Point(x, y);
        }

        public void UpdateData(GpuSnapshot snap, Dictionary<string, MetricStats> activeStats, FanStatus fanStatus, ActiveSession activeSession)
        {
            _snap = snap;
            _stats = activeStats;
            _fanStatus = fanStatus;

            if (activeSession != null)
            {
                _isGameSession = true;
                _sessionName = activeSession.GameName;
                _sessionDurationSec = activeSession.DurationSeconds();
            }
            else
            {
                _isGameSession = false;
                _sessionName = null;
                _sessionDurationSec = 0;
            }

            if (Visible)
            {
                EnsureTopMost();
                Invalidate();
            }
        }

        private MetricStats GetStat(string key)
        {
            if (_stats == null) return null;
            MetricStats st;
            return _stats.TryGetValue(key, out st) ? st : null;
        }

        private static string FmtVal(double? val, string suffix, int dec)
        {
            if (!val.HasValue) return "—";
            string fmt = dec == 0 ? "0" : "0." + new string('0', dec);
            return val.Value.ToString(fmt, CultureInfo.InvariantCulture) + suffix;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            bool hasAlert = (_fanStatus != null && _fanStatus.State == "alert")
                || (_snap != null && _snap.TempEdge.HasValue && _snap.TempEdge.Value >= 85.0)
                || (_snap != null && _snap.TempJunction.HasValue && _snap.TempJunction.Value >= 95.0);

            Color bgColor = Color.FromArgb(0x12, 0x15, 0x1B);
            Color borderColor = hasAlert ? Theme.DangerBorder : (_isGameSession ? Theme.BannerBorder : Theme.Border);

            var outerRect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundedRect(outerRect, 10))
            using (var bgBrush = new SolidBrush(bgColor))
            using (var borderPen = new Pen(borderColor, hasAlert ? 1.8f : 1.2f))
            {
                g.FillPath(bgBrush, path);
                g.DrawPath(borderPen, path);
            }

            const float padX = 12f;
            float y = 10f;

            using (var headerFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var colHdrFont = new Font("Segoe UI", 7.3f, FontStyle.Bold))
            using (var labelFont = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            using (var valFont = new Font("Segoe UI", 8.3f, FontStyle.Bold))
            using (var subFont = new Font("Segoe UI", 7.5f, FontStyle.Regular))
            using (var hintFont = new Font("Segoe UI", 7.0f, FontStyle.Regular))
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            using (var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var mutedBrush = new SolidBrush(Theme.TextMuted))
            using (var subBrush = new SolidBrush(Theme.TextSub))
            using (var brightBrush = new SolidBrush(Theme.TextBright))
            using (var blueBrush = new SolidBrush(Theme.AccentBlue))
            using (var greenBrush = new SolidBrush(Theme.Green))
            using (var dividerPen = new Pen(Color.FromArgb(0x25, 0x2C, 0x38), 1f))
            {
                // 1. Header (Session or General)
                Color dotColor = hasAlert ? Theme.Red : (_isGameSession ? Theme.Green : Theme.AccentBlue);
                using (var dotBrush = new SolidBrush(dotColor))
                    g.FillEllipse(dotBrush, padX, y + 4f, 7f, 7f);

                string leftTitle = _isGameSession
                    ? "SESSÃO · " + (_sessionName ?? "Jogo")
                    : _gpuShortName + " · GERAL";
                string rightTitle = _isGameSession
                    ? Theme.FmtDuration(_sessionDurationSec)
                    : "Monitor";

                float rightW = 62f;
                g.DrawString(leftTitle, headerFont, _isGameSession ? greenBrush : brightBrush,
                    new RectangleF(padX + 12f, y, Width - padX * 2 - 12f - rightW, 16f), sfLeft);
                g.DrawString(rightTitle, subFont, _isGameSession ? blueBrush : mutedBrush,
                    new RectangleF(Width - padX - rightW, y, rightW, 16f), sfRight);

                y += 20f;
                g.DrawLine(dividerPen, padX, y, Width - padX, y);
                y += 4f;

                // 1.5 FPS Strip (Atual + Mín / Méd / Máx)
                MetricStats fpsStat = GetStat("fps");
                double? curFps = _snap != null ? _snap.Fps : null;
                string fpsCurTxt = curFps.HasValue ? FmtVal(curFps, " FPS", 0) : "— FPS";
                string fpsStatsTxt = string.Format(
                    "Mín {0}  ·  Méd {1}  ·  Máx {2}",
                    FmtVal(fpsStat != null ? fpsStat.MinVal : null, "", 0),
                    FmtVal(fpsStat != null ? fpsStat.AvgVal : null, "", 0),
                    FmtVal(fpsStat != null ? fpsStat.MaxVal : null, "", 0));

                using (var fpsValFont = new Font("Segoe UI", 9.8f, FontStyle.Bold))
                using (var fpsBrush = new SolidBrush(Theme.FpsColor(curFps)))
                {
                    g.DrawString(fpsCurTxt, fpsValFont, fpsBrush,
                        new RectangleF(padX, y, 102f, 20f), sfLeft);
                }
                g.DrawString(fpsStatsTxt, subFont, subBrush,
                    new RectangleF(padX + 102f, y, Width - padX * 2 - 102f, 20f), sfRight);

                y += 21f;
                g.DrawLine(dividerPen, padX, y, Width - padX, y);
                y += 5f;

                // 2. Table Column Headers: Sensor | Atual | P95 | P98 | Máx
                float colLabelX = padX;
                float colLabelW = 78f;
                float colCurX = colLabelX + colLabelW;
                float colCurW = 74f;
                float colP95X = colCurX + colCurW;
                float colP95W = 64f;
                float colP98X = colP95X + colP95W;
                float colP98W = 64f;
                float colMaxX = colP98X + colP98W;
                float colMaxW = Width - padX - colMaxX;

                g.DrawString("MÉTRICA", colHdrFont, mutedBrush, new RectangleF(colLabelX, y, colLabelW, 14f), sfLeft);
                g.DrawString("ATUAL", colHdrFont, mutedBrush, new RectangleF(colCurX, y, colCurW, 14f), sfRight);
                g.DrawString("P95", colHdrFont, blueBrush, new RectangleF(colP95X, y, colP95W, 14f), sfRight);
                g.DrawString("P98", colHdrFont, blueBrush, new RectangleF(colP98X, y, colP98W, 14f), sfRight);
                using (var orangeBrush = new SolidBrush(Theme.Orange))
                    g.DrawString("MÁX", colHdrFont, orangeBrush, new RectangleF(colMaxX, y, colMaxW, 14f), sfRight);
                y += 16f;

                // 3. Metric Rows
                Action<string, string, string, string, string, Color, Color, Color, Color> drawRow = (label, cur, p95, p98, max, cCur, cP95, cP98, cMax) =>
                {
                    const float rowH = 21f;
                    g.DrawString(label, labelFont, subBrush, new RectangleF(colLabelX, y, colLabelW, rowH), sfLeft);
                    using (var b1 = new SolidBrush(cCur))
                    using (var b2 = new SolidBrush(cP95))
                    using (var b3 = new SolidBrush(cP98))
                    using (var b4 = new SolidBrush(cMax))
                    {
                        g.DrawString(cur, valFont, b1, new RectangleF(colCurX, y, colCurW, rowH), sfRight);
                        g.DrawString(p95, valFont, b2, new RectangleF(colP95X, y, colP95W, rowH), sfRight);
                        g.DrawString(p98, valFont, b3, new RectangleF(colP98X, y, colP98W, rowH), sfRight);
                        g.DrawString(max, valFont, b4, new RectangleF(colMaxX, y, colMaxW, rowH), sfRight);
                    }
                    y += rowH;
                };

                MetricStats edge = GetStat("temp_edge");
                MetricStats junc = GetStat("temp_junction");
                MetricStats memT = GetStat("temp_mem");
                MetricStats sclk = GetStat("clock_sclk_mhz");
                MetricStats fanPct = GetStat("fan_pwm_percent");
                MetricStats pwr = GetStat("power_watts");

                double? curEdge = _snap != null ? _snap.TempEdge : null;
                double? curJunc = _snap != null ? _snap.TempJunction : null;
                double? curMemT = _snap != null ? _snap.TempMem : null;
                double? curSclk = _snap != null ? _snap.ClockSclkMhz : null;
                double? curFanRpm = _snap != null ? _snap.FanRpm : null;
                double? curPwr = _snap != null ? _snap.PowerWatts : null;

                drawRow("GPU Temp",
                    FmtVal(curEdge, "°C", 1),
                    FmtVal(edge != null ? edge.P95Val : null, "°C", 1),
                    FmtVal(edge != null ? edge.P98Val : null, "°C", 1),
                    FmtVal(edge != null ? edge.MaxVal : null, "°C", 1),
                    Theme.TempColor(curEdge),
                    Theme.TempColor(edge != null ? edge.P95Val : null),
                    Theme.TempColor(edge != null ? edge.P98Val : null),
                    Theme.TempColor(edge != null ? edge.MaxVal : null));

                drawRow("Hotspot",
                    FmtVal(curJunc, "°C", 1),
                    FmtVal(junc != null ? junc.P95Val : null, "°C", 1),
                    FmtVal(junc != null ? junc.P98Val : null, "°C", 1),
                    FmtVal(junc != null ? junc.MaxVal : null, "°C", 1),
                    Theme.TempColor(curJunc),
                    Theme.TempColor(junc != null ? junc.P95Val : null),
                    Theme.TempColor(junc != null ? junc.P98Val : null),
                    Theme.TempColor(junc != null ? junc.MaxVal : null));

                drawRow("VRAM Temp",
                    FmtVal(curMemT, "°C", 1),
                    FmtVal(memT != null ? memT.P95Val : null, "°C", 1),
                    FmtVal(memT != null ? memT.P98Val : null, "°C", 1),
                    FmtVal(memT != null ? memT.MaxVal : null, "°C", 1),
                    Theme.TempColor(curMemT),
                    Theme.TempColor(memT != null ? memT.P95Val : null),
                    Theme.TempColor(memT != null ? memT.P98Val : null),
                    Theme.TempColor(memT != null ? memT.MaxVal : null));

                drawRow("Clock GPU",
                    FmtVal(curSclk, " MHz", 0),
                    FmtVal(sclk != null ? sclk.P95Val : null, "", 0),
                    FmtVal(sclk != null ? sclk.P98Val : null, "", 0),
                    FmtVal(sclk != null ? sclk.MaxVal : null, "", 0),
                    Theme.AccentBlue, Theme.TextPrimary, Theme.TextPrimary, Theme.TextBright);

                Color fanCol = Theme.TextPrimary;
                if (_fanStatus != null)
                {
                    if (_fanStatus.State == "alert") fanCol = Theme.Red;
                    else if (_fanStatus.State == "ok") fanCol = Theme.Green;
                    else if (_fanStatus.State == "zero_rpm") fanCol = Theme.AccentBlue;
                }
                drawRow("Fan",
                    FmtVal(curFanRpm, " RPM", 0),
                    FmtVal(fanPct != null ? fanPct.P95Val : null, "%", 0),
                    FmtVal(fanPct != null ? fanPct.P98Val : null, "%", 0),
                    FmtVal(fanPct != null ? fanPct.MaxVal : null, "%", 0),
                    fanCol, Theme.TextPrimary, Theme.TextPrimary, Theme.TextBright);

                drawRow("Consumo",
                    FmtVal(curPwr, " W", 0),
                    FmtVal(pwr != null ? pwr.P95Val : null, " W", 0),
                    FmtVal(pwr != null ? pwr.P98Val : null, " W", 0),
                    FmtVal(pwr != null ? pwr.MaxVal : null, " W", 0),
                    Theme.TextBright, Theme.TextPrimary, Theme.TextPrimary, Theme.TextBright);

                y += 4f;
                g.DrawLine(dividerPen, padX, y, Width - padX, y);
                y += 5f;

                // 4. Footer: GPU Load + VRAM + Hotkey hint
                string loadTxt = _snap != null && _snap.GpuBusyPercent.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "Uso {0:0}%", _snap.GpuBusyPercent.Value)
                    : "Uso —";

                string vramTxt;
                if (_snap != null && _snap.VramUsedMb.HasValue && _snap.VramTotalMb.HasValue)
                {
                    vramTxt = string.Format(CultureInfo.InvariantCulture, "VRAM {0:0.0}/{1:0.0} GB",
                        _snap.VramUsedMb.Value / 1024.0, _snap.VramTotalMb.Value / 1024.0);
                }
                else if (_snap != null && _snap.VramUsedMb.HasValue)
                {
                    vramTxt = string.Format(CultureInfo.InvariantCulture, "VRAM {0:0} MB", _snap.VramUsedMb.Value);
                }
                else
                {
                    vramTxt = "VRAM —";
                }

                if (_fanStatus != null && _fanStatus.State == "alert")
                {
                    using (var alertBrush = new SolidBrush(Theme.Red))
                        g.DrawString("ALERTA: " + _fanStatus.Detail, valFont, alertBrush,
                            new RectangleF(padX, y, Width - padX * 2, 16f), sfLeft);
                }
                else
                {
                    g.DrawString(loadTxt + "  ·  " + vramTxt, subFont, subBrush,
                        new RectangleF(padX, y, Width - padX * 2, 15f), sfLeft);
                }

                y += 16f;
                g.DrawString("PgUp: mostrar / mover   ·   PgDn: ocultar", hintFont, mutedBrush,
                    new RectangleF(padX, y, Width - padX * 2, 13f), sfLeft);
            }
        }
    }
}
