using Mcl.Core;

namespace Mcl.App;

internal enum VersionFilter { All, Release, Snapshot, Old }

internal sealed class DownloadPage : UserControl
{
    private readonly VersionListView _list;
    private readonly RoundedTextBox _search;
    private readonly RoundButton _installButton;
    private readonly RoundButton _refreshButton;
    private readonly RoundButton _openSettingsButton;
    private readonly DarkSelect _languageSelect;
    private readonly Label _selectionLabel;
    private readonly List<LanguageOption> _languages = GameLanguages.All.ToList();
    private readonly Dictionary<VersionFilter, RoundButton> _filterButtons = new();
    private readonly Dictionary<VersionFilter, string> _filterLabels = new()
    {
        [VersionFilter.All] = "全部",
        [VersionFilter.Release] = "正式版",
        [VersionFilter.Snapshot] = "快照",
        [VersionFilter.Old] = "旧版本"
    };

    private VersionManifest? _manifest;
    private HashSet<string> _installedIds = new(StringComparer.OrdinalIgnoreCase);
    private VersionFilter _filter = VersionFilter.All;
    private bool _busy;
    private bool _loading;
    private string? _lastSelectedId;

    public event Action<VersionEntry>? InstallRequested;
    public event Action? RefreshRequested;
    public event Action? OpenSettingsRequested;
    public event Action<string>? LanguageChanged;

    public LanguageOption SelectedLanguage
    {
        get
        {
            int index = _languageSelect.SelectedIndex;
            if (index < 0 || index >= _languages.Count) index = 0;
            return _languages[index];
        }
    }

    public DownloadPage()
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
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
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
        headerHost.Controls.Add(UiKit.MakeHeader("下载游戏", "从 Mojang 官方源安装原版 Minecraft · 可在设置中自定义游戏目录"), 0, 0);
        _openSettingsButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "更改游戏目录",
            Size = new Size(112, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 6, 0, 0)
        };
        _openSettingsButton.Click += (s, e) => OpenSettingsRequested?.Invoke();
        headerHost.Controls.Add(_openSettingsButton, 1, 0);
        _refreshButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "刷新列表",
            Size = new Size(112, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 6, 0, 0)
        };
        _refreshButton.Click += (s, e) => RefreshRequested?.Invoke();
        headerHost.Controls.Add(_refreshButton, 2, 0);
        root.Controls.Add(headerHost, 0, 0);

        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(filterBar, 0, 1);

        var filterFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        foreach (var filter in new[] { VersionFilter.All, VersionFilter.Release, VersionFilter.Snapshot, VersionFilter.Old })
        {
            var button = new RoundButton
            {
                Text = _filterLabels[filter],
                Size = new Size(filter == VersionFilter.All ? 66 : 78, 32),
                Kind = filter == VersionFilter.All ? ButtonKind.Primary : ButtonKind.Secondary,
                BackColor = Theme.Bg,
                Radius = 8,
                Font = Theme.F(9.5f),
                Margin = new Padding(0, 4, 6, 0)
            };
            var captured = filter;
            button.Click += (s, e) => SetFilter(captured);
            _filterButtons[filter] = button;
            filterFlow.Controls.Add(button);
        }
        filterBar.Controls.Add(filterFlow, 0, 0);

        _search = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            PlaceholderText = "搜索版本号，例如 1.20.4",
            Height = 36,
            Margin = new Padding(0, 6, 0, 2)
        };
        _search.TextChanged += (s, e) => OnSearchChanged();
        filterBar.Controls.Add(_search, 1, 0);

        var listCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(1),
            Margin = new Padding(0, 4, 0, 10),
            Radius = 12
        };
        _list = new VersionListView { Dock = DockStyle.Fill, EmptyText = "正在加载 Mojang 官方版本列表…" };
        _list.SelectionChanged += (s, e) =>
        {
            if (_list.SelectedId != null) _lastSelectedId = _list.SelectedId;
            UpdateSelection();
        };
        _list.ItemActivated += (s, e) => InstallSelected();
        listCard.Controls.Add(_list);
        root.Controls.Add(listCard, 0, 2);

        var selectionCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(18, 10, 14, 10),
            Margin = new Padding(0),
            Radius = 12
        };
        var selectionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0)
        };
        selectionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        selectionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selectionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selectionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _selectionLabel = UiKit.Label("请在上方选择一个版本", Theme.F(9.5f), Theme.Muted, Theme.Surface, maxWidth: true);
        _selectionLabel.Dock = DockStyle.Fill;
        _selectionLabel.AutoEllipsis = true;
        _selectionLabel.Margin = new Padding(0, 0, 12, 0);
        selectionLayout.Controls.Add(_selectionLabel, 0, 0);

        var languageFlow = new FlowLayoutPanel
        {
            BackColor = Theme.Surface,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 0, 10, 0)
        };
        var languageLabel = UiKit.Label("安装语言", Theme.F(9f), Theme.Muted, Theme.Surface);
        languageLabel.Margin = new Padding(0, 10, 4, 0);
        _languageSelect = new DarkSelect
        {
            BackColor = Theme.Surface,
            Size = new Size(208, 36),
            Font = Theme.F(9.5f),
            MaxDropDownHeight = 520,
            Margin = new Padding(0)
        };
        foreach (var language in _languages) _languageSelect.Items.Add(language.DisplayName);
        _languageSelect.SelectedIndex = 0; // 简体中文（中国大陆）作为默认语言
        _languageSelect.SelectedIndexChanged += (s, e) =>
        {
            int index = _languageSelect.SelectedIndex;
            if (index >= 0 && index < _languages.Count) LanguageChanged?.Invoke(_languages[index].Id);
        };
        languageFlow.Controls.Add(languageLabel);
        languageFlow.Controls.Add(_languageSelect);
        selectionLayout.Controls.Add(languageFlow, 1, 0);

        _installButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "下载并安装",
            Size = new Size(148, 40),
            BackColor = Theme.Surface,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Enabled = false,
            Margin = new Padding(0)
        };
        _installButton.Click += (s, e) => InstallSelected();
        selectionLayout.Controls.Add(_installButton, 2, 0);
        selectionCard.Controls.Add(selectionLayout);
        root.Controls.Add(selectionCard, 0, 3);
    }

    private void SetFilter(VersionFilter filter)
    {
        if (_filter == filter) return;
        _filter = filter;
        foreach (var kv in _filterButtons)
        {
            kv.Value.Kind = kv.Key == filter ? ButtonKind.Primary : ButtonKind.Secondary;
        }
        Rebuild(_lastSelectedId);
    }

    private void OnSearchChanged()
    {
        Rebuild(_list.SelectedId ?? _lastSelectedId);
    }

    public void SetLoading(string message)
    {
        _loading = true;
        _list.EmptyText = message;
        _list.SetItems(Array.Empty<VersionRow>(), null, keepSelection: false);
        _manifest = null;
        UpdateSelection();
    }

    public void SetLoadError(string message)
    {
        _loading = false;
        _list.EmptyText = message;
        _list.SetItems(Array.Empty<VersionRow>(), null, keepSelection: false);
        _manifest = null;
        UpdateSelection();
    }

    public void SetManifest(VersionManifest manifest, IEnumerable<string> installedIds)
    {
        _manifest = manifest;
        _installedIds = new HashSet<string>(installedIds, StringComparer.OrdinalIgnoreCase);
        _loading = false;
        string? desired = _lastSelectedId;
        if (string.IsNullOrEmpty(desired) && manifest.Versions.Any(v => v.Id == manifest.Latest.Release))
            desired = manifest.Latest.Release;
        Rebuild(desired);
    }

    public void SetInstalled(IEnumerable<string> installedIds)
    {
        _installedIds = new HashSet<string>(installedIds, StringComparer.OrdinalIgnoreCase);
        if (_manifest != null) Rebuild(_list.SelectedId ?? _lastSelectedId);
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _refreshButton.Enabled = !busy;
        _openSettingsButton.Enabled = !busy;
        _languageSelect.Enabled = !busy;
        UpdateSelection();
    }

    public void SetLanguage(string? id)
    {
        var language = GameLanguages.Find(id);
        int index = _languages.FindIndex(l => string.Equals(l.Id, language.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && _languageSelect.SelectedIndex != index)
            _languageSelect.SelectedIndex = index;
    }

    private void Rebuild(string? selectId)
    {
        if (_manifest == null)
        {
            UpdateSelection();
            return;
        }
        string query = _search.Text.Trim();
        IEnumerable<VersionEntry> source = _manifest.Versions;
        source = _filter switch
        {
            VersionFilter.Release => source.Where(v => string.Equals(v.Type, "release", StringComparison.OrdinalIgnoreCase)),
            VersionFilter.Snapshot => source.Where(v => string.Equals(v.Type, "snapshot", StringComparison.OrdinalIgnoreCase)),
            VersionFilter.Old => source.Where(v => v.Type.StartsWith("old_", StringComparison.OrdinalIgnoreCase)),
            _ => source
        };
        if (query.Length > 0)
            source = source.Where(v => v.Id.Contains(query, StringComparison.OrdinalIgnoreCase));
        var rows = source.Select(v => new VersionRow
        {
            Id = v.Id,
            Type = v.Type,
            ReleaseDate = v.ReleaseDate,
            IsInstalled = _installedIds.Contains(v.Id),
            IsLatestRelease = string.Equals(v.Id, _manifest.Latest.Release, StringComparison.OrdinalIgnoreCase),
            IsLatestSnapshot = string.Equals(v.Id, _manifest.Latest.Snapshot, StringComparison.OrdinalIgnoreCase)
        }).ToList();
        _list.EmptyText = query.Length > 0
            ? $"没有找到包含「{query}」的版本。"
            : "当前筛选条件下没有版本。";
        _list.SetItems(rows, selectId, keepSelection: true);
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var row = _list.SelectedItem;
        var entry = row == null ? null : _manifest?.Versions.FirstOrDefault(v => string.Equals(v.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (row == null || entry == null)
        {
            _selectionLabel.Text = _loading ? "正在加载官方版本列表…" : "请在上方选择一个版本";
            _installButton.Text = "下载并安装";
            _installButton.Enabled = false;
            return;
        }
        string installedText = _installedIds.Contains(row.Id) ? "已安装 · 可重新安装" : "未安装";
        _selectionLabel.Text = $"已选择  {row.Id}    ·    {VersionListView.TypeLabel(row.Type)}    ·    {row.ReleaseDate:yyyy-MM-dd}    ·    {installedText}";
        _installButton.Text = _installedIds.Contains(row.Id) ? "重新安装" : "下载并安装";
        _installButton.Enabled = !_busy;
    }

    private void InstallSelected()
    {
        if (_busy || _manifest == null) return;
        var row = _list.SelectedItem;
        if (row == null) return;
        var entry = _manifest.Versions.FirstOrDefault(v => string.Equals(v.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (entry != null) InstallRequested?.Invoke(entry);
    }
}
