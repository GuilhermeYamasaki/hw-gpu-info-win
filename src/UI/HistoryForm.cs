using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace HwGpuMonitor
{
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
            Size = new Size(1120, 420);
            MinimumSize = new Size(920, 320);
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
            _grid.Columns.Add("FpsMed", "FPS Méd");
            _grid.Columns.Add("FpsMin", "FPS Mín");
            _grid.Columns.Add("FpsMax", "FPS Máx");
            _grid.Columns.Add("GpuMed", "GPU Méd");
            _grid.Columns.Add("GpuP95", "GPU P95");
            _grid.Columns.Add("GpuP98", "GPU P98");
            _grid.Columns.Add("GpuStd", "GPU ±σ");
            _grid.Columns.Add("GpuMax", "GPU Máx");
            _grid.Columns.Add("Hotspot", "Hotspot");
            _grid.Columns.Add("FanMax", "Fan Máx");
            _grid.Columns.Add("FanPct", "Fan %");
            _grid.Columns.Add("ClkMed", "Clock Méd");

            int[] widths = { 116, 170, 66, 62, 60, 62, 66, 66, 66, 58, 66, 66, 74, 58, 74 };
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
                    Theme.Fmt(GetNestedDouble(rec, "fps", "avg"), "", 0).Trim(),
                    Theme.Fmt(GetNestedDouble(rec, "fps", "min"), "", 0).Trim(),
                    Theme.Fmt(GetNestedDouble(rec, "fps", "max"), "", 0).Trim(),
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
}
