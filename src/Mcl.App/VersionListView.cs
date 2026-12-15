using System.Drawing.Drawing2D;
using Mcl.Core;

namespace Mcl.App;

internal sealed class VersionRow
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "release";
    public DateTime ReleaseDate { get; set; }
    public bool IsInstalled { get; set; }
    public bool IsLatestRelease { get; set; }
    public bool IsLatestSnapshot { get; set; }
    public string? StatusText { get; set; }
}

/// <summary>Owner-drawn, virtualized version list used for both the download catalog and installed versions.</summary>
internal sealed class VersionListView : Control
{
    private const int HeaderHeight = 34;
    private const int RowHeight = 44;
    private const int ScrollWidth = 10;

    private readonly List<VersionRow> _items = new();
    private readonly Font _nameFont = Theme.F(10.5f, FontStyle.Bold);
    private readonly Font _colFont = Theme.F(9.5f);
    private readonly Font _headerFont = Theme.F(9f);
    private readonly Font _badgeFont = Theme.F(8f);
    private readonly Font _emptyFont = Theme.F(10.5f);
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;
    private int _scroll;
    private bool _scrollDragging;
    private int _dragStartY;
    private int _dragStartScroll;
    private bool _scrollThumbHover;

    public event EventHandler? SelectionChanged;
    public event EventHandler? ItemActivated;
    public string EmptyText { get; set; } = "暂无内容";
    public IReadOnlyList<VersionRow> Items => _items;
    public VersionRow? SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
    public string? SelectedId => SelectedItem?.Id;

    public VersionListView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.StandardClick |
                 ControlStyles.StandardDoubleClick, true);
        BackColor = Theme.Surface;
        TabStop = true;
        Font = _colFont;
        DoubleBuffered = true;
    }

    private int MaxScroll => Math.Max(0, _items.Count * RowHeight - Math.Max(1, Height - HeaderHeight));

    public void SetItems(IEnumerable<VersionRow> items, string? selectId = null, bool keepSelection = true)
    {
        string? previous = keepSelection ? SelectedId : null;
        _items.Clear();
        _items.AddRange(items);
        int index = -1;
        if (!string.IsNullOrEmpty(selectId)) index = FindIndex(selectId);
        if (index < 0 && !string.IsNullOrEmpty(previous)) index = FindIndex(previous);
        _selectedIndex = index;
        _hoverIndex = -1;
        ClampScroll();
        Invalidate();
    }

    private int FindIndex(string id)
    {
        for (int i = 0; i < _items.Count; i++)
            if (string.Equals(_items[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public void SelectById(string? id, bool raiseEvent = false)
    {
        int index = string.IsNullOrEmpty(id) ? -1 : FindIndex(id);
        if (index == _selectedIndex) return;
        _selectedIndex = index;
        EnsureVisible(index);
        Invalidate();
        if (raiseEvent) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSelection()
    {
        if (_selectedIndex == -1) return;
        _selectedIndex = -1;
        Invalidate();
    }

    private void SelectIndex(int index, bool raiseEvent)
    {
        if (index < 0 || index >= _items.Count) index = -1;
        if (index == _selectedIndex) return;
        _selectedIndex = index;
        EnsureVisible(index);
        Invalidate();
        if (raiseEvent) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureVisible(int index)
    {
        if (index < 0) return;
        int top = index * RowHeight;
        int view = Math.Max(1, Height - HeaderHeight);
        if (top < _scroll) _scroll = top;
        else if (top + RowHeight > _scroll + view) _scroll = top + RowHeight - view;
        ClampScroll();
    }

    private void ClampScroll()
    {
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampScroll();
        Invalidate();
    }

    private RectangleF ScrollTrack()
    {
        return new RectangleF(Width - ScrollWidth - 2, HeaderHeight + 6, 5, Math.Max(1, Height - HeaderHeight - 12));
    }

    private RectangleF ScrollThumb()
    {
        var track = ScrollTrack();
        int total = _items.Count * RowHeight;
        int view = Math.Max(1, Height - HeaderHeight);
        float h = Math.Max(30f, track.Height * Math.Min(1f, view / (float)Math.Max(1, total)));
        float y = MaxScroll <= 0 ? track.Y : track.Y + (track.Height - h) * (_scroll / (float)MaxScroll);
        return new RectangleF(track.X, y, track.Width, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        g.SetClip(new Rectangle(0, 0, Width, Height));

        // Header
        using (var hb = new SolidBrush(Theme.Surface2))
            g.FillRectangle(hb, 0, 0, Width, HeaderHeight);
        using (var line = new Pen(Theme.Border, 1f))
            g.DrawLine(line, 0, HeaderHeight - 0.5f, Width, HeaderHeight - 0.5f);

        float pad = 16f;
        float usable = Math.Max(160f, Width - pad * 2 - ScrollWidth);
        float nameW = usable * 0.36f;
        float typeW = usable * 0.17f;
        float dateW = usable * 0.25f;
        float nameX = pad;
        float typeX = nameX + nameW;
        float dateX = typeX + typeW;
        float statusX = dateX + dateW;
        float statusW = Math.Max(60f, Width - statusX - pad);

        Theme.DrawText(g, "版本", _headerFont, Theme.Faint, new RectangleF(nameX, 0, nameW, HeaderHeight));
        Theme.DrawText(g, "类型", _headerFont, Theme.Faint, new RectangleF(typeX, 0, typeW, HeaderHeight));
        Theme.DrawText(g, "发布时间", _headerFont, Theme.Faint, new RectangleF(dateX, 0, dateW, HeaderHeight));
        Theme.DrawText(g, "状态", _headerFont, Theme.Faint, new RectangleF(statusX, 0, statusW, HeaderHeight));

        int view = Height - HeaderHeight;
        if (view > 0)
        {
            g.SetClip(new Rectangle(0, HeaderHeight, Width, view));
            if (_items.Count == 0)
            {
                Theme.DrawText(g, EmptyText, _emptyFont, Theme.Muted,
                    new RectangleF(36, HeaderHeight + 20, Math.Max(10, Width - 72), Math.Max(20, view - 40)),
                    StringAlignment.Center, StringAlignment.Center, wrap: true, ellipsis: false);
            }
            else
            {
                int first = Math.Max(0, _scroll / RowHeight);
                int last = Math.Min(_items.Count - 1, (_scroll + view) / RowHeight + 1);
                for (int i = first; i <= last; i++)
                {
                    float y = HeaderHeight + i * RowHeight - _scroll;
                    var rowRect = new RectangleF(0, y, Width, RowHeight);
                    bool selected = i == _selectedIndex;
                    bool hover = i == _hoverIndex && !selected;
                    if (selected)
                    {
                        using var sb = new SolidBrush(Theme.AccentSoft);
                        g.FillRectangle(sb, rowRect);
                        using var bar = new SolidBrush(Theme.Accent);
                        g.FillRectangle(bar, 0, y + 8, 3, RowHeight - 16);
                    }
                    else if (hover)
                    {
                        using var hb2 = new SolidBrush(Theme.Surface2);
                        g.FillRectangle(hb2, rowRect);
                    }

                    var row = _items[i];
                    Color nameColor = selected ? Color.White : Theme.Text;
                    float textW = nameW - 12;
                    Theme.DrawText(g, row.Id, _nameFont, nameColor, new RectangleF(nameX, y, textW, RowHeight));

                    string? badge = row.IsLatestRelease ? "最新正式版" : row.IsLatestSnapshot ? "最新快照" : null;
                    if (badge != null)
                    {
                        float measured = g.MeasureString(row.Id, _nameFont).Width;
                        float badgeTextW = g.MeasureString(badge, _badgeFont).Width + 14;
                        if (measured + badgeTextW + 10 <= textW)
                        {
                            var pill = new RectangleF(nameX + measured + 8, y + (RowHeight - 20) / 2f, badgeTextW, 20);
                            Color pillBg = row.IsLatestRelease ? Color.FromArgb(70, Theme.Accent) : Color.FromArgb(52, Theme.Warning);
                            Color pillFg = row.IsLatestRelease ? Color.FromArgb(191, 219, 254) : Color.FromArgb(253, 230, 138);
                            Theme.FillRound(g, pill, 10, pillBg);
                            Theme.DrawText(g, badge, _badgeFont, pillFg, new RectangleF(pill.X, pill.Y, pill.Width, pill.Height),
                                StringAlignment.Center, StringAlignment.Center);
                        }
                    }

                    Theme.DrawText(g, TypeLabel(row.Type), _colFont, selected ? Color.FromArgb(226, 232, 240) : Theme.Muted,
                        new RectangleF(typeX, y, typeW - 6, RowHeight));
                    Theme.DrawText(g, row.ReleaseDate == DateTime.MinValue ? "—" : row.ReleaseDate.ToString("yyyy-MM-dd"),
                        _colFont, selected ? Color.FromArgb(226, 232, 240) : Theme.Muted, new RectangleF(dateX, y, dateW - 6, RowHeight));

                    string status = row.StatusText ?? (row.IsInstalled ? "已安装" : "可下载");
                    Color statusColor = row.StatusText != null ? Theme.AccentHover : row.IsInstalled ? Theme.Success : Theme.Faint;
                    if (row.IsInstalled && row.StatusText == null)
                    {
                        float dotX = statusX + 3;
                        float dotY = y + RowHeight / 2f;
                        using var dot = new SolidBrush(Theme.Success);
                        g.FillEllipse(dot, dotX, dotY - 3, 6, 6);
                        Theme.DrawText(g, status, _colFont, statusColor, new RectangleF(statusX + 15, y, statusW - 15, RowHeight));
                    }
                    else
                    {
                        Theme.DrawText(g, status, _colFont, statusColor, new RectangleF(statusX, y, statusW - 4, RowHeight));
                    }

                    if (i < _items.Count - 1)
                    {
                        using var sep = new Pen(Color.FromArgb(120, Theme.Border), 1f);
                        g.DrawLine(sep, nameX, y + RowHeight - 0.5f, Width - pad, y + RowHeight - 0.5f);
                    }
                }
            }
            g.SetClip(new Rectangle(0, 0, Width, Height));
        }

        if (MaxScroll > 0)
        {
            var track = ScrollTrack();
            Theme.FillRound(g, track, 2.5f, Color.FromArgb(110, Theme.Surface3));
            var thumb = ScrollThumb();
            Color thumbColor = _scrollDragging || _scrollThumbHover ? Theme.AccentHover : Theme.BorderLight;
            Theme.FillRound(g, thumb, 2.5f, thumbColor);
        }
    }

    public static string TypeLabel(string type)
    {
        return type.ToLowerInvariant() switch
        {
            "release" => "正式版",
            "snapshot" => "快照",
            "old_beta" => "旧 Beta",
            "old_alpha" => "旧 Alpha",
            "fabric" => "Fabric",
            _ => type
        };
    }

    private int IndexAtY(int y)
    {
        if (y < HeaderHeight) return -1;
        int index = (y - HeaderHeight + _scroll) / RowHeight;
        return index >= 0 && index < _items.Count ? index : -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (MaxScroll > 0 && e.X >= Width - 16)
        {
            var thumb = ScrollThumb();
            if (e.Y >= thumb.Top && e.Y <= thumb.Bottom)
            {
                _scrollDragging = true;
                _dragStartY = e.Y;
                _dragStartScroll = _scroll;
                Capture = true;
                return;
            }
            var track = ScrollTrack();
            if (e.Y >= track.Top && e.Y <= track.Bottom)
            {
                float ratio = Math.Clamp((e.Y - track.Top - thumb.Height / 2f) / Math.Max(1f, track.Height - thumb.Height), 0f, 1f);
                _scroll = (int)Math.Round(ratio * MaxScroll);
                Invalidate();
                return;
            }
        }
        int index = IndexAtY(e.Y);
        if (index >= 0) SelectIndex(index, raiseEvent: true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollDragging)
        {
            var track = ScrollTrack();
            var thumb = ScrollThumb();
            float range = Math.Max(1f, track.Height - thumb.Height);
            int delta = e.Y - _dragStartY;
            _scroll = Math.Clamp((int)Math.Round(_dragStartScroll + delta / range * MaxScroll), 0, MaxScroll);
            Invalidate();
            return;
        }
        int hover = IndexAtY(e.Y);
        bool thumbHover = MaxScroll > 0 && e.X >= Width - 16 && ScrollThumb().Contains(e.Location);
        if (hover != _hoverIndex || thumbHover != _scrollThumbHover)
        {
            _hoverIndex = hover;
            _scrollThumbHover = thumbHover;
            Cursor = thumbHover ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            _scrollDragging = false;
            Capture = false;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1 || _scrollThumbHover)
        {
            _hoverIndex = -1;
            _scrollThumbHover = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MaxScroll <= 0) return;
        _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta) * RowHeight * 3, 0, MaxScroll);
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        int index = IndexAtY(e.Y);
        if (index >= 0 && e.X < Width - ScrollWidth)
        {
            SelectIndex(index, raiseEvent: true);
            ItemActivated?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0) return;
        switch (e.KeyCode)
        {
            case Keys.Down:
                SelectIndex(Math.Min(_items.Count - 1, _selectedIndex + 1), true);
                e.Handled = true;
                break;
            case Keys.Up:
                SelectIndex(Math.Max(0, _selectedIndex <= 0 ? 0 : _selectedIndex - 1), true);
                e.Handled = true;
                break;
            case Keys.PageDown:
                _scroll = Math.Clamp(_scroll + Math.Max(RowHeight, (Height - HeaderHeight) / RowHeight * RowHeight), 0, MaxScroll);
                Invalidate();
                e.Handled = true;
                break;
            case Keys.PageUp:
                _scroll = Math.Clamp(_scroll - Math.Max(RowHeight, (Height - HeaderHeight) / RowHeight * RowHeight), 0, MaxScroll);
                Invalidate();
                e.Handled = true;
                break;
            case Keys.Home:
                SelectIndex(0, true);
                _scroll = 0;
                Invalidate();
                e.Handled = true;
                break;
            case Keys.End:
                SelectIndex(_items.Count - 1, true);
                _scroll = MaxScroll;
                Invalidate();
                e.Handled = true;
                break;
            case Keys.Enter:
                if (_selectedIndex >= 0)
                {
                    ItemActivated?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                }
                break;
        }
    }
}
