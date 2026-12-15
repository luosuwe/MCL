using Mcl.Core;

namespace Mcl.App;

internal sealed class ModsPage : UserControl
{
    private readonly RoundedTextBox _searchBox;
    private readonly RoundButton _searchButton;
    private readonly RoundButton _moreButton;
    private readonly RoundButton _fabricButton;
    private readonly RoundButton _openFolderButton;
    private readonly Label _targetLabel;
    private readonly Label _statusLabel;
    private readonly Label _emptyLabel;
    private readonly FlowLayoutPanel _resultsPanel;

    private readonly List<Control> _cards = new();
    private readonly Dictionary<string, RoundButton> _installButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Image> _cardImages = new();
    private readonly HashSet<string> _installedProjects = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _iconCts;

    private string _baseVersion = "";
    private string? _fabricVersion;
    private bool _isFabricTarget;
    private bool _hasSelection;
    private bool _searchBusy;
    private bool _installing;
    private bool _externalBusy;
    private int _offset;
    private int _totalHits;
    private bool _hasMore;
    private string _query = "";
    private string? _activeInstallProject;

    public event Action<string, int, bool>? SearchRequested;
    public event Action<ModrinthSearchHit>? InstallRequested;
    public event Action? InstallFabricRequested;
    public event Action? OpenModsFolderRequested;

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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        root.Controls.Add(UiKit.MakeHeader("模组库", "搜索 Modrinth 模组，一键下载到 Fabric 的 mods 文件夹"), 0, 0);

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
                TriggerSearch(false);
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
        _searchButton.Click += (s, e) => TriggerSearch(false);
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
            Size = new Size(108, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0, 0, 8, 0),
            Visible = false
        };
        _openFolderButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "打开 mods 文件夹",
            Size = new Size(148, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(0)
        };
        _fabricButton.Click += (s, e) =>
        {
            if (_installing || _externalBusy) return;
            InstallFabricRequested?.Invoke();
        };
        _openFolderButton.Click += (s, e) => OpenModsFolderRequested?.Invoke();
        targetButtons.Controls.Add(_fabricButton);
        targetButtons.Controls.Add(_openFolderButton);
        targetRow.Controls.Add(_targetLabel, 0, 0);
        targetRow.Controls.Add(targetButtons, 1, 0);
        root.Controls.Add(targetRow, 0, 2);

        _resultsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0, 0, 0, 8)
        };
        _resultsPanel.Resize += (s, e) => ResizeCards();
        root.Controls.Add(_resultsPanel, 0, 3);
        _emptyLabel = new Label
        {
            Text = "选择版本后，这里会显示热门 Fabric 模组。",
            AutoSize = false,
            Width = 600,
            Height = 110,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            Font = Theme.F(10f),
            Margin = new Padding(0, 24, 0, 0),
            UseMnemonic = false
        };
        _resultsPanel.Controls.Add(_emptyLabel);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _statusLabel = UiKit.Label("", Theme.F(9f), Theme.Muted, Theme.Bg, maxWidth: true);
        _statusLabel.AutoSize = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _moreButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "加载更多",
            Size = new Size(112, 34),
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            Margin = new Padding(8, 0, 0, 0),
            Visible = false
        };
        _moreButton.Click += (s, e) => TriggerSearch(true);
        footer.Controls.Add(_statusLabel, 0, 0);
        footer.Controls.Add(_moreButton, 1, 0);
        root.Controls.Add(footer, 0, 4);

        UpdateControls();
    }

    public void SetTarget(bool isFabric, string baseVersion, string? fabricVersion, bool hasSelection)
    {
        bool changed = !string.Equals(_baseVersion, baseVersion, StringComparison.OrdinalIgnoreCase) ||
                       _isFabricTarget != isFabric;
        _isFabricTarget = isFabric;
        _baseVersion = baseVersion ?? "";
        _fabricVersion = fabricVersion;
        _hasSelection = hasSelection;
        if (changed) _installedProjects.Clear();
        _fabricButton.Visible = hasSelection && !isFabric;
        if (!hasSelection)
        {
            _targetLabel.Text = "请先在启动页选择或安装一个版本。";
            if (changed) ClearResults();
            _emptyLabel.Text = "尚未选择游戏版本。\n请到「启动游戏」或「下载游戏」选择一个 Mojang 官方原版版本。";
            _emptyLabel.Visible = true;
        }
        else if (isFabric)
        {
            _targetLabel.Text = $"模组目标：{fabricVersion}（Minecraft {baseVersion} · Fabric）";
            if (changed) ClearResults();
            if (_cards.Count == 0) _emptyLabel.Text = "输入关键词搜索，或直接查看热门 Fabric 模组。";
        }
        else
        {
            _targetLabel.Text = $"当前版本：Minecraft {baseVersion}（官方原版）；安装模组时会自动创建 Fabric 实例。";
            if (changed) ClearResults();
            if (_cards.Count == 0) _emptyLabel.Text = "搜索并安装模组时，MCL 会自动为当前官方版本安装 Fabric。";
        }
        UpdateControls();
    }

    public string BaseVersion => _baseVersion;
    public bool HasSelection => _hasSelection;
    public bool IsFabricTarget => _isFabricTarget;

    public void SetSearching(bool searching, bool append)
    {
        _searchBusy = searching;
        if (searching)
        {
            _statusLabel.Text = append ? "正在加载更多模组…" : "正在搜索 Modrinth 模组…";
            if (!append)
            {
                ClearResults();
                _emptyLabel.Text = "正在搜索 Modrinth 模组…";
                _emptyLabel.Visible = true;
            }
        }
        UpdateControls();
    }

    public void SetResults(ModrinthSearchResult result, bool append)
    {
        _searchBusy = false;
        if (!append) ClearResults();
        _offset = result.Offset + result.Hits.Count;
        _totalHits = result.TotalHits;
        _hasMore = _offset < result.TotalHits;
        foreach (var hit in result.Hits) AddCard(hit);
        if (_cards.Count == 0)
        {
            _emptyLabel.Text = "没有找到适用于 Minecraft " + _baseVersion + " / Fabric 的模组。\n可以换一个关键词再试。";
            _emptyLabel.Visible = true;
        }
        else
        {
            _emptyLabel.Visible = false;
            _statusLabel.Text = $"共约 {_totalHits} 个兼容模组 · 已显示 {_cards.Count} 个";
        }
        _moreButton.Visible = _hasMore;
        UpdateControls();
    }

    public void SetError(string message)
    {
        _searchBusy = false;
        _statusLabel.Text = message;
        if (_cards.Count == 0)
        {
            _emptyLabel.Text = message;
            _emptyLabel.Visible = true;
        }
        UpdateControls();
    }

    public void SetStatus(string message)
    {
        _statusLabel.Text = message;
    }

    public void SetExternalBusy(bool busy)
    {
        _externalBusy = busy;
        UpdateControls();
    }

    public void FinishInstall(string projectId, bool success, string message)
    {
        _installing = false;
        _activeInstallProject = null;
        _statusLabel.Text = message;
        if (success) _installedProjects.Add(projectId);
        UpdateButtons();
    }

    private void TriggerSearch(bool append)
    {
        if (_searchBusy || _installing || _externalBusy || !_hasSelection) return;
        if (_searchBox.Text.Trim().Length == 0 && append)
        {
            // Popular listing can still load more.
        }
        _query = _searchBox.Text.Trim();
        SearchRequested?.Invoke(_query, append ? _offset : 0, append);
    }

    private void AddCard(ModrinthSearchHit hit)
    {
        int width = Math.Max(360, _resultsPanel.ClientSize.Width - 22);
        var card = new RoundedPanel
        {
            Width = width,
            Height = 94,
            FillColor = Theme.Surface,
            StrokeColor = Theme.Border,
            Radius = 12,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(0)
        };
        var icon = new PictureBox
        {
            Location = new Point(14, 18),
            Size = new Size(52, 52),
            BackColor = Theme.Surface2,
            SizeMode = PictureBoxSizeMode.Zoom,
            Cursor = Cursors.Hand,
            Tag = hit.Slug
        };
        var glyph = new Label
        {
            Text = string.IsNullOrEmpty(hit.Title) ? "M" : hit.Title[..1].ToUpperInvariant(),
            Location = new Point(14, 18),
            Size = new Size(52, 52),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface2,
            Font = Theme.F(16f, FontStyle.Bold),
            UseMnemonic = false
        };
        card.Controls.Add(glyph);
        card.Controls.Add(icon);

        const int buttonRight = 14;
        const int buttonWidth = 96;
        int titleLeft = 80;
        int titleWidth = Math.Max(80, width - titleLeft - buttonWidth - buttonRight - 16);
        var title = new Label
        {
            Text = hit.Title,
            Location = new Point(titleLeft, 12),
            Size = new Size(titleWidth, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            Font = Theme.F(10.5f, FontStyle.Bold),
            UseMnemonic = false
        };
        var meta = new Label
        {
            Text = $"作者：{hit.Author} · 下载 {FormatCount(hit.Downloads)}",
            Location = new Point(titleLeft, 35),
            Size = new Size(titleWidth, 19),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            ForeColor = Theme.Faint,
            BackColor = Theme.Surface,
            Font = Theme.F(8.5f),
            UseMnemonic = false
        };
        var description = new Label
        {
            Text = hit.Description,
            Location = new Point(titleLeft, 56),
            Size = new Size(titleWidth, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        var install = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "安装",
            Size = new Size(buttonWidth, 34),
            Location = new Point(width - buttonRight - buttonWidth, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = Theme.Surface,
            Font = Theme.F(9f, FontStyle.Bold),
            Tag = hit
        };
        install.Click += (s, e) => StartInstall(hit, install);
        card.Controls.Add(title);
        card.Controls.Add(meta);
        card.Controls.Add(description);
        card.Controls.Add(install);
        _cards.Add(card);
        _installButtons[hit.ProjectId] = install;
        _resultsPanel.Controls.Add(card);
        if (!string.IsNullOrWhiteSpace(hit.IconUrl))
            _ = LoadIconAsync(icon, glyph, hit.IconUrl, _iconCts?.Token ?? CancellationToken.None);
        UpdateButtons();
    }

    private void StartInstall(ModrinthSearchHit hit, RoundButton button)
    {
        if (_installing || _externalBusy || !_hasSelection) return;
        _installing = true;
        _activeInstallProject = hit.ProjectId;
        button.Text = "安装中…";
        _statusLabel.Text = $"正在准备安装「{hit.Title}」…";
        UpdateButtons();
        InstallRequested?.Invoke(hit);
    }

    private void UpdateButtons()
    {
        bool canClick = !_installing && !_searchBusy && !_externalBusy && _hasSelection;
        foreach (var kv in _installButtons)
        {
            var b = kv.Value;
            if (_installedProjects.Contains(kv.Key))
            {
                b.Text = "已安装";
                b.Enabled = false;
            }
            else if (_installing && string.Equals(kv.Key, _activeInstallProject, StringComparison.OrdinalIgnoreCase))
            {
                b.Text = "安装中…";
                b.Enabled = false;
            }
            else
            {
                b.Text = "安装";
                b.Enabled = canClick;
            }
        }
        _searchButton.Enabled = !_searchBusy && !_installing && !_externalBusy && _hasSelection;
        _searchBox.Enabled = !_searchBusy && !_installing && !_externalBusy && _hasSelection;
        _moreButton.Enabled = !_searchBusy && !_installing && !_externalBusy;
        _fabricButton.Enabled = !_installing && !_externalBusy && _hasSelection && !_isFabricTarget;
        _openFolderButton.Enabled = !_externalBusy;
    }

    private void UpdateControls()
    {
        UpdateButtons();
        _fabricButton.Visible = _hasSelection && !_isFabricTarget;
        _moreButton.Visible = _hasMore && _cards.Count > 0;
    }

    private void ClearResults()
    {
        try { _iconCts?.Cancel(); } catch { }
        try { _iconCts?.Dispose(); } catch { }
        _iconCts = new CancellationTokenSource();
        foreach (var card in _cards) card.Dispose();
        _cards.Clear();
        _installButtons.Clear();
        _resultsPanel.Controls.Clear();
        foreach (var image in _cardImages) image.Dispose();
        _cardImages.Clear();
        _activeInstallProject = null;
        _offset = 0;
        _totalHits = 0;
        _hasMore = false;
        _resultsPanel.Controls.Add(_emptyLabel);
        ResizeCards();
        UpdateControls();
    }

    private async Task LoadIconAsync(PictureBox picture, Label glyph, string url, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var resp = await Net.Shared.GetAsync(url, timeout.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;
            byte[] bytes = await resp.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            using var ms = new MemoryStream(bytes);
            using var source = Image.FromStream(ms);
            var copy = new Bitmap(source);
            if (IsDisposed || picture.IsDisposed)
            {
                copy.Dispose();
                return;
            }
            void Apply()
            {
                if (picture.IsDisposed) { copy.Dispose(); return; }
                _cardImages.Add(copy);
                picture.Image = copy;
                glyph.Visible = false;
            }
            if (InvokeRequired) BeginInvoke(new Action(Apply));
            else Apply();
        }
        catch
        {
            // Keep the initial-letter placeholder when an icon is unavailable.
        }
    }

    private void ResizeCards()
    {
        int width = Math.Max(360, _resultsPanel.ClientSize.Width - 22);
        foreach (var card in _cards)
        {
            if (card.Width != width) card.Width = width;
        }
        if (_emptyLabel is not null) _emptyLabel.Width = width;
    }

    private static string FormatCount(long count)
    {
        if (count >= 100_000_000) return (count / 100_000_000d).ToString("0.#") + "亿";
        if (count >= 10_000) return (count / 10_000d).ToString("0.#") + "万";
        return count.ToString("N0");
    }
}
