using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Mcl.Core;

namespace Mcl.App;

internal sealed class MainForm : Form
{
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private readonly AppConfig _config;
    private readonly LogHub _log;
    private readonly MinecraftService _mc;
    private readonly JavaRuntimeService _javaService;
    private readonly MicrosoftAuthService _msAuth;
    private readonly ExternalAuthService _externalAuth;
    private readonly AuthlibInjectorService _injector;
    private readonly FabricService _fabricService;
    private readonly LoaderService _loaderService;
    private readonly ModrinthService _modrinth;

    private TableLayoutPanel _rootLayout = null!;
    private TableLayoutPanel _mainLayout = null!;
    private RowStyle _footerRow = null!;
    private Panel _sidebar = null!;
    private Panel _titleBar = null!;
    private Label _titleBarPage = null!;
    private Panel _pageHost = null!;
    private Panel _footer = null!;
    private Label _footerStatus = null!;
    private Label _footerRight = null!;
    private Label _footerPercent = null!;
    private ProgressBarEx _footerProgress = null!;
    private RoundButton _cancelButton = null!;
    private WindowButton _minButton = null!;
    private WindowButton _maxButton = null!;
    private WindowButton _closeButton = null!;
    private ResizeGrip _resizeGrip = null!;

    private LogoBadge _logo = null!;
    private Label _brand = null!;
    private Label _brandSub = null!;
    private RoundedPanel _accountCard = null!;
    private RoundButton _accountButton = null!;
    private AvatarControl _avatar = null!;
    private Label _accountName = null!;
    private Label _accountMode = null!;
    private Label _accountVersion = null!;
    private readonly Dictionary<string, RoundButton> _navButtons = new();
    private readonly Dictionary<string, string> _pageTitles = new()
    {
        ["launch"] = "启动游戏",
        ["download"] = "下载游戏",
        ["mods"] = "模组库",
        ["versions"] = "版本管理",
        ["settings"] = "设置",
        ["logs"] = "日志"
    };

    private LaunchPage _launchPage = null!;
    private DownloadPage _downloadPage = null!;
    private VersionsPage _versionsPage = null!;
    private SettingsPage _settingsPage = null!;
    private LogsPage _logsPage = null!;
    private ModsPage _modsPage = null!;
    private readonly Dictionary<string, Control> _pages = new();
    private string _currentPage = "launch";

    private VersionManifest? _manifest;
    private List<InstalledVersion> _installed = new();
    private string? _selectedVersionId;
    private int _manifestRequestId;
    private bool _busy;
    private bool _gameRunning;
    private bool _minimizedForGame;
    private FormWindowState _stateBeforeGame = FormWindowState.Normal;
    private string? _runningVersionId;
    private string _idleStatus = "就绪";
    private string _stageText = "";
    private CancellationTokenSource? _cts;
    private Process? _gameProcess;
    private MicrosoftAccount? _msAccount;
    private ExternalAccount? _extAccount;
    private Rectangle _restoreBounds;
    private bool _gripResizing;
    private bool _modsInstallBusy;
    private string _modsLoadedKey = "";
    private CancellationTokenSource? _modsSearchCts;
    private readonly System.Windows.Forms.Timer _pageSlideTimer = new() { Interval = 15 };
    private Control? _slidingPage;
    private long _pageSlideStart;
    private Point _gripStartMouse;
    private Size _gripStartSize;

    public MainForm()
    {
        _config = AppPaths.LoadConfig();
        _config.Normalize();
        _log = new LogHub();
        _mc = new MinecraftService(_log);
        _javaService = new JavaRuntimeService(_log);
        _msAuth = new MicrosoftAuthService(_log);
        _externalAuth = new ExternalAuthService(_log);
        _injector = new AuthlibInjectorService(_log);
        _fabricService = new FabricService(_log);
        _loaderService = new LoaderService(_log);
        _modrinth = new ModrinthService(_log);
        _pageSlideTimer.Tick += (s, e) => StepPageSlide();

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = "MCL - Minecraft Launcher";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1200, 780);
        MinimumSize = new Size(1020, 700);
        BackColor = Theme.Bg;
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        BuildShell();
        BuildSidebar();
        BuildPages();
        WireEvents();

        _log.LineWritten += OnLogLine;
        _launchPage.Bind(_config.Username, _config.MemoryMB);
        _msAccount = MicrosoftAccountStore.Load();
        _extAccount = ExternalAccountStore.Load();
        if (_msAccount != null)
        {
            _extAccount = null;
            ExternalAccountStore.Clear();
            _launchPage.SetAccount(_msAccount.Name, "microsoft");
        }
        else if (_extAccount != null)
        {
            _launchPage.SetAccount(_extAccount.Name, "external");
        }
        _downloadPage.SetLanguage(_config.LanguageCode);
        UpdateConfigUi();
        RefreshInstalled(_config.LastVersion);
        ShowPage("launch");
        _idleStatus = "就绪";
        UpdateIdleFooter();
        UpdateSidebar();
    }

    private void BuildShell()
    {
        _rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 204));
        _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(_rootLayout);

        _sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar, Margin = new Padding(0) };
        _sidebar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
        };
        _rootLayout.Controls.Add(_sidebar, 0, 0);

        var mainHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = new Padding(0) };
        _rootLayout.Controls.Add(mainHost, 1, 0);

        _mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        _mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        _mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _footerRow = new RowStyle(SizeType.Absolute, 36);
        _mainLayout.RowStyles.Add(_footerRow);
        mainHost.Controls.Add(_mainLayout);

        _titleBar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = new Padding(0) };
        _titleBar.Paint += (s, e) =>
        {
            using var pen = new Pen(Color.FromArgb(70, Theme.Border), 1f);
            e.Graphics.DrawLine(pen, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
        };
        _mainLayout.Controls.Add(_titleBar, 0, 0);

        _titleBarPage = new Label
        {
            AutoSize = false,
            BackColor = Theme.Bg,
            ForeColor = Theme.Muted,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Text = "启动游戏",
            TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(24, 0),
            Size = new Size(300, 44)
        };
        _titleBar.Controls.Add(_titleBarPage);
        AttachDrag(_titleBar);
        AttachDrag(_titleBarPage);

        _minButton = new WindowButton { Kind = WindowButtonKind.Minimize, BackColor = Theme.Bg };
        _maxButton = new WindowButton { Kind = WindowButtonKind.Maximize, BackColor = Theme.Bg };
        _closeButton = new WindowButton { Kind = WindowButtonKind.Close, BackColor = Theme.Bg };
        _minButton.Click += (s, e) => WindowState = FormWindowState.Minimized;
        _maxButton.Click += (s, e) => ToggleMaximize();
        _closeButton.Click += (s, e) => Close();
        _titleBar.Controls.Add(_minButton);
        _titleBar.Controls.Add(_maxButton);
        _titleBar.Controls.Add(_closeButton);
        _titleBar.Resize += (s, e) =>
        {
            _closeButton.Left = _titleBar.ClientSize.Width - 46;
            _maxButton.Left = _titleBar.ClientSize.Width - 92;
            _minButton.Left = _titleBar.ClientSize.Width - 138;
            _closeButton.Top = _maxButton.Top = _minButton.Top = 0;
        };

        _pageHost = new BufferedPanel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Margin = new Padding(0) };
        _mainLayout.Controls.Add(_pageHost, 0, 1);

        _footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Footer, Margin = new Padding(0) };
        _footer.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
        };
        _footerStatus = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            BackColor = Theme.Footer,
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = Theme.F(9f),
            Text = "就绪",
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        _footerRight = new Label
        {
            AutoSize = true,
            BackColor = Theme.Footer,
            ForeColor = Theme.Faint,
            Font = Theme.F(8.5f),
            Text = "官方源 · Mojang",
            UseMnemonic = false
        };
        _footerPercent = new Label
        {
            AutoSize = false,
            BackColor = Theme.Footer,
            ForeColor = Color.FromArgb(191, 219, 254),
            Font = Theme.F(9f, FontStyle.Bold),
            Text = "0%",
            TextAlign = ContentAlignment.MiddleRight,
            Visible = false
        };
        _footerProgress = new ProgressBarEx { Visible = false, BackColor = Theme.Footer };
        _cancelButton = new RoundButton
        {
            Kind = ButtonKind.Danger,
            Text = "取消",
            Size = new Size(88, 32),
            BackColor = Theme.Footer,
            Font = Theme.F(9.5f),
            Visible = false
        };
        _cancelButton.Click += (s, e) =>
        {
            try { _cts?.Cancel(); } catch { }
            _cancelButton.Enabled = false;
            _footerStatus.Text = "正在取消…";
        };
        _footer.Controls.Add(_footerStatus);
        _footer.Controls.Add(_footerRight);
        _footer.Controls.Add(_footerPercent);
        _footer.Controls.Add(_footerProgress);
        _footer.Controls.Add(_cancelButton);
        _footer.Resize += (s, e) => LayoutFooter();
        _mainLayout.Controls.Add(_footer, 0, 2);

        _resizeGrip = new ResizeGrip { BackColor = Theme.Footer };
        _resizeGrip.MouseDown += (s, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (WindowState == FormWindowState.Normal)
            {
                _gripResizing = true;
                _gripStartMouse = Cursor.Position;
                _gripStartSize = Size;
                _resizeGrip.Capture = true;
            }
        };
        _resizeGrip.MouseMove += (s, e) =>
        {
            if (!_gripResizing) return;
            Point p = Cursor.Position;
            Size = new Size(
                Math.Max(MinimumSize.Width, _gripStartSize.Width + p.X - _gripStartMouse.X),
                Math.Max(MinimumSize.Height, _gripStartSize.Height + p.Y - _gripStartMouse.Y));
        };
        _resizeGrip.MouseUp += (s, e) =>
        {
            _gripResizing = false;
            _resizeGrip.Capture = false;
        };
        Controls.Add(_resizeGrip);
        _resizeGrip.BringToFront();
        Resize += (s, e) =>
        {
            _resizeGrip.Location = new Point(ClientSize.Width - _resizeGrip.Width, ClientSize.Height - _resizeGrip.Height);
            _resizeGrip.Visible = WindowState == FormWindowState.Normal;
            _maxButton.Kind = WindowState == FormWindowState.Maximized ? WindowButtonKind.Restore : WindowButtonKind.Maximize;
        };
    }

    private void BuildSidebar()
    {
        _logo = new LogoBadge { Location = new Point(18, 18), Size = new Size(40, 40), BackColor = Theme.Sidebar };
        _brand = new Label
        {
            Text = "MCL",
            AutoSize = true,
            Font = Theme.F(15f, FontStyle.Bold),
            ForeColor = Theme.Text,
            BackColor = Theme.Sidebar,
            Location = new Point(68, 17),
            UseMnemonic = false
        };
        _brandSub = new Label
        {
            Text = "MC LAUNCHER",
            AutoSize = true,
            Font = Theme.F(7.5f, FontStyle.Regular, "Segoe UI"),
            ForeColor = Theme.Faint,
            BackColor = Theme.Sidebar,
            Location = new Point(69, 45),
            UseMnemonic = false
        };
        _sidebar.Controls.Add(_logo);
        _sidebar.Controls.Add(_brand);
        _sidebar.Controls.Add(_brandSub);
        AttachDrag(_logo);
        AttachDrag(_brand);
        AttachDrag(_brandSub);

        var nav = new (string Key, string Text, string Icon)[]
        {
            ("launch", "启动游戏", "▶"),
            ("download", "下载游戏", "↓"),
            ("mods", "模组库", "◆"),
            ("versions", "版本管理", "▦"),
            ("settings", "设置", "⚙"),
            ("logs", "日志", "≡")
        };
        for (int i = 0; i < nav.Length; i++)
        {
            var item = nav[i];
            var button = new RoundButton
            {
                Kind = ButtonKind.Nav,
                Text = item.Text,
                Icon = item.Icon,
                BackColor = Theme.Sidebar,
                Size = new Size(176, 42),
                Location = new Point(14, 96 + i * 48),
                Font = Theme.F(10f),
                Radius = 10
            };
            button.Click += (s, e) => ShowPage(item.Key);
            _navButtons[item.Key] = button;
            _sidebar.Controls.Add(button);
        }

        _accountCard = new RoundedPanel
        {
            Size = new Size(176, 194),
            Location = new Point(14, 500),
            BackColor = Theme.Sidebar,
            FillColor = Theme.Surface,
            StrokeColor = Theme.Border,
            Radius = 12
        };
        _avatar = new AvatarControl { Location = new Point(14, 14), Size = new Size(40, 40), BackColor = Theme.Surface };
        _accountName = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(62, 15),
            Size = new Size(104, 22),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            Font = Theme.F(10f, FontStyle.Bold),
            Text = "Player",
            UseMnemonic = false
        };
        _accountMode = new Label
        {
            AutoSize = true,
            Location = new Point(62, 37),
            BackColor = Theme.Surface,
            ForeColor = Theme.Muted,
            Font = Theme.F(8.5f),
            Text = "离线模式",
            UseMnemonic = false
        };
        var divider = new Panel { Location = new Point(14, 66), Size = new Size(148, 1), BackColor = Theme.Border };
        var versionCaption = new Label
        {
            AutoSize = true,
            Location = new Point(14, 76),
            BackColor = Theme.Surface,
            ForeColor = Theme.Faint,
            Font = Theme.F(8f),
            Text = "当前版本",
            UseMnemonic = false
        };
        _accountVersion = new Label
        {
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(14, 95),
            Size = new Size(148, 22),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            Font = Theme.F(9.5f),
            Text = "未选择版本",
            UseMnemonic = false
        };
        var versionMeta = new Label
        {
            AutoSize = true,
            Location = new Point(14, 116),
            BackColor = Theme.Surface,
            ForeColor = Theme.Faint,
            Font = Theme.F(8f),
            Text = "Mojang 官方原版",
            UseMnemonic = false
        };
        _accountButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "登录账号",
            Location = new Point(14, 146),
            Size = new Size(148, 34),
            BackColor = Theme.Surface,
            Font = Theme.F(8.5f, FontStyle.Bold)
        };
        _accountButton.Click += (s, e) => OpenAccountPanel();
        _accountCard.Controls.Add(_avatar);
        _accountCard.Controls.Add(_accountName);
        _accountCard.Controls.Add(_accountMode);
        _accountCard.Controls.Add(divider);
        _accountCard.Controls.Add(versionCaption);
        _accountCard.Controls.Add(_accountVersion);
        _accountCard.Controls.Add(versionMeta);
        _accountCard.Controls.Add(_accountButton);
        _sidebar.Controls.Add(_accountCard);
        _sidebar.Resize += (s, e) =>
        {
            _accountCard.Left = 14;
            _accountCard.Top = Math.Max(360, _sidebar.ClientSize.Height - _accountCard.Height - 16);
        };
    }

    private void BuildPages()
    {
        _launchPage = new LaunchPage();
        _downloadPage = new DownloadPage();
        _versionsPage = new VersionsPage();
        _settingsPage = new SettingsPage();
        _logsPage = new LogsPage();
        _modsPage = new ModsPage();
        _pages["launch"] = _launchPage;
        _pages["download"] = _downloadPage;
        _pages["mods"] = _modsPage;
        _pages["versions"] = _versionsPage;
        _pages["settings"] = _settingsPage;
        _pages["logs"] = _logsPage;
        foreach (var page in _pages.Values)
        {
            page.Visible = false;
            page.Dock = DockStyle.None;
            page.Bounds = _pageHost.ClientRectangle;
            _pageHost.Controls.Add(page);
        }
        _pageHost.Resize += (s, e) =>
        {
            _pageSlideTimer.Stop();
            _slidingPage = null;
            foreach (var page in _pages.Values) page.Bounds = _pageHost.ClientRectangle;
        };
    }

    private void WireEvents()
    {
        _launchPage.StartRequested += () => _ = StartGameAsync(null);
        _launchPage.DownloadRequested += () => ShowPage("download");
        _launchPage.OpenGameDirRequested += () => OpenFolder(_config.GameDirectory);
        _launchPage.RefreshRequested += async () =>
        {
            RefreshInstalled(_selectedVersionId);
            await LoadManifestAsync(force: true);
        };
        _launchPage.VersionSelectionChanged += id => SelectVersionAndSync(id);
        _launchPage.UsernameChanged += () => UpdateSidebar();

        _downloadPage.InstallRequested += entry => _ = InstallVersionAsync(entry);
        _downloadPage.RefreshRequested += () => _ = LoadManifestAsync(force: true);
        _downloadPage.OpenSettingsRequested += () => ShowPage("settings");
        _downloadPage.LanguageChanged += id =>
        {
            _config.LanguageCode = GameLanguages.Find(id).Id;
            AppPaths.SaveConfig(_config);
        };

        _modsPage.SearchRequested += (query, offset, append) => _ = RunModSearchAsync(query, offset, append);
        _modsPage.InstallRequested += hit => _ = InstallModAsync(hit);
        _modsPage.DetailsRequested += OpenModDetails;
        _modsPage.InstallFabricRequested += () => _ = InstallFabricForSelectionAsync();
        _modsPage.ImportLocalModsRequested += () => _ = ImportLocalModsAsync();
        _modsPage.OpenModsFolderRequested += OpenModsFolder;
        _modsPage.ChangeModsDirectoryRequested += ChangeModsDirectory;
        _modsPage.UninstallRequested += hit => _ = UninstallModAsync(hit, true);

        _versionsPage.SelectionChanged += id =>
        {
            if (!string.IsNullOrEmpty(id)) SelectVersionAndSync(id);
        };
        _versionsPage.LaunchRequested += version =>
        {
            SelectVersionAndSync(version.Id);
            ShowPage("launch");
            _ = StartGameAsync(version.Id);
        };
        _versionsPage.DeleteRequested += version => DeleteVersion(version);
        _versionsPage.RefreshRequested += () => RefreshInstalled(_selectedVersionId);
        _versionsPage.OpenGameDirRequested += () => OpenFolder(_config.GameDirectory);

        _settingsPage.SaveRequested += ApplySettings;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _logsPage.SetText(_log.ReadTail(200_000));
        _log.Write($"MCL 启动器已就绪 · 游戏目录：{_config.GameDirectory}");
        await LoadManifestAsync(force: false);
    }

    private void OnLogLine(string line)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            if (InvokeRequired) BeginInvoke(new Action(() => _logsPage.AppendLine(line)));
            else _logsPage.AppendLine(line);
        }
        catch
        {
            // Ignore UI-thread shutdown races.
        }
    }

    private void UpdateConfigUi()
    {
        _launchPage.SetGameDirectory(_config.GameDirectory);
        _launchPage.SetJavaInfo(_config.UseOfficialJava, _config.CustomJavaPath);
        _settingsPage.Bind(_config);
    }

    private void UpdateSidebar()
    {
        string name = _launchPage.Username;
        if (string.IsNullOrEmpty(name)) name = "Player";
        _accountName.Text = name;
        _avatar.Initial = name;
        _accountMode.Text = _msAccount != null
            ? "微软正版 · 在线联机"
            : _extAccount != null
                ? "外置登录 · 在线联机"
                : "离线模式";
        _accountMode.ForeColor = _launchPage.IsOnline ? Theme.AccentHover : Theme.Muted;
        _accountVersion.Text = _selectedVersionId == null ? "未选择版本" : "Minecraft " + _selectedVersionId;
        _accountButton.Text = _launchPage.IsOnline ? "账号管理" : "登录账号";
        _accountButton.Enabled = !_busy && !_gameRunning && !_modsInstallBusy;
    }

    private void UpdateModsTarget()
    {
        ModIconCache.Configure(_config.GameDirectory);
        var installed = _installed.FirstOrDefault(v =>
            string.Equals(v.Id, _selectedVersionId, StringComparison.OrdinalIgnoreCase));
        string loader = installed == null ? "vanilla" : LoaderService.Normalize(installed.Loader);
        string baseVersion = installed == null
            ? ""
            : string.IsNullOrWhiteSpace(installed.GameVersion) ? installed.Id : installed.GameVersion;
        string oldKey = _modsPage.BaseVersion + "|" + _modsPage.TargetLoader + "|" +
                        (_modsPage.HasSelection ? "1" : "0");
        string newKey = baseVersion + "|" + loader + "|" + (installed != null ? "1" : "0");
        if (!string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase))
        {
            CancelModsSearch();
            _modsLoadedKey = "";
        }
        _modsPage.SetTarget(loader, baseVersion,
            installed != null && loader != "vanilla" ? installed.Id : null, installed != null);
        _modsPage.SetModsDirectory(GetModsDirectory());
        _modsPage.SetInstalledProjects(ModInstallStore.LoadProjectIds(GetModsDirectory()));
    }

    private string GetModsDirectory()
    {
        string dir = _config.ModsDirectory;
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(_config.GameDirectory, "mods");
        try { return Path.GetFullPath(dir); }
        catch { return Path.Combine(_config.GameDirectory, "mods"); }
    }

    private async Task EnsureModsLoadedAsync(bool force = false)
    {
        if (!_modsPage.HasSelection || _modsInstallBusy) return;
        string key = _modsPage.BaseVersion + "|" + _modsPage.TargetLoader;
        if (!force && string.Equals(key, _modsLoadedKey, StringComparison.OrdinalIgnoreCase)) return;
        _modsLoadedKey = key;
        await RunModSearchAsync("", 0, false);
    }

    private void CancelModsSearch()
    {
        var cts = _modsSearchCts;
        _modsSearchCts = null;
        try { cts?.Cancel(); } catch { }
        _modsPage.SetSearching(false, false);
    }

    private async Task RunModSearchAsync(string query, int offset, bool append)
    {
        if (!_modsPage.HasSelection) return;
        _modsPage.SetQuery(query);
        string baseVersion = _modsPage.BaseVersion;
        CancelModsSearch();
        var cts = new CancellationTokenSource();
        _modsSearchCts = cts;
        _modsPage.SetSearching(true, append);
        try
        {
            var result = await _modrinth.SearchAsync(query, baseVersion, "fabric", 12, offset, cts.Token);
            if (!ReferenceEquals(cts, _modsSearchCts)) return;
            _modsPage.SetResults(result, append);
        }
        catch (OperationCanceledException)
        {
            // A newer search or target change superseded this request.
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(cts, _modsSearchCts))
            {
                _log.Write("搜索模组失败：" + ex.Message, "WARN");
                _modsPage.SetError("搜索失败：" + ex.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(cts, _modsSearchCts)) _modsSearchCts = null;
            cts.Dispose();
        }
    }

    private async Task InstallModAsync(ModrinthSearchHit hit)
    {
        if (_busy || _gameRunning || _modsInstallBusy)
        {
            _modsPage.FinishInstall(hit.ProjectId, false, "当前有其他操作正在进行，请稍后再试。");
            return;
        }
        _modsInstallBusy = true;
        _modsPage.SetExternalBusy(true);
        bool targetChanged = false;
        try
        {
            var target = _installed.FirstOrDefault(v =>
                string.Equals(v.Id, _selectedVersionId, StringComparison.OrdinalIgnoreCase));
            if (target == null) throw new InvalidOperationException("请先在启动页选择一个已安装的版本。");
            string baseVersion = string.IsNullOrWhiteSpace(target.GameVersion) ? target.Id : target.GameVersion;
            string currentLoader = LoaderService.Normalize(target.Loader);
            var preferred = new List<string>();
            if (LoaderService.IsLoader(currentLoader)) preferred.Add(currentLoader);
            preferred.AddRange(LoaderService.InstallOrder);
            _modsPage.SetIndeterminate($"正在分析「{hit.Title}」支持的加载器…");
            string? loader = await _modrinth.FindCompatibleLoaderAsync(hit.ProjectId, baseVersion,
                preferred, CancellationToken.None);
            if (loader == null)
                throw new InvalidOperationException(
                    $"该模组没有适用于 Minecraft {baseVersion} 的 Fabric / Quilt / NeoForge / Forge 文件。");

            var loaderTarget = _installed.FirstOrDefault(v =>
                LoaderService.Normalize(v.Loader) == loader &&
                string.Equals(v.GameVersion, baseVersion, StringComparison.OrdinalIgnoreCase));
            if (loaderTarget == null)
            {
                var vanilla = _installed.FirstOrDefault(v =>
                                  LoaderService.Normalize(v.Loader) == "vanilla" &&
                                  string.Equals(v.Id, baseVersion, StringComparison.OrdinalIgnoreCase))
                              ?? _installed.FirstOrDefault(v =>
                                  LoaderService.Normalize(v.Loader) == "vanilla" &&
                                  string.Equals(v.GameVersion, baseVersion, StringComparison.OrdinalIgnoreCase));
                if (vanilla == null)
                    throw new InvalidOperationException(
                        $"安装 {LoaderService.DisplayName(loader)} 需要先安装 Mojang 官方原版 Minecraft {baseVersion}。");
                _modsPage.SetIndeterminate($"正在为 Minecraft {baseVersion} 安装 {LoaderService.DisplayName(loader)}…");
                string javaExecutable = "";
                if (loader is "forge" or "neoforge")
                {
                    var baseDetails = VersionDetails.Parse(
                        await File.ReadAllTextAsync(vanilla.JsonPath, CancellationToken.None));
                    var java = await _javaService.EnsureAsync(baseDetails, _config.DownloadThreads, null,
                        stage =>
                        {
                            _log.Write("Java：" + stage);
                            _modsPage.SetStatus(stage);
                        }, CancellationToken.None);
                    javaExecutable = java.JavaExecutable;
                }
                var installedLoader = await _loaderService.EnsureLoaderAsync(_config.GameDirectory, vanilla, loader,
                    javaExecutable, CancellationToken.None, stage =>
                    {
                        _log.Write($"加载器[{LoaderService.DisplayName(loader)}]：" + stage);
                        _modsPage.SetStatus(stage);
                    });
                RefreshInstalled(installedLoader.Id);
                targetChanged = true;
                loaderTarget = _installed.FirstOrDefault(v =>
                                   string.Equals(v.Id, installedLoader.Id, StringComparison.OrdinalIgnoreCase))
                               ?? installedLoader;
                _log.Write($"{LoaderService.DisplayName(loader)} 实例已就绪：{loaderTarget.Id}。");
            }
            else if (!string.Equals(_selectedVersionId, loaderTarget.Id, StringComparison.OrdinalIgnoreCase))
            {
                RefreshInstalled(loaderTarget.Id);
                targetChanged = true;
            }

            string mcVersion = baseVersion;
            string modsDir = GetModsDirectory();
            Directory.CreateDirectory(modsDir);
            _modsPage.SetIndeterminate($"正在解析「{hit.Title}」及必需依赖…");
            string lastLoggedFile = "";
            var installProgress = new Progress<ModrinthInstallProgress>(p =>
            {
                _modsPage.SetInstallProgress(p);
                if (!string.IsNullOrEmpty(p.CurrentFile) &&
                    !string.Equals(p.CurrentFile, lastLoggedFile, StringComparison.OrdinalIgnoreCase))
                {
                    lastLoggedFile = p.CurrentFile;
                    _log.Write($"模组下载：{p.CurrentFile}（{p.FilesDone}/{p.FilesTotal}）");
                }
            });
            var result = await _modrinth.InstallProjectAsync(hit.ProjectId, mcVersion, loader, modsDir,
                installProgress, CancellationToken.None);
            bool recorded = ModInstallStore.Record(modsDir, result.Items);
            string summary = $"已安装「{hit.Title}」：{result.Items.Count} 个文件（含必需依赖，加载器：{LoaderService.DisplayName(loader)}）。重启 {loaderTarget.Id} 后生效。";
            if (result.UsedFallbackVersion)
            {
                summary += $" 注意：该模组没有声明支持 Minecraft {mcVersion}，已安装其最新可用的 {LoaderService.DisplayName(loader)} 文件。";
                _log.Write($"模组 {hit.Title} 没有 Minecraft {mcVersion} 的标记，已强制安装最新 {loader} 版本，启动时可能被加载器拒绝。", "WARN");
            }
            _modsPage.SetExternalBusy(false);
            _modsPage.FinishInstall(hit.ProjectId, true, summary);
            var installedIds = new HashSet<string>(ModInstallStore.LoadProjectIds(modsDir), StringComparer.OrdinalIgnoreCase);
            foreach (var item in result.Items) installedIds.Add(item.ProjectId);
            _modsPage.SetInstalledProjects(installedIds);
            if (!recorded)
                _log.Write("模组安装记录保存失败；本次会话仍显示已安装，下次启动可能需要重新安装。", "WARN");
            _log.Write(summary);
        }
        catch (Exception ex)
        {
            _modsPage.SetExternalBusy(false);
            _modsPage.FinishInstall(hit.ProjectId, false, "安装失败：" + ex.Message);
            _log.Write($"安装模组 {hit.Title} 失败：{ex.Message}", "ERROR");
            if (!IsDisposed)
                MessageBox.Show(this, "安装模组失败：\r\n" + ex.Message, "模组库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _modsInstallBusy = false;
            _modsPage.SetExternalBusy(false);
            if (targetChanged && _currentPage == "mods")
                await EnsureModsLoadedAsync(force: true);
        }
    }

    private async Task InstallFabricForSelectionAsync()
    {
        if (_busy || _gameRunning || _modsInstallBusy) return;
        var target = _installed.FirstOrDefault(v =>
            string.Equals(v.Id, _selectedVersionId, StringComparison.OrdinalIgnoreCase));
        if (target == null || string.Equals(target.Loader, "fabric", StringComparison.OrdinalIgnoreCase)) return;
        _modsInstallBusy = true;
        _modsPage.SetExternalBusy(true);
        _modsPage.SetIndeterminate("正在安装 Fabric…");
        try
        {
            string baseVersion = string.IsNullOrWhiteSpace(target.GameVersion) ? target.Id : target.GameVersion;
            _modsPage.SetIndeterminate($"正在为 Minecraft {baseVersion} 安装 Fabric…");
            var fabric = await _fabricService.EnsureFabricAsync(_config.GameDirectory, target, CancellationToken.None,
                stage => { _log.Write("Fabric：" + stage); _modsPage.SetIndeterminate(stage); });
            RefreshInstalled(fabric.Id);
            _log.Write($"Fabric 实例已就绪：{fabric.Id}。");
        }
        catch (Exception ex)
        {
            _log.Write("安装 Fabric 失败：" + ex.Message, "ERROR");
            _modsPage.SetStatus("安装 Fabric 失败：" + ex.Message);
            if (!IsDisposed)
                MessageBox.Show(this, "安装 Fabric 失败：\r\n" + ex.Message, "模组库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _modsInstallBusy = false;
            _modsPage.SetExternalBusy(false);
            _modsPage.EndProgress();
            if (_currentPage == "mods") await EnsureModsLoadedAsync(force: true);
        }
    }

    private void OpenModsFolder()
    {
        string dir = GetModsDirectory();
        try { Directory.CreateDirectory(dir); } catch { }
        OpenFolder(dir);
    }

    private void ChangeModsDirectory()
    {
        if (_modsInstallBusy)
        {
            _modsPage.SetStatus("当前正在安装模组，请稍后再更改模组目录。");
            return;
        }
        string current = GetModsDirectory();
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择模组存放目录（mods 文件夹）",
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(current) ? current : _config.GameDirectory
        };
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath)) return;
        try
        {
            string chosen = Path.GetFullPath(dialog.SelectedPath);
            Directory.CreateDirectory(chosen);
            string defaultDir = Path.GetFullPath(Path.Combine(_config.GameDirectory, "mods"));
            _config.ModsDirectory = string.Equals(chosen, defaultDir, StringComparison.OrdinalIgnoreCase) ? "" : chosen;
            _config.Normalize();
            AppPaths.SaveConfig(_config);
            _log.Write("模组目录已设置为：" + GetModsDirectory());
            UpdateModsTarget();
            _modsPage.SetStatus("模组目录已更改：" + GetModsDirectory());
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "更改模组目录失败：\r\n" + ex.Message, "模组库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ImportLocalModsAsync()
    {
        if (_busy || _gameRunning || _modsInstallBusy)
        {
            _modsPage.SetStatus("当前有其他操作正在进行，请稍后再导入。");
            return;
        }
        using var picker = new OpenFileDialog
        {
            Title = "选择要导入的本地模组文件",
            Multiselect = true,
            Filter = "Minecraft 模组 (*.jar)|*.jar|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK || picker.FileNames.Length == 0) return;
        string modsDir = GetModsDirectory();
        Directory.CreateDirectory(modsDir);
        bool overwrite = true;
        var conflicts = picker.FileNames.Where(src =>
        {
            string dest = Path.Combine(modsDir, Path.GetFileName(src));
            return File.Exists(dest) && !string.Equals(Path.GetFullPath(src), Path.GetFullPath(dest),
                StringComparison.OrdinalIgnoreCase);
        }).ToList();
        if (conflicts.Count > 0)
        {
            var answer = MessageBox.Show(this,
                $"模组目录里已有 {conflicts.Count} 个同名文件。\r\n选择「是」覆盖，选择「否」保留现有文件并跳过。",
                "导入本地模组", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            overwrite = answer == DialogResult.Yes;
        }
        _modsInstallBusy = true;
        _modsPage.SetExternalBusy(true);
        _modsPage.SetIndeterminate($"正在导入本地模组（{picker.FileNames.Length} 个文件）…");
        bool targetChanged = false;
        try
        {
            var items = new List<ModrinthInstallItem>();
            int copied = 0, matched = 0;
            var selected = _installed.FirstOrDefault(v =>
                string.Equals(v.Id, _selectedVersionId, StringComparison.OrdinalIgnoreCase));
            string baseVersion = selected == null
                ? ""
                : string.IsNullOrWhiteSpace(selected.GameVersion) ? selected.Id : selected.GameVersion;
            string currentLoader = selected == null ? "vanilla" : LoaderService.Normalize(selected.Loader);
            for (int i = 0; i < picker.FileNames.Length; i++)
            {
                string source = picker.FileNames[i];
                string fileName = Path.GetFileName(source);
                string target = Path.Combine(modsDir, fileName);
                _modsPage.SetStatus($"正在导入 {fileName}（{i + 1}/{picker.FileNames.Length}）…");
                string? neededLoader = selected == null || string.IsNullOrWhiteSpace(baseVersion)
                    ? null
                    : DetectLocalModLoader(source, currentLoader);
                if (neededLoader != null && !string.Equals(neededLoader, currentLoader, StringComparison.OrdinalIgnoreCase))
                {
                    _modsPage.SetIndeterminate($"检测到 {LoaderService.DisplayName(neededLoader)} 模组，正在准备加载器…");
                    var loaderTarget = await FindOrInstallLoaderAsync(baseVersion, neededLoader, CancellationToken.None);
                    if (loaderTarget != null)
                    {
                        RefreshInstalled(loaderTarget.Id);
                        targetChanged = true;
                        currentLoader = neededLoader;
                    }
                }
                bool sameFile = string.Equals(Path.GetFullPath(source), Path.GetFullPath(target),
                    StringComparison.OrdinalIgnoreCase);
                if (!sameFile && File.Exists(target) && !overwrite) continue;
                if (!sameFile) File.Copy(source, target, overwrite);
                copied++;
                string sha1;
                await using (var stream = File.OpenRead(target))
                    sha1 = Convert.ToHexString(await SHA1.HashDataAsync(stream));
                var version = await _modrinth.LookupVersionByHashAsync(sha1);
                if (version != null && !string.IsNullOrWhiteSpace(version.ProjectId))
                {
                    matched++;
                    items.Add(new ModrinthInstallItem
                    {
                        ProjectId = version.ProjectId,
                        ProjectName = version.Name,
                        FileName = fileName
                    });
                }
            }
            if (items.Count > 0) ModInstallStore.Record(modsDir, items);
            _modsPage.SetInstalledProjects(ModInstallStore.LoadProjectIds(modsDir));
            string message = $"已导入 {copied} 个本地模组文件" +
                             (matched > 0 ? $"，其中 {matched} 个已匹配 Modrinth 安装记录。" : "。");
            _modsPage.SetStatus(message);
            _log.Write(message);
            await Task.Delay(300);
        }
        catch (Exception ex)
        {
            string message = "导入本地模组失败：" + ex.Message;
            _modsPage.SetStatus(message);
            _log.Write(message, "ERROR");
            if (!IsDisposed)
                MessageBox.Show(this, message, "模组库", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _modsInstallBusy = false;
            _modsPage.SetExternalBusy(false);
            _modsPage.EndProgress();
            if (targetChanged && _currentPage == "mods")
                await EnsureModsLoadedAsync(force: true);
        }
    }

    private static string? DetectLocalModLoader(string jarPath, string preferredLoader)
    {
        try
        {
            using var zip = ZipFile.OpenRead(jarPath);
            var names = new HashSet<string>(
                zip.Entries.Select(e => e.FullName.Replace('\\', '/')),
                StringComparer.OrdinalIgnoreCase);
            bool fabric = names.Contains("fabric.mod.json");
            bool quilt = names.Contains("quilt.mod.json");
            bool neoforge = names.Contains("META-INF/neoforge.mods.toml");
            bool forge = names.Contains("META-INF/mods.toml");
            var order = new List<string>();
            if (LoaderService.IsLoader(preferredLoader)) order.Add(LoaderService.Normalize(preferredLoader));
            order.AddRange(LoaderService.InstallOrder);
            foreach (string loader in order.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (loader == "fabric" && fabric) return loader;
                if (loader == "quilt" && quilt) return loader;
                if (loader == "neoforge" && neoforge) return loader;
                if (loader == "forge" && forge) return loader;
            }
        }
        catch
        {
            // Not a readable mod jar; the caller still copies the selected file.
        }
        return null;
    }

    private async Task<InstalledVersion?> FindOrInstallLoaderAsync(string baseVersion, string loader,
        CancellationToken ct)
    {
        loader = LoaderService.Normalize(loader);
        var existing = _installed.FirstOrDefault(v =>
            LoaderService.Normalize(v.Loader) == loader &&
            string.Equals(v.GameVersion, baseVersion, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing;
        var vanilla = _installed.FirstOrDefault(v =>
                          LoaderService.Normalize(v.Loader) == "vanilla" &&
                          string.Equals(v.Id, baseVersion, StringComparison.OrdinalIgnoreCase))
                      ?? _installed.FirstOrDefault(v =>
                          LoaderService.Normalize(v.Loader) == "vanilla" &&
                          string.Equals(v.GameVersion, baseVersion, StringComparison.OrdinalIgnoreCase));
        if (vanilla == null)
            throw new InvalidOperationException(
                $"安装 {LoaderService.DisplayName(loader)} 需要先安装 Mojang 官方原版 Minecraft {baseVersion}。");
        string javaExecutable = "";
        if (loader is "forge" or "neoforge")
        {
            var baseDetails = VersionDetails.Parse(
                await File.ReadAllTextAsync(vanilla.JsonPath, ct));
            _modsPage.SetIndeterminate($"正在准备 {LoaderService.DisplayName(loader)} 所需 Java…");
            var java = await _javaService.EnsureAsync(baseDetails, _config.DownloadThreads, null,
                stage =>
                {
                    _log.Write("Java：" + stage);
                    _modsPage.SetStatus(stage);
                }, ct);
            javaExecutable = java.JavaExecutable;
        }
        _modsPage.SetIndeterminate($"正在为 Minecraft {baseVersion} 安装 {LoaderService.DisplayName(loader)}…");
        var installedLoader = await _loaderService.EnsureLoaderAsync(_config.GameDirectory, vanilla, loader,
            javaExecutable, ct, stage =>
            {
                _log.Write($"加载器[{LoaderService.DisplayName(loader)}]：" + stage);
                _modsPage.SetStatus(stage);
            });
        _log.Write($"{LoaderService.DisplayName(loader)} 实例已就绪：{installedLoader.Id}。");
        return installedLoader;
    }

    private async Task UninstallModAsync(ModrinthSearchHit hit, bool ask)
    {
        if (_busy || _gameRunning || _modsInstallBusy)
        {
            _modsPage.SetStatus("当前有其他操作正在进行，请稍后再卸载。");
            return;
        }
        if (ask)
        {
            var answer = MessageBox.Show(this, $"确定卸载「{hit.Title}」吗？\r\n会删除该模组在模组目录中的文件。",
                "卸载模组", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;
        }
        string modsDir = GetModsDirectory();
        _modsInstallBusy = true;
        _modsPage.SetExternalBusy(true);
        _modsPage.BeginUninstall(hit.ProjectId, hit.Title);
        var timer = Stopwatch.StartNew();
        try
        {
            var progress = new Progress<ModUninstallProgress>(_modsPage.SetUninstallProgress);
            var result = await Task.Run(() => ModInstallStore.Uninstall(modsDir, hit.ProjectId, progress));
            int elapsed = (int)timer.ElapsedMilliseconds;
            if (elapsed < 450) await Task.Delay(450 - elapsed);
            _modsPage.SetInstalledProjects(ModInstallStore.LoadProjectIds(modsDir));
            string message;
            if (result.RemainingFiles.Count > 0)
                message = $"卸载「{hit.Title}」没有完成：{result.RemainingFiles.Count} 个文件被占用，请关闭游戏窗口后再试。";
            else if (result.RemovedFiles.Count > 0)
                message = $"已卸载「{hit.Title}」：删除 {result.RemovedFiles.Count} 个文件。";
            else
                message = "没有找到该模组的安装记录或文件。";
            _modsPage.FinishUninstall(message);
            _log.Write(message, result.RemainingFiles.Count > 0 ? "WARN" : "INFO");
            await Task.Delay(260);
        }
        catch (Exception ex)
        {
            _modsPage.SetInstalledProjects(ModInstallStore.LoadProjectIds(modsDir));
            string message = "卸载模组失败：" + ex.Message;
            _modsPage.FinishUninstall(message);
            _log.Write(message, "ERROR");
        }
        finally
        {
            _modsInstallBusy = false;
            _modsPage.SetExternalBusy(false);
            _modsPage.EndProgress();
        }
    }

    private void OpenModDetails(ModrinthSearchHit hit)
    {
        using var dialog = new ModDetailForm(_modrinth, hit, _modsPage.IsInstalled(hit.ProjectId));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (dialog.InstallRequested)
        {
            if (!_modsPage.InstallFromDetails(hit))
            {
                _log.Write("当前有操作正在进行，请稍后再从详情页安装模组。", "WARN");
                MessageBox.Show(this, "当前有操作正在进行，请稍后再点击安装。", "模组库",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        else if (dialog.UninstallRequested)
        {
            _ = UninstallModAsync(hit, false);
        }
    }

    private void RefreshInstalled(string? preferId)
    {
        try
        {
            _installed = _mc.GetInstalledVersions(_config.GameDirectory);
        }
        catch (Exception ex)
        {
            _installed = new List<InstalledVersion>();
            _log.Write("扫描已安装版本失败：" + ex.Message, "ERROR");
        }
        var ids = _installed.Select(v => v.Id).ToList();
        string? sel = !string.IsNullOrEmpty(preferId) ? preferId : _config.LastVersion;
        if (sel == null || !ids.Any(id => string.Equals(id, sel, StringComparison.OrdinalIgnoreCase)))
            sel = _installed.Count > 0 ? _installed[0].Id : null;
        _selectedVersionId = sel;
        _config.LastVersion = sel ?? "";
        string offlineName = _launchPage.OfflineUsername;
        _config.Username = string.IsNullOrWhiteSpace(offlineName) ? _config.Username : offlineName;
        _config.MemoryMB = _launchPage.MemoryMB;
        AppPaths.SaveConfig(_config);

        _downloadPage.SetInstalled(ids);
        _versionsPage.SetVersions(_installed, sel);
        _launchPage.SetInstalled(_installed, sel);
        UpdateSidebar();
        UpdateModsTarget();
        if (_currentPage == "mods") _ = EnsureModsLoadedAsync();
    }

    private void SelectVersionAndSync(string? id)
    {
        if (string.Equals(_selectedVersionId, id, StringComparison.OrdinalIgnoreCase)) return;
        _selectedVersionId = id;
        _config.LastVersion = id ?? "";
        _launchPage.SelectVersion(id);
        _versionsPage.SelectVersion(id);
        UpdateSidebar();
        UpdateModsTarget();
        if (_currentPage == "mods") _ = EnsureModsLoadedAsync();
        AppPaths.SaveConfig(_config);
    }

    private async Task LoadManifestAsync(bool force)
    {
        int requestId = ++_manifestRequestId;
        if (_manifest == null)
            _downloadPage.SetLoading("正在获取 Mojang 官方版本列表…");
        if (force) _log.Write("正在刷新 Mojang 官方版本列表…");
        try
        {
            var manifest = await _mc.GetManifestAsync(force, CancellationToken.None);
            if (requestId != _manifestRequestId) return;
            _manifest = manifest;
            var ids = _installed.Select(v => v.Id);
            _downloadPage.SetManifest(manifest, ids);
            _launchPage.SetManifest(manifest);
            _log.Write($"官方版本列表已加载：共 {manifest.Versions.Count} 个版本，最新正式版 {manifest.Latest.Release}，最新快照 {manifest.Latest.Snapshot}。");
        }
        catch (Exception ex)
        {
            if (requestId != _manifestRequestId) return;
            _log.Write("获取官方版本列表失败：" + ex.Message, "ERROR");
            if (_manifest == null)
            {
                _downloadPage.SetLoadError("无法获取 Mojang 官方版本列表。\n请检查网络连接后点击「刷新列表」。");
                _idleStatus = "获取版本列表失败，详情见日志";
                UpdateIdleFooter();
            }
        }
    }

    private void ShowPage(string key)
    {
        if (!_pages.ContainsKey(key)) return;
        bool alreadyVisible = string.Equals(_currentPage, key, StringComparison.Ordinal) &&
                              _pages[key].Visible;
        if (alreadyVisible)
        {
            if (key == "mods") _ = EnsureModsLoadedAsync();
            return;
        }
        FinishPageSlide();
        _currentPage = key;
        foreach (var kv in _pages) kv.Value.Visible = kv.Key == key;
        foreach (var kv in _navButtons) kv.Value.Selected = kv.Key == key;
        _titleBarPage.Text = _pageTitles.GetValueOrDefault(key, "");
        if (key == "logs") _logsPage.ScrollToEnd();
        var page = _pages[key];
        var host = _pageHost.ClientRectangle;
        page.Bounds = new Rectangle(18, 0, host.Width, host.Height);
        _slidingPage = page;
        _pageSlideStart = Environment.TickCount64;
        _pageSlideTimer.Stop();
        _pageSlideTimer.Start();
        if (key == "mods") _ = EnsureModsLoadedAsync();
    }

    private void StepPageSlide()
    {
        var page = _slidingPage;
        if (page == null || page.IsDisposed)
        {
            FinishPageSlide();
            return;
        }
        double t = Math.Clamp((Environment.TickCount64 - _pageSlideStart) / 180.0, 0, 1);
        double eased = 1 - Math.Pow(1 - t, 3);
        page.Left = (int)Math.Round(18 * (1 - eased));
        if (t >= 1) FinishPageSlide();
    }

    private void FinishPageSlide()
    {
        _pageSlideTimer.Stop();
        var page = _slidingPage;
        _slidingPage = null;
        if (page != null && !page.IsDisposed)
            page.Bounds = _pageHost.ClientRectangle;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _footerProgress.Value = 0;
            _footerPercent.Text = "0%";
            _footerProgress.Visible = true;
            _footerPercent.Visible = true;
            _cancelButton.Visible = true;
            _cancelButton.Enabled = true;
            _footerRight.Visible = false;
        }
        else
        {
            _footerProgress.Visible = false;
            _footerPercent.Visible = false;
            _cancelButton.Visible = false;
            _footerRight.Visible = true;
            _footerStatus.Text = _idleStatus;
        }
        _footerRow.Height = busy ? 76 : 36;
        _launchPage.SetBusy(busy);
        _downloadPage.SetBusy(busy);
        _modsPage.SetExternalBusy(busy);
        _versionsPage.SetBusy(busy);
        _settingsPage.SetBusy(busy);
        LayoutFooter();
        if (!busy) UpdateIdleFooter();
    }

    private void EndOperation()
    {
        try { _cts?.Dispose(); } catch { }
        _cts = null;
        SetBusy(false);
    }

    private void LayoutFooter()
    {
        int w = _footer.ClientSize.Width;
        if (w <= 0) return;
        if (_busy)
        {
            _footerStatus.SetBounds(24, 9, Math.Max(80, w - 150), 22);
            _footerPercent.SetBounds(w - 124, 9, 96, 22);
            _footerProgress.SetBounds(24, 48, Math.Max(80, w - 48), 8);
            _cancelButton.SetBounds(w - 112, 22, 88, 32);
        }
        else
        {
            _footerStatus.SetBounds(24, 7, Math.Max(80, w - 210), 20);
            _footerRight.Location = new Point(Math.Max(24, w - 24 - _footerRight.Width), 8);
        }
    }

    private void UpdateIdleFooter()
    {
        if (!_busy) _footerStatus.Text = _idleStatus;
    }

    private void SetStage(string text)
    {
        _stageText = text;
        if (_busy) _footerStatus.Text = text;
    }

    private void PostStage(string text)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => SetStage(text))); } catch { }
        }
        else
        {
            SetStage(text);
        }
    }

    private void ResetProgress()
    {
        _footerProgress.Value = 0;
        _footerPercent.Text = "0%";
    }

    private void OnDownloadProgress(DownloadProgress p)
    {
        if (!_busy || IsDisposed) return;
        _footerProgress.Value = p.Fraction;
        _footerPercent.Text = $"{(int)Math.Floor(p.Fraction * 100)}%";
        _footerStatus.Text = $"{_stageText}  ·  {SystemInfo.FormatBytes(p.DoneBytes)} / {SystemInfo.FormatBytes(p.TotalBytes)}  ·  {p.FilesDone}/{p.FilesTotal}";
    }

    private async Task InstallVersionAsync(VersionEntry entry)
    {
        if (_busy || _modsInstallBusy)
        {
            _log.Write("已有任务正在进行，请等待任务结束或先取消。", "WARN");
            return;
        }
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true);
        SetStage($"正在获取 {entry.Id} 的官方版本清单…");
        ResetProgress();
        _log.Write($"开始安装 Minecraft {entry.Id}（{VersionListView.TypeLabel(entry.Type)}，发布于 {entry.ReleaseDate:yyyy-MM-dd}）");
        try
        {
            var details = await _mc.GetVersionDetailsAsync(entry, ct);
            IProgress<DownloadProgress> progress = new Progress<DownloadProgress>(OnDownloadProgress);
            Action<string> stage = PostStage;
            await _mc.InstallVersionAsync(details, entry, _config.GameDirectory, _config.DownloadThreads,
                true, progress, stage, ct);
            RefreshInstalled(entry.Id);

            ResetProgress();
            SetStage("准备官方 Java 运行时…");
            var java = await _javaService.EnsureAsync(details, _config.DownloadThreads, progress, stage, ct);
            _log.Write($"Java 运行时已就绪：{java.VersionName}（{java.JavaExecutable}）");
            var language = _downloadPage.SelectedLanguage;
            string appliedCode = GameLanguages.Apply(_config.GameDirectory, details, language);
            _config.LanguageCode = language.Id;
            AppPaths.SaveConfig(_config);
            _log.Write($"游戏语言已设置为 {language.DisplayName}（lang:{appliedCode}）。");
            _log.Write($"Minecraft {entry.Id} 安装完成，可立即启动。");
            _idleStatus = $"安装完成：Minecraft {entry.Id}";
            ShowPage("launch");
        }
        catch (OperationCanceledException)
        {
            _idleStatus = "已取消安装";
            _log.Write($"已取消安装 Minecraft {entry.Id}。", "WARN");
        }
        catch (Exception ex)
        {
            _idleStatus = "安装失败，详情见日志";
            _log.Write($"安装 {entry.Id} 失败：{ex.Message}", "ERROR");
            if (!IsDisposed)
                MessageBox.Show(this, "安装失败：\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task StartGameAsync(string? id)
    {
        if (_busy || _gameRunning || _modsInstallBusy)
        {
            if (_gameRunning) _log.Write("游戏已在运行中。", "WARN");
            return;
        }
        id ??= _selectedVersionId;
        if (string.IsNullOrEmpty(id))
        {
            ShowPage("download");
            return;
        }
        var installed = _installed.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
        if (installed == null)
        {
            RefreshInstalled(id);
            installed = _installed.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
            if (installed == null)
            {
                MessageBox.Show(this, $"未找到已安装的版本：{id}。请重新安装后再启动。", "MCL",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        bool online = _msAccount != null || _extAccount != null;
        string username = _msAccount?.Name ?? _extAccount?.Name ?? _launchPage.Username;
        if (!online && (username.Length < 1 || username.Length > 16 || username.Any(char.IsWhiteSpace)))
        {
            MessageBox.Show(this, "玩家名称需为 1–16 个字符，且不能包含空格。", "MCL",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            ShowPage("launch");
            _launchPage.FocusUsername();
            return;
        }

        if (!online) _config.Username = _launchPage.OfflineUsername;
        _config.MemoryMB = _launchPage.MemoryMB;
        _config.LastVersion = id;
        AppPaths.SaveConfig(_config);

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true);
        SetStage("校对游戏文件…");
        ResetProgress();
        string accountKind = _msAccount != null ? "微软正版" : _extAccount != null ? "外置认证" : "离线";
        _log.Write($"准备启动 Minecraft {id}（{accountKind}账号 {username}，内存 {_config.MemoryMB} MB）…");
        try
        {
            IProgress<DownloadProgress> progress = new Progress<DownloadProgress>(OnDownloadProgress);
            Action<string> stage = PostStage;
            if (string.Equals(installed.Loader, "fabric", StringComparison.OrdinalIgnoreCase))
            {
                SetStage("检查 Fabric 实例库文件…");
                installed = await _fabricService.RepairIfNeededAsync(_config.GameDirectory, installed, ct, PostStage);
            }
            await _mc.PrepareForLaunchAsync(installed, _config.GameDirectory, _config.DownloadThreads,
                false, progress, stage, ct);

            var details = VersionDetails.Parse(await File.ReadAllTextAsync(installed.JsonPath, ct));
            string optionsPath = Path.Combine(_config.GameDirectory, "options.txt");
            if (!File.Exists(optionsPath))
            {
                var defaultLanguage = GameLanguages.Find(_config.LanguageCode);
                string appliedCode = GameLanguages.Apply(_config.GameDirectory, details, defaultLanguage);
                _log.Write($"未找到 options.txt，已应用默认语言：{defaultLanguage.DisplayName}（lang:{appliedCode}）。");
            }
            JavaRuntimeInfo java;
            if (_config.UseOfficialJava)
            {
                ResetProgress();
                SetStage("检查官方 Java 运行时…");
                java = await _javaService.EnsureAsync(details, _config.DownloadThreads, progress, stage, ct);
            }
            else
            {
                ResetProgress();
                SetStage("验证自定义 Java…");
                java = await _javaService.InspectCustomJavaAsync(_config.CustomJavaPath, ct);
            }

            if (java.MajorVersion > 0 && details.JavaMajor > 0 && java.MajorVersion < details.JavaMajor)
                throw new InvalidOperationException(
                    $"Minecraft {id} 需要 Java {details.JavaMajor} 或更高版本，当前 Java 为 {java.MajorVersion}。请在设置中改回自动使用官方 Java，或选择更高版本的 Java。");

            ct.ThrowIfCancellationRequested();
            LaunchAccount launchAccount;
            if (_msAccount != null)
            {
                ResetProgress();
                SetStage("检查微软账号登录…");
                _msAccount = await _msAuth.EnsureFreshAsync(_msAccount, ct);
                if (!MicrosoftAccountStore.Save(_msAccount))
                    _log.Write("账号登录状态保存失败；本次仍可正常联机，下次启动需要重新登录。", "WARN");
                launchAccount = new LaunchAccount
                {
                    Username = _msAccount.Name,
                    Uuid = _msAccount.Uuid,
                    AccessToken = _msAccount.AccessToken,
                    UserType = _msAccount.UserType,
                    Xuid = _msAccount.Xuid,
                    ClientId = _msAccount.ClientId,
                    UserProperties = "{}",
                    Online = true
                };
                username = _msAccount.Name;
                _log.Write($"微软正版账号验证通过：{username}（可进入正版服务器与 Realms）。");
            }
            else if (_extAccount != null)
            {
                ResetProgress();
                SetStage("验证外置账号登录…");
                _extAccount = await _externalAuth.EnsureValidAsync(_extAccount, ct);
                if (!ExternalAccountStore.Save(_extAccount))
                    _log.Write("外置账号登录状态保存失败；本次仍可正常联机，下次启动需要重新登录。", "WARN");
                SetStage("准备 authlib-injector…");
                string agentPath = await _injector.EnsureAsync(ct);
                launchAccount = new LaunchAccount
                {
                    Username = _extAccount.Name,
                    Uuid = _extAccount.Uuid.Replace("-", ""),
                    AccessToken = _extAccount.AccessToken,
                    UserType = string.IsNullOrWhiteSpace(_extAccount.UserType) ? "msa" : _extAccount.UserType,
                    Xuid = "0",
                    ClientId = "0",
                    UserProperties = "{}",
                    Online = true,
                    AuthlibAgentPath = agentPath,
                    AuthServerUrl = _extAccount.AuthServer
                };
                username = _extAccount.Name;
                _log.Write($"外置认证账号验证通过：{username}（认证服务器：{_extAccount.AuthServer}）。");
            }
            else
            {
                launchAccount = new LaunchAccount
                {
                    Username = username,
                    Uuid = LaunchBuilder.OfflineUuid(username),
                    AccessToken = "0",
                    UserType = "legacy",
                    Xuid = "0",
                    ClientId = "0",
                    UserProperties = "{}",
                    Online = false
                };
                _log.Write("当前为离线账号：只能单人游戏或进入离线模式服务器。");
            }
            SetStage("正在启动游戏…");
            var plan = LaunchBuilder.Build(details, _config.GameDirectory, installed.Directory, installed.JarPath,
                java.JavaExecutable, "1.0.10", launchAccount, _config.MemoryMB,
                string.Equals(installed.Loader, "fabric", StringComparison.OrdinalIgnoreCase)
                    ? GetModsDirectory()
                    : null);
            _log.Write($"使用 Java：{java.VersionName}（{java.JavaExecutable}）");
            if (details.JavaMajor > 0 && java.MajorVersion > details.JavaMajor)
                _log.Write($"Java {java.MajorVersion} 高于版本声明的 Java {details.JavaMajor}；如遇到兼容问题，请在设置中改用自动官方运行时。", "WARN");
            if (LaunchBuilder.NeedsVulkanImeFix(details.Id))
                _log.Write("Minecraft 26.3+ 已自动指定 Vulkan 渲染（--graphicsBackend vulkan），规避 OpenGL 下中文输入法抢占 WASD 按键的问题。");
            _log.Write("启动参数：" + plan.ArgumentDisplay);

            var proc = new Process { StartInfo = plan.StartInfo, EnableRaisingEvents = true };
            proc.Exited += (s, e) =>
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                try { BeginInvoke(new Action(() => HandleGameExited(proc))); } catch { }
            };
            if (!proc.Start()) throw new InvalidOperationException("无法启动游戏进程。");
            AllowSetForegroundWindow(proc.Id);
            _ = ActivateGameWindowAsync(proc);
            _gameProcess = proc;
            _gameRunning = true;
            _runningVersionId = id;
            _launchPage.SetRunning(true, id);
            _versionsPage.SetRunning(true);
            UpdateSidebar();
            _idleStatus = $"游戏已启动：Minecraft {id}（PID {proc.Id}）";
            _log.Write($"游戏已启动：Minecraft {id}，PID {proc.Id}。");
        }
        catch (OperationCanceledException)
        {
            _idleStatus = "已取消启动";
            _log.Write("已取消启动。", "WARN");
        }
        catch (Exception ex)
        {
            _idleStatus = "启动失败，详情见日志";
            _log.Write("启动失败：" + ex.Message, "ERROR");
            if (!IsDisposed)
                MessageBox.Show(this, "启动失败：\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            EndOperation();
        }
    }

    private void HandleGameExited(Process proc)
    {
        if (!ReferenceEquals(_gameProcess, proc)) return;
        int exitCode = 0;
        try { if (proc.HasExited) exitCode = proc.ExitCode; } catch { }
        string? id = _runningVersionId;
        _gameProcess = null;
        _gameRunning = false;
        _runningVersionId = null;
        _launchPage.SetRunning(false, null);
        _versionsPage.SetRunning(false);
        UpdateSidebar();
        if (_minimizedForGame)
        {
            _minimizedForGame = false;
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = _stateBeforeGame == FormWindowState.Minimized
                    ? FormWindowState.Normal
                    : _stateBeforeGame;
                Show();
                Activate();
            }
        }
        if (_launchPage.SelectedVersionId != id)
        {
            // Keep launcher selection unchanged; only running state was cleared.
        }
        _log.Write($"游戏已退出：Minecraft {id}，退出代码 {exitCode}。" +
                   (exitCode != 0 ? " 可查看游戏目录下 logs\\latest.log 获取详情。" : ""),
            exitCode == 0 ? "INFO" : "WARN");
        if (!_busy)
        {
            _idleStatus = exitCode == 0 ? "游戏已退出" : $"游戏异常退出（代码 {exitCode}），详情见日志";
            UpdateIdleFooter();
        }
    }

    private void OpenAccountPanel()
    {
        if (_busy || _gameRunning || _modsInstallBusy) return;
        bool online = _launchPage.IsOnline;
        bool external = online && _extAccount != null;
        using var dialog = new AccountForm(online, external,
            online ? _launchPage.Username : "", _launchPage.OfflineUsername);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        switch (dialog.RequestedAction)
        {
            case AccountFormAction.MicrosoftLogin:
                _ = MicrosoftLoginAsync();
                break;
            case AccountFormAction.ExternalLogin:
                _ = ExternalLoginAsync();
                break;
            case AccountFormAction.Logout:
                LogoutAccount();
                break;
        }
    }

    private async Task MicrosoftLoginAsync()
    {
        if (_busy || _gameRunning || _modsInstallBusy) return;
        using var dialog = new MicrosoftLoginForm(_msAuth);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Account == null) return;

        _msAccount = dialog.Account;
        _extAccount = null;
        ExternalAccountStore.Clear();
        bool saved = MicrosoftAccountStore.Save(_msAccount);
        _launchPage.SetAccount(_msAccount.Name, "microsoft");
        UpdateSidebar();
        _log.Write($"已登录微软正版账号：{_msAccount.Name}（UUID {_msAccount.Uuid}）。");
        if (!saved)
        {
            _log.Write("账号登录状态文件保存失败；本次可先联机，下次启动需要重新登录。", "WARN");
            MessageBox.Show(this, "登录成功，但账号状态保存失败；本次可先联机，下次启动需要重新登录。", "MCL",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        await Task.CompletedTask;
    }

    private async Task ExternalLoginAsync()
    {
        if (_busy || _gameRunning || _modsInstallBusy) return;
        using var dialog = new ExternalLoginForm(_externalAuth, _extAccount?.AuthServer, _extAccount?.LoginName);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Account == null) return;

        _msAccount = null;
        MicrosoftAccountStore.Clear();
        _extAccount = dialog.Account;
        bool saved = ExternalAccountStore.Save(_extAccount);
        _launchPage.SetAccount(_extAccount.Name, "external");
        UpdateSidebar();
        _log.Write($"已登录外置认证账号：{_extAccount.Name}（认证服务器：{_extAccount.AuthServer}）。");
        if (!saved)
        {
            _log.Write("外置账号登录状态保存失败；本次可先联机，下次启动需要重新登录。", "WARN");
            MessageBox.Show(this, "登录成功，但账号状态保存失败；本次可先联机，下次启动需要重新登录。", "MCL",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        await Task.CompletedTask;
    }

    private void LogoutAccount()
    {
        if ((_msAccount == null && _extAccount == null) || _busy || _gameRunning || _modsInstallBusy) return;
        var result = MessageBox.Show(this,
            "退出当前在线账号后将回到离线模式，只能玩单人游戏或进入离线服务器，进不了正版服务器与 Realms。\r\n\r\n确定退出吗？",
            "退出登录", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (result != DialogResult.Yes) return;
        _msAccount = null;
        _extAccount = null;
        MicrosoftAccountStore.Clear();
        ExternalAccountStore.Clear();
        _launchPage.SetAccount(null);
        UpdateSidebar();
        _log.Write("已退出在线账号，当前为离线模式。");
    }

    private async Task ActivateGameWindowAsync(Process proc)
    {
        try
        {
            long deadline = Environment.TickCount64 + 60000;
            while (!proc.HasExited && Environment.TickCount64 < deadline)
            {
                proc.Refresh();
                IntPtr hwnd = proc.MainWindowHandle;
                if (hwnd != IntPtr.Zero)
                {
                    // Let the game finish showing its window before taking focus.
                    await Task.Delay(700);
                    if (proc.HasExited) return;

                    // Try to bring the game to the foreground while the launcher
                    // still owns foreground rights.
                    ForceForeground(hwnd);
                    await Task.Delay(600);
                    if (GetForegroundWindow() == hwnd)
                    {
                        MinimizeForGame();
                        _log.Write("已切换到游戏窗口。");
                        return;
                    }

                    // Minimizing the launcher also stops keystrokes from being
                    // routed into the launcher's text boxes while the game loads.
                    MinimizeForGame();
                    await Task.Delay(200);
                    for (int attempt = 0; attempt < 8; attempt++)
                    {
                        if (proc.HasExited || IsDisposed) return;
                        proc.Refresh();
                        if (proc.MainWindowHandle != IntPtr.Zero) hwnd = proc.MainWindowHandle;
                        ForceForeground(hwnd);
                        await Task.Delay(500);
                        if (GetForegroundWindow() == hwnd)
                        {
                            _log.Write("已切换到游戏窗口。");
                            return;
                        }
                    }
                    return;
                }
                await Task.Delay(500);
            }
        }
        catch
        {
            // Focus hand-off is best effort; do not disturb the running game.
        }
    }

    private void MinimizeForGame()
    {
        if (!_minimizedForGame && WindowState != FormWindowState.Minimized)
        {
            _stateBeforeGame = WindowState;
            _minimizedForGame = true;
            WindowState = FormWindowState.Minimized;
        }
    }

    private static void ForceForeground(IntPtr hwnd)
    {
        uint foregroundProcess = 0;
        uint foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out foregroundProcess);
        uint currentThread = GetCurrentThreadId();
        bool attached = foregroundThread != 0 && foregroundThread != currentThread &&
                        AttachThreadInput(currentThread, foregroundThread, true);
        try
        {
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached) AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    private void DeleteVersion(InstalledVersion version)
    {
        if (_busy || _gameRunning) return;
        var result = MessageBox.Show(this,
            $"确定删除已安装的版本 {version.Id} 吗？\n\n仅删除版本目录：\n{version.Directory}\n\n存档、资源文件和本地库不会删除。",
            "删除版本", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (result != DialogResult.Yes) return;
        try
        {
            _mc.DeleteVersion(version, _config.GameDirectory);
            RefreshInstalled(null);
            _idleStatus = $"已删除版本：{version.Id}";
            UpdateIdleFooter();
        }
        catch (Exception ex)
        {
            _log.Write("删除版本失败：" + ex.Message, "ERROR");
            MessageBox.Show(this, "删除失败：\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplySettings(AppConfig cfg)
    {
        bool dirChanged = !string.Equals(Path.GetFullPath(cfg.GameDirectory), Path.GetFullPath(_config.GameDirectory), StringComparison.OrdinalIgnoreCase);
        _config.GameDirectory = cfg.GameDirectory;
        _config.DownloadThreads = cfg.DownloadThreads;
        _config.UseOfficialJava = cfg.UseOfficialJava;
        _config.CustomJavaPath = cfg.CustomJavaPath;
        _config.Normalize();
        AppPaths.SaveConfig(_config);
        UpdateConfigUi();
        _idleStatus = "设置已保存";
        UpdateIdleFooter();
        _log.Write($"设置已保存：游戏目录 {_config.GameDirectory}，下载线程 {_config.DownloadThreads}，Java {(_config.UseOfficialJava ? "自动（官方运行时）" : "自定义 " + _config.CustomJavaPath)}");
        RefreshInstalled(dirChanged ? null : _selectedVersionId);
    }

    private void OpenFolder(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) path = _config.GameDirectory;
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Write("打开目录失败：" + ex.Message, "WARN");
        }
    }

    private void AttachDrag(Control control)
    {
        control.MouseDown += (s, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks >= 2)
            {
                ToggleMaximize();
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        };
    }

    private void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Normal)
        {
            _restoreBounds = Bounds;
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            WindowState = FormWindowState.Normal;
            if (_restoreBounds.Width > 0 && _restoreBounds.Height > 0)
                Bounds = _restoreBounds;
        }
        _maxButton.Kind = WindowState == FormWindowState.Maximized ? WindowButtonKind.Restore : WindowButtonKind.Maximize;
        _resizeGrip.Visible = WindowState == FormWindowState.Normal;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy)
        {
            var result = MessageBox.Show(this, "后台任务仍在进行，确定退出 MCL 吗？", "MCL",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            try { _cts?.Cancel(); } catch { }
        }
        string name = _launchPage.OfflineUsername;
        if (name.Length is >= 1 and <= 16) _config.Username = name;
        _config.MemoryMB = _launchPage.MemoryMB;
        _config.Normalize();
        AppPaths.SaveConfig(_config);
        _log.Write("MCL 已关闭。");
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { _cts?.Dispose(); } catch { }
        try { _log.Dispose(); } catch { }
        base.OnFormClosed(e);
    }
}
