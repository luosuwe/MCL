using Mcl.Core;

namespace Mcl.App;

internal sealed class ExternalLoginForm : Form
{
    private readonly ExternalAuthService _auth;
    private readonly CancellationTokenSource _cts = new();
    private readonly RoundedTextBox _serverBox;
    private readonly RoundedTextBox _userBox;
    private readonly RoundedTextBox _passwordBox;
    private readonly Label _status;
    private readonly RoundButton _loginButton;
    private readonly RoundButton _cancelButton;
    private bool _busy;

    public ExternalAccount? Account { get; private set; }

    public ExternalLoginForm(ExternalAuthService auth, string? initialServer = null, string? initialUser = null)
    {
        _auth = auth;
        Text = "邮箱登录（外置认证）- MCL";
        ClientSize = new Size(568, 462);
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
            Text = "邮箱登录（第三方外置认证）",
            AutoSize = true,
            Location = new Point(24, 18),
            ForeColor = Theme.Text,
            Font = Theme.F(14f, FontStyle.Bold),
            UseMnemonic = false
        };
        var intro = new Label
        {
            Text = "这是 PCL 同类的第三方外置登录（Authlib Injector / Yggdrasil）：输入认证服务器以及该服务器上的邮箱/用户名和密码。\r\n" +
                   "登录后可进入使用同一认证服务器的联机服务器；它不属于 Mojang 微软正版登录，进不了官方正版服务器与 Realms。\r\n" +
                   "认证服务器地址由服务器提供，例如 LittleSkin：https://littleskin.cn/api/yggdrasil",
            Location = new Point(24, 50),
            Size = new Size(520, 66),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };

        var serverLabel = new Label
        {
            Text = "认证服务器（API 地址）",
            AutoSize = true,
            Location = new Point(24, 124),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _serverBox = new RoundedTextBox
        {
            Location = new Point(24, 146),
            Size = new Size(520, 38),
            BackColor = Theme.Bg,
            PlaceholderText = "https://littleskin.cn/api/yggdrasil"
        };
        var serverHint = new Label
        {
            Text = "可填写服务器文档给出的 Yggdrasil API 根地址；只填域名时启动器会自动尝试 /api/yggdrasil。",
            Location = new Point(24, 188),
            Size = new Size(520, 18),
            ForeColor = Theme.Faint,
            Font = Theme.F(8.5f),
            UseMnemonic = false
        };

        var userLabel = new Label
        {
            Text = "邮箱 / 用户名",
            AutoSize = true,
            Location = new Point(24, 212),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _userBox = new RoundedTextBox
        {
            Location = new Point(24, 234),
            Size = new Size(520, 38),
            BackColor = Theme.Bg,
            PlaceholderText = "注册认证服务器时使用的邮箱或用户名"
        };

        var passwordLabel = new Label
        {
            Text = "密码",
            AutoSize = true,
            Location = new Point(24, 282),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _passwordBox = new RoundedTextBox
        {
            Location = new Point(24, 304),
            Size = new Size(520, 38),
            BackColor = Theme.Bg,
            PlaceholderText = "认证服务器密码"
        };
        _passwordBox.InnerTextBox.UseSystemPasswordChar = true;

        _status = new Label
        {
            Text = "",
            Location = new Point(24, 350),
            Size = new Size(520, 40),
            ForeColor = Theme.Muted,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        _loginButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = "登录",
            Location = new Point(24, 402),
            Size = new Size(132, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold)
        };
        _cancelButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "取消",
            Location = new Point(456, 402),
            Size = new Size(88, 38),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f)
        };
        _loginButton.Click += async (s, e) => await LoginAsync();
        _cancelButton.Click += (s, e) => Close();

        Controls.Add(title);
        Controls.Add(intro);
        Controls.Add(serverLabel);
        Controls.Add(_serverBox);
        Controls.Add(serverHint);
        Controls.Add(userLabel);
        Controls.Add(_userBox);
        Controls.Add(passwordLabel);
        Controls.Add(_passwordBox);
        Controls.Add(_status);
        Controls.Add(_loginButton);
        Controls.Add(_cancelButton);

        _serverBox.Text = initialServer ?? "";
        _userBox.Text = initialUser ?? "";
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (string.IsNullOrWhiteSpace(_serverBox.Text)) _serverBox.FocusText();
        else if (string.IsNullOrWhiteSpace(_userBox.Text)) _userBox.FocusText();
        else _passwordBox.FocusText();
    }

    private async Task LoginAsync()
    {
        if (_busy) return;
        string server = _serverBox.Text.Trim();
        string user = _userBox.Text.Trim();
        string password = _passwordBox.Text;
        if (string.IsNullOrWhiteSpace(server))
        {
            _status.Text = "请填写认证服务器地址。";
            _serverBox.FocusText();
            return;
        }
        if (string.IsNullOrWhiteSpace(user))
        {
            _status.Text = "请填写认证服务器的邮箱或用户名。";
            _userBox.FocusText();
            return;
        }
        if (password.Length == 0)
        {
            _status.Text = "请填写密码。";
            _passwordBox.FocusText();
            return;
        }

        _busy = true;
        SetInputsEnabled(false);
        _status.Text = "正在连接认证服务器并登录…";
        try
        {
            var account = await _auth.AuthenticateAsync(server, user, password, _cts.Token);
            if (IsDisposed) return;
            Account = account;
            _passwordBox.Text = "";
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
            MessageBox.Show(this, "外置登录失败：\r\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _busy = false;
            SetInputsEnabled(true);
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        _serverBox.Enabled = enabled;
        _userBox.Enabled = enabled;
        _passwordBox.Enabled = enabled;
        _loginButton.Enabled = enabled;
        _cancelButton.Enabled = true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try { _cts.Cancel(); } catch { }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _passwordBox.Text = "";
        _cts.Dispose();
        base.OnFormClosed(e);
    }
}
