using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Mcl.App;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(11, 18, 32);
    public static readonly Color Sidebar = Color.FromArgb(13, 23, 42);
    public static readonly Color Surface = Color.FromArgb(18, 29, 48);
    public static readonly Color Surface2 = Color.FromArgb(23, 37, 61);
    public static readonly Color Surface3 = Color.FromArgb(30, 48, 78);
    public static readonly Color Border = Color.FromArgb(35, 51, 77);
    public static readonly Color BorderLight = Color.FromArgb(50, 69, 102);
    public static readonly Color Accent = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentHover = Color.FromArgb(96, 165, 250);
    public static readonly Color AccentPressed = Color.FromArgb(37, 99, 235);
    public static readonly Color AccentSoft = Color.FromArgb(30, 58, 95);
    public static readonly Color Text = Color.FromArgb(241, 245, 249);
    public static readonly Color Muted = Color.FromArgb(148, 163, 184);
    public static readonly Color Faint = Color.FromArgb(100, 116, 139);
    public static readonly Color Success = Color.FromArgb(34, 197, 94);
    public static readonly Color Warning = Color.FromArgb(245, 158, 11);
    public static readonly Color Danger = Color.FromArgb(239, 68, 68);
    public static readonly Color DangerHover = Color.FromArgb(248, 113, 113);
    public static readonly Color Footer = Color.FromArgb(12, 21, 38);

    private const string UiFamily = "Microsoft YaHei UI";

    public static Font F(float size, FontStyle style = FontStyle.Regular, string family = UiFamily)
    {
        try { return new Font(family, size, style, GraphicsUnit.Point); }
        catch { return new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Point); }
    }

    public static GraphicsPath RoundRect(RectangleF rect, float radius)
    {
        float r = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
        var path = new GraphicsPath();
        if (r <= 0.01f)
        {
            path.AddRectangle(rect);
            return path;
        }
        float d = r * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, RectangleF rect, float radius, Color color)
    {
        using var path = RoundRect(rect, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void StrokeRound(Graphics g, RectangleF rect, float radius, Color color, float width = 1f)
    {
        using var path = RoundRect(rect, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static void DrawText(Graphics g, string? text, Font font, Color color, RectangleF rect,
        StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center,
        bool wrap = false, bool ellipsis = true)
    {
        if (string.IsNullOrEmpty(text)) return;
        using var brush = new SolidBrush(color);
        using var sf = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = h,
            LineAlignment = v,
            Trimming = ellipsis && !wrap ? StringTrimming.EllipsisCharacter : StringTrimming.None,
            FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap
        };
        sf.SetTabStops(0, new[] { 24f });
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.DrawString(text, font, brush, rect, sf);
    }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static string FormatBytes(long bytes) => Core.SystemInfo.FormatBytes(bytes);
}
