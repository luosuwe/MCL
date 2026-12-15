using System.Diagnostics;
using Mcl.Core;

namespace Mcl.App;

internal sealed class VersionsPage : UserControl
{
    private readonly VersionListView _list;
    private readonly Label _selectionLabel;
    private readonly RoundButton _launchButton;
    private readonly RoundButton _openVersionButton;
    private readonly RoundButton _deleteButton;
    private readonly RoundButton _refreshButton;
    private readonly RoundButton _openGameDirButton;

    private List<InstalledVersion> _versions = new();
    private bool _busy;
    private bool _running;

    public event Action<InstalledVersion>? LaunchRequested;
    public event Action<InstalledVersion>? DeleteRequested;
    public event Action<string>? SelectionChanged;
    public event Action? RefreshRequested;
    public event Action? OpenGameDirRequested;

    public string? SelectedId => _list.SelectedId;

    public VersionsPage()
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
            RowCount = 3,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        Controls.Add(root);

        var headerHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true,
            Margin = new Padding(0)
        };
        headerHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerHost.Controls.Add(UiKit.MakeHeader("版本管理", "管理当前游戏目录中已安装的 Mojang 官方原版版本"), 0, 0);
        _openGameDirButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开游戏目录",
            Size = new Size(124, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 6, 0, 0)
        };
        _refreshButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "刷新",
            Size = new Size(78, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 6, 0, 0)
        };
        _openGameDirButton.Click += (s, e) => OpenGameDirRequested?.Invoke();
        _refreshButton.Click += (s, e) => RefreshRequested?.Invoke();
        headerHost.Controls.Add(_openGameDirButton, 1, 0);
        headerHost.Controls.Add(_refreshButton, 2, 0);
        root.Controls.Add(headerHost, 0, 0);

        var listCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(1),
            Margin = new Padding(0, 4, 0, 10),
            Radius = 12
        };
        _list = new VersionListView
        {
            Dock = DockStyle.Fill,
            EmptyText = "还没有安装任何版本。\n前往「下载游戏」选择官方版本并安装。"
        };
        _list.SelectionChanged += (s, e) =>
        {
            UpdateSelection();
            SelectionChanged?.Invoke(_list.SelectedId ?? "");
        };
        _list.ItemActivated += (s, e) => LaunchSelected();
        listCard.Controls.Add(_list);
        root.Controls.Add(listCard, 0, 1);

        var actionCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(18, 10, 14, 10),
            Margin = new Padding(0),
            Radius = 12
        };
        var actionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _selectionLabel = UiKit.Label("请选择一个已安装的版本", Theme.F(9.5f), Theme.Muted, Theme.Surface, maxWidth: true);
        _selectionLabel.Dock = DockStyle.Fill;
        _selectionLabel.Margin = new Padding(0, 0, 10, 0);
        actionLayout.Controls.Add(_selectionLabel, 0, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _launchButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "启动所选",
            Size = new Size(104, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0),
            Enabled = false
        };
        _openVersionButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开版本目录",
            Size = new Size(122, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0, 0, 8, 0),
            Enabled = false
        };
        _deleteButton = new RoundButton
        {
            Kind = ButtonKind.Danger,
            Text = "删除",
            Size = new Size(78, 38),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f),
            Margin = new Padding(0),
            Enabled = false
        };
        _launchButton.Click += (s, e) => LaunchSelected();
        _openVersionButton.Click += (s, e) => OpenVersionDirectory();
        _deleteButton.Click += (s, e) => DeleteSelected();
        actions.Controls.Add(_launchButton);
        actions.Controls.Add(_openVersionButton);
        actions.Controls.Add(_deleteButton);
        actionLayout.Controls.Add(actions, 1, 0);
        actionCard.Controls.Add(actionLayout);
        root.Controls.Add(actionCard, 0, 2);
    }

    public void SetVersions(List<InstalledVersion> versions, string? selectId)
    {
        _versions = versions;
        var rows = versions.Select(v => new VersionRow
        {
            Id = v.Id,
            Type = v.Type,
            ReleaseDate = v.ReleaseDate,
            IsInstalled = true
        }).ToList();
        _list.EmptyText = versions.Count == 0
            ? "还没有安装任何版本。\n前往「下载游戏」选择官方版本并安装。"
            : "";
        _list.SetItems(rows, string.IsNullOrEmpty(selectId) ? _list.SelectedId : selectId, keepSelection: true);
        UpdateSelection();
    }

    public void SelectVersion(string? id)
    {
        _list.SelectById(id);
        UpdateSelection();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _refreshButton.Enabled = !busy;
        UpdateSelection();
    }

    public void SetRunning(bool running)
    {
        _running = running;
        UpdateSelection();
    }

    private InstalledVersion? SelectedVersion
    {
        get
        {
            string? id = _list.SelectedId;
            return id == null ? null : _versions.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void UpdateSelection()
    {
        var version = SelectedVersion;
        bool has = version != null;
        if (has)
        {
            string date = version!.ReleaseDate == DateTime.MinValue ? "" : $" · 发布于 {version.ReleaseDate:yyyy-MM-dd}";
            _selectionLabel.Text = $"已选择  {version.Id}  ·  {VersionListView.TypeLabel(version.Type)}{date}";
            _selectionLabel.ForeColor = Theme.Text;
        }
        else
        {
            _selectionLabel.Text = _versions.Count == 0 ? "尚未安装版本" : "请选择一个已安装的版本";
            _selectionLabel.ForeColor = Theme.Muted;
        }
        _launchButton.Text = _running ? "游戏运行中" : "启动所选";
        _launchButton.Enabled = has && !_busy && !_running;
        _openVersionButton.Enabled = has;
        _deleteButton.Enabled = has && !_busy && !_running;
    }

    private void LaunchSelected()
    {
        if (_busy || _running) return;
        var version = SelectedVersion;
        if (version != null) LaunchRequested?.Invoke(version);
    }

    private void OpenVersionDirectory()
    {
        var version = SelectedVersion;
        if (version == null) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + version.Directory + "\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell errors.
        }
    }

    private void DeleteSelected()
    {
        if (_busy || _running) return;
        var version = SelectedVersion;
        if (version != null) DeleteRequested?.Invoke(version);
    }
}
