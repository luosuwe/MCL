using Mcl.Core;

namespace Mcl.App;

internal sealed class ModsPage : UserControl
{
    private readonly RoundedTextBox _searchBox;
    private readonly RoundButton _searchButton;
    private readonly RoundButton _fabricButton;
    private readonly RoundButton _importButton;
    private readonly RoundButton _changeDirectoryButton;
    private readonly RoundButton _openFolderButton;
    private readonly Label _targetLabel;
    private readonly Label _statusLabel;
    private readonly ProgressBarEx _progressBar;
    private readonly ModListView _list;

    private string _baseVersion = "";
    private string _modsDirectory = "";
    private string? _targetVersion;
    private string _loader = "vanilla";
    private bool _hasSelection;
    private bool _searchBusy;
    private bool _installing;
    private bool _uninstallActive;
    private bool _externalBusy;
    private int _offset;
    private bool _hasMore;
    private string _query = "";
    private string? _activeInstallProject;

    public event Action<string, int, bool>? SearchRequested;
    public event Action<ModrinthSearchHit>? InstallRequested;
    public event Action<ModrinthSearchHit>? DetailsRequested;
    public event Action<ModrinthSearchHit>? UninstallRequested;
    public event Action? InstallFabricRequested;
    public event Action? ImportLocalModsRequested;
    public event Action? ChangeModsDirectoryRequested;
    public event Action? OpenModsFolderRequested;

    public string BaseVersion => _baseVersion;
    public bool HasSelection => _hasSelection;
    public string TargetLoader => _loader;
    public bool IsFabricTarget => _loader == "fabric";

    public ModsPage()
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
            RowCount = 5,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        Controls.Add(root);

        root.Controls.Add(UiKit.MakeHeader("模组库", "浏览 Modrinth 全部模组 · 一键下载并管理模组"), 0, 0);

        var searchRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10)
        };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
        _searchBox = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            PlaceholderText = "搜索模组，例如 Sodium、JEI、Fabric API、投影…",
            Margin = new Padding(0, 0, 10, 0)
        };
        _searchBox.InnerTextBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                TriggerSearch();
            }
        };
        _searchButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "搜索",
            Size = new Size(96, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Margin = new Padding(0)
        };
        _searchButton.Click += (s, e) => TriggerSearch();
        searchRow.Controls.Add(_searchBox, 0, 0);
        searchRow.Controls.Add(_searchButton, 1, 0);
        root.Controls.Add(searchRow, 0, 1);

        var targetRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        targetRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _targetLabel = UiKit.Label("请先在启动页选择或安装一个版本。", Theme.F(9.5f), Theme.Text, Theme.Bg, maxWidth: true);
        _targetLabel.AutoSize = false;
        _targetLabel.Dock = DockStyle.Fill;
        _targetLabel.TextAlign = ContentAlignment.MiddleLeft;
        var targetButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Bg,
            Margin = new Padding(0)
        };
        _fabricButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "安装 Fabric",
            Size = new Size(100, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0, 0, 8, 0),
            Visible = false
        };
        _openFolderButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "打开目录",
            Size = new Size(82, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0)
        };
        _changeDirectoryButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "更改目录",
            Size = new Size(82, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0, 0, 8, 0)
        };
        _importButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "导入本地模组",
            Size = new Size(112, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0, 0, 8, 0)
        };
        _fabricButton.Click += (s, e) =>
        {
            if (_installing || _externalBusy) return;
            InstallFabricRequested?.Invoke();
        };
        _openFolderButton.Click += (s, e) => OpenModsFolderRequested?.Invoke();
        _changeDirectoryButton.Click += (s, e) =>
        {
            if (_searchBusy || _installing || _externalBusy) return;
            ChangeModsDirectoryRequested?.Invoke();
        };
        _importButton.Click += (s, e) =>
        {
            if (_searchBusy || _installing || _externalBusy) return;
            ImportLocalModsRequested?.Invoke();
        };
        targetButtons.Controls.Add(_fabricButton);
        targetButtons.Controls.Add(_importButton);
        targetButtons.Controls.Add(_changeDirectoryButton);
        targetButtons.Controls.Add(_openFolderButton);
        targetRow.Controls.Add(_targetLabel, 0, 0);
        targetRow.Controls.Add(targetButtons, 1, 0);
        root.Controls.Add(targetRow, 0, 2);

        _list = new ModListView
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        _list.InstallRequested += hit =>
        {
            if (_searchBusy || _externalBusy || _installing || !_hasSelection) return;
            StartInstall(hit);
        };
        _list.DetailsRequested += hit => DetailsRequested?.Invoke(hit);
        _list.UninstallRequested += hit =>
        {
            if (_searchBusy || _externalBusy || _installing || !_hasSelection) return;
            UninstallRequested?.Invoke(hit);
        };
        _list.LoadMoreRequested += (s, e) =>
        {
            if (_searchBusy || _installing || _externalBusy || !_hasMore || !_hasSelection) return;
            SearchRequested?.Invoke(_query, _offset, true);
        };
        root.Controls.Add(_list, 0, 3);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 4, 0, 0),
            Padding = new Padding(0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
        _statusLabel = UiKit.Label("输入关键词搜索模组；下滑自动加载更多，双击模组查看详情。",
            Theme.F(9f), Theme.Muted, Theme.Bg, maxWidth: true);
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _progressBar = new ProgressBarEx
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Height = 8,
            Visible = false
        };
        footer.Controls.Add(_statusLabel, 0, 0);
        footer.Controls.Add(_progressBar, 0, 1);
        root.Controls.Add(footer, 0, 4);

        UpdateControls();
    }

    public void SetTarget(string loader, string baseVersion, string? targetVersion, bool hasSelection)
    {
        loader = LoaderService.Normalize(loader);
        bool changed = !string.Equals(_baseVersion, baseVersion, StringComparison.OrdinalIgnoreCase) ||
                       !string.Equals(_loader, loader, StringComparison.OrdinalIgnoreCase);
        _loader = loader;
        _baseVersion = baseVersion ?? "";
        _targetVersion = targetVersion;
        _hasSelection = hasSelection;
        if (changed)
        {
            _list.Clear();
            _list.ResetInstalled();
            _list.SetLoading(false);
            _list.SetHasMore(false);
            _offset = 0;
            _hasMore = false;
                _searchBusy = false;
            }
        RefreshTargetLabel();
        if (!hasSelection)
        {
            _list.Clear();
            _list.SetEmptyText("尚未选择游戏版本。\n请到「启动游戏」或「下载游戏」选择一个 Mojang 官方原版版本。");
            _statusLabel.Text = "请先选择版本。";
        }
        else if (_loader != "vanilla")
        {
            _list.SetEmptyText("输入关键词搜索，或直接浏览 Modrinth 全部模组。");
            if (changed) _statusLabel.Text = $"当前加载器：{LoaderService.DisplayName(_loader)} · 下滑自动加载全部模组 · 双击查看详情";
        }
        else
        {
            _list.SetEmptyText("浏览 Modrinth 全部模组；安装时会自动选择并安装所需的 Fabric / Quilt / NeoForge / Forge。");
            if (changed) _statusLabel.Text = "浏览全部模组；安装时自动选择并安装加载器。";
        }
        UpdateControls();
    }

    public void SetModsDirectory(string directory)
    {
        _modsDirectory = directory ?? "";
        RefreshTargetLabel();
    }

    private void RefreshTargetLabel()
    {
        string target;
        if (!_hasSelection)
            target = "请先选择已安装版本";
        else if (_loader != "vanilla")
            target = $"{_targetVersion} · Minecraft {_baseVersion} · {LoaderService.DisplayName(_loader)}";
        else
            target = $"Minecraft {_baseVersion} 官方原版 · 安装时自动选择并安装加载器";
        _targetLabel.Text = string.IsNullOrWhiteSpace(_modsDirectory)
            ? target
            : target + "\n模组目录：" + _modsDirectory;
    }

    public void SetQuery(string query)
    {
        _query = query ?? "";
        _searchBox.Text = _query;
    }

    public void SetSearching(bool searching, bool append)
    {
        _searchBusy = searching;
        if (searching)
        {
            string message = append ? "正在加载更多模组…" : "正在搜索 Modrinth 模组…";
            _statusLabel.Text = message;
            if (!append)
            {
                _list.Clear();
                _list.SetHasMore(false);
                _list.SetEmptyText(message);
                _offset = 0;
                _hasMore = false;
            }
            _list.SetLoading(true);
        }
        else
        {
            _list.SetLoading(false);
        }
        UpdateControls();
    }

    public void SetResults(ModrinthSearchResult result, bool append)
    {
        _searchBusy = false;
        _list.SetLoading(false);
        _list.SetItems(result.Hits, append);
        _offset = result.Offset + result.Hits.Count;
        _hasMore = result.Hits.Count > 0 && _offset < result.TotalHits;
        _list.SetHasMore(_hasMore);

        if (_list.ItemCount == 0)
        {
            string message = "没有找到匹配的模组。\n可以换一个关键词或检查当前版本筛选。";
            _list.SetEmptyText(message);
            _statusLabel.Text = "没有找到匹配的模组。";
        }
        else if (_hasMore)
        {
            _statusLabel.Text = $"共约 {result.TotalHits} 个模组 · 已加载 {_list.ItemCount} 个 · 下滑自动加载 · 双击查看详情";
        }
        else
        {
            _statusLabel.Text = $"共约 {result.TotalHits} 个模组 · 已全部加载 {_list.ItemCount} 个 · 双击查看详情";
        }
        UpdateControls();
    }

    public void SetError(string message)
    {
        _searchBusy = false;
        _list.SetLoading(false);
        _list.SetHasMore(false);
        _statusLabel.Text = message;
        if (_list.ItemCount == 0) _list.SetEmptyText(message);
        UpdateControls();
    }

    public void SetStatus(string message)
    {
        _statusLabel.Text = message;
    }

    public void SetIndeterminate(string message)
    {
        _progressBar.Visible = true;
        _progressBar.IsIndeterminate = true;
        _statusLabel.Text = message;
    }

    public void SetInstallProgress(ModrinthInstallProgress progress)
    {
        if (!_installing) return;
        _progressBar.Visible = true;
        _progressBar.IsIndeterminate = false;
        _progressBar.Value = progress.Fraction;
        string bytes = progress.TotalBytes > 0
            ? $" · {Mcl.Core.SystemInfo.FormatBytes(progress.DoneBytes)} / {Mcl.Core.SystemInfo.FormatBytes(progress.TotalBytes)}"
            : "";
        string file = string.IsNullOrWhiteSpace(progress.CurrentFile) ? "正在下载模组…" : "正在下载 " + progress.CurrentFile;
        _statusLabel.Text = $"{file} · {progress.FilesDone}/{progress.FilesTotal} 个文件{bytes}";
    }

    public void EndProgress()
    {
        _progressBar.Visible = false;
        _progressBar.IsIndeterminate = false;
    }

    public void BeginUninstall(string projectId, string title)
    {
        _uninstallActive = true;
        _list.SetRemoving(projectId);
        _progressBar.Visible = true;
        _progressBar.IsIndeterminate = true;
        _progressBar.Value = 0;
        _statusLabel.Text = $"正在卸载「{title}」…";
    }

    public void SetUninstallProgress(ModUninstallProgress progress)
    {
        if (!_uninstallActive) return;
        _progressBar.IsIndeterminate = false;
        _progressBar.Value = progress.FilesTotal > 0
            ? Math.Clamp(progress.FilesDone / (double)progress.FilesTotal, 0, 1)
            : 0;
        string file = string.IsNullOrWhiteSpace(progress.CurrentFile) ? "" : " · " + progress.CurrentFile;
        _statusLabel.Text = $"正在卸载模组文件（{progress.FilesDone}/{progress.FilesTotal}）{file}";
    }

    public void FinishUninstall(string message)
    {
        _uninstallActive = false;
        _list.SetRemoving(null);
        _progressBar.Visible = true;
        _progressBar.IsIndeterminate = false;
        _progressBar.Value = 1;
        _statusLabel.Text = message;
    }

    public void SetExternalBusy(bool busy)
    {
        _externalBusy = busy;
        UpdateControls();
    }

    public bool IsInstalled(string projectId) => _list.IsInstalled(projectId);

    public void SetInstalledProjects(IEnumerable<string> projectIds)
    {
        _list.SetInstalledProjects(projectIds);
    }

    public bool InstallFromDetails(ModrinthSearchHit hit)
    {
        if (_installing || _externalBusy || _searchBusy || !_hasSelection) return false;
        StartInstall(hit);
        return true;
    }

    public void FinishInstall(string projectId, bool success, string message)
    {
        _installing = false;
        _activeInstallProject = null;
        _list.InstallFinished(projectId, success);
        _list.SetInstalling(null);
        EndProgress();
        _statusLabel.Text = message;
        UpdateControls();
    }

    private void StartInstall(ModrinthSearchHit hit)
    {
        if (_installing || _externalBusy || _searchBusy || !_hasSelection) return;
        _installing = true;
        _activeInstallProject = hit.ProjectId;
        _list.SetInstalling(hit.ProjectId);
        _progressBar.Visible = true;
        _progressBar.IsIndeterminate = true;
        _progressBar.Value = 0;
        _statusLabel.Text = $"正在准备安装「{hit.Title}」…";
        UpdateControls();
        InstallRequested?.Invoke(hit);
    }

    private void TriggerSearch()
    {
        if (_searchBusy || _installing || _externalBusy || !_hasSelection) return;
        _query = _searchBox.Text.Trim();
        _offset = 0;
        _hasMore = false;
        SearchRequested?.Invoke(_query, 0, false);
    }

    private void UpdateControls()
    {
        bool canSearch = !_searchBusy && !_installing && !_externalBusy && _hasSelection;
        _searchButton.Enabled = canSearch;
        _searchBox.Enabled = canSearch;
        _fabricButton.Visible = _hasSelection && _loader == "vanilla";
        _fabricButton.Enabled = canSearch && _loader == "vanilla";
        _changeDirectoryButton.Enabled = !_searchBusy && !_installing && !_externalBusy;
        _importButton.Enabled = !_searchBusy && !_installing && !_externalBusy;
        _list.SetInstallEnabled(!_installing && !_externalBusy && _hasSelection && !_searchBusy);
    }
}
