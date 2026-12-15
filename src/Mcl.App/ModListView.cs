using System.Drawing.Drawing2D;
using Mcl.Core;

namespace Mcl.App;

/// <summary>
/// Owner-drawn mod list with cached icons, infinite scrolling, double-click
/// details, hover states and right-to-left + scale-up entrance animations.
/// </summary>
internal sealed class ModListView : Control
{
    private sealed class Item
    {
        public ModrinthSearchHit Hit { get; init; } = new();
        public Image? Icon;
        public long AddedAt;
        public int DelayMs;
        public bool AnimateDone;
        public float Hover;
    }

    private const int CardHeight = 94;
    private const int CardGap = 10;
    private const int TopPad = 4;
    private const int BottomPad = 42;
    private const int EntranceDurationMs = 280;
    private const int ScrollWidth = 10;

    private readonly Font _titleFont = Theme.F(10.5f, FontStyle.Bold);
    private readonly Font _metaFont = Theme.F(8.5f);
    private readonly Font _descFont = Theme.F(9f);
    private readonly Font _buttonFont = Theme.F(9f, FontStyle.Bold);
    private readonly Font _iconFont = Theme.F(15f, FontStyle.Bold);
    private readonly Font _emptyFont = Theme.F(10f);
    private readonly List<Item> _items = new();
    private readonly HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };

    private int _scroll;
    private int _hoverIndex = -1;
    private int _hoverInstallIndex = -1;
    private int _pressedInstallIndex = -1;
    private bool _scrollDragging;
    private bool _scrollThumbHover;
    private int _dragStartY;
    private int _dragStartScroll;
    private bool _loading;
    private bool _hasMore;
    private bool _installEnabled = true;
    private bool _loadingMoreRequested;
    private string? _installingProject;
    private string? _removingProject;
    private string _emptyText = "输入关键词搜索，或直接查看热门 Fabric 模组。";

    public event Action<ModrinthSearchHit>? InstallRequested;
    public event Action<ModrinthSearchHit>? UninstallRequested;
    public event Action<ModrinthSearchHit>? DetailsRequested;
    public event EventHandler? LoadMoreRequested;

    public int ItemCount => _items.Count;
    public bool IsLoading => _loading;
    public string EmptyText
    {
        get => _emptyText;
        set { _emptyText = value ?? ""; Invalidate(); }
    }

    public void SetEmptyText(string text)
    {
        EmptyText = text;
    }

    public ModListView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.StandardClick |
                 ControlStyles.StandardDoubleClick, true);
        BackColor = Theme.Bg;
        TabStop = true;
        Cursor = Cursors.Default;
        DoubleBuffered = true;
        _animTimer.Tick += (s, e) => OnAnimationTick();
    }

    public void Clear()
    {
        _items.Clear();
        _installingProject = null;
        _loading = false;
        _hasMore = false;
        _loadingMoreRequested = false;
        _scroll = 0;
        _hoverIndex = -1;
        _hoverInstallIndex = -1;
        _pressedInstallIndex = -1;
        _animTimer.Stop();
        Invalidate();
    }

    public void ResetInstalled()
    {
        _installed.Clear();
        _installingProject = null;
        _removingProject = null;
        Invalidate();
    }

    public void SetInstalledProjects(IEnumerable<string> projectIds)
    {
        _installed.Clear();
        foreach (string id in projectIds)
            if (!string.IsNullOrWhiteSpace(id)) _installed.Add(id);
        Invalidate();
    }

    public bool IsInstalled(string projectId) => _installed.Contains(projectId);

    public void SetItems(IEnumerable<ModrinthSearchHit> hits, bool append)
    {
        if (!append)
        {
            _items.Clear();
            _scroll = 0;
            _hoverIndex = -1;
            _hoverInstallIndex = -1;
            _pressedInstallIndex = -1;
            _loadingMoreRequested = false;
        }
        long now = Environment.TickCount64;
        int batchIndex = 0;
        foreach (var hit in hits)
        {
            var item = new Item
            {
                Hit = hit,
                AddedAt = now,
                DelayMs = Math.Min(batchIndex, 7) * 30
            };
            _items.Add(item);
            var cached = ModIconCache.GetCached(hit.ProjectId);
            if (cached != null)
            {
                item.Icon = cached;
            }
            else
            {
                _ = LoadIconAsync(item);
            }
            batchIndex++;
        }
        if (_items.Count > 0) _loadingMoreRequested = false;
        ClampScroll();
        if (!_animTimer.Enabled) _animTimer.Start();
        Invalidate();
        CheckLoadMore();
    }

    public void SetLoading(bool loading)
    {
        if (_loading == loading) return;
        _loading = loading;
        if (loading) _loadingMoreRequested = false;
        if (!_animTimer.Enabled) _animTimer.Start();
        Invalidate();
        if (loading && _items.Count > 0) CheckLoadMore();
    }

    public void SetHasMore(bool hasMore)
    {
        _hasMore = hasMore;
        if (!hasMore) _loadingMoreRequested = false;
        Invalidate();
        if (hasMore) CheckLoadMore();
    }

    public void SetInstallEnabled(bool enabled)
    {
        _installEnabled = enabled;
        Invalidate();
    }

    public void SetInstalling(string? projectId)
    {
        _installingProject = projectId;
        Invalidate();
    }

    public void SetRemoving(string? projectId)
    {
        _removingProject = projectId;
        Invalidate();
    }

    public void InstallFinished(string projectId, bool success)
    {
        if (success) _installed.Add(projectId);
        _installingProject = null;
        Invalidate();
    }

    private async Task LoadIconAsync(Item item)
    {
        var image = await ModIconCache.GetAsync(item.Hit.ProjectId).ConfigureAwait(false);
        if (image == null) return;
        void Apply()
        {
            if (IsDisposed) return;
            if (_items.Contains(item))
            {
                item.Icon = image;
                Invalidate();
            }
        }
        if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(Apply));
        else Apply();
    }

    private void OnAnimationTick()
    {
        bool active = _loading;
        long now = Environment.TickCount64;
        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (!item.AnimateDone)
            {
                if (now >= item.AddedAt + item.DelayMs + EntranceDurationMs) item.AnimateDone = true;
                else active = true;
            }
            float target = i == _hoverIndex ? 1f : 0f;
            float next = item.Hover + (target - item.Hover) * 0.20f;
            if (Math.Abs(target - next) < 0.004f) next = target;
            if (Math.Abs(next - item.Hover) > 0.0001f)
            {
                item.Hover = next;
                active = true;
            }
        }
        Invalidate();
        if (!active) _animTimer.Stop();
    }

    private int MaxScroll
    {
        get
        {
            int content = TopPad + _items.Count * (CardHeight + CardGap) + BottomPad +
                          (_loading && _items.Count > 0 ? 34 : 0);
            return Math.Max(0, content - Height);
        }
    }

    private void ClampScroll()
    {
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
    }

    private RectangleF CardRect(int index)
    {
        float width = Math.Max(260, Width - ScrollWidth - 12);
        float y = TopPad + index * (CardHeight + CardGap) - _scroll;
        return new RectangleF(2, y, width, CardHeight);
    }

    private RectangleF InstallRect(int index)
    {
        var card = CardRect(index);
        return new RectangleF(card.Right - 14 - 96, card.Top + 30, 96, 34);
    }

    private int IndexAt(Point point)
    {
        if (point.X < 2 || point.X > Width - ScrollWidth - 4) return -1;
        int index = (point.Y + _scroll - TopPad) / (CardHeight + CardGap);
        if (index < 0 || index >= _items.Count) return -1;
        return CardRect(index).Contains(point) ? index : -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        g.SetClip(ClientRectangle);

        if (_items.Count == 0)
        {
            if (_loading)
            {
                DrawSpinner(g, Width / 2f, Height / 2f - 22, 16);
                Theme.DrawText(g, _emptyText, _emptyFont, Theme.Muted,
                    new RectangleF(20, Height / 2f - 4, Math.Max(10, Width - 40), 64),
                    StringAlignment.Center, StringAlignment.Near, wrap: true, ellipsis: false);
            }
            else
            {
                Theme.DrawText(g, _emptyText, _emptyFont, Theme.Muted,
                    new RectangleF(36, 20, Math.Max(10, Width - 72), Math.Max(20, Height - 40)),
                    StringAlignment.Center, StringAlignment.Center, wrap: true, ellipsis: false);
            }
        }
        else
        {
            long now = Environment.TickCount64;
            int first = Math.Max(0, (_scroll - TopPad) / (CardHeight + CardGap));
            int last = Math.Min(_items.Count - 1, (_scroll + Height - TopPad) / (CardHeight + CardGap) + 1);
            for (int i = first; i <= last; i++)
            {
                var item = _items[i];
                var rect = CardRect(i);
                if (rect.Bottom < -20 || rect.Top > Height + 20) continue;
                float progress = item.AnimateDone
                    ? 1f
                    : (float)Math.Clamp((now - item.AddedAt - item.DelayMs) / (double)EntranceDurationMs, 0, 1);
                float eased = 1f - (float)Math.Pow(1 - progress, 3);
                float slide = (1 - eased) * 16f;
                var state = g.Save();
                if (progress < 1f)
                {
                    float cx = rect.Left + rect.Width / 2f;
                    float cy = rect.Top + rect.Height / 2f;
                    g.TranslateTransform(cx + slide, cy);
                    g.TranslateTransform(-cx, -cy);
                }
                DrawCard(g, rect, item, i);
                g.Restore(state);
            }

            if (_loading)
            {
                float y = TopPad + _items.Count * (CardHeight + CardGap) - _scroll + 10;
                if (y > -30 && y < Height + 30)
                {
                    DrawSpinner(g, 28, y + 8, 14);
                    Theme.DrawText(g, "正在加载更多模组…", _metaFont, Theme.Muted,
                        new RectangleF(48, y - 2, Math.Max(40, Width - 70), 22));
                }
            }
        }

        g.SetClip(new Rectangle(0, 0, Width, Height));
        DrawScrollbar(g);
    }

    private void DrawCard(Graphics g, RectangleF rect, Item item, int index)
    {
        bool hovered = index == _hoverIndex;
        float hover = item.Hover;
        Color fill = Theme.Mix(Theme.Surface, Theme.Surface2, hover * 0.55f);
        Color border = Theme.Mix(Theme.Border, Theme.Accent, hover);
        Theme.FillRound(g, rect, 12, fill);
        Theme.StrokeRound(g, rect, 12, border);

        var hit = item.Hit;
        var iconRect = new RectangleF(rect.Left + 14, rect.Top + 18, 52, 52);
        if (item.Icon != null)
        {
            var clipPath = Theme.RoundRect(iconRect, 10);
            var oldClip = g.Clip;
            g.SetClip(clipPath, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(item.Icon, iconRect);
            g.Clip = oldClip;
        }
        else
        {
            Theme.FillRound(g, iconRect, 10, Theme.Surface2);
            string glyph = string.IsNullOrEmpty(hit.Title) ? "M" : hit.Title[..1].ToUpperInvariant();
            Theme.DrawText(g, glyph, _iconFont, Theme.Muted,
                new RectangleF(iconRect.X, iconRect.Y, iconRect.Width, iconRect.Height),
                StringAlignment.Center, StringAlignment.Center);
        }

        float buttonWidth = 96;
        float textLeft = rect.Left + 80;
        float textWidth = Math.Max(80, rect.Right - 14 - buttonWidth - 16 - textLeft);
        bool installed = _installed.Contains(hit.ProjectId);
        Theme.DrawText(g, hit.Title, _titleFont, Theme.Text,
            new RectangleF(textLeft, rect.Top + 10, textWidth, 24));
        Theme.DrawText(g, $"作者：{hit.Author} · 下载 {FormatCount(hit.Downloads)}", _metaFont, Theme.Faint,
            new RectangleF(textLeft, rect.Top + 34, textWidth, 18));
        Theme.DrawText(g, hit.Description, _descFont, Theme.Muted,
            new RectangleF(textLeft, rect.Top + 56, textWidth, 22));

        var buttonRect = InstallRect(index);
        bool installing = string.Equals(_installingProject, hit.ProjectId, StringComparison.OrdinalIgnoreCase);
        bool removing = string.Equals(_removingProject, hit.ProjectId, StringComparison.OrdinalIgnoreCase);
        bool anyBusy = !string.IsNullOrEmpty(_installingProject) || !string.IsNullOrEmpty(_removingProject);
        bool buttonHover = index == _hoverInstallIndex && !anyBusy && _installEnabled;
        Color buttonFill;
        Color buttonFore;
        Color buttonBorder = Color.Transparent;
        string buttonText;
        if (removing)
        {
            buttonFill = Theme.AccentSoft;
            buttonFore = Theme.AccentHover;
            buttonText = "卸载中…";
        }
        else if (installed)
        {
            bool canAct = _installEnabled && !anyBusy;
            buttonFill = canAct && buttonHover ? Color.FromArgb(76, 31, 40) : Theme.Surface2;
            buttonFore = canAct ? Color.FromArgb(252, 165, 165) : Theme.Faint;
            buttonBorder = Color.FromArgb(92, 43, 53);
            buttonText = "卸载";
        }
        else if (installing)
        {
            buttonFill = Theme.AccentSoft;
            buttonFore = Theme.AccentHover;
            buttonText = "安装中…";
        }
        else if (!_installEnabled || anyBusy)
        {
            buttonFill = Theme.Surface3;
            buttonFore = Theme.Faint;
            buttonText = "安装";
        }
        else
        {
            buttonFill = buttonHover ? Theme.AccentHover : Theme.Accent;
            buttonFore = Color.White;
            buttonText = "安装";
        }
        Theme.FillRound(g, buttonRect, 8, buttonFill);
        if (buttonBorder.A > 0) Theme.StrokeRound(g, buttonRect, 8, buttonBorder);
        Theme.DrawText(g, buttonText, _buttonFont, buttonFore, buttonRect,
            StringAlignment.Center, StringAlignment.Center);
    }

    private void DrawScrollbar(Graphics g)
    {
        if (MaxScroll <= 0) return;
        float trackX = Width - ScrollWidth;
        var track = new RectangleF(trackX, 4, 5, Math.Max(1, Height - 8));
        Theme.FillRound(g, track, 2.5f, Color.FromArgb(90, Theme.Surface3));
        float total = TopPad + _items.Count * (CardHeight + CardGap) + BottomPad;
        float view = Math.Max(1, Height);
        float h = Math.Max(30f, track.Height * Math.Min(1f, view / Math.Max(1, total)));
        float y = track.Y + (track.Height - h) * (_scroll / (float)Math.Max(1, MaxScroll));
        Color thumbColor = _scrollDragging || _scrollThumbHover ? Theme.AccentHover : Theme.BorderLight;
        Theme.FillRound(g, new RectangleF(track.X, y, track.Width, h), 2.5f, thumbColor);
    }

    private static void DrawSpinner(Graphics g, float cx, float cy, float size)
    {
        float angle = (Environment.TickCount64 % 1000) * 0.36f;
        var rect = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);
        using var pen = new Pen(Theme.AccentHover, 2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawArc(pen, rect, angle, 255f);
    }

    private void CheckLoadMore()
    {
        if (!_hasMore || _loading || _loadingMoreRequested || _items.Count == 0 || !IsHandleCreated) return;
        if (_scroll >= MaxScroll - 140 || MaxScroll == 0)
        {
            _loadingMoreRequested = true;
            LoadMoreRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampScroll();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollDragging)
        {
            float trackHeight = Math.Max(1, Height - 8);
            float h = Math.Max(30f, trackHeight * Math.Min(1f, Height / (float)Math.Max(1, TopPad + _items.Count * (CardHeight + CardGap) + BottomPad)));
            float range = Math.Max(1f, trackHeight - h);
            int delta = e.Y - _dragStartY;
            _scroll = Math.Clamp((int)Math.Round(_dragStartScroll + delta / range * MaxScroll), 0, MaxScroll);
            Invalidate();
            CheckLoadMore();
            return;
        }
        int index = IndexAt(e.Location);
        int installIndex = index >= 0 && InstallRect(index).Contains(e.Location) ? index : -1;
        bool thumbHover = MaxScroll > 0 && e.X >= Width - 18 && e.Y >= 4 &&
                          e.Y <= Height - 4;
        if (index != _hoverIndex || installIndex != _hoverInstallIndex || thumbHover != _scrollThumbHover)
        {
            _hoverIndex = index;
            _hoverInstallIndex = installIndex;
            _scrollThumbHover = thumbHover;
            Cursor = installIndex >= 0
                ? Cursors.Hand
                : thumbHover ? Cursors.Hand : Cursors.Default;
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1 || _hoverInstallIndex != -1 || _scrollThumbHover)
        {
            _hoverIndex = -1;
            _hoverInstallIndex = -1;
            _scrollThumbHover = false;
            Cursor = Cursors.Default;
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (MaxScroll > 0 && e.X >= Width - 18)
        {
            var track = new RectangleF(Width - ScrollWidth, 4, 5, Math.Max(1, Height - 8));
            float total = TopPad + _items.Count * (CardHeight + CardGap) + BottomPad;
            float h = Math.Max(30f, track.Height * Math.Min(1f, Height / (float)Math.Max(1, total)));
            float y = track.Y + (track.Height - h) * (_scroll / (float)Math.Max(1, MaxScroll));
            var thumb = new RectangleF(track.X, y, track.Width, h);
            if (e.Y >= thumb.Top && e.Y <= thumb.Bottom)
            {
                _scrollDragging = true;
                _dragStartY = e.Y;
                _dragStartScroll = _scroll;
                Capture = true;
                return;
            }
            if (e.Y >= track.Top && e.Y <= track.Bottom)
            {
                float ratio = Math.Clamp((e.Y - track.Top - h / 2f) / Math.Max(1f, track.Height - h), 0, 1);
                _scroll = (int)Math.Round(ratio * MaxScroll);
                Invalidate();
                CheckLoadMore();
                return;
            }
        }
        int index = IndexAt(e.Location);
        if (index >= 0 && InstallRect(index).Contains(e.Location))
        {
            var hit = _items[index].Hit;
            bool canAct = _installEnabled && string.IsNullOrEmpty(_installingProject) &&
                          string.IsNullOrEmpty(_removingProject);
            if (canAct) _pressedInstallIndex = index;
        }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            if (_scrollDragging)
            {
                _scrollDragging = false;
                Capture = false;
            }
            if (_pressedInstallIndex >= 0)
            {
                int pressed = _pressedInstallIndex;
                _pressedInstallIndex = -1;
                if (pressed < _items.Count && InstallRect(pressed).Contains(e.Location))
                {
                    var hit = _items[pressed].Hit;
                    bool canAct = _installEnabled && string.IsNullOrEmpty(_installingProject) &&
                                  string.IsNullOrEmpty(_removingProject);
                    if (canAct)
                    {
                        if (_installed.Contains(hit.ProjectId)) UninstallRequested?.Invoke(hit);
                        else InstallRequested?.Invoke(hit);
                    }
                }
            }
        }
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        int index = IndexAt(e.Location);
        if (index < 0) return;
        if (InstallRect(index).Contains(e.Location)) return;
        DetailsRequested?.Invoke(_items[index].Hit);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MaxScroll <= 0) return;
        _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta) * 112, 0, MaxScroll);
        Invalidate();
        CheckLoadMore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Dispose();
            _titleFont.Dispose();
            _metaFont.Dispose();
            _descFont.Dispose();
            _buttonFont.Dispose();
            _iconFont.Dispose();
            _emptyFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private static string FormatCount(long count)
    {
        if (count >= 100_000_000) return (count / 100_000_000d).ToString("0.#") + "亿";
        if (count >= 10_000) return (count / 10_000d).ToString("0.#") + "万";
        return count.ToString("N0");
    }
}
