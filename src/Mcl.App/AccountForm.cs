namespace Mcl.App;

internal enum AccountFormAction
{
    None,
    MicrosoftLogin,
    ExternalLogin,
    Logout
}

internal sealed class AccountForm : Form
{
    public AccountFormAction RequestedAction { get; private set; } = AccountFormAction.None;

    public AccountForm(bool online, bool external, string onlineName, string offlineName)
    {
        Text = "账号管理 - MCL";
        ClientSize = new Size(460, 392);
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
            Text = "账号管理",
            AutoSize = true,
            Location = new Point(24, 20),
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            Font = Theme.F(15f, FontStyle.Bold),
            UseMnemonic = false
        };
        var current = new Label
        {
            Text = online ? "当前账号：" + onlineName : "当前账号：离线模式（" + offlineName + "）",
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(24, 62),
            Size = new Size(412, 28),
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            Font = Theme.F(11f, FontStyle.Bold),
            UseMnemonic = false
        };
        var mode = new Label
        {
            Text = online
                ? (external ? "登录方式：外置认证账号" : "登录方式：微软正版账号")
                : "登录方式：离线模式（单人游戏 / 离线服务器）",
            AutoSize = true,
            Location = new Point(24, 92),
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            UseMnemonic = false
        };
        var description = new Label
        {
            Text = "微软正版账号用于官方正版服务器与 Realms；邮箱登录是 PCL 同类的外置认证，用于对应认证服务器的联机。\r\n" +
                   "离线模式不需要登录，直接在启动页修改离线名字即可。",
            AutoSize = false,
            Location = new Point(24, 122),
            Size = new Size(412, 48),
            ForeColor = Theme.Muted,
            BackColor = Theme.Bg,
            Font = Theme.F(9f),
            UseMnemonic = false
        };

        var msButton = new RoundButton
        {
            Kind = ButtonKind.Primary,
            Text = online && !external ? "切换微软账号" : "登录微软正版账号",
            Location = new Point(24, 186),
            Size = new Size(412, 40),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold)
        };
        var externalButton = new RoundButton
        {
            Kind = ButtonKind.Secondary,
            Text = online && external ? "切换外置账号" : "邮箱登录（外置认证）",
            Location = new Point(24, 234),
            Size = new Size(412, 40),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold)
        };
        var logoutButton = new RoundButton
        {
            Kind = ButtonKind.Danger,
            Text = "退出登录",
            Location = new Point(24, 282),
            Size = new Size(412, 40),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f, FontStyle.Bold),
            Visible = online
        };
        var closeButton = new RoundButton
        {
            Kind = ButtonKind.Ghost,
            Text = "关闭",
            Location = new Point(350, 336),
            Size = new Size(86, 36),
            BackColor = Theme.Bg,
            Font = Theme.F(9.5f)
        };
        msButton.Click += (s, e) => Finish(AccountFormAction.MicrosoftLogin);
        externalButton.Click += (s, e) => Finish(AccountFormAction.ExternalLogin);
        logoutButton.Click += (s, e) => Finish(AccountFormAction.Logout);
        closeButton.Click += (s, e) => Close();

        Controls.Add(title);
        Controls.Add(current);
        Controls.Add(mode);
        Controls.Add(description);
        Controls.Add(msButton);
        Controls.Add(externalButton);
        Controls.Add(logoutButton);
        Controls.Add(closeButton);
        CancelButton = closeButton;
    }

    private void Finish(AccountFormAction action)
    {
        RequestedAction = action;
        DialogResult = DialogResult.OK;
        Close();
    }
}
