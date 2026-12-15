namespace Mcl.App;

internal static class UiKit
{
    public static Label Label(string text, Font font, Color color, Color backColor,
        bool maxWidth = false, int width = 240)
    {
        var label = new Label
        {
            Text = text,
            Font = font,
            ForeColor = color,
            BackColor = backColor,
            UseMnemonic = false,
            Margin = new Padding(0, 1, 0, 1)
        };
        if (maxWidth)
        {
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.Dock = DockStyle.Fill;
            label.Height = font.Height + 8;
            label.Width = width;
            label.TextAlign = ContentAlignment.MiddleLeft;
        }
        else
        {
            label.AutoSize = true;
        }
        return label;
    }

    public static TableLayoutPanel MakeHeader(string title, string subtitle)
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            ColumnCount = 1,
            RowCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0),
            Padding = new Padding(0, 0, 0, 10)
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.Controls.Add(Label(title, Theme.F(22f, FontStyle.Bold), Theme.Text, Theme.Bg), 0, 0);
        var sub = Label(subtitle, Theme.F(9.5f), Theme.Muted, Theme.Bg);
        sub.Margin = new Padding(1, 2, 0, 0);
        host.Controls.Add(sub, 0, 1);
        return host;
    }

    public static TableLayoutPanel InfoBlock(string caption, Label valueLabel, Color backColor)
    {
        var block = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = backColor,
            ColumnCount = 1,
            RowCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0)
        };
        block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var cap = Label(caption, Theme.F(8.5f), Theme.Faint, backColor);
        cap.Margin = new Padding(0, 6, 0, 1);
        valueLabel.Dock = DockStyle.Fill;
        valueLabel.AutoSize = false;
        valueLabel.AutoEllipsis = true;
        valueLabel.Height = valueLabel.Font.Height + 8;
        valueLabel.Margin = new Padding(0, 0, 0, 2);
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;
        block.Controls.Add(cap, 0, 0);
        block.Controls.Add(valueLabel, 0, 1);
        return block;
    }
}
