using System.Diagnostics;
using Mcl.Core;

namespace Mcl.App;

internal sealed class SettingsPage : UserControl
{
    private readonly RoundedTextBox _gameDirBox;
    private readonly RoundedTextBox _javaBox;
    private readonly RoundButton _browseGameButton;
    private readonly RoundButton _openGameButton;
    private readonly RoundButton _browseJavaButton;
    private readonly RoundButton _saveButton;
    private readonly RoundButton _openDataButton;
    private readonly RadioButton _autoJavaRadio;
    private readonly RadioButton _customJavaRadio;
    private readonly ModernSlider _threadsSlider;
    private readonly Label _threadsValue;
    private readonly Label _dataInfo;
    private readonly Label _runtimeInfo;
    private AppConfig _baseConfig = AppConfig.CreateDefault();
    private bool _busy;
    private bool _binding;

    public event Action<AppConfig>? SaveRequested;

    public SettingsPage()
    {
        BackColor = Theme.Bg;
        Dock = DockStyle.Fill;
        Margin = new Padding(0);
        Padding = new Padding(26, 2, 26, 8);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var headerHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            Margin = new Padding(0)
        };
        headerHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerHost.Controls.Add(UiKit.MakeHeader("设置", "游戏目录、下载线程与 Java 运行时"), 0, 0);
        _saveButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "保存设置",
            Size = new Size(112, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 8, 0, 0)
        };
        _saveButton.Click += (s, e) => Save();
        headerHost.Controls.Add(_saveButton, 1, 0);
        root.Controls.Add(headerHost, 0, 0);

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            AutoScroll = true,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.Controls.Add(scroll, 0, 1);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 6,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0),
            Padding = new Padding(0, 0, 2, 4)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 288));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 138));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 2));
        scroll.Controls.Add(content);

        // Game directory card
        var dirCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(20, 14, 20, 12),
            Margin = new Padding(0),
            Radius = 14
        };
        content.Controls.Add(dirCard, 0, 0);
        var dirLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 5,
            Margin = new Padding(0)
        };
        dirLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dirLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dirLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dirLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
        dirLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        dirLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dirCard.Controls.Add(dirLayout);
        dirLayout.Controls.Add(UiKit.Label("游戏目录", Theme.F(12f, FontStyle.Bold), Theme.Text, Theme.Surface), 0, 0);
        dirLayout.Controls.Add(UiKit.Label("官方版本将安装到该目录的 versions、libraries、assets 子目录，可与 PCL / 官方启动器共用。",
            Theme.F(9f), Theme.Muted, Theme.Surface), 0, 1);

        var dirRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0)
        };
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _gameDirBox = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            PlaceholderText = "选择 .minecraft 目录",
            Margin = new Padding(0, 0, 8, 0)
        };
        _browseGameButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "浏览…",
            Size = new Size(76, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0, 0, 6, 0)
        };
        _openGameButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "打开",
            Size = new Size(62, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0)
        };
        _browseGameButton.Click += (s, e) => BrowseGameDirectory();
        _openGameButton.Click += (s, e) => OpenFolder(_gameDirBox.Text.Trim().Trim('"'));
        dirRow.Controls.Add(_gameDirBox, 0, 0);
        dirRow.Controls.Add(_browseGameButton, 1, 0);
        dirRow.Controls.Add(_openGameButton, 2, 0);
        dirLayout.Controls.Add(dirRow, 0, 3);
        dirLayout.Controls.Add(UiKit.Label("修改游戏目录后点击右上角「保存设置」，启动器会重新扫描该目录中已安装的官方版本。", Theme.F(8.5f), Theme.Faint, Theme.Surface), 0, 4);

        // Download + Java card
        var javaCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(20, 14, 20, 12),
            Margin = new Padding(0),
            Radius = 14
        };
        content.Controls.Add(javaCard, 0, 2);
        var javaLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 11,
            Margin = new Padding(0)
        };
        javaLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        javaLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        javaCard.Controls.Add(javaLayout);
        javaLayout.Controls.Add(UiKit.Label("下载与 Java 运行时", Theme.F(12f, FontStyle.Bold), Theme.Text, Theme.Surface), 0, 0);
        javaLayout.Controls.Add(UiKit.Label("并发下载线程数影响下载速度；Java 默认按版本自动匹配 Mojang 官方运行时。",
            Theme.F(9f), Theme.Muted, Theme.Surface), 0, 1);

        var threadsHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        threadsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        threadsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var threadsLabel = UiKit.Label("下载线程数", Theme.F(9f), Theme.Muted, Theme.Surface);
        threadsLabel.AutoSize = false;
        threadsLabel.Dock = DockStyle.Fill;
        threadsLabel.TextAlign = ContentAlignment.MiddleLeft;
        threadsHeader.Controls.Add(threadsLabel, 0, 0);
        _threadsValue = UiKit.Label("16 线程", Theme.F(10f, FontStyle.Bold), Theme.AccentHover, Theme.Surface);
        _threadsValue.AutoSize = false;
        _threadsValue.TextAlign = ContentAlignment.MiddleRight;
        _threadsValue.Dock = DockStyle.Fill;
        threadsHeader.Controls.Add(_threadsValue, 1, 0);
        javaLayout.Controls.Add(threadsHeader, 0, 3);
        _threadsSlider = new ModernSlider
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Minimum = 4,
            Maximum = 64,
            Step = 4,
            Value = 16,
            Margin = new Padding(0)
        };
        _threadsSlider.ValueChanged += (s, e) => _threadsValue.Text = $"{_threadsSlider.Value} 线程";
        javaLayout.Controls.Add(_threadsSlider, 0, 4);
        javaLayout.Controls.Add(UiKit.Label("推荐 12–24；线程过多可能触发 CDN 限速。", Theme.F(8.5f), Theme.Faint, Theme.Surface), 0, 5);

        _autoJavaRadio = new RadioButton
        {
            Text = "自动使用 Mojang 官方 Java 运行时（推荐）",
            AutoSize = true,
            Checked = true,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            FlatStyle = FlatStyle.Flat,
            UseMnemonic = false,
            Margin = new Padding(0, 2, 0, 0)
        };
        _customJavaRadio = new RadioButton
        {
            Text = "使用自定义 Java 可执行文件",
            AutoSize = true,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            FlatStyle = FlatStyle.Flat,
            UseMnemonic = false,
            Margin = new Padding(0, 2, 0, 2)
        };
        _autoJavaRadio.CheckedChanged += (s, e) => UpdateJavaControls();
        _customJavaRadio.CheckedChanged += (s, e) => UpdateJavaControls();
        javaLayout.Controls.Add(_autoJavaRadio, 0, 7);
        javaLayout.Controls.Add(UiKit.Label("启动时自动下载与版本匹配的官方 Java（首次需要下载约 100–200 MB），无需系统预装 Java。",
            Theme.F(8.5f), Theme.Faint, Theme.Surface), 0, 8);
        javaLayout.Controls.Add(_customJavaRadio, 0, 9);

        var javaRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 2, 0, 0)
        };
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        javaRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _javaBox = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            PlaceholderText = "选择 java.exe 或 javaw.exe",
            Margin = new Padding(0, 0, 8, 0)
        };
        _browseJavaButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "浏览…",
            Size = new Size(76, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0)
        };
        _browseJavaButton.Click += (s, e) => BrowseJava();
        javaRow.Controls.Add(_javaBox, 0, 0);
        javaRow.Controls.Add(_browseJavaButton, 1, 0);
        javaLayout.Controls.Add(javaRow, 0, 10);

        // Data card
        var dataCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(20, 14, 20, 12),
            Margin = new Padding(0),
            Radius = 14
        };
        content.Controls.Add(dataCard, 0, 4);
        var dataLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 1,
            RowCount = 5,
            Margin = new Padding(0)
        };
        dataLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dataLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dataLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dataLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dataLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        dataLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dataCard.Controls.Add(dataLayout);
        dataLayout.Controls.Add(UiKit.Label("数据与下载源", Theme.F(12f, FontStyle.Bold), Theme.Text, Theme.Surface), 0, 0);
        _runtimeInfo = UiKit.Label("", Theme.F(8.5f), Theme.Muted, Theme.Surface, maxWidth: true);
        _dataInfo = UiKit.Label("", Theme.F(8.5f), Theme.Faint, Theme.Surface, maxWidth: true);
        dataLayout.Controls.Add(_runtimeInfo, 0, 1);
        dataLayout.Controls.Add(_dataInfo, 0, 2);
        _openDataButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开数据目录",
            Size = new Size(122, 34),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0)
        };
        _openDataButton.Click += (s, e) => OpenFolder(AppPaths.AppDataDirectory);
        dataLayout.Controls.Add(_openDataButton, 0, 4);

        UpdateJavaControls();
    }

    public void Bind(AppConfig config)
    {
        _binding = true;
        _baseConfig = Clone(config);
        _gameDirBox.Text = config.GameDirectory;
        _javaBox.Text = config.CustomJavaPath;
        _threadsSlider.Value = Math.Clamp(config.DownloadThreads, 4, 64);
        _threadsValue.Text = $"{_threadsSlider.Value} 线程";
        _autoJavaRadio.Checked = config.UseOfficialJava;
        _customJavaRadio.Checked = !config.UseOfficialJava;
        _runtimeInfo.Text = "官方 Java 运行时目录：" + AppPaths.RuntimeDirectory;
        _dataInfo.Text = "配置与日志目录：" + AppPaths.AppDataDirectory + "    官方源：piston-meta.mojang.com / libraries.minecraft.net / resources.download.minecraft.net";
        _binding = false;
        UpdateJavaControls();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _saveButton.Enabled = !busy;
        _gameDirBox.Enabled = !busy;
        _browseGameButton.Enabled = !busy;
        _openGameButton.Enabled = !busy;
        _threadsSlider.Enabled = !busy;
        _autoJavaRadio.Enabled = !busy;
        _customJavaRadio.Enabled = !busy;
        _openDataButton.Enabled = !busy;
        UpdateJavaControls();
    }

    private void UpdateJavaControls()
    {
        if (_binding) return;
        bool custom = _customJavaRadio.Checked;
        _javaBox.Enabled = custom && !_busy;
        _browseJavaButton.Enabled = custom && !_busy;
    }

    private void BrowseGameDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择 .minecraft 游戏目录",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        string current = _gameDirBox.Text.Trim().Trim('"');
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            _gameDirBox.Text = dialog.SelectedPath;
    }

    private void BrowseJava()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 Java 可执行文件",
            Filter = "Java 可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        string current = _javaBox.Text.Trim().Trim('"');
        if (File.Exists(current)) dialog.InitialDirectory = Path.GetDirectoryName(current);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
            _javaBox.Text = dialog.FileName;
    }

    private void Save()
    {
        if (_busy) return;
        string gameDirText = _gameDirBox.Text.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(gameDirText))
        {
            MessageBox.Show(FindForm(), "请先选择游戏目录。", "MCL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string gameDir;
        try
        {
            gameDir = Path.GetFullPath(gameDirText);
            Directory.CreateDirectory(gameDir);
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), "游戏目录无效或无法创建：\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        bool useOfficial = _autoJavaRadio.Checked;
        string javaPath = _javaBox.Text.Trim().Trim('"');
        if (!useOfficial)
        {
            if (string.IsNullOrWhiteSpace(javaPath) || !File.Exists(javaPath))
            {
                MessageBox.Show(FindForm(), "请选择有效的 java.exe 或 javaw.exe，或改回自动使用官方 Java。", "MCL",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { javaPath = Path.GetFullPath(javaPath); } catch { }
        }

        var cfg = Clone(_baseConfig);
        cfg.GameDirectory = gameDir;
        cfg.DownloadThreads = _threadsSlider.Value;
        cfg.UseOfficialJava = useOfficial;
        cfg.CustomJavaPath = javaPath;
        cfg.Normalize();
        SaveRequested?.Invoke(cfg);
    }

    private void OpenFolder(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell errors.
        }
    }

    private static AppConfig Clone(AppConfig config)
    {
        return new AppConfig
        {
            GameDirectory = config.GameDirectory,
            ModsDirectory = config.ModsDirectory,
            Username = config.Username,
            MemoryMB = config.MemoryMB,
            UseOfficialJava = config.UseOfficialJava,
            CustomJavaPath = config.CustomJavaPath,
            DownloadThreads = config.DownloadThreads,
            LastVersion = config.LastVersion,
            LanguageCode = config.LanguageCode
        };
    }
}
