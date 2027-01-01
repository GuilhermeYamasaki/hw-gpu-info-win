using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace HwGpuMonitor
{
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
        private SummaryCard _fpsCard;
        private TempChartControl _tempChart;
        private DataGridView _grid;
        private ComboBox _intervalCombo;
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
            Size = new Size(820, 600);
            MinimumSize = new Size(740, 500);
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
                ColumnCount = 4,
                RowCount = 1,
                Height = 74,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = Theme.BgWindow
            };
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));
            cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23f));

            _tempCard = new SummaryCard("Temperatura GPU") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 3, 0) };
            _clockCard = new SummaryCard("Clock GPU") { Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0) };
            _fanCard = new SummaryCard("Ventoinha (Fan)") { Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0) };
            _fpsCard = new SummaryCard("FPS") { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 0, 0) };
            cardsRow.Controls.Add(_tempCard, 0, 0);
            cardsRow.Controls.Add(_clockCard, 1, 0);
            cardsRow.Controls.Add(_fanCard, 2, 0);
            cardsRow.Controls.Add(_fpsCard, 3, 0);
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

            _alertsCheck = MakeCheckBox("Alertas", true,
                "Emite bip e notificação se a fan parar acima de 60 °C ou se a GPU passar de 85 °C");

            _trayCloseCheck = MakeCheckBox("Bandeja", true, "Minimizar para a bandeja ao fechar a janela");

            _overlayCheck = MakeCheckBox("Overlay", false,
                "Exibir card flutuante por cima dos jogos (PgUp: mostrar/mover · PgDn: ocultar)");
            _overlayCheck.CheckedChanged += (s, e) =>
            {
                if (_updatingOverlayCheck) return;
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

            var historyBtn = HistoryForm.MakeButton("Histórico", false);
            _toolTip.SetToolTip(historyBtn, "Ver histórico de sessões de jogos da Steam");
            historyBtn.Click += (s, e) => OpenHistory();

            _copyJsonBtn = HistoryForm.MakeButton("JSON", false);
            _toolTip.SetToolTip(_copyJsonBtn, "Copiar métricas atuais, mínimas, médias e máximas em JSON");
            _copyJsonBtn.Click += (s, e) => CopyJson();

            var resetBtn = HistoryForm.MakeButton("Resetar", false);
            _toolTip.SetToolTip(resetBtn, "Resetar Mínima, Média e Máxima");
            resetBtn.Click += (s, e) => ResetStats();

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
            AddMetricRow("fps", "Taxa de Quadros (FPS)", v => Theme.Fmt(v, "FPS", 0), 1, false);
            AddMetricRow("gpu_busy_percent", "Uso da GPU", v => Theme.Fmt(v, "%", 0), 1, false);
            AddMetricRow("vram_used_mb", "VRAM Usada", v => Theme.Fmt(v, "MB", 0), 0, false);
            AddMetricRow("power_watts", "Consumo", v => Theme.Fmt(v, "W", 1), 1, false);
        }

        private void SetupTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Mostrar / Ocultar", null, (s, e) => ToggleVisibility());
            menu.Items.Add("Overlay (PgUp / PgDn)", null, (s, e) =>
                SetOverlayVisible(_overlay == null || !_overlay.Visible));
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

            MetricStats fpsStat = _monitor.Stats["fps"];
            string fpsSub = _monitor.FpsAccessDenied
                ? "ETW sem permissão (Admin / Perf Log Users)"
                : string.Format("Mín {0} · Méd {1} · Máx {2}",
                    Theme.Fmt(fpsStat.MinVal, "", 0).Trim(),
                    Theme.Fmt(fpsStat.AvgVal, "", 0).Trim(),
                    Theme.Fmt(fpsStat.MaxVal, "", 0).Trim());
            _fpsCard.SetData(
                Theme.Fmt(snap.Fps, "FPS", 0),
                fpsSub,
                Theme.FpsColor(snap.Fps));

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
                    SetOverlayVisible(true);
                else
                    _overlay.CycleCorner();
            }
            else if (pgDn && !_pgDnDown && !mods)
            {
                if (_overlay.Visible)
                    SetOverlayVisible(false);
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

            if (newGameStarted && resetOnGame)
            {
                _monitor.ResetMinMax();
                _tempChart.Clear();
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
            }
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
}
