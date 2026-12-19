using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OtimizadorWin11
{
    public class ToggleSwitch : Control
    {
        private bool _checked;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(46, 24);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(1, 1, Width - 3, Height - 3);
            int radius = rect.Height;

            using (var path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, radius, radius, 90, 180);
                path.AddArc(rect.Right - radius, rect.Y, radius, radius, 270, 180);
                path.CloseFigure();

                Color trackColor = _checked ? Color.FromArgb(16, 185, 129) : Color.FromArgb(51, 65, 85);
                using (var brush = new SolidBrush(trackColor))
                    e.Graphics.FillPath(brush, path);
            }

            int thumbSize = Height - 6;
            int thumbX = _checked ? Width - thumbSize - 4 : 3;
            using (var thumbBrush = new SolidBrush(Color.White))
                e.Graphics.FillEllipse(thumbBrush, thumbX, 3, thumbSize, thumbSize);
        }
    }

    public class MainForm : Form
    {
        private readonly Color BgNavy = Color.FromArgb(11, 15, 23);
        private readonly Color SidebarBg = Color.FromArgb(13, 18, 28);
        private readonly Color CardBg = Color.FromArgb(20, 27, 40);
        private readonly Color CardHover = Color.FromArgb(27, 36, 52);
        private readonly Color RowBg = Color.FromArgb(22, 30, 44);
        private readonly Color BorderColor = Color.FromArgb(36, 47, 68);
        private readonly Color Emerald = Color.FromArgb(16, 185, 129);
        private readonly Color EmeraldBright = Color.FromArgb(34, 197, 94);
        private readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
        private readonly Color AccentPurple = Color.FromArgb(168, 85, 247);
        private readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
        private readonly Color AccentRed = Color.FromArgb(239, 68, 68);
        private readonly Color TextWhite = Color.FromArgb(248, 250, 252);
        private readonly Color TextMuted = Color.FromArgb(148, 163, 184);

        private HardwareSnapshot _snapshot;
        private List<OptimizationItem> _tweaks;
        private Dictionary<string, List<ToggleSwitch>> _switchMap = new Dictionary<string, List<ToggleSwitch>>();
        private Dictionary<string, List<Label>> _badgeMap = new Dictionary<string, List<Label>>();
        private Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        private Dictionary<string, Panel> _modeCards = new Dictionary<string, Panel>();
        private string _activeMode = "Gamer";

        private Label _lblRamVal;
        private Label _lblProcVal;
        private Label _lblCpuVal;
        private Label _lblCountBadge;
        private Label _lblBottomStatus;
        private Label _lblDefenderStatus;
        private Label _lblGainsCenter;
        private Label _lblGainsList;
        private Panel _gainsCard;
        private int _gainsSweepAngle = 0;
        private Panel _ramBarFill;
        private ProgressBar _progressBar;
        private RichTextBox _logBox;
        private Panel _contentHost;
        private Panel _optShellPanel;
        private Panel _leftListHost;
        private Dictionary<string, Panel> _subLists = new Dictionary<string, Panel>();
        private ListView _procListView;
        private ListView _startupListView;
        private ListView _diskListView;
        private ComboBox _cmbDrives;
        private Label _lblDiskStatus;
        private ProgressBar _diskProgress;
        private Button _btnDiskBack;
        private RichTextBox _diskSummaryBox;
        private string _currentDiskPath = "";
        private ListView _uninstListView;
        private ImageList _uninstIcons;
        private ListView _leftoverListView;
        private Label _lblUninstStatus;
        private bool _isRunning;
        private PerformanceCounter _cpuCounter;
        private System.Windows.Forms.Timer _liveTimer;

        public MainForm()
        {
            Text = "WIN11 OPTIMIZER PRO — Universal Edition (AMD / NVIDIA / Intel)";
            Size = new Size(1340, 840);
            MinimumSize = new Size(1024, 680);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgNavy;
            ForeColor = TextWhite;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            try { _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total"); _cpuCounter.NextValue(); } catch { }

            _tweaks = TweaksRegistry.BuildAllTweaks();
            BuildLayout();
            SwitchPage("Dashboard");
            SelectMode("Gamer");
            RefreshHardwareInfo();
            RefreshAppliedBadges();

            _liveTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _liveTimer.Tick += (s, e) => UpdateLiveMetrics();
            _liveTimer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_liveTimer != null) _liveTimer.Stop();
            base.OnFormClosed(e);
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private Panel CreateRoundedCard(int x, int y, int w, int h, Color bg, Color? borderOverride = null)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = Color.Transparent };
            p.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, p.Width - 1, p.Height - 1);
                using (var path = RoundedRect(rect, 12))
                using (var b = new SolidBrush(bg))
                using (var pen = new Pen(borderOverride ?? BorderColor, 1))
                {
                    e.Graphics.FillPath(b, path);
                    e.Graphics.DrawPath(pen, path);
                }
            };
            return p;
        }

        private void BuildLayout()
        {
            // ==================== LEFT SIDEBAR ====================
            var sidebar = new Panel { Dock = DockStyle.Left, Width = 235, BackColor = SidebarBg };

            var logoBox = new Panel { Dock = DockStyle.Top, Height = 176, BackColor = SidebarBg };
            logoBox.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var arcRect = new Rectangle(74, 14, 86, 86);
                using (var penBg = new Pen(Color.FromArgb(30, 41, 59), 8) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var penFg = new Pen(EmeraldBright, 8) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    e.Graphics.DrawArc(penBg, arcRect, 180, 180);
                    e.Graphics.DrawArc(penFg, arcRect, 180, 140);
                }
                using (var needlePen = new Pen(TextWhite, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    e.Graphics.DrawLine(needlePen, 117, 57, 141, 30);
            };
            var lblBrand = new Label
            {
                Text = "WIN11\nOPTIMIZER\nPRO",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = TextWhite,
                Location = new Point(15, 66),
                Size = new Size(205, 66)
            };
            var lblTag = new Label
            {
                Text = "Mais desempenho.\nMais estabilidade.",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 8f),
                ForeColor = TextMuted,
                Location = new Point(15, 136),
                Size = new Size(205, 32)
            };
            logoBox.Controls.AddRange(new Control[] { lblBrand, lblTag });

            var navFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 465,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(12, 4, 12, 4)
            };

            AddNavButton(navFlow, "Dashboard", "\uE80F", "Dashboard");
            AddNavButton(navFlow, "Processos", "\uE950", "Processos RAM");
            AddNavButton(navFlow, "Energia", "\uE7FC", "Jogos e FPS");
            AddNavButton(navFlow, "Privacidade", "\uE945", "Sistema e Privacidade");
            AddNavButton(navFlow, "Bloatware", "\uE74D", "Apps e Limpeza");
            AddNavButton(navFlow, "Rede", "\uE774", "Rede e Internet");
            AddNavButton(navFlow, "Pontuais", "\uE768", "Acoes Pontuais");
            AddNavButton(navFlow, "Defender", "\uEA18", "Windows Defender");
            AddNavButton(navFlow, "LiveProcs", "\uE9D9", "Processos Ativos");
            AddNavButton(navFlow, "Startup", "\uE7E8", "Inicializacao");
            AddNavButton(navFlow, "DiskAnalyzer", "\uEDA2", "Analisador de Disco");
            AddNavButton(navFlow, "Uninstaller", "\uE74D", "Desinstalador Pro");

            var sideBottom = new Panel { Dock = DockStyle.Bottom, Height = 98, BackColor = SidebarBg };
            sideBottom.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var gp = new GraphicsPath())
                {
                    gp.AddBezier(0, 95, 60, 62, 140, 108, 235, 76);
                    gp.AddLine(235, 98, 0, 98);
                    gp.CloseFigure();
                    using (var br = new SolidBrush(Color.FromArgb(40, 16, 185, 129)))
                        e.Graphics.FillPath(br, gp);
                }
            };
            var statusCard = CreateRoundedCard(14, 10, 207, 56, CardBg);
            var lblReadyIcon = new Label { Text = "\uE73E", Font = new Font("Segoe MDL2 Assets", 12f), ForeColor = EmeraldBright, Location = new Point(12, 18), AutoSize = true };
            var lblReady = new Label { Text = "Sistema Otimizado", Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(42, 10), AutoSize = true };
            var lblReadySub = new Label { Text = "Pronto para usar!", Font = new Font("Segoe UI", 7.8f), ForeColor = TextMuted, Location = new Point(42, 30), AutoSize = true };
            statusCard.Controls.AddRange(new Control[] { lblReadyIcon, lblReady, lblReadySub });
            sideBottom.Controls.Add(statusCard);

            sidebar.Controls.Add(sideBottom);
            sidebar.Controls.Add(navFlow);
            sidebar.Controls.Add(logoBox);

            // ==================== BOTTOM STATUS BAR ====================
            var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = SidebarBg };
            _lblBottomStatus = new Label
            {
                Text = "Pronto para otimizar • Clique em qualquer item para ver detalhes (Bom / Ruim)",
                ForeColor = EmeraldBright,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(18, 9),
                AutoSize = true
            };
            var lblVerRight = new Label
            {
                Text = "Win11 Optimizer Pro v2.0.0",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(bottomBar.Width - 180, 9),
                AutoSize = true
            };
            bottomBar.Controls.AddRange(new Control[] { _lblBottomStatus, lblVerRight });

            // ==================== CONTENT HOST ====================
            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = BgNavy, Padding = new Padding(18, 12, 18, 8) };

            _optShellPanel = BuildOptimizationShell();
            _optShellPanel.Dock = DockStyle.Fill;
            _contentHost.Controls.Add(_optShellPanel);

            _subLists["Dashboard"] = BuildListCard("Otimizacoes Recomendadas", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Take(8));
            _subLists["Processos"] = BuildListCard("Processos & RAM", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Where(t => t.Category == TweakCategory.ProcessesAndRam));
            _subLists["Energia"] = BuildListCard("Jogos, Energia & GPU", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Where(t => t.Category == TweakCategory.PowerAndGpu));
            _subLists["Privacidade"] = BuildListCard("Sistema & Privacidade", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Where(t => t.Category == TweakCategory.PrivacyAndSystem));
            _subLists["Bloatware"] = BuildListCard("Apps & Limpeza", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Where(t => t.Category == TweakCategory.BloatwareAndApps));
            _subLists["Rede"] = BuildListCard("Rede & Latencia", "Clique em qualquer item para ver o que desativa (Bom / Ruim)", _tweaks.Where(t => t.Category == TweakCategory.NetworkAndLatency));
            _subLists["Pontuais"] = BuildListCard("Acoes Pontuais (Execucao Unica / Alternaveis)", "Comandos de limpeza, AppX e planos de energia — nao ficam marcados como permanente", _tweaks.Where(t => t.Category == TweakCategory.OneTimeActions));
            _subLists["Defender"] = BuildDefenderListCard();

            foreach (var sub in _subLists.Values)
            {
                sub.Dock = DockStyle.Fill;
                sub.Visible = false;
                _leftListHost.Controls.Add(sub);
            }

            _pages["LiveProcs"] = BuildLiveProcessesPage();
            _pages["Startup"] = BuildStartupPage();
            _pages["DiskAnalyzer"] = BuildDiskAnalyzerPage();
            _pages["Uninstaller"] = BuildUninstallerPage();

            foreach (var p in _pages.Values)
            {
                p.Dock = DockStyle.Fill;
                p.Visible = false;
                _contentHost.Controls.Add(p);
            }

            Controls.Add(_contentHost);
            Controls.Add(bottomBar);
            Controls.Add(sidebar);
        }

        private Panel BuildOptimizationShell()
        {
            var page = new Panel { BackColor = BgNavy };

            // 1. Hero Banner (Dock Top)
            var heroCard = new Panel { Dock = DockStyle.Top, Height = 116, BackColor = Color.Transparent };
            heroCard.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, heroCard.Width - 1, heroCard.Height - 1);
                using (var path = RoundedRect(rect, 14))
                using (var brush = new LinearGradientBrush(rect, Color.FromArgb(18, 36, 74), Color.FromArgb(16, 22, 34), LinearGradientMode.Horizontal))
                using (var pen = new Pen(BorderColor, 1))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);

                    // Blue Win11 wave artwork on the left
                    e.Graphics.SetClip(path);
                    for (int i = 0; i < 4; i++)
                    {
                        using (var waveBrush = new LinearGradientBrush(
                            new Rectangle(0, 0, 210, 116),
                            Color.FromArgb(90 - i * 15, 59, 130, 246),
                            Color.FromArgb(20, 37, 99, 235),
                            LinearGradientMode.ForwardDiagonal))
                        using (var gp = new GraphicsPath())
                        {
                            gp.AddBezier(-10, 116, 30 + i * 18, 20 + i * 8, 95 + i * 12, 95 - i * 10, 185 - i * 10, -10);
                            gp.AddLine(185, 116, -10, 116);
                            gp.CloseFigure();
                            e.Graphics.FillPath(waveBrush, gp);
                        }
                    }
                    e.Graphics.ResetClip();
                }

                // Windows 11 4-pane blue logo centered vertically on top right
                int wx = 932, wy = 45;
                using (var winBrush = new SolidBrush(Color.FromArgb(56, 189, 248)))
                {
                    e.Graphics.FillRectangle(winBrush, wx, wy, 11, 11);
                    e.Graphics.FillRectangle(winBrush, wx + 13, wy, 11, 11);
                    e.Graphics.FillRectangle(winBrush, wx, wy + 13, 11, 11);
                    e.Graphics.FillRectangle(winBrush, wx + 13, wy + 13, 11, 11);
                }
            };

            var lblWelcome = new Label { Text = "Bem-vindo ao\nWin11 Optimizer Pro!", Font = new Font("Segoe UI", 14.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(188, 14), Size = new Size(265, 54), BackColor = Color.Transparent };
            var lblWelcomeSub = new Label { Text = "Otimize seu Windows 11 de forma\nfacil, rapida e segura.", Font = new Font("Segoe UI", 8.5f), ForeColor = TextMuted, Location = new Point(188, 70), Size = new Size(265, 34), BackColor = Color.Transparent };
            var lblWin11 = new Label { Text = "Windows 11\n64 bits", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(962, 42), AutoSize = true, BackColor = Color.Transparent };

            // 3 Telemetry Cards inside Hero
            var ramCard = CreateRoundedCard(462, 18, 178, 80, Color.FromArgb(15, 21, 33));
            var icoRam = new Label { Text = "\uE950", Font = new Font("Segoe MDL2 Assets", 16f), ForeColor = EmeraldBright, Location = new Point(12, 16), AutoSize = true };
            var lblRamT = new Label { Text = "Memoria RAM", Font = new Font("Segoe UI", 8f), ForeColor = TextMuted, Location = new Point(44, 12), AutoSize = true };
            _lblRamVal = new Label { Text = "-- / -- GB", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(44, 30), AutoSize = true };
            var ramTrack = new Panel { Location = new Point(14, 62), Size = new Size(150, 5), BackColor = Color.FromArgb(30, 41, 59) };
            _ramBarFill = new Panel { Location = new Point(0, 0), Size = new Size(45, 5), BackColor = EmeraldBright };
            ramTrack.Controls.Add(_ramBarFill);
            ramCard.Controls.AddRange(new Control[] { icoRam, lblRamT, _lblRamVal, ramTrack });

            var procCard = CreateRoundedCard(648, 18, 140, 80, Color.FromArgb(15, 21, 33));
            var icoProc = new Label { Text = "\uE9D9", Font = new Font("Segoe MDL2 Assets", 16f), ForeColor = AccentPurple, Location = new Point(12, 16), AutoSize = true };
            var lblProcT = new Label { Text = "Processos", Font = new Font("Segoe UI", 8f), ForeColor = TextMuted, Location = new Point(44, 12), AutoSize = true };
            _lblProcVal = new Label { Text = "--", Font = new Font("Segoe UI", 14.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(44, 32), AutoSize = true };
            procCard.Controls.AddRange(new Control[] { icoProc, lblProcT, _lblProcVal });

            var cpuCard = CreateRoundedCard(796, 18, 122, 80, Color.FromArgb(15, 21, 33));
            var icoCpu = new Label { Text = "\uE950", Font = new Font("Segoe MDL2 Assets", 15f), ForeColor = AccentAmber, Location = new Point(10, 16), AutoSize = true };
            var lblCpuT = new Label { Text = "CPU", Font = new Font("Segoe UI", 8f), ForeColor = TextMuted, Location = new Point(40, 12), AutoSize = true };
            _lblCpuVal = new Label { Text = "12%", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(40, 32), AutoSize = true };
            cpuCard.Controls.AddRange(new Control[] { icoCpu, lblCpuT, _lblCpuVal });

            heroCard.Controls.AddRange(new Control[] { lblWelcome, lblWelcomeSub, lblWin11, ramCard, procCard, cpuCard });

            // 2. Action & Mode Row (Responsive 4-column TableLayoutPanel)
            var modeRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 76,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 6),
                BackColor = Color.Transparent
            };
            for (int c = 0; c < 4; c++)
                modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            var btnOptimize = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Cursor = Cursors.Hand, BackColor = Color.Transparent };
            btnOptimize.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, btnOptimize.Width - 1, btnOptimize.Height - 1);
                using (var path = RoundedRect(rect, 12))
                using (var brush = new LinearGradientBrush(rect, Color.FromArgb(34, 197, 94), Color.FromArgb(16, 185, 129), LinearGradientMode.Horizontal))
                {
                    e.Graphics.FillPath(brush, path);
                }
            };
            var icoBolt = new Label { Text = "\uE945", Font = new Font("Segoe MDL2 Assets", 18f), ForeColor = Color.White, Location = new Point(14, 16), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblOptBtnT = new Label { Text = "Otimizar Agora", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = Color.White, Location = new Point(48, 10), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblOptBtnS = new Label { Text = "Aplicar recomendacoes", Font = new Font("Segoe UI", 7.8f), ForeColor = Color.FromArgb(220, 252, 231), Location = new Point(50, 34), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            EventHandler runClick = async (s, e) => await RunSelectedTweaksAsync();
            btnOptimize.Click += runClick;
            icoBolt.Click += runClick;
            lblOptBtnT.Click += runClick;
            lblOptBtnS.Click += runClick;
            btnOptimize.Controls.AddRange(new Control[] { icoBolt, lblOptBtnT, lblOptBtnS });

            modeRow.Controls.Add(btnOptimize, 0, 0);
            modeRow.Controls.Add(CreateResponsiveModeCard("Gamer", "\uE7FC", "Modo Gamer", "Maximo Desempenho", AccentBlue), 1, 0);
            modeRow.Controls.Add(CreateResponsiveModeCard("Equilibrio", "\uE945", "Modo Equilibrio", "Desempenho e Economia", AccentBlue), 2, 0);
            modeRow.Controls.Add(CreateResponsiveModeCard("Extremo", "\uEC0A", "Modo Extremo", "Menor Consumo / Procs", EmeraldBright), 3, 0);

            // 3. Main Body Split (Left 68% ListHost, Right 32% Gains + Tips/Log)
            var bodySplit = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            bodySplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68f));
            bodySplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));

            _leftListHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 10, 0), BackColor = Color.Transparent };

            var rightCol = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0, 4, 0, 0),
                BackColor = Color.Transparent
            };
            rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 49f));
            rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 51f));

            _gainsCard = CreateRoundedCard(0, 0, 318, 250, CardBg);
            _gainsCard.Dock = DockStyle.Fill;
            _gainsCard.Margin = new Padding(0, 0, 0, 8);
            var lblGains = new Label { Text = "Ganhos Esperados", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(18, 12), AutoSize = true };
            _gainsCard.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int cx = Math.Max(40, (_gainsCard.Width - 140) / 2);
                var arcRect = new Rectangle(cx, 44, 140, 140);
                using (var penBg = new Pen(Color.FromArgb(30, 41, 59), 12) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var penFg = new Pen(EmeraldBright, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    e.Graphics.DrawArc(penBg, arcRect, 160, 220);
                    if (_gainsSweepAngle > 0)
                        e.Graphics.DrawArc(penFg, arcRect, 160, _gainsSweepAngle);
                }
            };
            _lblGainsCenter = new Label { Text = "0 procs\n0 MB\nestimados", TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(16, 76), Size = new Size(280, 68), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            _lblGainsList = new Label { Text = "✓  0 MB de RAM estimada\n✓  0 processos a menos\n✓  0 ajustes ativos", Font = new Font("Segoe UI", 8.8f), ForeColor = EmeraldBright, Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(18, 0, 8, 8) };
            _gainsCard.Controls.AddRange(new Control[] { lblGains, _lblGainsCenter, _lblGainsList });

            var tipsCard = CreateRoundedCard(0, 0, 318, 253, CardBg);
            tipsCard.Dock = DockStyle.Fill;
            var lblTips = new Label { Text = "Dicas Rapidas & Log", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(16, 12), AutoSize = true };

            var tipsBtnBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 6, 8, 4), BackColor = Color.Transparent };
            var lblTipsSpacer = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };

            var btnFreeRam = CreateButton("Liberar RAM", Emerald, Color.White, new Size(90, 28));
            btnFreeRam.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnFreeRam.Click += (s, e) => { TweaksRegistry.FreeRamNow(Log); RefreshHardwareInfo(); };

            var btnExport = CreateButton("Exportar TXT", AccentBlue, Color.White, new Size(92, 28));
            btnExport.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnExport.Click += (s, e) => ExportReportTxt();

            var btnReboot = CreateButton("Reiniciar PC", AccentRed, Color.White, new Size(88, 28));
            btnReboot.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnReboot.Click += (s, e) =>
            {
                if (MessageBox.Show("Reiniciar o PC agora?", "Reiniciar", MessageBoxButtons.YesNo) == DialogResult.Yes)
                    Process.Start("shutdown", "/r /t 3");
            };
            tipsBtnBar.Controls.AddRange(new Control[] { btnFreeRam, btnExport, btnReboot });

            _progressBar = new ProgressBar { Dock = DockStyle.Top, Height = 5, Style = ProgressBarStyle.Continuous };
            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(12, 16, 24),
                ForeColor = TextWhite,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 8f),
                ReadOnly = true
            };

            var logPad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 12), BackColor = Color.Transparent };
            logPad.Controls.Add(_logBox);
            logPad.Controls.Add(_progressBar);

            tipsCard.Controls.Add(logPad);
            tipsCard.Controls.Add(tipsBtnBar);
            tipsCard.Controls.Add(lblTipsSpacer);
            tipsCard.Controls.Add(lblTips);

            rightCol.Controls.Add(_gainsCard, 0, 0);
            rightCol.Controls.Add(tipsCard, 0, 1);

            bodySplit.Controls.Add(_leftListHost, 0, 0);
            bodySplit.Controls.Add(rightCol, 1, 0);

            page.Controls.Add(bodySplit);
            page.Controls.Add(modeRow);
            page.Controls.Add(heroCard);
            return page;
        }

        private Panel CreateResponsiveModeCard(string key, string iconGlyph, string title, string sub, Color accent)
        {
            var card = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 4, 0), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            card.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                bool active = (_activeMode == key);
                var rect = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
                using (var path = RoundedRect(rect, 12))
                using (var b = new SolidBrush(active ? CardHover : CardBg))
                using (var pen = new Pen(active ? accent : BorderColor, active ? 2 : 1))
                {
                    e.Graphics.FillPath(b, path);
                    e.Graphics.DrawPath(pen, path);
                }
            };

            var ico = new Label { Text = iconGlyph, Font = new Font("Segoe MDL2 Assets", 15f), ForeColor = accent, Location = new Point(12, 17), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblT = new Label { Text = title, Font = new Font("Segoe UI", 9.2f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(44, 10), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblS = new Label { Text = sub, Font = new Font("Segoe UI", 7.6f), ForeColor = TextMuted, Location = new Point(44, 32), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };

            EventHandler click = (s, e) => SelectMode(key);
            card.Click += click; ico.Click += click; lblT.Click += click; lblS.Click += click;

            card.Controls.AddRange(new Control[] { ico, lblT, lblS });
            _modeCards[key] = card;
            return card;
        }

        private void AddModeCard(Panel parent, string key, string iconGlyph, string title, string sub, int x, int y, Color accent)
        {
            var card = new Panel { Location = new Point(x, y), Size = new Size(246, 64), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            card.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                bool active = (_activeMode == key);
                var rect = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
                using (var path = RoundedRect(rect, 12))
                using (var b = new SolidBrush(active ? CardHover : CardBg))
                using (var pen = new Pen(active ? accent : BorderColor, active ? 2 : 1))
                {
                    e.Graphics.FillPath(b, path);
                    e.Graphics.DrawPath(pen, path);
                }
            };

            var ico = new Label { Text = iconGlyph, Font = new Font("Segoe MDL2 Assets", 16f), ForeColor = accent, Location = new Point(14, 18), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblT = new Label { Text = title, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(48, 12), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblS = new Label { Text = sub, Font = new Font("Segoe UI", 7.8f), ForeColor = TextMuted, Location = new Point(48, 34), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            var lblArrow = new Label { Text = ">", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(220, 20), AutoSize = true, BackColor = Color.Transparent, Cursor = Cursors.Hand };

            EventHandler click = (s, e) => SelectMode(key);
            card.Click += click; ico.Click += click; lblT.Click += click; lblS.Click += click; lblArrow.Click += click;

            card.Controls.AddRange(new Control[] { ico, lblT, lblS, lblArrow });
            _modeCards[key] = card;
            parent.Controls.Add(card);
        }

        private void SyncSwitches(string id, bool val)
        {
            if (!_switchMap.ContainsKey(id)) return;
            foreach (var s in _switchMap[id])
            {
                if (s.Checked != val) s.Checked = val;
            }
        }

        private void SelectMode(string mode)
        {
            _activeMode = mode;
            foreach (var kv in _modeCards) kv.Value.Invalidate();

            foreach (var item in _tweaks)
            {
                bool check = false;
                if (mode == "Gamer") check = item.IsRecommended;
                else if (mode == "Equilibrio") check = item.IsRecommended && item.Id != "svc_legacy" && item.Id != "svc_wsearch";
                else if (mode == "Extremo") check = item.Id != "power_plan_balanced";

                item.IsSelected = check;
                SyncSwitches(item.Id, check);
            }
            UpdateSelectedCount();
            Log("INFO", "Modo selecionado: " + mode);
        }

        private static void GetEstimatedImpact(string id, out int procs, out int ramMb)
        {
            switch (id)
            {
                case "svchost_group": procs = 45; ramMb = 80; break;
                case "svc_telemetry": procs = 12; ramMb = 120; break;
                case "svc_sysmain": procs = 1; ramMb = 500; break;
                case "drv_ndu": procs = 1; ramMb = 100; break;
                case "svc_legacy": procs = 14; ramMb = 110; break;
                case "svc_spooler": procs = 2; ramMb = 25; break;
                case "svc_wifi_bt": procs = 4; ramMb = 35; break;
                case "svc_wsearch": procs = 2; ramMb = 140; break;
                case "mem_compression_off": procs = 0; ramMb = 250; break;
                case "svc_deep_user": procs = 10; ramMb = 90; break;
                case "svc_network_discovery": procs = 7; ramMb = 55; break;
                case "ui_widgets_copilot_ai": procs = 5; ramMb = 320; break;
                case "browsers_bg": procs = 6; ramMb = 350; break;
                case "uwp_background": procs = 4; ramMb = 120; break;
                case "gamedvr_off": procs = 2; ramMb = 80; break;
                case "delivery_opt_off": procs = 1; ramMb = 70; break;
                case "visual_transparency_off": procs = 0; ramMb = 90; break;
                case "appx_bloat": procs = 4; ramMb = 150; break;
                case "remove_onedrive": procs = 2; ramMb = 140; break;
                case "disable_hvci": procs = 2; ramMb = 300; break;
                case "disable_defender": procs = 3; ramMb = 360; break;
                default: procs = 0; ramMb = 10; break;
            }
        }

        private void UpdateSelectedCount()
        {
            if (_lblCountBadge == null) return;
            int count = 0;
            int estProcs = 0;
            int estRamMb = 0;

            foreach (var t in _tweaks)
            {
                if (t.IsSelected)
                {
                    count++;
                    int p, r;
                    GetEstimatedImpact(t.Id, out p, out r);
                    estProcs += p;
                    estRamMb += r;
                }
            }

            _lblCountBadge.Text = string.Format("{0} de {1} opcoes selecionadas", count, _tweaks.Count);

            if (_gainsCard != null && _lblGainsCenter != null && _lblGainsList != null)
            {
                _gainsSweepAngle = _tweaks.Count > 0 ? (int)Math.Round(220.0 * count / _tweaks.Count) : 0;
                string ramStr = estRamMb >= 1000
                    ? string.Format("-{0:0.0} GB", estRamMb / 1024.0)
                    : string.Format("-{0} MB", estRamMb);

                _lblGainsCenter.Text = string.Format("-{0} procs\n{1}\nRAM estimada", estProcs, ramStr);
                _lblGainsList.Text = string.Format("✓  {0} de RAM liberada\n✓  ~{1} processos a menos\n✓  {2} de {3} ajustes ativos",
                    ramStr.Replace("-", ""), estProcs, count, _tweaks.Count);
                _gainsCard.Invalidate();
            }
        }

        private Panel BuildListCard(string headerTitle, string subTitle, IEnumerable<OptimizationItem> items)
        {
            var container = CreateRoundedCard(0, 0, 725, 515, CardBg);
            var icoH = new Label { Text = "\uE945", Font = new Font("Segoe MDL2 Assets", 13f), ForeColor = EmeraldBright, Location = new Point(16, 15), AutoSize = true };
            var lblH = new Label { Text = headerTitle, Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(44, 12), AutoSize = true };
            var lblSub = new Label { Text = subTitle, Font = new Font("Segoe UI", 8f), ForeColor = TextMuted, Location = new Point(46, 34), AutoSize = true };

            if (headerTitle == "Otimizacoes Recomendadas")
            {
                _lblCountBadge = new Label { Text = "0 de 0 opcoes selecionadas", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = EmeraldBright, Location = new Point(425, 18), AutoSize = true };
                container.Controls.Add(_lblCountBadge);
            }

            var btnClearAll = CreateButton("Desmarcar Tudo", Color.FromArgb(30, 41, 59), TextMuted, new Size(112, 26));
            btnClearAll.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnClearAll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClearAll.Location = new Point(container.Width - 128, 14);
            btnClearAll.Click += (s, e) => SelectMode("Limpar");
            container.Controls.Add(btnClearAll);

            if (headerTitle == "Otimizacoes Recomendadas" && _lblCountBadge != null)
            {
                _lblCountBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _lblCountBadge.Location = new Point(container.Width - 310, 18);
            }

            var flow = new FlowLayoutPanel
            {
                Location = new Point(14, 60),
                Size = new Size(container.Width - 28, container.Height - 72),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            foreach (var item in items)
                flow.Controls.Add(CreateDashboardRow(item, 676));

            flow.SizeChanged += (s, e) =>
            {
                int w = Math.Max(420, flow.ClientSize.Width - 22);
                foreach (Control c in flow.Controls)
                {
                    if (c is Panel) c.Width = w;
                }
            };

            container.Controls.AddRange(new Control[] { icoH, lblH, lblSub, flow });
            return container;
        }

        private Panel CreateDashboardRow(OptimizationItem item, int width = 676)
        {
            var row = new Panel { Width = width, Height = 54, BackColor = RowBg, Margin = new Padding(0, 0, 0, 6), Cursor = Cursors.Hand };
            var sw = new ToggleSwitch { Checked = item.IsSelected, Location = new Point(12, 15) };
            sw.CheckedChanged += (s, e) =>
            {
                item.IsSelected = sw.Checked;
                SyncSwitches(item.Id, sw.Checked);
                if (sw.Checked && item.Id == "power_plan_ultimate")
                    SyncSwitches("power_plan_balanced", false);
                else if (sw.Checked && item.Id == "power_plan_balanced")
                    SyncSwitches("power_plan_ultimate", false);
                UpdateSelectedCount();
            };

            var ico = new Label
            {
                Text = item.IsExtreme ? "\uE7BA" : "\uE713",
                Font = new Font("Segoe MDL2 Assets", 13f),
                ForeColor = item.IsExtreme ? AccentAmber : EmeraldBright,
                Location = new Point(66, 16),
                AutoSize = true,
                Cursor = Cursors.Hand
            };

            int textWidth = width - 210;
            var lblT = new Label { Text = item.Title, Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(98, 7), Size = new Size(textWidth, 19), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Cursor = Cursors.Hand };
            var lblD = new Label { Text = item.Description, Font = new Font("Segoe UI", 7.8f), ForeColor = TextMuted, Location = new Point(98, 28), Size = new Size(textWidth, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Cursor = Cursors.Hand };

            var lblBadge = new Label
            {
                Text = item.IsExtreme ? "Extremo" : (item.IsRecommended ? "Recomendado" : "Opcional"),
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                ForeColor = item.IsExtreme ? AccentAmber : (item.IsRecommended ? EmeraldBright : TextMuted),
                Location = new Point(width - 102, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AutoSize = true,
                Cursor = Cursors.Hand
            };

            EventHandler openDetails = (s, e) => OpenTweakDetail(item, sw);
            row.Click += openDetails; ico.Click += openDetails; lblT.Click += openDetails; lblD.Click += openDetails; lblBadge.Click += openDetails;

            if (!_switchMap.ContainsKey(item.Id)) _switchMap[item.Id] = new List<ToggleSwitch>();
            _switchMap[item.Id].Add(sw);
            if (!_badgeMap.ContainsKey(item.Id)) _badgeMap[item.Id] = new List<Label>();
            _badgeMap[item.Id].Add(lblBadge);

            row.Controls.AddRange(new Control[] { sw, ico, lblT, lblD, lblBadge });
            return row;
        }

        private void RefreshAppliedBadges()
        {
            foreach (var item in _tweaks)
            {
                bool applied = item.IsApplied != null && item.IsApplied();
                if (!_badgeMap.ContainsKey(item.Id)) continue;
                foreach (var lbl in _badgeMap[item.Id])
                {
                    if (applied)
                    {
                        lbl.Text = "✓ Aplicado";
                        lbl.ForeColor = EmeraldBright;
                    }
                    else
                    {
                        lbl.Text = item.IsExtreme ? "Extremo" : (item.IsRecommended ? "Recomendado" : "Opcional");
                        lbl.ForeColor = item.IsExtreme ? AccentAmber : (item.IsRecommended ? TextMuted : TextMuted);
                    }
                }
            }
        }

        private void OpenTweakDetail(OptimizationItem item, ToggleSwitch sw)
        {
            using (var dlg = new DetailDialog(item, Log))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (dlg.WasReverted)
                    {
                        RefreshAppliedBadges();
                        RefreshHardwareInfo();
                    }
                    else
                    {
                        sw.Checked = dlg.IsSelectedResult;
                    }
                }
            }
        }

        private Panel BuildDefenderListCard()
        {
            var container = CreateRoundedCard(0, 0, 725, 515, CardBg);

            _lblDefenderStatus = new Label { Text = "Verificando status...", Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = AccentAmber, Location = new Point(16, 14), AutoSize = true };
            var lblInfo = new Label
            {
                Text = "No Windows 11, desligue manualmente a 'Protecao contra Violacao' antes de aplicar o bloqueio.\nClique no botao 1, desative as 4 chaves na tela que abrir, e depois clique no botao 2.",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.2f),
                Location = new Point(16, 40),
                Size = new Size(690, 36)
            };

            var btnOpenSec = CreateButton("1. Abrir Seguranca", AccentBlue, Color.White, new Size(185, 32));
            btnOpenSec.Location = new Point(16, 84);
            btnOpenSec.Click += (s, e) =>
            {
                try { Process.Start("windowsdefender://threatsettings/"); }
                catch { Process.Start("ms-settings:windowsdefender"); }
            };

            var btnDisableNow = CreateButton("2. Desativar Defender", AccentRed, Color.White, new Size(185, 32));
            btnDisableNow.Location = new Point(212, 84);
            btnDisableNow.Click += (s, e) =>
            {
                RefreshHardwareInfo();
                TweaksRegistry.DisableWindowsDefender(Log, _snapshot);
                RefreshHardwareInfo();
            };

            var btnEnableNow = CreateButton("Reativar Defender", BorderColor, EmeraldBright, new Size(160, 32));
            btnEnableNow.Location = new Point(408, 84);
            btnEnableNow.Click += (s, e) =>
            {
                TweaksRegistry.EnableWindowsDefender(Log);
                RefreshHardwareInfo();
            };

            var flow = new FlowLayoutPanel
            {
                Location = new Point(14, 128),
                Size = new Size(700, 376),
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            foreach (var item in _tweaks.Where(t => t.Category == TweakCategory.WindowsDefender))
                flow.Controls.Add(CreateDashboardRow(item, 676));

            container.Controls.AddRange(new Control[] { _lblDefenderStatus, lblInfo, btnOpenSec, btnDisableNow, btnEnableNow, flow });
            return container;
        }

        private Panel BuildLiveProcessesPage()
        {
            var page = new Panel { BackColor = BgNavy };
            var top = new Panel { Dock = DockStyle.Top, Height = 44 };
            var lbl = new Label { Text = "Top 25 Processos consumindo mais RAM", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(0, 10), AutoSize = true };
            var btnRef = CreateButton("Atualizar", CardBg, TextWhite, new Size(110, 30));
            btnRef.Location = new Point(340, 6);
            btnRef.Click += (s, e) => RefreshLiveProcesses();

            var btnKill = CreateButton("Encerrar Selecionado", AccentRed, Color.White, new Size(155, 30));
            btnKill.Location = new Point(460, 6);
            btnKill.Click += (s, e) =>
            {
                if (_procListView.SelectedItems.Count == 0) return;
                int pid = int.Parse(_procListView.SelectedItems[0].SubItems[1].Text);
                string name = _procListView.SelectedItems[0].Text;
                try
                {
                    Process.GetProcessById(pid).Kill();
                    Log("OK", "Encerrado: " + name);
                    RefreshLiveProcesses();
                    RefreshHardwareInfo();
                }
                catch (Exception ex) { Log("ERRO", ex.Message); }
            };
            top.Controls.AddRange(new Control[] { lbl, btnRef, btnKill });

            _procListView = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, BackColor = CardBg, ForeColor = TextWhite, BorderStyle = BorderStyle.None };
            _procListView.Columns.Add("Processo", 360);
            _procListView.Columns.Add("PID", 110);
            _procListView.Columns.Add("RAM (MB)", 160);

            page.Controls.Add(_procListView);
            page.Controls.Add(top);
            return page;
        }

        private void RefreshLiveProcesses()
        {
            if (_procListView == null) return;
            _procListView.Items.Clear();
            foreach (var p in Process.GetProcesses().OrderByDescending(p => { try { return p.WorkingSet64; } catch { return 0; } }).Take(25))
            {
                try
                {
                    double mb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1);
                    var item = new ListViewItem(p.ProcessName);
                    item.SubItems.Add(p.Id.ToString());
                    item.SubItems.Add(mb.ToString("N1") + " MB");
                    _procListView.Items.Add(item);
                }
                catch { }
            }
        }

        private Panel BuildStartupPage()
        {
            var page = new Panel { BackColor = BgNavy };
            var top = new Panel { Dock = DockStyle.Top, Height = 44 };
            var lbl = new Label { Text = "Programas na Inicializacao do Windows (Run)", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(0, 10), AutoSize = true };
            var btnRem = CreateButton("Remover Selecionado", AccentRed, Color.White, new Size(165, 30));
            btnRem.Location = new Point(400, 6);
            btnRem.Click += (s, e) =>
            {
                if (_startupListView.SelectedItems.Count == 0) return;
                var sel = _startupListView.SelectedItems[0];
                string hive = sel.SubItems[1].Text;
                string name = sel.Text;
                try
                {
                    var root = hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                    using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (key != null) key.DeleteValue(name, false);
                    }
                    Log("OK", "Removido da inicializacao: " + name);
                    RefreshStartupItems();
                }
                catch (Exception ex) { Log("ERRO", ex.Message); }
            };
            top.Controls.AddRange(new Control[] { lbl, btnRem });

            _startupListView = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, BackColor = CardBg, ForeColor = TextWhite, BorderStyle = BorderStyle.None };
            _startupListView.Columns.Add("Nome", 260);
            _startupListView.Columns.Add("Local", 80);
            _startupListView.Columns.Add("Comando", 640);

            page.Controls.Add(_startupListView);
            page.Controls.Add(top);
            return page;
        }

        private void RefreshStartupItems()
        {
            if (_startupListView == null) return;
            _startupListView.Items.Clear();
            ReadRunKey(Registry.CurrentUser, "HKCU");
            ReadRunKey(Registry.LocalMachine, "HKLM");
        }

        private Panel BuildUninstallerPage()
        {
            var page = new Panel { BackColor = BgNavy };
            var top = new Panel { Dock = DockStyle.Top, Height = 52 };
            var lbl = new Label { Text = "Desinstalador Pro (Estilo Revo: Desinstala + Busca Sobras de Arquivos e Registro)", Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(0, 14), AutoSize = true };

            var btnRefresh = CreateButton("Atualizar", CardBg, TextWhite, new Size(90, 30));
            btnRefresh.Location = new Point(620, 10);
            btnRefresh.Click += (s, e) => RefreshInstalledApps();

            var btnUninst = CreateButton("Desinstalar + Buscar Sobras", AccentRed, Color.White, new Size(205, 30));
            btnUninst.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnUninst.Location = new Point(718, 10);
            btnUninst.Click += async (s, e) => await RunUninstallerAndScanAsync(runUninstaller: true);

            var btnScanOnly = CreateButton("So Buscar Sobras", AccentBlue, Color.White, new Size(135, 30));
            btnScanOnly.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnScanOnly.Location = new Point(930, 10);
            btnScanOnly.Click += async (s, e) => await RunUninstallerAndScanAsync(runUninstaller: false);

            top.Controls.AddRange(new Control[] { lbl, btnRefresh, btnUninst, btnScanOnly });

            _lblUninstStatus = new Label { Text = "Selecione um programa abaixo para desinstalar ou buscar sobras profundas.", Font = new Font("Segoe UI", 8.5f), ForeColor = TextMuted, Dock = DockStyle.Top, Height = 24 };

            _uninstIcons = new ImageList { ImageSize = new Size(20, 20), ColorDepth = ColorDepth.Depth32Bit };
            _uninstListView = new ListView
            {
                Dock = DockStyle.Top,
                Height = 310,
                View = View.Details,
                FullRowSelect = true,
                SmallImageList = _uninstIcons,
                BackColor = CardBg,
                ForeColor = TextWhite,
                BorderStyle = BorderStyle.None
            };
            _uninstListView.Columns.Add("Programa", 380);
            _uninstListView.Columns.Add("Publicado por", 270);
            _uninstListView.Columns.Add("Versao", 140);
            _uninstListView.Columns.Add("Tamanho", 130);

            var midBar = new Panel { Dock = DockStyle.Top, Height = 42 };
            var lblLeft = new Label { Text = "Sobras Encontradas (Arquivos, Pastas e Chaves de Registro):", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = AccentAmber, Location = new Point(0, 11), AutoSize = true };
            var btnDelLeft = CreateButton("Apagar Sobras Selecionadas", AccentRed, Color.White, new Size(210, 30));
            btnDelLeft.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnDelLeft.Location = new Point(850, 6);
            btnDelLeft.Click += (s, e) => DeleteSelectedLeftovers();
            midBar.Controls.AddRange(new Control[] { lblLeft, btnDelLeft });

            _leftoverListView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                BackColor = Color.FromArgb(16, 21, 31),
                ForeColor = TextWhite,
                BorderStyle = BorderStyle.None
            };
            _leftoverListView.Columns.Add("Tipo", 110);
            _leftoverListView.Columns.Add("Caminho / Chave", 680);
            _leftoverListView.Columns.Add("Detalhe", 260);

            page.Controls.Add(_leftoverListView);
            page.Controls.Add(midBar);
            page.Controls.Add(_uninstListView);
            page.Controls.Add(_lblUninstStatus);
            page.Controls.Add(top);
            return page;
        }

        private void RefreshInstalledApps()
        {
            if (_uninstListView == null) return;
            _uninstListView.Items.Clear();
            _uninstIcons.Images.Clear();
            _uninstIcons.Images.Add("default", SystemIcons.Application);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roots = new[]
            {
                Tuple.Create(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                Tuple.Create(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
                Tuple.Create(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
            };

            var rows = new List<Tuple<string, string, string, long, string, string>>();
            foreach (var r in roots)
            {
                try
                {
                    using (var key = r.Item1.OpenSubKey(r.Item2))
                    {
                        if (key == null) continue;
                        foreach (var sub in key.GetSubKeyNames())
                        {
                            try
                            {
                                using (var sk = key.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    string name = (sk.GetValue("DisplayName") ?? "").ToString().Trim();
                                    string uninst = (sk.GetValue("UninstallString") ?? "").ToString().Trim();
                                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(uninst) || seen.Contains(name)) continue;
                                    seen.Add(name);
                                    string pub = (sk.GetValue("Publisher") ?? "").ToString().Trim();
                                    string ver = (sk.GetValue("DisplayVersion") ?? "").ToString().Trim();
                                    string iconPath = (sk.GetValue("DisplayIcon") ?? "").ToString().Trim();
                                    if (string.IsNullOrEmpty(iconPath))
                                    {
                                        string instLoc = (sk.GetValue("InstallLocation") ?? "").ToString().Trim().Trim('"');
                                        if (!string.IsNullOrEmpty(instLoc) && System.IO.Directory.Exists(instLoc))
                                        {
                                            try
                                            {
                                                var firstExe = System.IO.Directory.EnumerateFiles(instLoc, "*.exe").FirstOrDefault();
                                                if (firstExe != null) iconPath = firstExe;
                                            }
                                            catch { }
                                        }
                                    }
                                    long sizeKb = 0;
                                    object estObj = sk.GetValue("EstimatedSize");
                                    if (estObj != null) long.TryParse(estObj.ToString(), out sizeKb);
                                    rows.Add(Tuple.Create(name, pub, ver, sizeKb, uninst, iconPath));
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            foreach (var row in rows.OrderBy(x => x.Item1))
            {
                string iconKey = "default";
                if (!string.IsNullOrEmpty(row.Item6))
                {
                    try
                    {
                        string cleanPath = row.Item6.Split(',')[0].Trim('"', ' ');
                        if (System.IO.File.Exists(cleanPath))
                        {
                            var ico = Icon.ExtractAssociatedIcon(cleanPath);
                            if (ico != null)
                            {
                                iconKey = row.Item1;
                                _uninstIcons.Images.Add(iconKey, ico);
                            }
                        }
                    }
                    catch { }
                }

                string sizeStr = row.Item4 > 0 ? FormatBytes(row.Item4 * 1024L) : "--";
                var lvi = new ListViewItem(row.Item1, iconKey) { Tag = row.Item5 };
                lvi.SubItems.Add(string.IsNullOrEmpty(row.Item2) ? "--" : row.Item2);
                lvi.SubItems.Add(string.IsNullOrEmpty(row.Item3) ? "--" : row.Item3);
                lvi.SubItems.Add(sizeStr);
                _uninstListView.Items.Add(lvi);
            }
            _lblUninstStatus.Text = string.Format("{0} programas instalados encontrados.", rows.Count);
        }

        private async Task RunUninstallerAndScanAsync(bool runUninstaller)
        {
            if (_uninstListView.SelectedItems.Count == 0)
            {
                MessageBox.Show("Selecione um programa na lista.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var sel = _uninstListView.SelectedItems[0];
            string appName = sel.Text;
            string publisher = sel.SubItems[1].Text;
            string uninstCmd = (sel.Tag ?? "").ToString();

            if (runUninstaller)
            {
                _lblUninstStatus.Text = "Executando desinstalador de " + appName + "...";
                _lblUninstStatus.ForeColor = AccentAmber;
                await Task.Run(() =>
                {
                    try
                    {
                        var psi = new ProcessStartInfo("cmd.exe", "/c " + uninstCmd) { UseShellExecute = true };
                        using (var p = Process.Start(psi))
                        {
                            if (p != null) p.WaitForExit();
                        }
                    }
                    catch (Exception ex) { Log("AVISO", "Desinstalador: " + ex.Message); }
                });
            }

            _lblUninstStatus.Text = "Varrendo arquivos, pastas e registro em busca de sobras de '" + appName + "'...";
            _lblUninstStatus.ForeColor = AccentAmber;
            _leftoverListView.Items.Clear();

            var term = appName.Split(new[] { ' ', '-', '(' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? appName;
            if (term.Length < 3) term = appName;

            var leftovers = await Task.Run(() =>
            {
                var found = new List<Tuple<string, string, string>>();

                // 1. Folders & Files scan
                var roots = new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs")
                };

                foreach (var r in roots.Distinct())
                {
                    if (string.IsNullOrEmpty(r) || !System.IO.Directory.Exists(r)) continue;
                    try
                    {
                        foreach (var d in System.IO.Directory.GetDirectories(r))
                        {
                            string dn = System.IO.Path.GetFileName(d);
                            if (dn.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (!string.IsNullOrEmpty(publisher) && publisher.Length >= 4 && dn.IndexOf(publisher.Split(' ')[0], StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                found.Add(Tuple.Create("Pasta", d, "Pasta residual"));
                            }
                        }
                    }
                    catch { }
                }

                // 2. Registry scan (Software, MuiCache, Compatibility Assistant, FeatureUsage, Run)
                var regPaths = new[]
                {
                    Tuple.Create(Registry.CurrentUser, @"Software"),
                    Tuple.Create(Registry.LocalMachine, @"SOFTWARE"),
                    Tuple.Create(Registry.LocalMachine, @"SOFTWARE\WOW6432Node")
                };
                foreach (var rp in regPaths)
                {
                    try
                    {
                        using (var k = rp.Item1.OpenSubKey(rp.Item2))
                        {
                            if (k == null) continue;
                            foreach (var sub in k.GetSubKeyNames())
                            {
                                if (sub.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    string hive = rp.Item1 == Registry.CurrentUser ? "HKCU" : "HKLM";
                                    found.Add(Tuple.Create("RegChave", hive + "\\" + rp.Item2 + "\\" + sub, "Chave de configuracao"));
                                }
                            }
                        }
                    }
                    catch { }
                }

                var valuePaths = new[]
                {
                    Tuple.Create(Registry.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", "MuiCache"),
                    Tuple.Create(Registry.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", "AppCompatStore"),
                    Tuple.Create(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched", "FeatureUsage"),
                    Tuple.Create(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Startup HKCU"),
                    Tuple.Create(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Startup HKLM")
                };
                foreach (var vp in valuePaths)
                {
                    try
                    {
                        using (var k = vp.Item1.OpenSubKey(vp.Item2))
                        {
                            if (k == null) continue;
                            foreach (var vn in k.GetValueNames())
                            {
                                if (vn.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    string hive = vp.Item1 == Registry.CurrentUser ? "HKCU" : "HKLM";
                                    found.Add(Tuple.Create("RegValor", hive + "\\" + vp.Item2 + "||" + vn, vp.Item3));
                                }
                            }
                        }
                    }
                    catch { }
                }

                return found;
            });

            foreach (var l in leftovers)
            {
                var lvi = new ListViewItem(l.Item1) { Checked = true };
                lvi.SubItems.Add(l.Item2);
                lvi.SubItems.Add(l.Item3);
                _leftoverListView.Items.Add(lvi);
            }

            _lblUninstStatus.Text = string.Format("Varredura concluida para '{0}': {1} sobras encontradas!", appName, leftovers.Count);
            _lblUninstStatus.ForeColor = leftovers.Count > 0 ? AccentAmber : EmeraldBright;
            if (runUninstaller) RefreshInstalledApps();
        }

        private void DeleteSelectedLeftovers()
        {
            var checkedItems = _leftoverListView.CheckedItems.Cast<ListViewItem>().ToList();
            if (checkedItems.Count == 0)
            {
                MessageBox.Show("Marque pelo menos uma sobra para apagar.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (MessageBox.Show(string.Format("Deseja apagar permanentemente {0} item(ns) marcado(s)?", checkedItems.Count),
                "Confirmar Limpeza Profunda", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            int removed = 0;
            foreach (var item in checkedItems)
            {
                string type = item.Text;
                string target = item.SubItems[1].Text;
                try
                {
                    if (type == "Pasta" && System.IO.Directory.Exists(target))
                    {
                        System.IO.Directory.Delete(target, true);
                        removed++;
                    }
                    else if (type == "RegChave")
                    {
                        bool isCu = target.StartsWith("HKCU\\");
                        string sub = target.Substring(5);
                        var root = isCu ? Registry.CurrentUser : Registry.LocalMachine;
                        root.DeleteSubKeyTree(sub, false);
                        removed++;
                    }
                    else if (type == "RegValor")
                    {
                        var parts = target.Split(new[] { "||" }, StringSplitOptions.None);
                        bool isCu = parts[0].StartsWith("HKCU\\");
                        string sub = parts[0].Substring(5);
                        var root = isCu ? Registry.CurrentUser : Registry.LocalMachine;
                        using (var k = root.OpenSubKey(sub, true))
                        {
                            if (k != null) { k.DeleteValue(parts[1], false); removed++; }
                        }
                    }
                    _leftoverListView.Items.Remove(item);
                }
                catch (Exception ex) { Log("AVISO", target + ": " + ex.Message); }
            }
            Log("OK", string.Format("{0} sobra(s) removida(s) permanentemente!", removed));
        }

        private Panel BuildDiskAnalyzerPage()
        {
            var page = new Panel { BackColor = BgNavy };
            var top = new Panel { Dock = DockStyle.Top, Height = 52 };
            var lbl = new Label { Text = "Analisador de Espaco em Disco (Mais Pesado -> Mais Leve)", Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = TextWhite, Location = new Point(0, 14), AutoSize = true };

            _cmbDrives = new ComboBox
            {
                Location = new Point(445, 11),
                Size = new Size(110, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CardBg,
                ForeColor = TextWhite,
                FlatStyle = FlatStyle.Flat
            };
            foreach (var d in System.IO.DriveInfo.GetDrives().Where(x => x.IsReady))
                _cmbDrives.Items.Add(d.Name);
            if (_cmbDrives.Items.Count > 0) _cmbDrives.SelectedIndex = 0;

            var btnScan = CreateButton("Analisar Disco", Emerald, Color.White, new Size(125, 30));
            btnScan.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            btnScan.Location = new Point(560, 10);
            btnScan.Click += async (s, e) => { if (_cmbDrives.SelectedItem != null) await ScanFolderAsync(_cmbDrives.SelectedItem.ToString()); };

            _btnDiskBack = CreateButton("Voltar", CardBg, TextWhite, new Size(80, 30));
            _btnDiskBack.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            _btnDiskBack.Location = new Point(692, 10);
            _btnDiskBack.Enabled = false;
            _btnDiskBack.Click += async (s, e) =>
            {
                if (!string.IsNullOrEmpty(_currentDiskPath))
                {
                    var parent = System.IO.Directory.GetParent(_currentDiskPath.TrimEnd('\\'));
                    if (parent != null) await ScanFolderAsync(parent.FullName);
                }
            };

            var btnClean = CreateButton("Limpar Selecionado (Seguro)", AccentRed, Color.White, new Size(195, 30));
            btnClean.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            btnClean.Location = new Point(780, 10);
            btnClean.Click += (s, e) => CleanSelectedDiskItem();

            var btnSummary = CreateButton("Ver Resumo", AccentBlue, Color.White, new Size(95, 30));
            btnSummary.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnSummary.Location = new Point(982, 10);
            btnSummary.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_diskSummaryText))
                    MessageBox.Show(_diskSummaryText, "Resumo Detalhado do Disco", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    MessageBox.Show("Clique em 'Analisar Disco' primeiro.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            _lblDiskStatus = new Label { Text = "Selecione um disco e clique em Analisar Disco (duplo clique em uma pasta para abrir).", Font = new Font("Segoe UI", 8.5f), ForeColor = TextMuted, Dock = DockStyle.Top, Height = 22 };
            _diskProgress = new ProgressBar { Dock = DockStyle.Top, Height = 6, Style = ProgressBarStyle.Continuous };

            top.Controls.AddRange(new Control[] { lbl, _cmbDrives, btnScan, _btnDiskBack, btnClean, btnSummary });

            _diskListView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BackColor = CardBg,
                ForeColor = TextWhite,
                BorderStyle = BorderStyle.None
            };
            _diskListView.Columns.Add("Pasta / Arquivo", 260);
            _diskListView.Columns.Add("Tamanho", 110);
            _diskListView.Columns.Add("Classificacao", 190);
            _diskListView.Columns.Add("Orientacao", 490);
            _diskListView.DoubleClick += async (s, e) =>
            {
                if (_diskListView.SelectedItems.Count == 0) return;
                string fullPath = (_diskListView.SelectedItems[0].Tag ?? "").ToString();
                if (System.IO.Directory.Exists(fullPath))
                {
                    await ScanFolderAsync(fullPath);
                }
            };

            page.Controls.Add(_diskListView);
            page.Controls.Add(_diskProgress);
            page.Controls.Add(_lblDiskStatus);
            page.Controls.Add(top);
            return page;
        }

        private string _diskSummaryText = "";

        private static void ClassifyDiskItem(string fullPath, string name, out string safety, out string advice, out Color color)
        {
            string lower = name.ToLowerInvariant();
            if (lower == "windows" || lower == "system32" || lower == "winsxs" || lower == "boot" ||
                lower == "efi" || lower == "recovery" || lower == "pagefile.sys" || lower == "swapfile.sys" ||
                lower == "system volume information" || lower == "perflogs")
            {
                safety = "NAO APAGAR (Sistema)";
                advice = "Essencial para o Windows iniciar e funcionar. Nunca apague.";
                color = Color.FromArgb(239, 68, 68);
            }
            else if (lower == "$recycle.bin" || lower == "windows.old" || lower == "hiberfil.sys" ||
                     lower == "temp" || lower == "tmp" || lower == "prefetch" || lower == "crashdumps")
            {
                safety = "PODE APAGAR SEM MEDO";
                advice = "Lixo/temporario ou backup antigo do Windows. Seguro para remover.";
                color = Color.FromArgb(34, 197, 94);
            }
            else
            {
                safety = "CUIDADO (Dados/Apps)";
                advice = "Contem programas, jogos ou arquivos pessoais. Abra e verifique antes de apagar.";
                color = Color.FromArgb(245, 158, 11);
            }
        }

        private static long GetDirectorySizeSafe(string path)
        {
            long size = 0;
            try
            {
                foreach (var f in System.IO.Directory.EnumerateFiles(path))
                {
                    try { size += new System.IO.FileInfo(f).Length; } catch { }
                }
                foreach (var d in System.IO.Directory.EnumerateDirectories(path))
                {
                    try
                    {
                        var attr = new System.IO.DirectoryInfo(d).Attributes;
                        if ((attr & System.IO.FileAttributes.ReparsePoint) == 0)
                            size += GetDirectorySizeSafe(d);
                    }
                    catch { }
                }
            }
            catch { }
            return size;
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format("{0:0.00} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L) return string.Format("{0:0.0} MB", bytes / 1048576.0);
            return string.Format("{0:0} KB", bytes / 1024.0);
        }

        private async Task ScanFolderAsync(string folderPath)
        {
            _currentDiskPath = folderPath;
            var parentDir = System.IO.Directory.GetParent(folderPath.TrimEnd('\\'));
            _btnDiskBack.Enabled = (parentDir != null);

            _lblDiskStatus.Text = "Analisando " + folderPath + " em paralelo (aguarde)...";
            _lblDiskStatus.ForeColor = AccentAmber;
            _diskListView.Items.Clear();

            string[] dirs = new string[0];
            try { dirs = System.IO.Directory.GetDirectories(folderPath); } catch { }
            _diskProgress.Value = 0;
            _diskProgress.Maximum = Math.Max(1, dirs.Length);

            var results = await Task.Run(() =>
            {
                var bag = new System.Collections.Concurrent.ConcurrentBag<Tuple<string, string, long>>();
                var active = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>();
                System.Threading.Tasks.Parallel.ForEach(dirs, d =>
                {
                    string name = System.IO.Path.GetFileName(d);
                    active[name] = 1;
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _lblDiskStatus.Text = "Calculando em " + folderPath + ": " + string.Join(", ", active.Keys.Take(3));
                        }));
                    }
                    catch { }

                    long sz = GetDirectorySizeSafe(d);
                    bag.Add(Tuple.Create(d, name, sz));
                    byte dummy;
                    active.TryRemove(name, out dummy);
                    try
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (_diskProgress.Value < _diskProgress.Maximum) _diskProgress.Value++;
                            if (active.Count > 0)
                                _lblDiskStatus.Text = "Calculando em " + folderPath + ": " + string.Join(", ", active.Keys.Take(3));
                        }));
                    }
                    catch { }
                });

                try
                {
                    foreach (var f in System.IO.Directory.GetFiles(folderPath))
                    {
                        try
                        {
                            var fi = new System.IO.FileInfo(f);
                            bag.Add(Tuple.Create(f, fi.Name, fi.Length));
                        }
                        catch { }
                    }
                }
                catch { }
                return bag.OrderByDescending(x => x.Item3).ToList();
            });

            foreach (var entry in results)
            {
                string safety, advice;
                Color c;
                ClassifyDiskItem(entry.Item1, entry.Item2, out safety, out advice, out c);
                var lvi = new ListViewItem(entry.Item2) { Tag = entry.Item1, ForeColor = c };
                lvi.SubItems.Add(FormatBytes(entry.Item3));
                lvi.SubItems.Add(safety);
                lvi.SubItems.Add(advice);
                _diskListView.Items.Add(lvi);
            }

            _lblDiskStatus.Text = string.Format("Pasta atual: {0} ({1} itens do mais pesado para o mais leve • Duplo clique em uma pasta para abrir)", folderPath, results.Count);
            _lblDiskStatus.ForeColor = EmeraldBright;

            if (parentDir == null)
            {
                UpdateDiskSummary(folderPath, results);
            }
        }

        private async void UpdateDiskSummary(string driveRoot, List<Tuple<string, string, long>> rootResults)
        {
            try
            {
                var di = new System.IO.DriveInfo(driveRoot);
                double totalGb = di.TotalSize / 1073741824.0;
                double freeGb = di.AvailableFreeSpace / 1073741824.0;
                double usedGb = totalGb - freeGb;

                var sb = new System.Text.StringBuilder();
                sb.AppendLine(string.Format("=== RESUMO DO DISCO {0} ===", driveRoot));
                sb.AppendLine(string.Format("Total: {0:0.00} GB", totalGb));
                sb.AppendLine(string.Format("Usado: {0:0.00} GB", usedGb));
                sb.AppendLine(string.Format("Livre: {0:0.00} GB", freeGb));
                sb.AppendLine();
                sb.AppendLine("--- MAIORES NA RAIZ ---");
                foreach (var r in rootResults.Take(8))
                    sb.AppendLine(string.Format("{0,-20} {1}", r.Item2, FormatBytes(r.Item3)));

                _diskSummaryText = sb.ToString() + "\nCalculando detalhamento...";
                _lblDiskStatus.Text = string.Format("{0}  |  Total: {1:0.0} GB  •  Usado: {2:0.0} GB  •  Livre: {3:0.0} GB  (Duplo clique para abrir pasta)", driveRoot, totalGb, usedGb, freeGb);

                string detailText = await Task.Run(() =>
                {
                    var dsb = new System.Text.StringBuilder();
                    var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (userProfile.StartsWith(driveRoot, StringComparison.OrdinalIgnoreCase) && System.IO.Directory.Exists(userProfile))
                    {
                        dsb.AppendLine();
                        dsb.AppendLine(string.Format("--- {0} ---", userProfile));
                        var uList = new List<Tuple<string, long>>();
                        foreach (var sub in new[] { "Downloads", "AppData", "Documents", "Desktop", "Videos", "Pictures" })
                        {
                            string p = System.IO.Path.Combine(userProfile, sub);
                            if (System.IO.Directory.Exists(p))
                                uList.Add(Tuple.Create(sub, GetDirectorySizeSafe(p)));
                        }
                        foreach (var u in uList.OrderByDescending(x => x.Item2))
                            dsb.AppendLine(string.Format("  {0,-16} {1}", u.Item1, FormatBytes(u.Item2)));
                    }

                    string winDir = System.IO.Path.Combine(driveRoot, "Windows");
                    if (System.IO.Directory.Exists(winDir))
                    {
                        dsb.AppendLine();
                        dsb.AppendLine("--- C:\\Windows ---");
                        foreach (var sub in new[] { "WinSxS", "System32", "Installer", "SysWOW64", "Logs", "SoftwareDistribution", "Temp", "Prefetch" })
                        {
                            string p = System.IO.Path.Combine(winDir, sub);
                            if (System.IO.Directory.Exists(p))
                                dsb.AppendLine(string.Format("  {0,-20} {1}", sub, FormatBytes(GetDirectorySizeSafe(p))));
                        }
                    }
                    return dsb.ToString();
                });

                _diskSummaryText = sb.ToString() + detailText;
            }
            catch { }
        }

        private void CleanSelectedDiskItem()
        {
            if (_diskListView.SelectedItems.Count == 0) return;
            var sel = _diskListView.SelectedItems[0];
            string safety = sel.SubItems[2].Text;
            string fullPath = (sel.Tag ?? "").ToString();

            if (safety != "PODE APAGAR SEM MEDO")
            {
                MessageBox.Show("Por seguranca, este botao apaga apenas itens classificados como 'PODE APAGAR SEM MEDO'.\nPara itens de Dados/Apps ou Sistema, nao apagamos automaticamente.",
                    "Protecao do Sistema", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (MessageBox.Show("Deseja apagar permanentemente:\n" + fullPath + "?", "Confirmar Limpeza", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                if (System.IO.Directory.Exists(fullPath))
                    System.IO.Directory.Delete(fullPath, true);
                else if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                Log("OK", "Removido do disco: " + fullPath);
                _diskListView.Items.Remove(sel);
            }
            catch (Exception ex)
            {
                Log("AVISO", "Alguns arquivos em uso nao puderam ser apagados: " + ex.Message);
            }
        }

        private void ReadRunKey(RegistryKey root, string hiveLabel)
        {
            try
            {
                using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (key == null) return;
                    foreach (var name in key.GetValueNames())
                    {
                        var item = new ListViewItem(name);
                        item.SubItems.Add(hiveLabel);
                        item.SubItems.Add((key.GetValue(name) ?? "").ToString());
                        _startupListView.Items.Add(item);
                    }
                }
            }
            catch { }
        }

        private void AddNavButton(FlowLayoutPanel parent, string key, string iconGlyph, string text)
        {
            var btn = new Button
            {
                Text = "        " + text,
                TextAlign = ContentAlignment.MiddleLeft,
                Size = new Size(210, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = SidebarBg,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 1, 0, 1)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Paint += (s, e) =>
            {
                using (var icoFont = new Font("Segoe MDL2 Assets", 11f))
                using (var br = new SolidBrush(btn.ForeColor))
                {
                    e.Graphics.DrawString(iconGlyph, icoFont, br, 12, 8);
                }
            };
            btn.Click += (s, e) => SwitchPage(key);
            _navButtons[key] = btn;
            parent.Controls.Add(btn);
        }

        private void SwitchPage(string key)
        {
            bool isFullPage = (key == "LiveProcs" || key == "Startup" || key == "DiskAnalyzer" || key == "Uninstaller");
            _optShellPanel.Visible = !isFullPage;

            foreach (var kv in _pages) kv.Value.Visible = (kv.Key == key);
            if (!isFullPage)
            {
                foreach (var kv in _subLists) kv.Value.Visible = (kv.Key == key);
            }

            foreach (var kv in _navButtons)
            {
                bool active = (kv.Key == key);
                kv.Value.BackColor = active ? Emerald : SidebarBg;
                kv.Value.ForeColor = active ? Color.White : TextMuted;
                kv.Value.Font = new Font("Segoe UI", 9.2f, active ? FontStyle.Bold : FontStyle.Regular);
            }
            if (key == "LiveProcs") RefreshLiveProcesses();
            if (key == "Startup") RefreshStartupItems();
            if (key == "Uninstaller") RefreshInstalledApps();
        }

        private Button CreateButton(string text, Color backColor, Color foreColor, Size size)
        {
            var btn = new Button { Text = text, BackColor = backColor, ForeColor = foreColor, FlatStyle = FlatStyle.Flat, Size = size, Cursor = Cursors.Hand };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private void UpdateLiveMetrics()
        {
            if (_isRunning) return;
            try
            {
                var live = SystemInfo.CaptureLiveCounters();
                _lblRamVal.Text = string.Format("{0:0.0} / {1:0.0} GB", live.UsedRamGB, live.TotalRamGB);
                int pct = live.TotalRamGB > 0 ? (int)Math.Min(100, (live.UsedRamGB / live.TotalRamGB) * 100) : 0;
                _ramBarFill.Width = Math.Max(8, (int)(150 * (pct / 100.0)));
                _lblProcVal.Text = live.ProcessCount.ToString();

                if (_cpuCounter != null)
                {
                    int cpu = (int)Math.Round(_cpuCounter.NextValue());
                    _lblCpuVal.Text = string.Format("{0}%", Math.Max(0, Math.Min(100, cpu)));
                }
            }
            catch { }
        }

        private void RefreshHardwareInfo()
        {
            _snapshot = SystemInfo.Capture();
            _lblRamVal.Text = string.Format("{0} / {1} GB", _snapshot.UsedRamGB, _snapshot.TotalRamGB);
            int pct = _snapshot.TotalRamGB > 0 ? (int)Math.Min(100, (_snapshot.UsedRamGB / _snapshot.TotalRamGB) * 100) : 0;
            _ramBarFill.Width = Math.Max(8, (int)(150 * (pct / 100.0)));
            _lblProcVal.Text = _snapshot.ProcessCount.ToString();

            try
            {
                if (_cpuCounter != null)
                    _lblCpuVal.Text = string.Format("{0}%", (int)_cpuCounter.NextValue());
            }
            catch { }

            if (_lblDefenderStatus != null)
            {
                string tp = _snapshot.IsTamperProtectionOn ? "ATIVADA (Desligue antes!)" : "Desativada (Pronto)";
                string msmp = _snapshot.IsDefenderRunning ? "Rodando" : "Parado";
                _lblDefenderStatus.Text = string.Format("Protecao contra Violacao: {0}   •   MsMpEng.exe: {1}", tp, msmp);
                _lblDefenderStatus.ForeColor = _snapshot.IsTamperProtectionOn ? AccentRed : EmeraldBright;
            }
        }

        private async Task RunSelectedTweaksAsync()
        {
            if (_isRunning) return;
            var selected = _tweaks.Where(t => t.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Selecione pelo menos uma otimizacao.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _isRunning = true;
            _progressBar.Value = 0;
            _progressBar.Maximum = selected.Count;
            _lblBottomStatus.Text = "Aplicando otimizacoes...";

            await Task.Run(() =>
            {
                foreach (var item in selected)
                {
                    Log("INFO", item.Title);
                    try { item.Execute(Log, _snapshot); }
                    catch (Exception ex) { Log("ERRO", ex.Message); }
                    StepProgress();
                }
            });

            RefreshHardwareInfo();
            RefreshAppliedBadges();
            _lblBottomStatus.Text = string.Format("Ultima otimizacao: {0:dd/MM/yyyy HH:mm} • Reinicie o PC para concluir!", DateTime.Now);
            _isRunning = false;
            MessageBox.Show("Otimizacoes aplicadas! Reinicie o computador para concluir.", "Concluido", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void StepProgress()
        {
            if (InvokeRequired) { Invoke(new Action(StepProgress)); return; }
            if (_progressBar.Value < _progressBar.Maximum) _progressBar.Value++;
        }

        private void ExportReportTxt()
        {
            try
            {
                using (var sfd = new SaveFileDialog())
                {
                    sfd.Title = "Exportar Relatorio de Otimizacoes";
                    sfd.Filter = "Arquivo de Texto (*.txt)|*.txt";
                    sfd.FileName = string.Format("Relatorio_OtimizadorWin11_{0:yyyyMMdd_HHmm}.txt", DateTime.Now);
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;

                    var snap = SystemInfo.Capture();
                    var applied = new List<string>();
                    var notApplied = new List<string>();

                    foreach (var t in _tweaks)
                    {
                        bool isApp = t.IsApplied != null && t.IsApplied();
                        if (isApp) applied.Add("[OK] " + t.Title);
                        else notApplied.Add("[--] " + t.Title);
                    }

                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine("============================================================");
                    sb.AppendLine("  WIN11 OPTIMIZER PRO - RELATORIO DE OTIMIZACOES");
                    sb.AppendLine("============================================================");
                    sb.AppendLine("Data/Hora: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));
                    sb.AppendLine("CPU:       " + snap.CpuName);
                    sb.AppendLine("GPU:       " + snap.GpuName + " (" + snap.GpuVendor + ")");
                    sb.AppendLine(string.Format("RAM:       {0:0.0} / {1:0.0} GB", snap.UsedRamGB, snap.TotalRamGB));
                    sb.AppendLine("Processos: " + snap.ProcessCount);
                    sb.AppendLine("OS Build:  Windows 11 Build " + snap.OsBuild);
                    sb.AppendLine();
                    sb.AppendLine(string.Format("--- OTIMIZACOES APLICADAS NO PC ({0}) ---", applied.Count));
                    foreach (var line in applied) sb.AppendLine(line);
                    sb.AppendLine();
                    sb.AppendLine(string.Format("--- NAO APLICADAS / PADRAO ({0}) ---", notApplied.Count));
                    foreach (var line in notApplied) sb.AppendLine(line);
                    sb.AppendLine();
                    sb.AppendLine("--- LOG DA SESSAO ATUAL ---");
                    sb.AppendLine(_logBox.Text);

                    System.IO.File.WriteAllText(sfd.FileName, sb.ToString(), System.Text.Encoding.UTF8);
                    Log("OK", "Relatorio exportado: " + sfd.FileName);
                    MessageBox.Show("Relatorio salvo com sucesso em:\n" + sfd.FileName, "Exportado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Log("ERRO", "Falha ao exportar TXT: " + ex.Message);
            }
        }

        private void Log(string level, string message)
        {
            if (InvokeRequired) { Invoke(new Action<string, string>(Log), level, message); return; }

            Color c = TextWhite;
            if (level == "OK") c = EmeraldBright;
            else if (level == "AVISO") c = AccentAmber;
            else if (level == "ERRO") c = AccentRed;
            else if (level == "INFO") c = Color.FromArgb(147, 197, 253);

            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.SelectionLength = 0;
            _logBox.SelectionColor = c;
            _logBox.AppendText(string.Format("[{0}] {1}\r\n", level, message));
            _logBox.ScrollToCaret();
        }
    }
}
