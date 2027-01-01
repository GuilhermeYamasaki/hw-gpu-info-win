using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HwGpuMonitor
{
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
}
