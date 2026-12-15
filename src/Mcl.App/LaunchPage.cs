using Mcl.Core;

namespace Mcl.App;

internal sealed class LaunchPage : UserControl
{
    private sealed class HeroBanner : Panel
    {
        private readonly Label _tag;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly TableLayoutPanel _layout;

        public RoundButton StartButton { get; }

        public HeroBanner()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Margin = new Padding(0);
            _layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Color.Transparent,
                Padding = new Padding(28, 14, 210, 12),
                Margin = new Padding(0)
            };
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _tag = new Label
            {
                BackColor = Color.Transparent,
                Font = Theme.F(9.5f),
                ForeColor = Color.FromArgb(203, 224, 255),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 2)
            };
            _title = new Label
            {
                BackColor = Color.Transparent,
                Font = Theme.F(22f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = new Padding(0)
            };
            _subtitle = new Label
            {
                BackColor = Color.Transparent,
                Font = Theme.F(10f),
                ForeColor = Color.FromArgb(203, 224, 255),
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                AutoEllipsis = true,
                Margin = new Padding(0)
            };
            var flow = new FlowLayoutPanel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            StartButton = new RoundButton
            {
                Kind = ButtonKind.Primary,
                Text = "启动游戏",
                Size = new Size(172, 44),
                BackColor = Color.Transparent,
                Font = Theme.F(10.5f, FontStyle.Bold),
                Radius = 11,
                Margin = new Padding(0)
            };
            flow.Controls.Add(StartButton);
            _layout.Controls.Add(_tag, 0, 0);
            _layout.Controls.Add(_title, 0, 1);
            _layout.Controls.Add(_subtitle, 0, 2);
            _layout.Controls.Add(flow, 0, 4);
            Controls.Add(_layout);
        }

        public void SetContent(string title, string tag, string subtitle, string buttonText, bool buttonEnabled)
        {
            _title.Text = title;
            _tag.Text = tag;
            _subtitle.Text = subtitle;
            StartButton.Text = buttonText;
            StartButton.Enabled = buttonEnabled;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var rect = new RectangleF(0, 0, Width, Height);
            using var path = Theme.RoundRect(rect, 16);
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                       new PointF(0, 0), new PointF(Width, Height),
                       Color.FromArgb(29, 78, 216), Color.FromArgb(10, 27, 59)))
            {
                var blend = new System.Drawing.Drawing2D.ColorBlend(3)
                {
                    Positions = new[] { 0f, 0.55f, 1f },
                    Colors = new[] { Color.FromArgb(37, 99, 235), Color.FromArgb(20, 58, 122), Color.FromArgb(10, 27, 59) }
                };
                brush.InterpolationColors = blend;
                g.FillPath(brush, path);
            }

            var oldClip = g.Clip;
            g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);

            // Faint pixel grid for texture.
            using (var pixel = new SolidBrush(Color.FromArgb(11, 255, 255, 255)))
            {
                int cell = 34;
                for (int row = 0; row < Height / cell + 1; row++)
                {
                    for (int col = 0; col < Width / cell + 1; col++)
                    {
                        if (((row * 7 + col * 11) % 5) == 0)
                            g.FillRectangle(pixel, col * cell + 8, row * cell + 8, 18, 18);
                    }
                }
            }
            using (var glow = new SolidBrush(Color.FromArgb(32, 125, 211, 252)))
                g.FillEllipse(glow, Width - 320, -130, 330, 330);
            using (var glow2 = new SolidBrush(Color.FromArgb(28, 0, 0, 0)))
                g.FillEllipse(glow2, -120, Height - 60, 320, 180);

            // Grass block illustration on the right.
            float cx = Width - 108, cy = Height / 2f - 6, s = 50;
            PointF P(float dx, float dy) => new(cx + dx, cy + dy);
            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillEllipse(shadow, cx - 82, cy + 88, 164, 28);
            var left = new[] { P(-s, 0), P(0, s), P(0, 2 * s), P(-s, s) };
            var right = new[] { P(s, 0), P(0, s), P(0, 2 * s), P(s, s) };
            var top = new[] { P(0, -s), P(s, 0), P(0, s), P(-s, 0) };
            using (var b = new SolidBrush(Color.FromArgb(238, 108, 180, 72))) g.FillPolygon(b, left);
            using (var b = new SolidBrush(Color.FromArgb(238, 66, 134, 55))) g.FillPolygon(b, right);
            using (var b = new SolidBrush(Color.FromArgb(245, 126, 211, 87))) g.FillPolygon(b, top);
            using (var pen = new Pen(Color.FromArgb(75, 0, 0, 0), 2f))
            {
                g.DrawPolygon(pen, top);
                g.DrawPolygon(pen, left);
                g.DrawPolygon(pen, right);
            }
            using (var hi = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
                g.FillPolygon(hi, new[] { P(0, -s), P(s, 0), P(0, s) });
            using (var gridPen = new Pen(Color.FromArgb(36, 255, 255, 255), 1f))
            {
                g.DrawLine(gridPen, P(-s / 2, s / 2), P(0, s));
                g.DrawLine(gridPen, P(0, s), P(s / 2, s / 2.0f));
            }
            // Small floating cubes.
            using (var b = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
            {
                g.FillRectangle(b, cx + 74, cy - 70, 18, 18);
                g.FillRectangle(b, cx - 104, cy - 46, 12, 12);
                g.FillRectangle(b, cx + 66, cy + 60, 10, 10);
            }
            g.Clip = oldClip;
            g.ResetClip();
            using (var border = new Pen(Color.FromArgb(46, 144, 205, 255), 1f))
                g.DrawPath(border, path);
        }
    }

    private readonly RoundedTextBox _nameBox;
    private readonly Label _nameHint;
    private readonly Label _accountLabel;
    private readonly RoundButton _msLoginButton;
    private readonly RoundButton _externalLoginButton;
    private readonly RoundButton _logoutButton;
    private readonly ModernSlider _memorySlider;
    private readonly Label _memoryValue;
    private readonly Label _memoryHint;
    private readonly DarkSelect _versionCombo;
    private readonly HeroBanner _hero;
    private readonly Label _javaValue;
    private readonly Label _gameDirValue;
    private readonly Label _statusValue;
    private readonly RoundButton _refreshButton;
    private readonly RoundButton _openDirButton;
    private readonly ToolTip _toolTip = new();

    private List<InstalledVersion> _installed = new();
    private VersionManifest? _manifest;
    private string? _selectedId;
    private bool _binding;
    private bool _busy;
    private bool _running;
    private string? _runningId;
    private string _gameDir = "";
    private string _offlineUsername = "Player";
    private string? _onlineName;
    private string? _accountKind;

    public event Action? StartRequested;
    public event Action? DownloadRequested;
    public event Action? OpenGameDirRequested;
    public event Action? RefreshRequested;
    public event Action<string?>? VersionSelectionChanged;
    public event Action? UsernameChanged;
    public event Action? MicrosoftLoginRequested;
    public event Action? ExternalLoginRequested;
    public event Action? LogoutRequested;

    public string Username => IsOnline ? _onlineName! : _nameBox.Text.Trim();
    public string OfflineUsername => _offlineUsername;
    public bool IsOnline => !string.IsNullOrEmpty(_onlineName);
    public int MemoryMB => _memorySlider.Value;
    public string? SelectedVersionId => _selectedId;

    public void FocusUsername()
    {
        try { _nameBox.FocusText(); } catch { }
    }

    public LaunchPage()
    {
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        Padding = new Padding(26, 6, 26, 12);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 4,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 194));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        root.Controls.Add(UiKit.MakeHeader("启动游戏", "选择已安装的官方版本，一键开始游戏"), 0, 0);

        _hero = new HeroBanner { Dock = DockStyle.Fill };
        root.Controls.Add(_hero, 0, 1);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(body, 0, 3);

        var leftCard = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Padding = new Padding(20, 16, 20, 14) };
        var rightCard = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(20, 16, 20, 14) };
        body.Controls.Add(leftCard, 0, 0);
        body.Controls.Add(rightCard, 1, 0);

        // Left: game settings
        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 13,
            Margin = new Padding(0)
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // heading
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // description
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));       // gap
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // version caption
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));      // version selector
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // name caption
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));      // name box
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // name hint
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));       // gap
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));      // memory caption
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));      // slider
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // memory hint
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));      // filler
        leftCard.Controls.Add(left);

        left.Controls.Add(UiKit.Label("游戏设置", Theme.F(12f, FontStyle.Bold), Theme.Text, Theme.Surface), 0, 0);
        left.Controls.Add(UiKit.Label("离线模式 · 使用 Mojang 官方游戏文件", Theme.F(9f), Theme.Muted, Theme.Surface), 0, 1);

        var versionCaption = UiKit.Label("游戏版本", Theme.F(9f), Theme.Muted, Theme.Surface);
        versionCaption.Margin = new Padding(0, 0, 0, 4);
        left.Controls.Add(versionCaption, 0, 3);
        _versionCombo = new DarkSelect { Dock = DockStyle.Fill, Margin = new Padding(0), Enabled = false };
        _versionCombo.SelectedIndexChanged += OnVersionComboChanged;
        left.Controls.Add(_versionCombo, 0, 4);

        var nameCaption = UiKit.Label("玩家名称", Theme.F(9f), Theme.Muted, Theme.Surface);
        nameCaption.Margin = new Padding(0, 4, 0, 4);
        left.Controls.Add(nameCaption, 0, 5);

        _nameBox = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            PlaceholderText = "例如：Steve",
            MaxLength = 16,
            Margin = new Padding(0)
        };
        _nameBox.TextChanged += (s, e) =>
        {
            if (!IsOnline) _offlineUsername = _nameBox.Text.Trim();
            UpdateAccountUi();
            UsernameChanged?.Invoke();
        };
        left.Controls.Add(_nameBox, 0, 6);
        _nameHint = UiKit.Label("1–16 个字符，不能包含空格；启动时生成对应的离线 UUID。",
            Theme.F(8.5f), Theme.Faint, Theme.Surface);
        left.Controls.Add(_nameHint, 0, 7);

        var memoryHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        memoryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        memoryHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        var memoryCaption = UiKit.Label("内存分配", Theme.F(9f), Theme.Muted, Theme.Surface);
        memoryCaption.AutoSize = false;
        memoryCaption.Dock = DockStyle.Fill;
        memoryCaption.TextAlign = ContentAlignment.MiddleLeft;
        memoryHeader.Controls.Add(memoryCaption, 0, 0);
        _memoryValue = UiKit.Label("2048 MB", Theme.F(10f, FontStyle.Bold), Theme.AccentHover, Theme.Surface);
        _memoryValue.AutoSize = false;
        _memoryValue.TextAlign = ContentAlignment.MiddleRight;
        _memoryValue.Dock = DockStyle.Fill;
        memoryHeader.Controls.Add(_memoryValue, 1, 0);
        left.Controls.Add(memoryHeader, 0, 9);

        _memorySlider = new ModernSlider
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Minimum = 512,
            Maximum = AppConfig.MaxMemoryMB(),
            Step = 256,
            Value = 2048,
            Margin = new Padding(0, 2, 0, 0)
        };
        _memorySlider.ValueChanged += (s, e) => UpdateMemoryLabel();
        left.Controls.Add(_memorySlider, 0, 10);
        _memoryHint = UiKit.Label("", Theme.F(8.5f), Theme.Faint, Theme.Surface);
        left.Controls.Add(_memoryHint, 0, 11);

        var accountPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 12, 0, 0),
            Padding = new Padding(0)
        };
        accountPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        accountPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        accountPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        _accountLabel = UiKit.Label("账号：离线模式", Theme.F(9f), Theme.Muted, Theme.Surface, maxWidth: true);
        accountPanel.Controls.Add(_accountLabel, 0, 0);
        var accountButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 4, 0, 0)
        };
        _msLoginButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "微软正版登录",
            Size = new Size(146, 36),
            BackColor = Theme.Surface,
            Font = Theme.F(9f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _externalLoginButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "邮箱登录（外置）",
            Size = new Size(146, 36),
            BackColor = Theme.Surface,
            Font = Theme.F(9f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0)
        };
        _logoutButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "退出登录",
            Size = new Size(104, 36),
            BackColor = Theme.Surface,
            Font = Theme.F(9f),
            Margin = new Padding(0),
            Visible = false
        };
        _externalLoginButton.Click += (s, e) => ExternalLoginRequested?.Invoke();
        _msLoginButton.Click += (s, e) => MicrosoftLoginRequested?.Invoke();
        _logoutButton.Click += (s, e) => LogoutRequested?.Invoke();
        accountButtons.Controls.Add(_externalLoginButton);
        accountButtons.Controls.Add(_msLoginButton);
        accountButtons.Controls.Add(_logoutButton);
        accountPanel.Controls.Add(accountButtons, 0, 1);
        left.Controls.Add(accountPanel, 0, 12);

        // Right: runtime info
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 9,
            Margin = new Padding(0)
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightCard.Controls.Add(right);

        right.Controls.Add(UiKit.Label("运行状态", Theme.F(12f, FontStyle.Bold), Theme.Text, Theme.Surface), 0, 0);
        right.Controls.Add(UiKit.Label("启动前自动校对游戏文件与 Java 运行时", Theme.F(9f), Theme.Muted, Theme.Surface), 0, 1);
        _statusValue = UiKit.Label("就绪", Theme.F(10f), Theme.Text, Theme.Surface, maxWidth: true);
        _javaValue = UiKit.Label("自动 · 官方 Java 运行时", Theme.F(10f), Theme.Text, Theme.Surface, maxWidth: true);
        _gameDirValue = UiKit.Label("", Theme.F(9.5f), Theme.Text, Theme.Surface, maxWidth: true);
        right.Controls.Add(UiKit.InfoBlock("当前状态", _statusValue, Theme.Surface), 0, 3);
        right.Controls.Add(UiKit.InfoBlock("Java 运行时", _javaValue, Theme.Surface), 0, 4);
        right.Controls.Add(UiKit.InfoBlock("游戏目录", _gameDirValue, Theme.Surface), 0, 5);
        right.Controls.Add(UiKit.Label("版本来源：Mojang 官方版本清单（version_manifest_v2）", Theme.F(8.5f), Theme.Faint, Theme.Surface, maxWidth: true), 0, 6);

        var buttonFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _openDirButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开游戏目录",
            Size = new Size(132, 36),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0, 0, 8, 0)
        };
        _refreshButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "刷新版本",
            Size = new Size(104, 36),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0)
        };
        buttonFlow.Controls.Add(_openDirButton);
        buttonFlow.Controls.Add(_refreshButton);
        right.Controls.Add(buttonFlow, 0, 8);

        _openDirButton.Click += (s, e) => OpenGameDirRequested?.Invoke();
        _refreshButton.Click += (s, e) => RefreshRequested?.Invoke();
        _hero.StartButton.Click += (s, e) =>
        {
            if (string.IsNullOrEmpty(_selectedId)) DownloadRequested?.Invoke();
            else StartRequested?.Invoke();
        };
    }

    public void Bind(string username, int memoryMB)
    {
        _offlineUsername = username;
        if (!IsOnline) _nameBox.Text = username;
        _memorySlider.Maximum = AppConfig.MaxMemoryMB();
        _memorySlider.Value = Math.Clamp(memoryMB, _memorySlider.Minimum, _memorySlider.Maximum);
        UpdateMemoryLabel();
        UpdateAccountUi();
    }

    public void SetAccount(string? name, string? accountKind = null)
    {
        _onlineName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        _accountKind = IsOnline ? (string.IsNullOrWhiteSpace(accountKind) ? "microsoft" : accountKind) : null;
        _nameBox.Text = IsOnline ? _onlineName! : _offlineUsername;
        UpdateAccountUi();
        UsernameChanged?.Invoke();
    }

    private void UpdateAccountUi()
    {
        bool online = IsOnline;
        bool external = online && string.Equals(_accountKind, "external", StringComparison.OrdinalIgnoreCase);
        _nameBox.ReadOnly = online;
        _nameBox.Enabled = !_busy && !online;
        _nameHint.Text = online
            ? (external
                ? "已登录外置认证账号；启动时通过 authlib-injector 使用该认证服务器的联机会话。"
                : "已登录微软正版账号；启动时使用正版档案名称与联机会话。")
            : "1–16 个字符，不能包含空格；启动时生成对应的离线 UUID。";
        _accountLabel.Text = online
            ? (external
                ? $"外置账号：{_onlineName} · 可进入同一认证服务器的联机"
                : $"正版账号：{_onlineName} · 可进入正版服务器")
            : $"离线账号：{_offlineUsername} · 只能单人游戏 / 离线服务器";
        _externalLoginButton.Text = external ? "切换外置账号" : "邮箱登录（外置）";
        _msLoginButton.Text = online && !external ? "切换微软账号" : "微软正版登录";
        _logoutButton.Visible = online;
        _msLoginButton.Enabled = !_busy && !_running;
        _externalLoginButton.Enabled = !_busy && !_running;
        _logoutButton.Enabled = !_busy && !_running;
    }

    private void UpdateMemoryLabel()
    {
        _memoryValue.Text = $"{_memorySlider.Value} MB";
        long totalMB = Core.SystemInfo.TotalPhysicalMemoryMB;
        _memoryHint.Text = $"本机物理内存 {totalMB / 1024.0:0.#} GB · 建议分配 2048–4096 MB";
    }

    public void SetJavaInfo(bool official, string customPath)
    {
        _javaValue.Text = official ? "自动 · Mojang 官方运行时（按版本匹配）" : $"自定义 · {Path.GetFileName(customPath)}";
        _toolTip.SetToolTip(_javaValue, official ? "启动时自动下载并匹配该版本所需的官方 Java" : customPath);
    }

    public void SetGameDirectory(string path)
    {
        _gameDir = path;
        _gameDirValue.Text = path;
        _toolTip.SetToolTip(_gameDirValue, path);
    }

    public void SetManifest(VersionManifest manifest)
    {
        _manifest = manifest;
        UpdateHero();
    }

    public void SetInstalled(List<InstalledVersion> items, string? selectedId)
    {
        _installed = items;
        _binding = true;
        _versionCombo.Items.Clear();
        foreach (var v in _installed) _versionCombo.Items.Add(v.Id);
        int index = -1;
        if (!string.IsNullOrEmpty(selectedId))
        {
            index = _installed.FindIndex(v => string.Equals(v.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        }
        if (index < 0 && _installed.Count > 0) index = 0;
        _versionCombo.Enabled = _installed.Count > 0;
        _versionCombo.SelectedIndex = index;
        _selectedId = index >= 0 ? _installed[index].Id : null;
        _binding = false;
        UpdateHero();
        UpdateStatusLabel();
    }

    public void SelectVersion(string? id)
    {
        if (string.Equals(id, _selectedId, StringComparison.OrdinalIgnoreCase)) return;
        int index = string.IsNullOrEmpty(id)
            ? -1
            : _installed.FindIndex(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
        _binding = true;
        _versionCombo.SelectedIndex = index;
        _selectedId = index >= 0 ? _installed[index].Id : null;
        _binding = false;
        UpdateHero();
        UpdateStatusLabel();
    }

    private void OnVersionComboChanged(object? sender, EventArgs e)
    {
        if (_binding) return;
        int index = _versionCombo.SelectedIndex;
        _selectedId = index >= 0 && index < _installed.Count ? _installed[index].Id : null;
        UpdateHero();
        UpdateStatusLabel();
        VersionSelectionChanged?.Invoke(_selectedId);
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _memorySlider.Enabled = !busy;
        _versionCombo.Enabled = !busy && _installed.Count > 0;
        _refreshButton.Enabled = !busy;
        UpdateAccountUi();
        UpdateHero();
        UpdateStatusLabel();
    }

    public void SetRunning(bool running, string? versionId)
    {
        _running = running;
        _runningId = versionId;
        UpdateAccountUi();
        UpdateHero();
        UpdateStatusLabel();
    }

    private void UpdateStatusLabel()
    {
        if (_busy)
            _statusValue.Text = "正在下载 / 校验…";
        else if (_running)
            _statusValue.Text = $"游戏运行中 · Minecraft {_runningId}";
        else if (_selectedId == null)
            _statusValue.Text = _installed.Count == 0 ? "尚未安装" : "请选择版本";
        else
            _statusValue.Text = "就绪，可以启动";
    }

    private void UpdateHero()
    {
        var inst = _selectedId == null
            ? null
            : _installed.Find(v => string.Equals(v.Id, _selectedId, StringComparison.OrdinalIgnoreCase));
        if (inst == null)
        {
            _hero.SetContent("开始你的 Minecraft 之旅", "尚未安装",
                "从 Mojang 官方源选择并下载原版 Minecraft；安装完成后即可在这里一键启动。",
                "下载游戏", !_busy);
            return;
        }

        string typeLabel = VersionListView.TypeLabel(inst.Type);
        string tag = _manifest != null && string.Equals(_manifest.Latest.Release, inst.Id, StringComparison.OrdinalIgnoreCase)
            ? "最新正式版"
            : typeLabel;
        string date = inst.ReleaseDate == DateTime.MinValue ? "" : $" · 发布于 {inst.ReleaseDate:yyyy-MM-dd}";
        string subtitle = $"{typeLabel}{date} · 官方原版文件已安装，可直接启动";
        _hero.SetContent("Minecraft " + inst.Id, tag, subtitle,
            _running ? "游戏运行中" : "启动游戏", !_busy && !_running);
    }
}
