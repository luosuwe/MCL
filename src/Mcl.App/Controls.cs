using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Mcl.App;

internal class RoundedPanel : Panel
{
    public Color FillColor { get; set; } = Theme.Surface;
    public Color StrokeColor { get; set; } = Theme.Border;
    public int Radius { get; set; } = 14;
    public bool DrawStroke { get; set; } = true;

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        using var path = Theme.RoundRect(rect, Radius);
        using var brush = new SolidBrush(FillColor);
        g.FillPath(brush, path);
        if (DrawStroke && StrokeColor.A > 0)
        {
            using var pen = new Pen(StrokeColor, 1f);
            g.DrawPath(pen, path);
        }
    }
}

internal enum ButtonKind
{
    Primary,
    Secondary,
    Ghost,
    Danger,
    Nav
}

internal sealed class RoundButton : Button
{
    private bool _hover;
    private bool _down;
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 15 };
    private float _hoverAmount;
    private float _downAmount;
    private ButtonKind _kind = ButtonKind.Primary;
    private bool _selected;
    private string _icon = "";
    private Rectangle _navBaseBounds;
    private bool _navBaseValid;

    public ButtonKind Kind
    {
        get => _kind;
        set { _kind = value; Invalidate(); }
    }

    public int Radius { get; set; } = 10;

    public string Icon
    {
        get => _icon;
        set { _icon = value ?? ""; Invalidate(); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
    }

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Color.Transparent;
        FlatAppearance.MouseDownBackColor = Color.Transparent;
        UseVisualStyleBackColor = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.F(10f);
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        TabStop = true;
        _animTimer.Tick += (s, e) =>
        {
            float hover = MoveTowards(_hoverAmount, _hover ? 1f : 0f, 0.18f);
            float down = MoveTowards(_downAmount, _down ? 1f : 0f, 0.26f);
            bool changed = Math.Abs(hover - _hoverAmount) > 0.0001f || Math.Abs(down - _downAmount) > 0.0001f;
            _hoverAmount = hover;
            _downAmount = down;
            if (Kind == ButtonKind.Nav) ApplyNavBounds();
            if (changed || Kind == ButtonKind.Nav) Invalidate();
            if (Math.Abs(hover - (_hover ? 1f : 0f)) < 0.0001f &&
                Math.Abs(down - (_down ? 1f : 0f)) < 0.0001f)
                _animTimer.Stop();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        if (BackColor == Color.Transparent) base.OnPaintBackground(e);
        else g.Clear(BackColor);

        Color bg, fg, border = Color.Transparent;
        switch (Kind)
        {
            case ButtonKind.Primary:
                bg = !Enabled ? Theme.Surface3 : Blend(Blend(Theme.Accent, Theme.AccentHover, _hoverAmount), Theme.AccentPressed, _downAmount);
                fg = Enabled ? Color.White : Theme.Faint;
                break;
            case ButtonKind.Secondary:
                bg = !Enabled ? Theme.Surface2 : Blend(Blend(Theme.Surface2, Color.FromArgb(33, 52, 84), _hoverAmount), Theme.Surface3, _downAmount);
                fg = Enabled ? Theme.Text : Theme.Faint;
                border = Theme.BorderLight;
                break;
            case ButtonKind.Danger:
                bg = !Enabled ? Theme.Surface2 : Blend(Blend(Color.FromArgb(55, 24, 31), Color.FromArgb(76, 31, 40), _hoverAmount), Color.FromArgb(94, 37, 46), _downAmount);
                fg = Enabled ? Color.FromArgb(252, 165, 165) : Theme.Faint;
                border = Color.FromArgb(92, 43, 53);
                break;
            case ButtonKind.Nav:
                // Menu buttons only grow on hover; no color flash/background change.
                bg = _selected ? Theme.Accent : Color.Transparent;
                fg = _selected ? Color.White : Theme.Muted;
                break;
            default: // Ghost
                bg = !Enabled ? Color.Transparent : Blend(Blend(Color.Transparent, Theme.Surface2, _hoverAmount), Theme.Surface3, _downAmount);
                fg = !Enabled ? Theme.Faint : Blend(Theme.Muted, Theme.Text, Math.Max(_hoverAmount, _downAmount));
                break;
        }

        var rect = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        if (bg.A > 0)
        {
            using var path = Theme.RoundRect(rect, Radius);
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);
        }
        if (border.A > 0)
        {
            using var path = Theme.RoundRect(rect, Radius);
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }

        float contentScale = Kind == ButtonKind.Nav ? 1f + 0.055f * _hoverAmount : 1f;
        var contentState = g.Save();
        if (contentScale > 1.0005f)
        {
            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(contentScale, contentScale);
            g.TranslateTransform(-Width / 2f, -Height / 2f);
        }
        if (!string.IsNullOrEmpty(Icon))
        {
            using var iconFont = Theme.F(11.5f, FontStyle.Regular, "Segoe UI Symbol");
            Theme.DrawText(g, Icon, iconFont, fg, new RectangleF(12, 0, 24, Height), StringAlignment.Center, StringAlignment.Center);
            Theme.DrawText(g, Text, Font, fg, new RectangleF(40, 0, Math.Max(0, Width - 48), Height), StringAlignment.Near, StringAlignment.Center);
        }
        else
        {
            Theme.DrawText(g, Text, Font, fg, new RectangleF(8, 0, Math.Max(0, Width - 16), Height), StringAlignment.Center, StringAlignment.Center);
        }
        g.Restore(contentState);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        if (Kind == ButtonKind.Nav && _hoverAmount <= 0.01f)
        {
            _navBaseBounds = Bounds;
            _navBaseValid = true;
        }
        if (!_animTimer.Enabled) _animTimer.Start();
        base.OnMouseEnter(e);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _down = false;
        if (!_animTimer.Enabled) _animTimer.Start();
        base.OnMouseLeave(e);
    }
    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            _down = true;
            if (!_animTimer.Enabled) _animTimer.Start();
        }
        base.OnMouseDown(mevent);
    }
    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _down = false;
        if (!_animTimer.Enabled) _animTimer.Start();
        base.OnMouseUp(mevent);
    }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }

    private void ApplyNavBounds()
    {
        if (Kind != ButtonKind.Nav || !_navBaseValid) return;
        int dw = (int)Math.Round(8 * _hoverAmount);
        int dh = (int)Math.Round(4 * _hoverAmount);
        var target = new Rectangle(
            _navBaseBounds.X - dw / 2,
            _navBaseBounds.Y - dh / 2,
            _navBaseBounds.Width + dw,
            _navBaseBounds.Height + dh);
        if (Bounds != target) Bounds = target;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }

    private static float MoveTowards(float current, float target, float maxDelta)
    {
        if (Math.Abs(target - current) <= maxDelta) return target;
        return current + Math.Sign(target - current) * maxDelta;
    }

    private static Color Blend(Color from, Color to, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(from.A + (to.A - from.A) * amount),
            (int)Math.Round(from.R + (to.R - from.R) * amount),
            (int)Math.Round(from.G + (to.G - from.G) * amount),
            (int)Math.Round(from.B + (to.B - from.B) * amount));
    }
}

internal enum WindowButtonKind { Minimize, Maximize, Restore, Close }

internal sealed class WindowButton : Button
{
    private bool _hover;
    private WindowButtonKind _kind;

    public WindowButtonKind Kind
    {
        get => _kind;
        set { _kind = value; AccessibleName = value.ToString(); Invalidate(); }
    }

    public WindowButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = Color.Transparent;
        FlatAppearance.MouseDownBackColor = Color.Transparent;
        UseVisualStyleBackColor = false;
        BackColor = Theme.Bg;
        Size = new Size(46, 44);
        TabStop = false;
        Cursor = Cursors.Default;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_hover)
        {
            using var brush = new SolidBrush(Kind == WindowButtonKind.Close ? Color.FromArgb(221, 48, 48) : Theme.Surface2);
            g.FillRectangle(brush, ClientRectangle);
        }
        Color fg = _hover && Kind == WindowButtonKind.Close ? Color.White : Theme.Text;
        float cx = Width / 2f, cy = Height / 2f;
        using var pen = new Pen(fg, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (Kind)
        {
            case WindowButtonKind.Minimize:
                g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                break;
            case WindowButtonKind.Maximize:
                g.DrawRectangle(pen, cx - 5, cy - 5, 10, 10);
                break;
            case WindowButtonKind.Restore:
                g.DrawRectangle(pen, cx - 5, cy - 3, 8, 8);
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 2, cy - 3), new PointF(cx - 2, cy - 5),
                    new PointF(cx + 5, cy - 5), new PointF(cx + 5, cy + 2),
                    new PointF(cx + 3, cy + 2)
                });
                break;
            case WindowButtonKind.Close:
                g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
                break;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
}

internal sealed class ResizeGrip : Control
{
    public ResizeGrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(18, 18);
        Cursor = Cursors.SizeNWSE;
        BackColor = Theme.Bg;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(150, Theme.Muted), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < 3; i++)
        {
            int offset = 4 + i * 4;
            g.DrawLine(pen, Width - offset, Height - 4, Width - 4, Height - offset);
        }
    }
}

internal sealed class RoundedTextBox : UserControl
{
    private readonly TextBox _inner = new();
    private bool _focused;

    public TextBox InnerTextBox => _inner;

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set => _inner.Text = value ?? "";
    }

    public string PlaceholderText
    {
        get => _inner.PlaceholderText;
        set => _inner.PlaceholderText = value ?? "";
    }

    public bool ReadOnly
    {
        get => _inner.ReadOnly;
        set => _inner.ReadOnly = value;
    }

    public int MaxLength
    {
        get => _inner.MaxLength;
        set => _inner.MaxLength = value;
    }

    public RoundedTextBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Height = 38;
        TabStop = false;
        _inner.BorderStyle = BorderStyle.None;
        _inner.BackColor = Theme.Surface2;
        _inner.ForeColor = Theme.Text;
        _inner.Font = Theme.F(10f);
        _inner.TabStop = true;
        _inner.Enter += (s, e) => { _focused = true; Invalidate(); };
        _inner.Leave += (s, e) => { _focused = false; Invalidate(); };
        _inner.TextChanged += (s, e) => OnTextChanged(EventArgs.Empty);
        Controls.Add(_inner);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int innerHeight = _inner.PreferredHeight;
        _inner.SetBounds(12, Math.Max(0, (Height - innerHeight) / 2), Math.Max(10, Width - 24), innerHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var rect = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        using var path = Theme.RoundRect(rect, 9f);
        using var brush = new SolidBrush(Theme.Surface2);
        g.FillPath(brush, path);
        using var pen = new Pen(_focused ? Theme.Accent : Theme.BorderLight, _focused ? 1.4f : 1f);
        g.DrawPath(pen, path);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        _inner.Enabled = Enabled;
        base.OnEnabledChanged(e);
    }

    public void FocusText() => _inner.Focus();
}

internal sealed class ModernSlider : Control
{
    private int _minimum = 512;
    private int _maximum = 16384;
    private int _step = 256;
    private int _value = 2048;
    private bool _dragging;

    public event EventHandler? ValueChanged;

    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; if (_maximum < _minimum) _maximum = _minimum; Value = Math.Max(_minimum, _value); Invalidate(); }
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = Math.Max(_minimum, value); Value = Math.Min(_maximum, _value); Invalidate(); }
    }

    public int Step
    {
        get => _step;
        set { _step = Math.Max(1, value); Value = _value; Invalidate(); }
    }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _minimum, _maximum);
            if (_step > 0)
            {
                int steps = (int)Math.Round((v - _minimum) / (double)_step);
                v = Math.Clamp(_minimum + steps * _step, _minimum, _maximum);
            }
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ModernSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Surface;
        Height = 30;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    private float Ratio => _maximum <= _minimum ? 0 : Math.Clamp((_value - _minimum) / (float)(_maximum - _minimum), 0f, 1f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        float left = 11, right = Width - 11, width = Math.Max(1, right - left);
        float cy = Height / 2f;
        var track = new RectangleF(left, cy - 3, width, 6);
        Theme.FillRound(g, track, 3, Theme.Surface3);
        float fillWidth = width * Ratio;
        if (fillWidth > 0.5f)
            Theme.FillRound(g, new RectangleF(left, cy - 3, Math.Max(6, fillWidth), 6), 3, Theme.Accent);
        float tx = left + width * Ratio;
        using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillEllipse(shadow, tx - 8, cy - 7, 17, 17);
        using (var thumb = new SolidBrush(Color.White)) g.FillEllipse(thumb, tx - 7.5f, cy - 7.5f, 15, 15);
        using (var pen = new Pen(Theme.Accent, 2f)) g.DrawEllipse(pen, tx - 6.5f, cy - 6.5f, 13, 13);
        if (Focused) using (var pen = new Pen(Color.FromArgb(120, Theme.AccentHover), 1f)) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
    }

    private void SetFromX(int x)
    {
        float left = 11, width = Math.Max(1, Width - 22);
        float ratio = Math.Clamp((x - left) / width, 0f, 1f);
        Value = (int)Math.Round(_minimum + ratio * (_maximum - _minimum));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _dragging = true;
        Capture = true;
        SetFromX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Value += e.Delta > 0 ? _step : -_step;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value -= _step; e.Handled = true; }
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value += _step; e.Handled = true; }
        else if (e.KeyCode == Keys.Home) { Value = _minimum; e.Handled = true; }
        else if (e.KeyCode == Keys.End) { Value = _maximum; e.Handled = true; }
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

internal sealed class ProgressBarEx : Control
{
    private double _value;
    private double _displayValue;
    private bool _indeterminate;
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };

    public double Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, 0, 1);
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
        }
    }

    public bool IsIndeterminate
    {
        get => _indeterminate;
        set
        {
            if (_indeterminate == value) return;
            _indeterminate = value;
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
        }
    }

    public ProgressBarEx()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Footer;
        Height = 8;
        TabStop = false;
        _animTimer.Tick += (s, e) =>
        {
            if (_indeterminate)
            {
                Invalidate();
                return;
            }
            double next = _displayValue + (_value - _displayValue) * 0.28;
            if (Math.Abs(_value - next) < 0.001) next = _value;
            bool changed = Math.Abs(next - _displayValue) > 0.00001;
            _displayValue = next;
            if (changed || Math.Abs(_displayValue - _value) > 0.00001) Invalidate();
            if (Math.Abs(_displayValue - _value) < 0.001) _animTimer.Stop();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var track = new RectangleF(0, 0, Math.Max(1, Width), Height);
        Theme.FillRound(g, track, Height / 2f, Theme.Surface3);
        if (_indeterminate)
        {
            float segment = Math.Max(Height * 3f, Width * 0.24f);
            float travel = Width + segment;
            float x = ((Environment.TickCount64 % 1500) / 1500f) * travel - segment;
            var fillRect = new RectangleF(x, 0, segment, Height);
            float left = Math.Max(0, fillRect.Left);
            float right = Math.Min(Width, fillRect.Right);
            if (right > left)
            {
                using var path = Theme.RoundRect(new RectangleF(left, 0, right - left, Height), Height / 2f);
                using var brush = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Theme.Accent, Color.FromArgb(96, 165, 250), 0f);
                g.FillPath(brush, path);
            }
            return;
        }
        if (_displayValue > 0.001)
        {
            float w = (float)(Width * _displayValue);
            var fill = new RectangleF(0, 0, Math.Max(Height, w), Height);
            using var path = Theme.RoundRect(fill, Height / 2f);
            using var brush = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Theme.Accent, Color.FromArgb(96, 165, 250), 0f);
            g.FillPath(brush, path);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class AvatarControl : Control
{
    private string _initial = "P";

    public string Initial
    {
        get => _initial;
        set { _initial = string.IsNullOrEmpty(value) ? "?" : value[..1].ToUpperInvariant(); Invalidate(); }
    }

    public AvatarControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Sidebar;
        Size = new Size(42, 42);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var rect = new RectangleF(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
        using var brush = new LinearGradientBrush(rect, Color.FromArgb(59, 130, 246), Color.FromArgb(99, 102, 241), 45f);
        g.FillEllipse(brush, rect);
        using var font = Theme.F(13f, FontStyle.Bold);
        Theme.DrawText(g, _initial, font, Color.White, rect, StringAlignment.Center, StringAlignment.Center);
    }
}

internal enum LogoStyle { Badge, Small }

internal sealed class LogoBadge : Control
{
    public LogoBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Sidebar;
        Size = new Size(42, 42);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var rect = new RectangleF(1, 1, Width - 2, Height - 2);
        using (var bg = new LinearGradientBrush(rect, Color.FromArgb(37, 99, 235), Color.FromArgb(11, 29, 64), 45f))
        {
            using var path = Theme.RoundRect(rect, Width * 0.24f);
            g.FillPath(bg, path);
        }
        float cx = Width / 2f, cy = Height / 2f, s = Width * 0.23f;
        PointF P(float dx, float dy) => new(cx + dx, cy + dy);
        var top = new[] { P(0, -s), P(s, 0), P(0, s), P(-s, 0) };
        var left = new[] { P(-s, 0), P(0, s), P(0, 2 * s), P(-s, s) };
        var right = new[] { P(s, 0), P(0, s), P(0, 2 * s), P(s, s) };
        using (var b = new SolidBrush(Color.FromArgb(126, 211, 87))) g.FillPolygon(b, top);
        using (var b = new SolidBrush(Color.FromArgb(105, 176, 70))) g.FillPolygon(b, left);
        using (var b = new SolidBrush(Color.FromArgb(61, 126, 49))) g.FillPolygon(b, right);
    }
}

internal sealed class DarkSelect : Control
{
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _dropDownOpen;
    private ContextMenuStrip? _menu;

    public List<string> Items { get; } = new();
    public int MaxDropDownHeight { get; set; } = 360;
    public event EventHandler? SelectedIndexChanged;
    public string? SelectedItem => _selectedIndex >= 0 && _selectedIndex < Items.Count ? Items[_selectedIndex] : null;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int index = value < 0 || value >= Items.Count ? -1 : value;
            if (index == _selectedIndex) return;
            _selectedIndex = index;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public DarkSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Surface;
        Height = 36;
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = Theme.F(10f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var rect = new RectangleF(0.5f, 0.5f, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        using (var path = Theme.RoundRect(rect, 8f))
        using (var brush = new SolidBrush(Theme.Surface2))
            g.FillPath(brush, path);
        using (var path = Theme.RoundRect(rect, 8f))
        using (var pen = new Pen(Focused || _dropDownOpen ? Theme.Accent : _hover ? Theme.AccentHover : Theme.BorderLight, 1f))
            g.DrawPath(pen, path);

        string text = _selectedIndex >= 0 && _selectedIndex < Items.Count ? Items[_selectedIndex] : "未选择版本";
        Color fg = Enabled ? Theme.Text : Theme.Faint;
        Theme.DrawText(g, text, Font, fg, new RectangleF(14, 0, Math.Max(10, Width - 44), Height));

        float cx = Width - 20, cy = Height / 2f;
        using var chevron = new Pen(Enabled ? Theme.Muted : Theme.Faint, 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawLines(chevron, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        ShowMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled || Items.Count == 0) return;
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
        {
            ShowMenu();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            SelectedIndex = Math.Min(Items.Count - 1, _selectedIndex + 1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            SelectedIndex = Math.Max(0, _selectedIndex <= 0 ? 0 : _selectedIndex - 1);
            e.Handled = true;
        }
    }

    private void ShowMenu()
    {
        if (!Enabled || Items.Count == 0) return;
        _menu?.Dispose();
        var menu = new ContextMenuStrip
        {
            BackColor = Theme.Surface2,
            ForeColor = Theme.Text,
            Font = Theme.F(9.5f),
            ShowImageMargin = false,
            ShowCheckMargin = false,
            DropShadowEnabled = true,
            Padding = new Padding(0, 4, 0, 4),
            MinimumSize = new Size(Math.Max(Width, 160), 0),
            Renderer = new DarkMenuRenderer()
        };
        menu.MaximumSize = new Size(Math.Max(Width, 420), Math.Max(160, MaxDropDownHeight));
        for (int i = 0; i < Items.Count; i++)
        {
            int captured = i;
            var item = new ToolStripMenuItem(Items[i])
            {
                ForeColor = Theme.Text,
                BackColor = Theme.Surface2,
                AutoSize = false,
                Height = 32,
                Width = Math.Max(Width - 4, 156),
                Padding = new Padding(8, 0, 8, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            item.Click += (s, e) => SelectedIndex = captured;
            menu.Items.Add(item);
        }
        _menu = menu;
        _dropDownOpen = true;
        Invalidate();
        menu.Closed += (s, e) =>
        {
            _dropDownOpen = false;
            Invalidate();
            try { BeginInvoke(new Action(() => menu.Dispose())); } catch { menu.Dispose(); }
        };
        menu.Show(this, new Point(0, Height + 2));
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Theme.Surface2);
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Color color = e.Item.Selected ? Theme.AccentSoft : Theme.Surface2;
            using var b = new SolidBrush(color);
            var rect = new Rectangle(2, 1, Math.Max(0, e.Item.Width - 4), Math.Max(0, e.Item.Height - 2));
            using var path = Theme.RoundRect(rect, 5f);
            e.Graphics.FillPath(b, path);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Theme.BorderLight, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }
    }

    private sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Surface2;
        public override Color MenuBorder => Theme.BorderLight;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientBegin => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientEnd => Theme.AccentSoft;
        public override Color ImageMarginGradientBegin => Theme.Surface2;
        public override Color ImageMarginGradientMiddle => Theme.Surface2;
        public override Color ImageMarginGradientEnd => Theme.Surface2;
    }
}
