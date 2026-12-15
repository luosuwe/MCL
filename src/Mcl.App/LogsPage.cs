using System.Diagnostics;
using Mcl.Core;

namespace Mcl.App;

internal sealed class LogsPage : UserControl
{
    private readonly RichTextBox _box;
    private readonly Font _logFont = Theme.F(9.5f, FontStyle.Regular, "Consolas");

    public LogsPage()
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
        headerHost.Controls.Add(UiKit.MakeHeader("日志", "下载、校验与启动过程的运行记录"), 0, 0);
        var actions = new FlowLayoutPanel
        {
            BackColor = Theme.Bg,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };
        var openButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开日志文件夹",
            Size = new Size(128, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Margin = new Padding(8, 6, 8, 0)
        };
        var clearButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "清空显示",
            Size = new Size(88, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Margin = new Padding(0, 6, 0, 0)
        };
        openButton.Click += (s, e) => OpenLogsFolder();
        clearButton.Click += (s, e) => ClearDisplay();
        actions.Controls.Add(openButton);
        actions.Controls.Add(clearButton);
        headerHost.Controls.Add(actions, 1, 0);
        root.Controls.Add(headerHost, 0, 0);

        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Bg,
            Padding = new Padding(14, 12, 8, 12),
            Margin = new Padding(0),
            Radius = 12
        };
        _box = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface,
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = _logFont,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.None,
            HideSelection = false,
            ShortcutsEnabled = true,
            MaxLength = 0
        };
        card.Controls.Add(_box);
        root.Controls.Add(card, 0, 1);
    }

    public void SetText(string text)
    {
        _box.Clear();
        if (!string.IsNullOrEmpty(text))
        {
            _box.AppendText(text);
            _box.SelectionStart = _box.TextLength;
            _box.ScrollToCaret();
        }
    }

    public void AppendLine(string line)
    {
        try
        {
            if (_box.TextLength > 900_000)
            {
                _box.Select(0, 200_000);
                _box.SelectedText = "";
            }
            Color color = line.Contains("[ERROR]", StringComparison.Ordinal)
                ? Color.FromArgb(252, 165, 165)
                : line.Contains("[WARN]", StringComparison.Ordinal)
                    ? Color.FromArgb(253, 230, 138)
                    : Color.FromArgb(203, 213, 225);
            _box.SelectionStart = _box.TextLength;
            _box.SelectionLength = 0;
            _box.SelectionColor = color;
            _box.AppendText(line + Environment.NewLine);
            _box.SelectionColor = _box.ForeColor;
            _box.SelectionStart = _box.TextLength;
            _box.ScrollToCaret();
        }
        catch
        {
            // UI diagnostics must never interrupt downloads.
        }
    }

    public void ClearDisplay() => _box.Clear();

    public void ScrollToEnd()
    {
        try
        {
            _box.SelectionStart = _box.TextLength;
            _box.ScrollToCaret();
        }
        catch
        {
            // Ignore focus races.
        }
    }

    private void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.LogsDirectory + "\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell errors.
        }
    }
}
