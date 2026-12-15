using System.Diagnostics;
using Mcl.Core;

namespace Mcl.App;

internal sealed class ModDetailForm : Form
{
    private readonly ModrinthService _service;
    private readonly ModrinthSearchHit _hit;
    private readonly CancellationTokenSource _cts = new();
    private readonly PictureBox _icon;
    private readonly Label _iconGlyph;
    private readonly Label _title;
    private readonly Label _meta;
    private readonly Label _tags;
    private readonly Label _description;
    private readonly TextBox _body;
    private readonly Label _status;
    private readonly RoundButton _installButton;
    private readonly RoundButton _openButton;
    private ModrinthProjectInfo? _project;

    public bool InstallRequested { get; private set; }
    public bool UninstallRequested { get; private set; }

    public ModDetailForm(ModrinthService service, ModrinthSearchHit hit, bool installed)
    {
        _service = service;
        _hit = hit;
        Text = "模组详情 - MCL";
        ClientSize = new Size(780, 650);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.F(9.5f);

        _icon = new PictureBox
        {
            Location = new Point(24, 22),
            Size = new Size(76, 76),
            BackColor = Theme.Surface2,
            SizeMode = PictureBoxSizeMode.Zoom
        };
        _iconGlyph = new Label
        {
            Text = string.IsNullOrEmpty(hit.Title) ? "M" : hit.Title[..1].ToUpperInvariant(),
            Location = new Point(24, 22),
            Size = new Size(76, 76),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface2,
            ForeColor = Theme.Muted,
            Font = Theme.F(24f, FontStyle.Bold),
            UseMnemonic = false
        };
        _title = new Label
        {
            Text = hit.Title,
            Location = new Point(114, 20),
            Size = new Size(638, 32),
            AutoEllipsis = true,
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            Font = Theme.F(15f, FontStyle.Bold),
            UseMnemonic = false
        };
        _meta = new Label
        {
            Text = $"作者：{hit.Author} · 下载 {FormatCount(hit.Downloads)}",
            Location = new Point(114, 53),
            Size = new Size(638, 22),
            AutoEllipsis = true,
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _tags = new Label
        {
            Text = hit.Categories.Length > 0 ? string.Join(" · ", hit.Categories) : "",
            Location = new Point(114, 78),
            Size = new Size(638, 22),
            AutoEllipsis = true,
            ForeColor = Theme.Faint,
            BackColor = Theme.Bg,
            Font = Theme.F(8.5f),
            UseMnemonic = false
        };
        _description = new Label
        {
            Text = hit.Description,
            Location = new Point(24, 112),
            Size = new Size(728, 48),
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            UseMnemonic = false
        };
        _body = new TextBox
        {
            Location = new Point(24, 168),
            Size = new Size(728, 386),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.F(9.5f),
            Text = "正在加载模组详情…"
        };
        _status = new Label
        {
            Text = installed
                ? "按 Esc 关闭；点击「卸载模组」会删除此模组在模组目录中的文件。"
                : "按 Esc 关闭；点击「安装」会把模组下载到当前模组的 mods 目录。",
            Location = new Point(24, 562),
            Size = new Size(480, 24),
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            Font = Theme.F(8.5f),
            UseMnemonic = false
        };
        _openButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "打开 Modrinth 页面",
            Location = new Point(24, 596),
            Size = new Size(154, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9f)
        };
        _installButton = new RoundButton
        {
            Kind = installed ? ButtonKind.Danger : ButtonKind.Primary,
            Text = installed ? "卸载模组" : "安装",
            Location = new Point(190, 596),
            Size = new Size(112, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold)
        };
        var closeButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "关闭",
            Location = new Point(670, 596),
            Size = new Size(82, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f)
        };
        _openButton.Click += (s, e) => OpenProjectPage();
        _installButton.Click += (s, e) =>
        {
            if (!_installButton.Enabled) return;
            if (installed) UninstallRequested = true;
            else InstallRequested = true;
            DialogResult = DialogResult.OK;
            Close();
        };
        closeButton.Click += (s, e) => Close();

        Controls.Add(_icon);
        Controls.Add(_iconGlyph);
        Controls.Add(_title);
        Controls.Add(_meta);
        Controls.Add(_tags);
        Controls.Add(_description);
        Controls.Add(_body);
        Controls.Add(_status);
        Controls.Add(_openButton);
        Controls.Add(_installButton);
        Controls.Add(closeButton);
        AcceptButton = _installButton;
        CancelButton = closeButton;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = LoadIconAsync();
        await LoadProjectAsync();
    }

    private async Task LoadIconAsync()
    {
        var cached = ModIconCache.GetCached(_hit.ProjectId);
        if (cached != null)
        {
            _icon.Image = cached;
            _iconGlyph.Visible = false;
            return;
        }
        try
        {
            var image = await ModIconCache.GetAsync(_hit.ProjectId, _cts.Token);
            if (image != null && !IsDisposed)
            {
                _icon.Image = image;
                _iconGlyph.Visible = false;
            }
        }
        catch (OperationCanceledException)
        {
            // Closing the dialog.
        }
    }

    private async Task LoadProjectAsync()
    {
        try
        {
            var project = await _service.GetProjectAsync(_hit.ProjectId, _cts.Token);
            if (IsDisposed) return;
            _project = project;
            if (!string.IsNullOrWhiteSpace(project.Title)) _title.Text = project.Title;
            if (!string.IsNullOrWhiteSpace(project.Description)) _description.Text = project.Description;
            _meta.Text = $"作者：{_hit.Author} · 下载 {FormatCount(project.Downloads)} · 关注 {FormatCount(project.Follows)}";
            var tags = new List<string>();
            if (!string.IsNullOrWhiteSpace(project.Description) && project.Categories.Length == 0)
                tags.Add(_hit.Author);
            if (project.Categories.Length > 0) tags.Add(string.Join(" · ", project.Categories));
            if (project.Loaders.Length > 0) tags.Add("加载器：" + string.Join(" / ", project.Loaders));
            if (project.GameVersions.Length > 0)
                tags.Add("版本：" + string.Join(", ", project.GameVersions.Take(6)) +
                         (project.GameVersions.Length > 6 ? " …" : ""));
            _tags.Text = string.Join("  |  ", tags);
            _body.Text = string.IsNullOrWhiteSpace(project.Body) ? project.Description : project.Body;
            _body.SelectionStart = 0;
            _body.SelectionLength = 0;
        }
        catch (OperationCanceledException)
        {
            // Closing the dialog.
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _body.Text = _hit.Description + "\r\n\r\n（详细介绍加载失败：" + ex.Message + "）";
            _status.Text = "详细介绍加载失败： " + ex.Message;
        }
    }

    private void OpenProjectPage()
    {
        string slug = !string.IsNullOrWhiteSpace(_project?.Slug) ? _project!.Slug :
            !string.IsNullOrWhiteSpace(_hit.Slug) ? _hit.Slug : _hit.ProjectId;
        try
        {
            Process.Start(new ProcessStartInfo("https://modrinth.com/mod/" + Uri.EscapeDataString(slug))
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Opening the browser is best effort.
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try { _cts.Cancel(); } catch { }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _cts.Dispose();
        base.OnFormClosed(e);
    }

    private static string FormatCount(long count)
    {
        if (count >= 100_000_000) return (count / 100_000_000d).ToString("0.#") + "亿";
        if (count >= 10_000) return (count / 10_000d).ToString("0.#") + "万";
        return count.ToString("N0");
    }
}
