using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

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

    internal class CardPanel : Panel
    {
        public Color CardBackColor { get; set; }
        public Color CardBorderColor { get; set; }
        public int CornerRadius { get; set; }

        public CardPanel()
        {
            CardBackColor = Theme.BgCard;
            CardBorderColor = Theme.Border;
            CornerRadius = 8;
            BackColor = Theme.BgWindow;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundedRect(rect, CornerRadius))
            using (var brush = new SolidBrush(CardBackColor))
            using (var pen = new Pen(CardBorderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class BadgeLabel : Control
    {
        public Color BadgeBackColor { get; set; }
        public Color BadgeBorderColor { get; set; }

        public BadgeLabel()
        {
            BadgeBackColor = Color.FromArgb(0x2B, 0x2F, 0x38);
            BadgeBorderColor = Color.FromArgb(0x44, 0x4C, 0x56);
            ForeColor = Theme.TextMuted;
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.BgCard;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size textSize = TextRenderer.MeasureText(Text ?? "", Font);
            return new Size(textSize.Width + 22, Math.Max(26, textSize.Height + 8));
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Size = GetPreferredSize(Size.Empty);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.RoundedRect(rect, 11))
            using (var brush = new SolidBrush(BadgeBackColor))
            using (var pen = new Pen(BadgeBorderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class SummaryCard : CardPanel
    {
        private readonly Label _titleLbl;
        private readonly Label _valueLbl;
        private readonly Label _subLbl;

        public SummaryCard(string title)
        {
            Padding = new Padding(10, 6, 10, 6);
            Height = 72;

            _titleLbl = new Label
            {
                Text = title.ToUpperInvariant(),
                ForeColor = Theme.TextMuted,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                AutoSize = true
            };

            _valueLbl = new Label
            {
                Text = "—",
                ForeColor = Theme.TextBright,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                Dock = DockStyle.Top,
                AutoSize = true
            };

            _subLbl = new Label
            {
                Text = "—",
                ForeColor = Theme.TextSub,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Regular),
                Dock = DockStyle.Fill,
                AutoEllipsis = true
            };

            Controls.Add(_subLbl);
            Controls.Add(_valueLbl);
            Controls.Add(_titleLbl);
        }

        public void SetData(string value, string sub, Color color)
        {
            _valueLbl.Text = value;
            _valueLbl.ForeColor = color;
            _subLbl.Text = sub;
        }
    }

    internal sealed class TempChartControl : Control
    {
        private readonly int _maxPoints;
        private readonly List<Tuple<double?, double?>> _history = new List<Tuple<double?, double?>>();

        public TempChartControl(int maxPoints = 120)
        {
            _maxPoints = maxPoints;
            BackColor = Theme.BgCard;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        public void AddSample(double? edge, double? junction)
        {
            if (_history.Count >= _maxPoints)
                _history.RemoveAt(0);
            _history.Add(Tuple.Create(edge, junction));
            Invalidate();
        }

        public void Clear()
        {
            _history.Clear();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.BgCard);

            float left = 34f, top = 22f, right = 8f, bottom = 6f;
            var plot = new RectangleF(left, top, Math.Max(10f, Width - left - right), Math.Max(10f, Height - top - bottom));

            double minT = 20.0, maxT = 100.0;
            foreach (var item in _history)
            {
                if (item.Item1.HasValue && item.Item1.Value > maxT - 5)
                    maxT = Math.Min(120.0, (((int)item.Item1.Value / 10) + 2) * 10.0);
                if (item.Item2.HasValue && item.Item2.Value > maxT - 5)
                    maxT = Math.Min(120.0, (((int)item.Item2.Value / 10) + 2) * 10.0);
            }

            using (var gridPen = new Pen(Theme.Border, 1f) { DashStyle = DashStyle.Dash })
            using (var labelFont = new Font("Segoe UI", 7.5f))
            using (var legendFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var mutedBrush = new SolidBrush(Color.FromArgb(0x7D, 0x85, 0x90)))
            using (var greenBrush = new SolidBrush(Theme.Green))
            using (var orangeBrush = new SolidBrush(Theme.Orange))
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                int[] marks = { 20, 40, 60, 80, 100, 120 };
                foreach (int mark in marks)
                {
                    if (mark > maxT) continue;
                    float ratio = (float)((mark - minT) / (maxT - minT));
                    float y = plot.Bottom - ratio * plot.Height;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    g.DrawString(mark + "°", labelFont, mutedBrush, new RectangleF(0, y - 8, left - 4, 16), sfRight);
                }

                double? lastEdge = _history.Count > 0 ? _history[_history.Count - 1].Item1 : null;
                double? lastJunc = _history.Count > 0 ? _history[_history.Count - 1].Item2 : null;

                g.DrawString("● GPU: " + Theme.Fmt(lastEdge, "°C", 1), legendFont, greenBrush, plot.Left, 3);
                g.DrawString("● Hotspot: " + Theme.Fmt(lastJunc, "°C", 1), legendFont, orangeBrush, plot.Left + 118, 3);
                g.DrawString(_history.Count + " amostras", labelFont, mutedBrush, new RectangleF(plot.Left, 3, plot.Width, 15), sfRight);

                if (_history.Count < 2) return;

                Func<bool, PointF[]> buildPoints = isHotspot =>
                {
                    var pts = new List<PointF>();
                    int count = _history.Count;
                    float step = plot.Width / Math.Max(1, _maxPoints - 1);
                    float startX = plot.Right - (count - 1) * step;
                    for (int i = 0; i < count; i++)
                    {
                        double? val = isHotspot ? _history[i].Item2 : _history[i].Item1;
                        if (!val.HasValue) continue;
                        double clamped = Math.Max(minT, Math.Min(maxT, val.Value));
                        float ratio = (float)((clamped - minT) / (maxT - minT));
                        pts.Add(new PointF(startX + i * step, plot.Bottom - ratio * plot.Height));
                    }
                    return pts.ToArray();
                };

                PointF[] edgePts = buildPoints(false);
                if (edgePts.Length >= 2)
                {
                    using (var fillPath = new GraphicsPath())
                    {
                        fillPath.AddLines(edgePts);
                        fillPath.AddLine(edgePts[edgePts.Length - 1].X, plot.Bottom, edgePts[0].X, plot.Bottom);
                        fillPath.CloseFigure();
                        using (var grad = new LinearGradientBrush(
                            new PointF(plot.Left, plot.Top),
                            new PointF(plot.Left, plot.Bottom),
                            Color.FromArgb(70, 92, 225, 168),
                            Color.FromArgb(0, 92, 225, 168)))
                        {
                            g.FillPath(grad, fillPath);
                        }
                    }
                    using (var pen = new Pen(Theme.Green, 2f))
                        g.DrawLines(pen, edgePts);
                }

                PointF[] juncPts = buildPoints(true);
                if (juncPts.Length >= 2)
                {
                    using (var pen = new Pen(Theme.Orange, 1.6f))
                        g.DrawLines(pen, juncPts);
                }
            }
        }
    }

    internal sealed class HistoryForm : Form
    {
        private readonly GameSessionTracker _tracker;
        private List<Dictionary<string, object>> _records = new List<Dictionary<string, object>>();
        private readonly DataGridView _grid;
        private readonly Button _copyOneBtn;
        private readonly Button _copyAllBtn;
        private readonly Button _clearBtn;

        public HistoryForm(GameSessionTracker tracker)
        {
            _tracker = tracker;
            Text = "Histórico de Jogos (Steam)";
            Size = new Size(980, 420);
            MinimumSize = new Size(820, 320);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                RowCount = 3,
                ColumnCount = 1,
                BackColor = Theme.BgWindow
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var infoLbl = new Label
            {
                Text = "Arquivo: " + _tracker.HistoryPath,
                ForeColor = Theme.TextMuted,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6)
            };
            root.Controls.Add(infoLbl, 0, 0);

            _grid = CreateStyledGrid();
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.Add("Data", "Data");
            _grid.Columns.Add("Jogo", "Jogo");
            _grid.Columns.Add("Duracao", "Duração");
            _grid.Columns.Add("GpuMed", "GPU Méd");
            _grid.Columns.Add("GpuP95", "GPU P95");
            _grid.Columns.Add("GpuP98", "GPU P98");
            _grid.Columns.Add("GpuStd", "GPU ±σ");
            _grid.Columns.Add("GpuMax", "GPU Máx");
            _grid.Columns.Add("Hotspot", "Hotspot");
            _grid.Columns.Add("FanMax", "Fan Máx");
            _grid.Columns.Add("FanPct", "Fan %");
            _grid.Columns.Add("ClkMed", "Clock Méd");

            int[] widths = { 116, 180, 68, 68, 68, 68, 60, 68, 68, 76, 62, 76 };
            for (int i = 0; i < widths.Length; i++)
            {
                _grid.Columns[i].Width = widths[i];
                _grid.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
                if (i == 1)
                    _grid.Columns[i].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                else
                    _grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            _grid.SelectionChanged += (s, e) => UpdateButtons();

            var ctxMenu = new ContextMenuStrip();
            ctxMenu.Items.Add("Copiar JSON desta gameplay", null, (s, e) => CopySelected());
            _grid.CellMouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                {
                    _grid.ClearSelection();
                    _grid.Rows[e.RowIndex].Selected = true;
                    ctxMenu.Show(Cursor.Position);
                }
            };
            root.Controls.Add(_grid, 0, 1);

            var btnBar = new Panel { Dock = DockStyle.Fill, Height = 36, Padding = new Padding(0, 6, 0, 0) };
            _copyOneBtn = MakeButton("Copiar 1 gameplay", false);
            _copyOneBtn.Click += (s, e) => CopySelected();
            _copyAllBtn = MakeButton("Copiar tudo (JSON)", false);
            _copyAllBtn.Click += (s, e) => CopyAll();
            _clearBtn = MakeButton("Apagar todo o histórico", true);
            _clearBtn.Click += (s, e) => ClearHistory();
            var closeBtn = MakeButton("Fechar", false);
            closeBtn.Click += (s, e) => Close();

            var leftFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Theme.BgWindow
            };
            leftFlow.Controls.Add(_copyOneBtn);
            leftFlow.Controls.Add(_copyAllBtn);
            leftFlow.Controls.Add(_clearBtn);

            closeBtn.Dock = DockStyle.Right;
            btnBar.Controls.Add(leftFlow);
            btnBar.Controls.Add(closeBtn);
            root.Controls.Add(btnBar, 0, 2);

            Controls.Add(root);
            LoadRows();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyDarkTitleBar(this);
        }

        private static double? GetNestedDouble(Dictionary<string, object> rec, string section, string key)
        {
            object secObj;
            if (!rec.TryGetValue(section, out secObj)) return null;
            var dict = secObj as Dictionary<string, object>;
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            try { return Convert.ToDouble(val, CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        private void LoadRows()
        {
            _records = _tracker.LoadHistory();
            _grid.Rows.Clear();
            foreach (var rec in _records)
            {
                string started = rec.ContainsKey("started_at") && rec["started_at"] != null
                    ? rec["started_at"].ToString() : "";
                if (started.Length >= 16) started = started.Substring(0, 16).Replace("T", " ");
                string game = rec.ContainsKey("game") && rec["game"] != null ? rec["game"].ToString() : "—";
                int durSec = 0;
                if (rec.ContainsKey("duration_sec") && rec["duration_sec"] != null)
                    int.TryParse(rec["duration_sec"].ToString(), out durSec);

                _grid.Rows.Add(
                    started,
                    game,
                    Theme.FmtDuration(durSec),
                    Theme.Fmt(GetNestedDouble(rec, "temp_edge_c", "avg"), "°C", 1),
                    Theme.Fmt(GetNestedDouble(rec, "temp_edge_c", "p95"), "°C", 1),
                    Theme.Fmt(GetNestedDouble(rec, "temp_edge_c", "p98"), "°C", 1),
                    Theme.FmtStd(GetNestedDouble(rec, "temp_edge_c", "std_dev"), 1),
                    Theme.Fmt(GetNestedDouble(rec, "temp_edge_c", "max"), "°C", 1),
                    Theme.Fmt(GetNestedDouble(rec, "temp_junction_c", "max"), "°C", 1),
                    Theme.Fmt(GetNestedDouble(rec, "fan_rpm", "max"), "RPM", 0),
                    Theme.Fmt(GetNestedDouble(rec, "fan_pwm_percent", "max"), "%", 0),
                    Theme.Fmt(GetNestedDouble(rec, "clock_sclk_mhz", "avg"), "MHz", 0)
                );
            }
            if (_grid.Rows.Count > 0) _grid.Rows[0].Selected = true;
            UpdateButtons();
        }

        private int SelectedIndex()
        {
            if (_grid.SelectedRows.Count == 0) return -1;
            int idx = _grid.SelectedRows[0].Index;
            return (idx >= 0 && idx < _records.Count) ? idx : -1;
        }

        private void UpdateButtons()
        {
            _copyOneBtn.Enabled = SelectedIndex() >= 0;
            _copyAllBtn.Enabled = _records.Count > 0;
            _clearBtn.Enabled = _records.Count > 0;
        }

        private void CopySelected()
        {
            int idx = SelectedIndex();
            if (idx < 0) return;
            Theme.SafeSetClipboard(JsonHelper.SerializePretty(_records[idx]));
            FlashButton(_copyOneBtn, "Gameplay copiada!", "Copiar 1 gameplay");
        }

        private void CopyAll()
        {
            Theme.SafeSetClipboard(JsonHelper.SerializePretty(_records));
            FlashButton(_copyAllBtn, "Tudo copiado!", "Copiar tudo (JSON)");
        }

        private void ClearHistory()
        {
            if (_records.Count == 0) return;
            var res = MessageBox.Show(
                this,
                string.Format("Tem certeza que deseja apagar todas as {0} gameplays salvas no histórico?\nEsta ação não pode ser desfeita.", _records.Count),
                "Apagar todo o histórico",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (res != DialogResult.Yes) return;
            _tracker.ClearHistory();
            LoadRows();
        }

        internal static void FlashButton(Button btn, string tempText, string originalText)
        {
            btn.Text = tempText;
            var t = new Timer { Interval = 1500 };
            t.Tick += (s, e) =>
            {
                t.Stop();
                t.Dispose();
                if (!btn.IsDisposed) btn.Text = originalText;
            };
            t.Start();
        }

        internal static Button MakeButton(string text, bool danger)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = danger ? Theme.DangerBg : Theme.BtnBg,
                ForeColor = danger ? Theme.DangerFg : Theme.TextPrimary,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Padding = new Padding(6, 2, 6, 2),
                Height = 28,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = danger ? Theme.DangerBorder : Theme.BtnBorder;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = danger ? Color.FromArgb(0x63, 0x22, 0x26) : Theme.BtnHover;
            return btn;
        }

        internal static DataGridView CreateStyledGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.BgCard,
                BorderStyle = BorderStyle.FixedSingle,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(0x26, 0x2C, 0x38),
                EnableHeadersVisualStyles = false,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                RowTemplate = { Height = 23 },
                ColumnHeadersHeight = 26,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single
            };
            grid.DefaultCellStyle.BackColor = Theme.BgCard;
            grid.DefaultCellStyle.ForeColor = Theme.TextPrimary;
            grid.DefaultCellStyle.SelectionBackColor = Theme.BgSelect;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.DefaultCellStyle.Font = new Font("Segoe UI", 8.8f);

            grid.AlternatingRowsDefaultCellStyle.BackColor = Theme.BgAltRow;
            grid.AlternatingRowsDefaultCellStyle.ForeColor = Theme.TextPrimary;
            grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = Theme.BgSelect;
            grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;

            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.BgHeader;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.TextSub;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.BgHeader;

            Theme.EnableDoubleBuffer(grid);
            return grid;
        }
    }

    internal sealed class FanCurveChartControl : Control
    {
        private FanCurveRecommendation _rec;

        public FanCurveChartControl()
        {
            BackColor = Theme.BgCard;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        public void SetRecommendation(FanCurveRecommendation rec)
        {
            _rec = rec;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.BgCard);

            float left = 42f, top = 26f, right = 18f, bottom = 26f;
            var plot = new RectangleF(left, top, Math.Max(20f, Width - left - right), Math.Max(20f, Height - top - bottom));

            const float minT = 30f, maxT = 100f;
            const float minS = 0f, maxS = 100f;

            Func<float, float> mapX = t => plot.Left + (Math.Max(minT, Math.Min(maxT, t)) - minT) / (maxT - minT) * plot.Width;
            Func<float, float> mapY = s => plot.Bottom - (Math.Max(minS, Math.Min(maxS, s)) - minS) / (maxS - minS) * plot.Height;

            using (var gridPen = new Pen(Theme.Border, 1f) { DashStyle = DashStyle.Dash })
            using (var axisFont = new Font("Segoe UI", 7.8f))
            using (var legendFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var ptFont = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (var mutedBrush = new SolidBrush(Theme.TextMuted))
            using (var blueBrush = new SolidBrush(Theme.AccentBlue))
            using (var greenBrush = new SolidBrush(Theme.Green))
            using (var orangeBrush = new SolidBrush(Theme.Orange))
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            using (var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            {
                // Grade horizontal (0..100%)
                for (int s = 0; s <= 100; s += 20)
                {
                    float y = mapY(s);
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    g.DrawString(s + "%", axisFont, mutedBrush, new RectangleF(0, y - 8, left - 6, 16), sfRight);
                }

                // Grade vertical (30..100 °C)
                for (int t = 30; t <= 100; t += 10)
                {
                    float x = mapX(t);
                    g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                    g.DrawString(t + "°C", axisFont, mutedBrush, new RectangleF(x - 18, plot.Bottom + 4, 36, 16), sfCenter);
                }

                // Legenda no topo
                g.DrawString("┅ Atual (Adrenalin)", legendFont, blueBrush, plot.Left, 4);
                g.DrawString("● Sugerida (5 pontos)", legendFont, greenBrush, plot.Left + 135, 4);

                if (_rec == null) return;

                // Linha vertical do Hotspot P95 observado no histórico
                if (_rec.ObservedHotspotP95.HasValue)
                {
                    float p95X = mapX((float)_rec.ObservedHotspotP95.Value);
                    using (var p95Pen = new Pen(Theme.Orange, 1.4f) { DashStyle = DashStyle.Dot })
                        g.DrawLine(p95Pen, p95X, plot.Top, p95X, plot.Bottom);
                    string p95Lbl = string.Format(CultureInfo.InvariantCulture, "Seu P95: {0:0}°C", _rec.ObservedHotspotP95.Value);
                    g.DrawString(p95Lbl, legendFont, orangeBrush, plot.Right - 100, 4);
                }

                // Curva Atual (tracejada azul)
                if (_rec.CurrentCurve != null && _rec.CurrentCurve.Points.Length == 5)
                {
                    var curPts = new PointF[5];
                    for (int i = 0; i < 5; i++)
                        curPts[i] = new PointF(mapX(_rec.CurrentCurve.Points[i].TempC), mapY(_rec.CurrentCurve.Points[i].SpeedPct));

                    using (var curPen = new Pen(Theme.AccentBlue, 1.8f) { DashStyle = DashStyle.Dash })
                        g.DrawLines(curPen, curPts);

                    foreach (var pt in curPts)
                    {
                        using (var fill = new SolidBrush(Theme.BgCard))
                        using (var pen = new Pen(Theme.AccentBlue, 1.8f))
                        {
                            g.FillEllipse(fill, pt.X - 4, pt.Y - 4, 8, 8);
                            g.DrawEllipse(pen, pt.X - 4, pt.Y - 4, 8, 8);
                        }
                    }
                }

                // Curva Sugerida (sólida verde + preenchimento suave + rótulos P1..P5)
                if (_rec.SuggestedCurve != null && _rec.SuggestedCurve.Points.Length == 5)
                {
                    var sugPts = new PointF[5];
                    for (int i = 0; i < 5; i++)
                        sugPts[i] = new PointF(mapX(_rec.SuggestedCurve.Points[i].TempC), mapY(_rec.SuggestedCurve.Points[i].SpeedPct));

                    using (var fillPath = new GraphicsPath())
                    {
                        fillPath.AddLines(sugPts);
                        fillPath.AddLine(sugPts[4].X, plot.Bottom, sugPts[0].X, plot.Bottom);
                        fillPath.CloseFigure();
                        using (var grad = new LinearGradientBrush(
                            new PointF(plot.Left, plot.Top),
                            new PointF(plot.Left, plot.Bottom),
                            Color.FromArgb(65, 92, 225, 168),
                            Color.FromArgb(0, 92, 225, 168)))
                        {
                            g.FillPath(grad, fillPath);
                        }
                    }

                    using (var sugPen = new Pen(Theme.Green, 2.3f))
                        g.DrawLines(sugPen, sugPts);

                    for (int i = 0; i < 5; i++)
                    {
                        var pt = sugPts[i];
                        var fp = _rec.SuggestedCurve.Points[i];
                        using (var pen = new Pen(Theme.BgWindow, 1.5f))
                        {
                            g.FillEllipse(greenBrush, pt.X - 5, pt.Y - 5, 10, 10);
                            g.DrawEllipse(pen, pt.X - 5, pt.Y - 5, 10, 10);
                        }

                        string tag = string.Format("P{0} ({1}°/{2}%)", i + 1, fp.TempC, fp.SpeedPct);
                        float tagX = Math.Max(plot.Left + 2, Math.Min(plot.Right - 72, pt.X - 28));
                        float tagY = pt.Y < plot.Top + 22 ? pt.Y + 8 : pt.Y - 19;
                        g.DrawString(tag, ptFont, greenBrush, tagX, tagY);
                    }
                }
            }
        }
    }

    internal sealed class FanCurveForm : Form
    {
        private readonly AmdGpuMonitor _monitor;
        private readonly GameSessionTracker _tracker;
        private readonly ComboBox _profileCombo;
        private readonly BadgeLabel _sourceBadge;
        private readonly Label _summaryLbl;
        private readonly Label _noteLbl;
        private readonly FanCurveChartControl _chart;
        private readonly DataGridView _grid;
        private readonly Button _copyBtn;
        private FanCurveRecommendation _currentRec;

        public FanCurveForm(AmdGpuMonitor monitor, GameSessionTracker tracker)
        {
            _monitor = monitor;
            _tracker = tracker;

            Text = "Sugestão de Curva de Fan (5 pontos · Adrenalin)";
            Size = new Size(760, 560);
            MinimumSize = new Size(680, 500);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Theme.BgWindow
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Top bar
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Summary banner
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // 5-point chart
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 146)); // 5-point table
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Bottom buttons

            // 1. Top bar
            var topBar = new Panel { Dock = DockStyle.Fill, Height = 34, Margin = new Padding(0, 0, 0, 6) };
            var leftFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Theme.BgWindow };
            var profLbl = new Label
            {
                Text = "Perfil:",
                ForeColor = Theme.TextSub,
                AutoSize = true,
                Margin = new Padding(0, 6, 4, 0),
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
            };

            _profileCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 195,
                BackColor = Theme.BgCard,
                ForeColor = Theme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.8f),
                Margin = new Padding(0, 3, 8, 0)
            };
            _profileCombo.Items.AddRange(new object[]
            {
                "Silencioso (Hotspot ~83 °C)",
                "Equilibrado (Hotspot ~78 °C)",
                "Frio (Hotspot ~72 °C)"
            });
            _profileCombo.SelectedIndex = 1;
            _profileCombo.SelectedIndexChanged += (s, e) => Recalculate();

            var reloadBtn = HistoryForm.MakeButton("Atualizar curva", false);
            reloadBtn.Click += (s, e) => Recalculate();

            leftFlow.Controls.Add(profLbl);
            leftFlow.Controls.Add(_profileCombo);
            leftFlow.Controls.Add(reloadBtn);

            _sourceBadge = new BadgeLabel { Dock = DockStyle.Right, Margin = new Padding(0, 3, 0, 3) };
            topBar.Controls.Add(leftFlow);
            topBar.Controls.Add(_sourceBadge);
            root.Controls.Add(topBar, 0, 0);

            // 2. Summary Banner
            var banner = new CardPanel
            {
                Dock = DockStyle.Fill,
                CardBackColor = Theme.BannerBg,
                CardBorderColor = Theme.BannerBorder,
                CornerRadius = 7,
                Padding = new Padding(10, 7, 10, 7),
                Margin = new Padding(0, 0, 0, 8),
                AutoSize = true
            };
            var bannerStack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, AutoSize = true, BackColor = Theme.BannerBg };
            _summaryLbl = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = Theme.BannerText,
                BackColor = Theme.BannerBg,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 2)
            };
            _noteLbl = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(700, 0),
                ForeColor = Theme.TextSub,
                BackColor = Theme.BannerBg,
                Font = new Font("Segoe UI", 8f)
            };
            bannerStack.Controls.Add(_summaryLbl, 0, 0);
            bannerStack.Controls.Add(_noteLbl, 0, 1);
            banner.Controls.Add(bannerStack);
            root.Controls.Add(banner, 0, 1);

            // 3. Chart Card
            var chartCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6), Margin = new Padding(0, 0, 0, 8) };
            _chart = new FanCurveChartControl { Dock = DockStyle.Fill };
            chartCard.Controls.Add(_chart);
            root.Controls.Add(chartCard, 0, 2);

            // 4. 5-point table
            _grid = HistoryForm.CreateStyledGrid();
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Margin = new Padding(0, 0, 0, 8);
            string[] cols = { "Ponto", "Atual (Temp)", "Atual (Fan)", "Sugerido (Temp)", "Sugerido (Fan)", "Ajuste Fan" };
            for (int i = 0; i < cols.Length; i++)
            {
                int idx = _grid.Columns.Add("fc" + i, cols[i]);
                _grid.Columns[idx].SortMode = DataGridViewColumnSortMode.NotSortable;
                _grid.Columns[idx].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                _grid.Columns[idx].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            root.Controls.Add(_grid, 0, 3);

            // 5. Bottom buttons
            var btnBar = new Panel { Dock = DockStyle.Fill, Height = 32 };
            _copyBtn = HistoryForm.MakeButton("Copiar 5 pontos", false);
            _copyBtn.Dock = DockStyle.Left;
            _copyBtn.Click += (s, e) => CopyPoints();

            var closeBtn = HistoryForm.MakeButton("Fechar", false);
            closeBtn.Dock = DockStyle.Right;
            closeBtn.Click += (s, e) => Close();

            btnBar.Controls.Add(_copyBtn);
            btnBar.Controls.Add(closeBtn);
            root.Controls.Add(btnBar, 0, 4);

            Controls.Add(root);
            Shown += (s, e) => _grid.ClearSelection();
            Recalculate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyDarkTitleBar(this);
        }

        private FanProfile SelectedProfile()
        {
            if (_profileCombo.SelectedIndex == 0) return FanProfile.Silencioso;
            if (_profileCombo.SelectedIndex == 2) return FanProfile.Frio;
            return FanProfile.Equilibrado;
        }

        private void Recalculate()
        {
            FanCurve current = _monitor.ReadCurrentFanCurve();
            var history = _tracker.LoadHistory();
            _currentRec = FanCurveAdvisor.Suggest(current, history, SelectedProfile());

            if (_currentRec.CurrentCurve.FromDriver)
            {
                _sourceBadge.BadgeBackColor = Color.FromArgb(0x13, 0x3A, 0x2A);
                _sourceBadge.ForeColor = Theme.Green;
                _sourceBadge.BadgeBorderColor = Color.FromArgb(0x23, 0x6B, 0x4D);
                _sourceBadge.Text = "CURVA ATUAL · ADRENALIN";
            }
            else
            {
                _sourceBadge.BadgeBackColor = Color.FromArgb(0x2B, 0x2F, 0x38);
                _sourceBadge.ForeColor = Theme.TextMuted;
                _sourceBadge.BadgeBorderColor = Color.FromArgb(0x44, 0x4C, 0x56);
                _sourceBadge.Text = "CURVA BASE";
            }

            _summaryLbl.Text = _currentRec.Summary;
            _noteLbl.Text = _currentRec.Note;
            _chart.SetRecommendation(_currentRec);

            _grid.Rows.Clear();
            for (int i = 0; i < 5; i++)
            {
                var c = _currentRec.CurrentCurve.Points[i];
                var s = _currentRec.SuggestedCurve.Points[i];
                int diff = s.SpeedPct - c.SpeedPct;
                string diffTxt = diff == 0 ? "0%" : (diff > 0 ? "+" + diff + "%" : diff + "%");

                int rowIdx = _grid.Rows.Add(
                    "P" + (i + 1),
                    c.TempC + " °C",
                    c.SpeedPct + " %",
                    s.TempC + " °C",
                    s.SpeedPct + " %",
                    diffTxt);

                var row = _grid.Rows[rowIdx];
                row.Cells[0].Style.ForeColor = Theme.AccentBlue;
                row.Cells[3].Style.ForeColor = Theme.Green;
                row.Cells[4].Style.ForeColor = Theme.Green;
                if (diff > 0) row.Cells[5].Style.ForeColor = Theme.Orange;
                else if (diff < 0) row.Cells[5].Style.ForeColor = Theme.Green;
                else row.Cells[5].Style.ForeColor = Theme.TextMuted;
            }
            _grid.ClearSelection();
        }

        private void CopyPoints()
        {
            if (_currentRec == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("Curva de Fan Sugerida — Perfil " + _currentRec.Profile + " (Hotspot °C / Velocidade %)");
            for (int i = 0; i < 5; i++)
            {
                var p = _currentRec.SuggestedCurve.Points[i];
                sb.AppendLine(string.Format("P{0}: {1} °C -> {2}%", i + 1, p.TempC, p.SpeedPct));
            }
            Theme.SafeSetClipboard(sb.ToString());
            HistoryForm.FlashButton(_copyBtn, "Copiado!", "Copiar 5 pontos");
        }
    }

    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppSettingsKeyPath = @"Software\HwGpuMonitor";
        private const string ValueName = "HwGpuMonitor";
        private const string InitializedValueName = "AutoStartInitialized";
        private const string ResetOnGameValueName = "ResetOnGame";

        public static bool GetResetOnGame()
        {
            try
            {
                using (RegistryKey appKey = Registry.CurrentUser.OpenSubKey(AppSettingsKeyPath, false))
                {
                    if (appKey == null) return true;
                    object val = appKey.GetValue(ResetOnGameValueName);
                    if (val == null) return true;
                    return Convert.ToInt32(val) != 0;
                }
            }
            catch
            {
                return true;
            }
        }

        public static void SetResetOnGame(bool enabled)
        {
            try
            {
                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(AppSettingsKeyPath))
                {
                    if (appKey != null)
                        appKey.SetValue(ResetOnGameValueName, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static string ExpectedCommand()
        {
            return "\"" + Application.ExecutablePath + "\" --minimized";
        }

        public static bool EnsureDefaultAndGetState()
        {
            try
            {
                bool initialized = false;
                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(AppSettingsKeyPath))
                {
                    if (appKey != null)
                    {
                        object val = appKey.GetValue(InitializedValueName);
                        initialized = val != null && Convert.ToInt32(val) == 1;
                        if (!initialized)
                            appKey.SetValue(InitializedValueName, 1, RegistryValueKind.DWord);
                    }
                }

                if (!initialized)
                {
                    SetEnabled(true);
                    return true;
                }

                bool enabled = IsEnabled();
                if (enabled)
                {
                    // Keep executable path up to date if the .exe was moved
                    SetEnabled(true);
                }
                return enabled;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string val = key.GetValue(ValueName) as string;
                    return !string.IsNullOrWhiteSpace(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enabled)
                        key.SetValue(ValueName, ExpectedCommand(), RegistryValueKind.String);
                    else if (key.GetValue(ValueName) != null)
                        key.DeleteValue(ValueName, false);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }

    internal sealed class GpuMonitorForm : Form
    {
        private const double TempAlertEdge = 85.0;
        private const double TempAlertJunction = 95.0;
        private const double AlertCooldownSec = 30.0;

        private readonly AmdGpuMonitor _monitor = new AmdGpuMonitor();
        private readonly GameSessionTracker _sessionTracker = new GameSessionTracker();
        private readonly Stopwatch _alertWatch = Stopwatch.StartNew();
        private double _lastAlertSec = -999.0;
        private GpuSnapshot _lastSnapshot;
        private bool _quitting;
        private bool _trayHintShown;

        private BadgeLabel _fanBadge;
        private CardPanel _gameBanner;
        private Label _gameBannerLbl;
        private SummaryCard _tempCard;
        private SummaryCard _clockCard;
        private SummaryCard _fanCard;
        private TempChartControl _tempChart;
        private DataGridView _grid;
        private ComboBox _intervalCombo;
        private CheckBox _onTopCheck;
        private CheckBox _alertsCheck;
        private CheckBox _trayCloseCheck;
        private CheckBox _overlayCheck;
        private CheckBox _autoStartCheck;
        private CheckBox _resetOnGameCheck;
        private ToolStripMenuItem _trayAutoStartItem;
        private ToolStripMenuItem _trayResetOnGameItem;
        private bool _updatingAutoStart;
        private bool _updatingResetOnGame;
        private readonly bool _startMinimized;
        private bool _initialHideDone;
        private Button _copyJsonBtn;
        private Timer _timer;
        private Timer _hotkeyTimer;
        private OverlayForm _overlay;
        private bool _pgUpDown;
        private bool _pgDnDown;
        private bool _overlayAutoShown;
        private bool _updatingOverlayCheck;
        private NotifyIcon _trayIcon;
        private Icon _currentTrayIcon;
        private ToolTip _toolTip;
        private EventWaitHandle _showEvent;
        private ManualResetEvent _stopEvent;
        private Thread _ipcThread;

        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_PRIOR = 0x21;
        private const int VK_NEXT = 0x22;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private sealed class RowBinding
        {
            public DataGridViewRow Row;
            public Func<double?, string> Formatter;
            public int StdDecimals;
            public bool IsTemp;
        }

        private readonly Dictionary<string, RowBinding> _rowBindings = new Dictionary<string, RowBinding>();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public GpuMonitorForm(bool startMinimized = false)
        {
            _startMinimized = startMinimized;
            Text = "HW GPU Monitor";
            Size = new Size(760, 580);
            MinimumSize = new Size(700, 480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = new Font("Segoe UI", 9f);
            _toolTip = new ToolTip();

            bool autoStartEnabled = StartupManager.EnsureDefaultAndGetState();
            bool resetOnGameEnabled = StartupManager.GetResetOnGame();

            BuildUi();
            PopulateGrid();
            SetupTray();
            SyncAutoStartUi(autoStartEnabled);
            SyncResetOnGameUi(resetOnGameEnabled);
            StartSingleInstanceListener();

            _overlay = new OverlayForm(_monitor.GpuName);

            Shown += (s, e) => _grid.ClearSelection();

            _timer = new Timer { Interval = 1000 };
            _timer.Tick += (s, e) => RefreshSensors();
            _timer.Start();

            _hotkeyTimer = new Timer { Interval = 60 };
            _hotkeyTimer.Tick += (s, e) => PollHotkeys();
            _hotkeyTimer.Start();

            RefreshSensors();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startMinimized && !_initialHideDone)
            {
                _initialHideDone = true;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyDarkTitleBar(this);
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                ColumnCount = 1,
                RowCount = 6,
                BackColor = Theme.BgWindow
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Header
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Game Banner
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Summary Cards
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));// Chart
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));// Table
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Controls

            // 1. Header
            var header = new CardPanel { Dock = DockStyle.Fill, Height = 52, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(0, 0, 0, 6) };
            var headerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.BgCard };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titlePanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgCard };
            var gpuTitle = new Label
            {
                Text = _monitor.GpuName,
                ForeColor = Color.White,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 20
            };

            string vramInfo = _monitor.VramTotalMb.HasValue
                ? string.Format(CultureInfo.InvariantCulture, " · {0:0} GB {1}", Math.Round(_monitor.VramTotalMb.Value / 1024.0), string.IsNullOrEmpty(_monitor.MemoryType) ? "VRAM" : _monitor.MemoryType)
                : "";
            var gpuSub = new Label
            {
                Text = _monitor.BackendInfo + vramInfo,
                ForeColor = Theme.TextMuted,
                BackColor = Theme.BgCard,
                Font = new Font("Segoe UI", 8f),
                Dock = DockStyle.Fill
            };
            titlePanel.Controls.Add(gpuSub);
            titlePanel.Controls.Add(gpuTitle);

            _fanBadge = new BadgeLabel { Text = "FAN: —", Anchor = AnchorStyles.Right, Margin = new Padding(8, 5, 0, 5) };
            headerLayout.Controls.Add(titlePanel, 0, 0);
            headerLayout.Controls.Add(_fanBadge, 1, 0);
            header.Controls.Add(headerLayout);
            root.Controls.Add(header, 0, 0);

            // 2. Steam Game Banner
            _gameBanner = new CardPanel
            {
                Dock = DockStyle.Fill,
                Height = 28,
                CardBackColor = Theme.BannerBg,
                CardBorderColor = Theme.BannerBorder,
                CornerRadius = 7,
                Padding = new Padding(10, 4, 10, 4),
                Margin = new Padding(0, 0, 0, 6),
                Visible = false
            };
            _gameBannerLbl = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Theme.BannerText,
                BackColor = Theme.BannerBg,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            _gameBanner.Controls.Add(_gameBannerLbl);
            root.Controls.Add(_gameBanner, 0, 1);

            // 3. Summary Cards
            var cardsRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Height = 74,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = Theme.BgWindow
            };
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

            _tempCard = new SummaryCard("Temperatura GPU") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) };
            _clockCard = new SummaryCard("Clock GPU") { Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0) };
            _fanCard = new SummaryCard("Ventoinha (Fan)") { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 0, 0) };
            cardsRow.Controls.Add(_tempCard, 0, 0);
            cardsRow.Controls.Add(_clockCard, 1, 0);
            cardsRow.Controls.Add(_fanCard, 2, 0);
            root.Controls.Add(cardsRow, 0, 2);

            // 4. Temp Chart
            var chartCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(6, 5, 6, 5), Margin = new Padding(0, 0, 0, 6) };
            _tempChart = new TempChartControl(120) { Dock = DockStyle.Fill };
            chartCard.Controls.Add(_tempChart);
            root.Controls.Add(chartCard, 0, 3);

            // 5. HWMonitor-style Table
            _grid = HistoryForm.CreateStyledGrid();
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Margin = new Padding(0, 0, 0, 6);

            string[] headers = { "Sensor", "Atual", "Mín", "Méd", "P95", "P98", "±σ", "Máx" };
            int[] widths = { 160, 72, 72, 72, 72, 72, 58, 72 };
            for (int i = 0; i < headers.Length; i++)
            {
                int colIdx = _grid.Columns.Add("col" + i, headers[i]);
                var col = _grid.Columns[colIdx];
                col.SortMode = DataGridViewColumnSortMode.NotSortable;
                col.Width = widths[i];
                if (i == 0)
                {
                    col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
                }
                else
                {
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
            }
            _grid.Columns[4].ToolTipText = "Percentil 95: 95% das leituras ficaram abaixo deste valor";
            _grid.Columns[5].ToolTipText = "Percentil 98: 98% das leituras ficaram abaixo deste valor";
            _grid.Columns[6].ToolTipText = "Desvio padrão (±σ): mede a oscilação em torno da média";
            root.Controls.Add(_grid, 0, 4);

            // 6. Controls Bar (2 compact rows so checkboxes & buttons never overlap)
            var controlsPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                BackColor = Theme.BgWindow,
                Margin = new Padding(0)
            };
            controlsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            controlsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var checksRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                BackColor = Theme.BgWindow,
                Margin = new Padding(0, 0, 0, 4)
            };

            _onTopCheck = MakeCheckBox("Topo", false, "Manter janela sempre no topo");
            _onTopCheck.CheckedChanged += (s, e) => TopMost = _onTopCheck.Checked;

            _alertsCheck = MakeCheckBox("Alertas", true,
                "Emite bip e notificação se a fan parar acima de 60 °C ou se a GPU passar de 85 °C");

            _trayCloseCheck = MakeCheckBox("Bandeja", true, "Minimizar para a bandeja ao fechar a janela");

            _overlayCheck = MakeCheckBox("Overlay", false,
                "Exibir card flutuante por cima dos jogos (PgUp: mostrar/mover · PgDn: ocultar)");
            _overlayCheck.CheckedChanged += (s, e) =>
            {
                if (_updatingOverlayCheck) return;
                _overlayAutoShown = false;
                SetOverlayVisible(_overlayCheck.Checked);
            };

            _autoStartCheck = MakeCheckBox("Auto-iniciar", false,
                "Iniciar minimizado na bandeja automaticamente quando o Windows ligar");
            _autoStartCheck.CheckedChanged += (s, e) =>
            {
                if (_updatingAutoStart) return;
                SetAutoStart(_autoStartCheck.Checked);
            };

            _resetOnGameCheck = MakeCheckBox("Resetar no jogo", true,
                "Se ativado, zera as métricas do app, overlay e histórico ao abrir um jogo da Steam; se desativado, mantém os dados acumulados");
            _resetOnGameCheck.CheckedChanged += (s, e) =>
            {
                if (_updatingResetOnGame) return;
                SetResetOnGame(_resetOnGameCheck.Checked);
            };

            checksRow.Controls.Add(_onTopCheck);
            checksRow.Controls.Add(_alertsCheck);
            checksRow.Controls.Add(_trayCloseCheck);
            checksRow.Controls.Add(_overlayCheck);
            checksRow.Controls.Add(_autoStartCheck);
            checksRow.Controls.Add(_resetOnGameCheck);

            var actionsRow = new Panel { Dock = DockStyle.Fill, Height = 30, BackColor = Theme.BgWindow, Margin = new Padding(0) };

            var leftBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Theme.BgWindow
            };

            _intervalCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 76,
                BackColor = Theme.BgCard,
                ForeColor = Theme.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(0, 3, 8, 0)
            };
            _intervalCombo.Items.AddRange(new object[] { "500 ms", "1 s", "2 s" });
            _intervalCombo.SelectedIndex = 1;
            _intervalCombo.SelectedIndexChanged += (s, e) =>
            {
                int[] ms = { 500, 1000, 2000 };
                _timer.Interval = ms[Math.Max(0, _intervalCombo.SelectedIndex)];
            };
            _toolTip.SetToolTip(_intervalCombo, "Intervalo de atualização");
            leftBar.Controls.Add(_intervalCombo);

            var rightBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                BackColor = Theme.BgWindow
            };

            var fanCurveBtn = HistoryForm.MakeButton("Curva Fan", false);
            _toolTip.SetToolTip(fanCurveBtn, "Ver curva atual do Adrenalin e sugestão de 5 pontos baseada no histórico");
            fanCurveBtn.Click += (s, e) => OpenFanCurve();

            var historyBtn = HistoryForm.MakeButton("Histórico", false);
            _toolTip.SetToolTip(historyBtn, "Ver histórico de sessões de jogos da Steam");
            historyBtn.Click += (s, e) => OpenHistory();

            _copyJsonBtn = HistoryForm.MakeButton("JSON", false);
            _toolTip.SetToolTip(_copyJsonBtn, "Copiar métricas atuais, mínimas, médias e máximas em JSON");
            _copyJsonBtn.Click += (s, e) => CopyJson();

            var resetBtn = HistoryForm.MakeButton("Resetar", false);
            _toolTip.SetToolTip(resetBtn, "Resetar Mínima, Média e Máxima");
            resetBtn.Click += (s, e) => ResetStats();

            rightBar.Controls.Add(fanCurveBtn);
            rightBar.Controls.Add(historyBtn);
            rightBar.Controls.Add(_copyJsonBtn);
            rightBar.Controls.Add(resetBtn);

            actionsRow.Controls.Add(leftBar);
            actionsRow.Controls.Add(rightBar);
            controlsPanel.Controls.Add(checksRow, 0, 0);
            controlsPanel.Controls.Add(actionsRow, 0, 1);
            root.Controls.Add(controlsPanel, 0, 5);

            Controls.Add(root);
        }

        private CheckBox MakeCheckBox(string text, bool isChecked, string tip)
        {
            var cb = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = Color.FromArgb(0xC9, 0xD1, 0xD9),
                BackColor = Theme.BgWindow,
                Font = new Font("Segoe UI", 8.5f),
                Margin = new Padding(0, 5, 8, 0),
                Cursor = Cursors.Hand
            };
            _toolTip.SetToolTip(cb, tip);
            return cb;
        }

        private void AddGroupRow(string title)
        {
            int idx = _grid.Rows.Add(title, "", "", "", "", "", "", "");
            var row = _grid.Rows[idx];
            row.DefaultCellStyle.BackColor = Theme.BgHeader;
            row.DefaultCellStyle.ForeColor = Theme.AccentBlue;
            row.DefaultCellStyle.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            row.DefaultCellStyle.SelectionBackColor = Theme.BgHeader;
            row.DefaultCellStyle.SelectionForeColor = Theme.AccentBlue;
        }

        private void AddMetricRow(string key, string label, Func<double?, string> formatter, int stdDec, bool isTemp)
        {
            int idx = _grid.Rows.Add("    " + label, "—", "—", "—", "—", "—", "—", "—");
            _rowBindings[key] = new RowBinding
            {
                Row = _grid.Rows[idx],
                Formatter = formatter,
                StdDecimals = stdDec,
                IsTemp = isTemp
            };
        }

        private void PopulateGrid()
        {
            AddGroupRow("Temperaturas");
            AddMetricRow("temp_edge", "GPU (Edge)", v => Theme.Fmt(v, "°C", 1), 1, true);
            AddMetricRow("temp_junction", "Hotspot (Junction)", v => Theme.Fmt(v, "°C", 1), 1, true);
            AddMetricRow("temp_mem", "Memória (VRAM)", v => Theme.Fmt(v, "°C", 1), 1, true);

            AddGroupRow("Clocks");
            AddMetricRow("clock_sclk_mhz", "GPU Core (SCLK)", v => Theme.Fmt(v, "MHz", 0), 0, false);
            AddMetricRow("clock_mclk_mhz", "Memória (MCLK)", v => Theme.Fmt(v, "MHz", 0), 0, false);

            AddGroupRow("Ventoinha (Fan)");
            AddMetricRow("fan_rpm", "Rotação (RPM)", v => Theme.Fmt(v, "RPM", 0), 0, false);
            AddMetricRow("fan_pwm_percent", "Velocidade (PWM)", v => Theme.Fmt(v, "%", 0), 1, false);

            AddGroupRow("Carga & Energia");
            AddMetricRow("gpu_busy_percent", "Uso da GPU", v => Theme.Fmt(v, "%", 0), 1, false);
            AddMetricRow("vram_used_mb", "VRAM Usada", v => Theme.Fmt(v, "MB", 0), 0, false);
            AddMetricRow("power_watts", "Consumo", v => Theme.Fmt(v, "W", 1), 1, false);
        }

        private void SetupTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Mostrar / Ocultar", null, (s, e) => ToggleVisibility());
            menu.Items.Add("Overlay (PgUp / PgDn)", null, (s, e) =>
            {
                _overlayAutoShown = false;
                SetOverlayVisible(_overlay == null || !_overlay.Visible);
            });
            menu.Items.Add("Mover Overlay (Canto)", null, (s, e) =>
            {
                if (_overlay != null)
                {
                    if (!_overlay.Visible) SetOverlayVisible(true);
                    else _overlay.CycleCorner();
                }
            });
            _trayAutoStartItem = new ToolStripMenuItem("Iniciar com o Windows")
            {
                CheckOnClick = false
            };
            _trayAutoStartItem.Click += (s, e) => SetAutoStart(!_trayAutoStartItem.Checked);
            menu.Items.Add(_trayAutoStartItem);
            _trayResetOnGameItem = new ToolStripMenuItem("Resetar métricas ao abrir jogo")
            {
                CheckOnClick = false
            };
            _trayResetOnGameItem.Click += (s, e) => SetResetOnGame(!_trayResetOnGameItem.Checked);
            menu.Items.Add(_trayResetOnGameItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Curva de Fan (Sugestão)", null, (s, e) => OpenFanCurve());
            menu.Items.Add("Histórico de Jogos", null, (s, e) => OpenHistory());
            menu.Items.Add("Copiar JSON", null, (s, e) => CopyJson());
            menu.Items.Add("Resetar Mín / Máx", null, (s, e) => ResetStats());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, (s, e) => QuitApp());

            _trayIcon = new NotifyIcon
            {
                Text = "HW GPU Monitor",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) ToggleVisibility();
            };
            UpdateTrayIcon(null, false);
        }

        private void UpdateTrayIcon(double? temp, bool fanAlert)
        {
            const int size = 32;
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Color bg, fg;
                if (fanAlert)
                {
                    bg = Color.FromArgb(0xC9, 0x2A, 0x2A);
                    fg = Color.White;
                }
                else if (temp.HasValue && temp.Value >= 85.0)
                {
                    bg = Color.FromArgb(0xD9, 0x48, 0x48);
                    fg = Color.White;
                }
                else if (temp.HasValue && temp.Value >= 70.0)
                {
                    bg = Color.FromArgb(0xD9, 0x82, 0x2B);
                    fg = Theme.BgWindow;
                }
                else
                {
                    bg = Color.FromArgb(0x1F, 0x6F, 0x54);
                    fg = Color.White;
                }

                using (var path = Theme.RoundedRect(new Rectangle(1, 1, size - 3, size - 3), 6))
                using (var brush = new SolidBrush(bg))
                using (var pen = new Pen(Color.FromArgb(0x0D, 0x11, 0x17), 1.5f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }

                string text = fanAlert ? "!" : (temp.HasValue ? ((int)Math.Round(temp.Value)).ToString(CultureInfo.InvariantCulture) : "--");
                using (var font = new Font("Segoe UI", text.Length <= 2 ? 12.5f : 9.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fgBrush = new SolidBrush(fg))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(text, font, fgBrush, new RectangleF(0, 1, size, size), sf);
                }

                IntPtr hIcon = bmp.GetHicon();
                Icon newIcon = (Icon)Icon.FromHandle(hIcon).Clone();
                DestroyIcon(hIcon);

                Icon oldIcon = _currentTrayIcon;
                _currentTrayIcon = newIcon;
                if (_trayIcon != null) _trayIcon.Icon = newIcon;
                Icon = newIcon;
                if (oldIcon != null) oldIcon.Dispose();
            }
        }

        private void StartSingleInstanceListener()
        {
            try
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
                _stopEvent = new ManualResetEvent(false);
                _ipcThread = new Thread(() =>
                {
                    WaitHandle[] handles = { _stopEvent, _showEvent };
                    try
                    {
                        while (true)
                        {
                            int idx = WaitHandle.WaitAny(handles);
                            if (idx == 0) break;
                            if (idx == 1 && !IsDisposed)
                            {
                                try
                                {
                                    BeginInvoke(new Action(ShowAndActivate));
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                })
                {
                    IsBackground = true,
                    Name = "SingleInstanceListener"
                };
                _ipcThread.Start();
            }
            catch { }
        }

        private void ShowAndActivate()
        {
            Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            bool wasTopMost = TopMost;
            TopMost = true;
            BringToFront();
            Activate();
            TopMost = wasTopMost;
        }

        private void ToggleVisibility()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                Hide();
            }
            else
            {
                ShowAndActivate();
            }
        }

        private void QuitApp()
        {
            _quitting = true;
            _timer.Stop();
            if (_hotkeyTimer != null)
            {
                _hotkeyTimer.Stop();
                _hotkeyTimer.Dispose();
                _hotkeyTimer = null;
            }
            if (_overlay != null)
            {
                try { _overlay.Close(); _overlay.Dispose(); } catch { }
                _overlay = null;
            }
            if (_stopEvent != null)
            {
                try { _stopEvent.Set(); } catch { }
            }
            if (_ipcThread != null && _ipcThread.IsAlive)
            {
                try { _ipcThread.Join(500); } catch { }
                _ipcThread = null;
            }
            if (_stopEvent != null)
            {
                _stopEvent.Dispose();
                _stopEvent = null;
            }
            if (_showEvent != null)
            {
                _showEvent.Dispose();
                _showEvent = null;
            }
            var finalOverride = (_resetOnGameCheck != null && !_resetOnGameCheck.Checked) ? _monitor.Stats : null;
            _sessionTracker.FinalizeIfActive(finalOverride);
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
            _monitor.Dispose();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_quitting && e.CloseReason == CloseReason.UserClosing && _trayIcon != null && _trayCloseCheck.Checked)
            {
                e.Cancel = true;
                Hide();
                if (!_trayHintShown)
                {
                    _trayHintShown = true;
                    _trayIcon.ShowBalloonTip(2500, "HW GPU Monitor",
                        "Continuando em segundo plano na bandeja do sistema.", ToolTipIcon.Info);
                }
                return;
            }
            base.OnFormClosing(e);
            if (!_quitting) QuitApp();
        }

        private void ApplyFanBadge(FanStatus status)
        {
            Color bg, fg, border;
            switch (status.State)
            {
                case "ok":
                    bg = Color.FromArgb(0x13, 0x3A, 0x2A);
                    fg = Theme.Green;
                    border = Color.FromArgb(0x23, 0x6B, 0x4D);
                    break;
                case "zero_rpm":
                    bg = Color.FromArgb(0x21, 0x29, 0x36);
                    fg = Color.FromArgb(0x9E, 0xCB, 0xFF);
                    border = Theme.BtnBorder;
                    break;
                case "alert":
                    bg = Theme.DangerBg;
                    fg = Theme.DangerFg;
                    border = Theme.DangerBorder;
                    break;
                default:
                    bg = Color.FromArgb(0x2B, 0x2F, 0x38);
                    fg = Theme.TextMuted;
                    border = Color.FromArgb(0x44, 0x4C, 0x56);
                    break;
            }

            _fanBadge.BadgeBackColor = bg;
            _fanBadge.ForeColor = fg;
            _fanBadge.BadgeBorderColor = border;
            _fanBadge.Text = status.Label;
            _toolTip.SetToolTip(_fanBadge, status.Detail);
        }

        private void CheckAlerts(GpuSnapshot snap, FanStatus fanStatus)
        {
            if (!_alertsCheck.Checked) return;
            double now = _alertWatch.Elapsed.TotalSeconds;
            if (now - _lastAlertSec < AlertCooldownSec) return;

            string title = null, msg = null;
            if (fanStatus.State == "alert")
            {
                title = "ALERTA: Ventoinha da GPU parada!";
                msg = fanStatus.Detail;
            }
            else if (snap.TempEdge.HasValue && snap.TempEdge.Value >= TempAlertEdge)
            {
                title = "ALERTA: Temperatura alta na GPU!";
                msg = string.Format("GPU em {0} (Hotspot {1})", Theme.Fmt(snap.TempEdge, "°C", 1), Theme.Fmt(snap.TempJunction, "°C", 1));
            }
            else if (snap.TempJunction.HasValue && snap.TempJunction.Value >= TempAlertJunction)
            {
                title = "ALERTA: Hotspot alto na GPU!";
                msg = string.Format("Hotspot em {0} (GPU {1})", Theme.Fmt(snap.TempJunction, "°C", 1), Theme.Fmt(snap.TempEdge, "°C", 1));
            }

            if (title != null && msg != null)
            {
                _lastAlertSec = now;
                SystemSounds.Exclamation.Play();
                if (_trayIcon != null)
                    _trayIcon.ShowBalloonTip(5000, title, msg, ToolTipIcon.Error);
            }
        }

        private void RefreshSensors()
        {
            GpuSnapshot snap = _monitor.Poll();
            _lastSnapshot = snap;
            FanStatus fanStatus = _monitor.EvaluateFanStatus(snap);

            UpdateGameSession(snap);

            ApplyFanBadge(fanStatus);
            _tempChart.AddSample(snap.TempEdge, snap.TempJunction);

            MetricStats edgeStat = _monitor.Stats["temp_edge"];
            _tempCard.SetData(
                Theme.Fmt(snap.TempEdge, "°C", 1),
                string.Format("Méd {0} · P95 {1} · P98 {2} · Máx {3}",
                    Theme.Fmt(edgeStat.AvgVal, "°C", 0),
                    Theme.Fmt(edgeStat.P95Val, "°C", 0),
                    Theme.Fmt(edgeStat.P98Val, "°C", 0),
                    Theme.Fmt(edgeStat.MaxVal, "°C", 0)),
                Theme.TempColor(snap.TempEdge));

            MetricStats sclkStat = _monitor.Stats["clock_sclk_mhz"];
            _clockCard.SetData(
                Theme.Fmt(snap.ClockSclkMhz, "MHz", 0),
                string.Format("P95 {0} · P98 {1} · Máx {2}",
                    Theme.Fmt(sclkStat.P95Val, "MHz", 0),
                    Theme.Fmt(sclkStat.P98Val, "MHz", 0),
                    Theme.Fmt(sclkStat.MaxVal, "MHz", 0)),
                Theme.AccentBlue);

            Color fanColor = Theme.TextSub;
            if (fanStatus.State == "ok") fanColor = Theme.Green;
            else if (fanStatus.State == "zero_rpm") fanColor = Color.FromArgb(0x9E, 0xCB, 0xFF);
            else if (fanStatus.State == "alert") fanColor = Theme.Red;
            _fanCard.SetData(Theme.Fmt(snap.FanRpm, "RPM", 0), fanStatus.Detail, fanColor);

            foreach (var kv in _rowBindings)
            {
                MetricStats st = _monitor.Stats[kv.Key];
                RowBinding b = kv.Value;
                b.Row.Cells[1].Value = b.Formatter(st.Current);
                b.Row.Cells[2].Value = b.Formatter(st.MinVal);
                b.Row.Cells[3].Value = b.Formatter(st.AvgVal);
                b.Row.Cells[4].Value = b.Formatter(st.P95Val);
                b.Row.Cells[5].Value = b.Formatter(st.P98Val);
                b.Row.Cells[6].Value = Theme.FmtStd(st.StdDev, b.StdDecimals);
                b.Row.Cells[7].Value = b.Formatter(st.MaxVal);

                if (b.IsTemp)
                {
                    b.Row.Cells[1].Style.ForeColor = Theme.TempColor(st.Current);
                    b.Row.Cells[3].Style.ForeColor = Theme.TempColor(st.AvgVal);
                    b.Row.Cells[4].Style.ForeColor = Theme.TempColor(st.P95Val);
                    b.Row.Cells[5].Style.ForeColor = Theme.TempColor(st.P98Val);
                    b.Row.Cells[7].Style.ForeColor = Theme.TempColor(st.MaxVal);
                }
            }

            if (_overlay != null)
            {
                ActiveSession active = _sessionTracker.Active;
                bool useSessionStats = active != null && (_resetOnGameCheck == null || _resetOnGameCheck.Checked);
                var statsSource = useSessionStats ? active.Stats : _monitor.Stats;
                _overlay.UpdateData(snap, statsSource, fanStatus, active);
            }
            UpdateTrayIcon(snap.TempEdge, fanStatus.State == "alert");
            if (_trayIcon != null)
            {
                // NotifyIcon.Text no Windows tem limite de 63 caracteres
                string tip = string.Format("GPU: {0} | Hot: {1}\n{2} | {3}",
                    Theme.Fmt(snap.TempEdge, "°C", 0),
                    Theme.Fmt(snap.TempJunction, "°C", 0),
                    Theme.Fmt(snap.ClockSclkMhz, "MHz", 0),
                    Theme.Fmt(snap.FanRpm, "RPM", 0));
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
            CheckAlerts(snap, fanStatus);
        }

        private void SetAutoStart(bool enabled)
        {
            StartupManager.SetEnabled(enabled);
            SyncAutoStartUi(StartupManager.IsEnabled());
        }

        private void SyncAutoStartUi(bool enabled)
        {
            _updatingAutoStart = true;
            if (_autoStartCheck != null) _autoStartCheck.Checked = enabled;
            if (_trayAutoStartItem != null) _trayAutoStartItem.Checked = enabled;
            _updatingAutoStart = false;
        }

        private void SetResetOnGame(bool enabled)
        {
            StartupManager.SetResetOnGame(enabled);
            SyncResetOnGameUi(enabled);
        }

        private void SyncResetOnGameUi(bool enabled)
        {
            _updatingResetOnGame = true;
            if (_resetOnGameCheck != null) _resetOnGameCheck.Checked = enabled;
            if (_trayResetOnGameItem != null) _trayResetOnGameItem.Checked = enabled;
            _updatingResetOnGame = false;
        }

        private void SetOverlayVisible(bool visible)
        {
            if (_overlay == null) return;
            if (visible)
            {
                ActiveSession active = _sessionTracker.Active;
                bool useSessionStats = active != null && (_resetOnGameCheck == null || _resetOnGameCheck.Checked);
                var statsSource = useSessionStats ? active.Stats : _monitor.Stats;
                FanStatus fanStatus = _lastSnapshot != null ? _monitor.EvaluateFanStatus(_lastSnapshot) : null;
                _overlay.UpdateData(_lastSnapshot, statsSource, fanStatus, active);
                _overlay.ShowOverlay();
            }
            else
            {
                _overlay.HideOverlay();
            }

            if (_overlayCheck != null && _overlayCheck.Checked != visible)
            {
                _updatingOverlayCheck = true;
                _overlayCheck.Checked = visible;
                _updatingOverlayCheck = false;
            }
        }

        private void PollHotkeys()
        {
            if (_quitting || _overlay == null) return;

            bool pgUp = (GetAsyncKeyState(VK_PRIOR) & 0x8000) != 0;
            bool pgDn = (GetAsyncKeyState(VK_NEXT) & 0x8000) != 0;
            bool mods = ((GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0)
                || ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0)
                || ((GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0);

            if (pgUp && !_pgUpDown && !mods)
            {
                if (!_overlay.Visible)
                {
                    _overlayAutoShown = false;
                    SetOverlayVisible(true);
                }
                else
                {
                    _overlay.CycleCorner();
                }
            }
            else if (pgDn && !_pgDnDown && !mods)
            {
                if (_overlay.Visible)
                {
                    _overlayAutoShown = false;
                    SetOverlayVisible(false);
                }
            }

            _pgUpDown = pgUp;
            _pgDnDown = pgDn;
        }

        private void UpdateGameSession(GpuSnapshot snap)
        {
            bool resetOnGame = _resetOnGameCheck == null || _resetOnGameCheck.Checked;
            string prevAppId = _sessionTracker.Active != null ? _sessionTracker.Active.AppId : null;
            var ev = _sessionTracker.Update(snap, resetOnGame ? null : _monitor.Stats);
            string newAppId = _sessionTracker.Active != null ? _sessionTracker.Active.AppId : null;
            bool newGameStarted = newAppId != null && newAppId != prevAppId;

            if (newGameStarted)
            {
                if (resetOnGame)
                {
                    _monitor.ResetMinMax();
                    _tempChart.Clear();
                }
                if (_overlay != null && !_overlay.Visible)
                {
                    _overlayAutoShown = true;
                    SetOverlayVisible(true);
                }
            }

            if (ev != null && ev.Item1 == "saved" && _trayIcon != null)
            {
                var rec = ev.Item2 as Dictionary<string, object>;
                if (rec != null)
                {
                    string game = rec.ContainsKey("game") ? rec["game"].ToString() : "Jogo";
                    int durSec = rec.ContainsKey("duration_sec") ? Convert.ToInt32(rec["duration_sec"]) : 0;
                    var edgeDict = rec.ContainsKey("temp_edge_c") ? rec["temp_edge_c"] as Dictionary<string, object> : null;
                    double? avgT = edgeDict != null && edgeDict["avg"] != null ? (double?)Convert.ToDouble(edgeDict["avg"], CultureInfo.InvariantCulture) : null;
                    double? maxT = edgeDict != null && edgeDict["max"] != null ? (double?)Convert.ToDouble(edgeDict["max"], CultureInfo.InvariantCulture) : null;
                    _trayIcon.ShowBalloonTip(4000, "Sessão salva: " + game,
                        string.Format("Duração {0} · GPU Méd {1} · Máx {2}",
                            Theme.FmtDuration(durSec), Theme.Fmt(avgT, "°C", 1), Theme.Fmt(maxT, "°C", 1)),
                        ToolTipIcon.Info);
                }
            }

            ActiveSession active = _sessionTracker.Active;
            if (active != null)
            {
                var edge = resetOnGame ? active.Stats["temp_edge"] : _monitor.Stats["temp_edge"];
                _gameBannerLbl.Text = string.Format(
                    "Steam · {0} · {1} · GPU Méd {2} · P95 {3} · P98 {4} · Máx {5}",
                    active.GameName,
                    Theme.FmtDuration(active.DurationSeconds()),
                    Theme.Fmt(edge.AvgVal, "°C", 1),
                    Theme.Fmt(edge.P95Val, "°C", 1),
                    Theme.Fmt(edge.P98Val, "°C", 1),
                    Theme.Fmt(edge.MaxVal, "°C", 1));
                _gameBanner.Visible = true;
            }
            else
            {
                _gameBanner.Visible = false;
                if (_overlayAutoShown)
                {
                    _overlayAutoShown = false;
                    SetOverlayVisible(false);
                }
            }
        }

        private void OpenFanCurve()
        {
            using (var dlg = new FanCurveForm(_monitor, _sessionTracker))
                dlg.ShowDialog(this);
        }

        private void OpenHistory()
        {
            using (var dlg = new HistoryForm(_sessionTracker))
                dlg.ShowDialog(this);
        }

        private void CopyJson()
        {
            string json = JsonHelper.SerializePretty(_monitor.ToDict(_lastSnapshot));
            Theme.SafeSetClipboard(json);
            HistoryForm.FlashButton(_copyJsonBtn, "Copiado!", "JSON");
        }

        private void ResetStats()
        {
            _monitor.ResetMinMax();
            _tempChart.Clear();
            RefreshSensors();
        }
    }

    internal static class Program
    {
        internal const string MutexName = @"Local\HwGpuMonitor_SingleInstance_Mutex";
        internal const string ShowEventName = @"Local\HwGpuMonitor_SingleInstance_ShowEvent";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && (args[0] == "--test" || args[0] == "--json"))
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                using (var mon = new AmdGpuMonitor())
                {
                    var snap = mon.Poll();
                    Console.WriteLine(JsonHelper.SerializePretty(mon.ToDict(snap)));
                    return mon.IsAvailable ? 0 : 1;
                }
            }

            if (args.Length > 0 && args[0] == "--curve")
            {
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                using (var mon = new AmdGpuMonitor())
                {
                    var tracker = new GameSessionTracker();
                    var cur = mon.ReadCurrentFanCurve();
                    var rec = FanCurveAdvisor.Suggest(cur, tracker.LoadHistory(), FanProfile.Equilibrado);
                    Console.WriteLine("FromDriver=" + rec.CurrentCurve.FromDriver + " SessionsUsed=" + rec.SessionsUsed);
                    Console.WriteLine("Summary: " + rec.Summary);
                    for (int i = 0; i < 5; i++)
                    {
                        var c = rec.CurrentCurve.Points[i];
                        var s = rec.SuggestedCurve.Points[i];
                        Console.WriteLine(string.Format("  P{0}: {1}C/{2}% -> {3}C/{4}%", i + 1, c.TempC, c.SpeedPct, s.TempC, s.SpeedPct));
                    }
                    return 0;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (var showEvent = EventWaitHandle.OpenExisting(ShowEventName))
                            showEvent.Set();
                    }
                    catch { }
                    return 0;
                }

                bool startMinimized = false;
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }

                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new GpuMonitorForm(startMinimized));
                GC.KeepAlive(mutex);
                return 0;
            }
        }
    }
}
