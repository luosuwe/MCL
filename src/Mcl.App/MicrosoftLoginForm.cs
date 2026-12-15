using System.Diagnostics;
using Mcl.Core;

namespace Mcl.App;

internal sealed class MicrosoftLoginForm : Form
{
    private readonly MicrosoftAuthService _auth;
    private readonly CancellationTokenSource _cts = new();
    private readonly Label _status;
    private readonly Label _code;
    private readonly Label _url;
    private readonly RoundButton _openButton;
    private readonly RoundButton _copyButton;
    private MicrosoftDeviceCode? _deviceCode;
    private bool _started;

    public MicrosoftAccount? Account { get; private set; }

    public MicrosoftLoginForm(MicrosoftAuthService auth)
    {
        _auth = auth;
        Text = "微软账号登录 - MCL";
        ClientSize = new Size(540, 370);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.F(9.5f);

        var title = new Label
        {
            Text = "登录微软账号，启用正版联机",
            AutoSize = true,
            Location = new Point(24, 20),
            ForeColor = Theme.Text,
            Font = Theme.F(14f, FontStyle.Bold),
            UseMnemonic = false
        };
        var intro = new Label
        {
            Text = "点击「打开登录页面」后，在浏览器中输入下方代码，并登录已购买 Minecraft: Java Edition 的微软账号。\r\n" +
                   "离线账号只能玩单人游戏或离线服务器，无法进入正版服务器与 Realms。",
            Location = new Point(24, 56),
            Size = new Size(492, 44),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _code = new Label
        {
            Text = "------",
            Location = new Point(24, 114),
            Size = new Size(492, 52),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface,
            ForeColor = Theme.AccentHover,
            Font = Theme.F(20f, FontStyle.Bold),
            UseMnemonic = false
        };
        _url = new Label
        {
            Text = "https://www.microsoft.com/link",
            Location = new Point(24, 172),
            Size = new Size(492, 20),
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _status = new Label
        {
            Text = "正在向微软请求登录代码…",
            Location = new Point(24, 204),
            Size = new Size(492, 46),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _openButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "打开登录页面",
            Location = new Point(24, 300),
            Size = new Size(148, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Enabled = false
        };
        _copyButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = "复制代码",
            Location = new Point(182, 300),
            Size = new Size(112, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f),
            Enabled = false
        };
        var cancelButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "取消",
            Location = new Point(428, 300),
            Size = new Size(88, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f)
        };
        _openButton.Click += (s, e) => OpenVerificationPage();
        _copyButton.Click += (s, e) =>
        {
            if (_deviceCode == null) return;
            try { Clipboard.SetText(_deviceCode.UserCode); } catch { }
        };
        cancelButton.Click += (s, e) => Close();

        Controls.Add(title);
        Controls.Add(intro);
        Controls.Add(_code);
        Controls.Add(_url);
        Controls.Add(_status);
        Controls.Add(_openButton);
        Controls.Add(_copyButton);
        Controls.Add(cancelButton);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_started) return;
        _started = true;
        await StartLoginAsync();
    }

    private async Task StartLoginAsync()
    {
        try
        {
            var code = await _auth.RequestDeviceCodeAsync(_cts.Token);
            if (IsDisposed) return;
            _deviceCode = code;
            _code.Text = code.UserCode;
            _url.Text = code.VerificationUri;
            _status.Text = "请在浏览器中打开登录页面，输入上面的代码并完成微软账号登录。登录成功后本窗口会自动关闭。";
            _openButton.Enabled = true;
            _copyButton.Enabled = true;
            try { Clipboard.SetText(code.UserCode); } catch { }
            OpenVerificationPage();

            var account = await _auth.CompleteDeviceCodeLoginAsync(code, _cts.Token, SetStatus);
            if (IsDisposed) return;
            Account = account;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) Close();
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _status.Text = "登录失败：" + ex.Message;
            MessageBox.Show(this, ex.Message, "微软登录失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SetStatus(string text)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => { if (!IsDisposed) _status.Text = text; })); } catch { }
        }
        else
        {
            _status.Text = text;
        }
    }

    private void OpenVerificationPage()
    {
        var url = _deviceCode?.VerificationUri;
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "打开浏览器失败：" + ex.Message + "\r\n请手动打开 " + url, "MCL",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
}
