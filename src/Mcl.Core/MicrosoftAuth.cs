using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class MicrosoftAuthException : Exception
{
    public MicrosoftAuthException(string message) : base(message) { }
    public MicrosoftAuthException(string message, Exception inner) : base(message, inner) { }
}

public sealed class MicrosoftDeviceCode
{
    public string DeviceCode { get; set; } = "";
    public string UserCode { get; set; } = "";
    public string VerificationUri { get; set; } = "";
    public int ExpiresInSeconds { get; set; }
    public int IntervalSeconds { get; set; } = 5;
    public string Message { get; set; } = "";
}

/// <summary>Microsoft / Xbox / Minecraft session for one authenticated player.</summary>
public sealed class MicrosoftAccount
{
    public string RefreshToken { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public string Uuid { get; set; } = "";
    public string Name { get; set; } = "";
    public string Xuid { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string UserType { get; set; } = "msa";
}

/// <summary>
/// Microsoft consumer device-code login followed by Xbox Live, XSTS and
/// Minecraft Services authentication.
///
/// The default public client id is the one published by the open-source
/// Prism Launcher project for consumer device-code login. It is a public
/// application id (no client secret); MCL does not include Prism code.
/// </summary>
public sealed class MicrosoftAuthService
{
    public const string DefaultClientId = "c36a9fb6-4f2a-41ff-90bd-ae7cc92031eb";
    private const string DeviceCodeEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
    private const string TokenEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private const string Scope = "XboxLive.signin offline_access";
    private const string XboxLiveUserAuth = "https://user.auth.xboxlive.com/user/authenticate";
    private const string XboxLiveXstsAuth = "https://xsts.auth.xboxlive.com/xsts/authorize";
    private const string MinecraftXboxLogin = "https://api.minecraftservices.com/authentication/login_with_xbox";
    private const string MinecraftProfile = "https://api.minecraftservices.com/minecraft/profile";
    private const string MinecraftEntitlements = "https://api.minecraftservices.com/entitlements/mcstore";

    private readonly LogHub? _log;

    public string ClientId { get; set; } = DefaultClientId;

    public MicrosoftAuthService(LogHub? log = null)
    {
        _log = log;
    }

    public async Task<MicrosoftDeviceCode> RequestDeviceCodeAsync(CancellationToken ct = default)
    {
        var (status, body) = await PostFormAsync(DeviceCodeEndpoint, new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["scope"] = Scope
        }, ct).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (status != HttpStatusCode.OK)
            throw new MicrosoftAuthException("无法获取微软登录代码：" + ErrorText(root, status));

        string verification = GetString(root, "verification_uri");
        if (string.IsNullOrEmpty(verification)) verification = GetString(root, "verification_url");
        var code = new MicrosoftDeviceCode
        {
            DeviceCode = GetString(root, "device_code"),
            UserCode = GetString(root, "user_code"),
            VerificationUri = verification,
            ExpiresInSeconds = GetInt(root, "expires_in", 900),
            IntervalSeconds = Math.Max(3, GetInt(root, "interval", 5)),
            Message = GetString(root, "message")
        };
        if (string.IsNullOrEmpty(code.DeviceCode) || string.IsNullOrEmpty(code.UserCode))
            throw new MicrosoftAuthException("微软登录响应不完整，请稍后重试。");
        if (string.IsNullOrEmpty(code.VerificationUri)) code.VerificationUri = "https://www.microsoft.com/link";
        return code;
    }

    public async Task<MicrosoftAccount> CompleteDeviceCodeLoginAsync(MicrosoftDeviceCode code, CancellationToken ct = default,
        Action<string>? progress = null)
    {
        progress?.Invoke("等待在浏览器中完成微软登录…");
        string msaAccessToken;
        string refreshToken;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, code.ExpiresInSeconds));
        int interval = Math.Max(3, code.IntervalSeconds);

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (DateTimeOffset.UtcNow >= deadline)
                throw new MicrosoftAuthException("登录代码已过期，请重新点击微软登录获取新代码。");

            await Task.Delay(TimeSpan.FromSeconds(interval), ct).ConfigureAwait(false);
            var (status, body) = await PostFormAsync(TokenEndpoint, new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["client_id"] = ClientId,
                ["device_code"] = code.DeviceCode
            }, ct).ConfigureAwait(false);

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (status == HttpStatusCode.OK)
            {
                msaAccessToken = GetString(root, "access_token");
                refreshToken = GetString(root, "refresh_token");
                if (string.IsNullOrEmpty(msaAccessToken))
                    throw new MicrosoftAuthException("微软登录响应缺少访问令牌，请重试。");
                break;
            }

            string error = GetString(root, "error");
            if (string.Equals(error, "authorization_pending", StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(error, "slow_down", StringComparison.OrdinalIgnoreCase))
            {
                interval += 5;
                continue;
            }
            if (string.Equals(error, "authorization_declined", StringComparison.OrdinalIgnoreCase))
                throw new MicrosoftAuthException("微软登录已被取消。");
            if (string.Equals(error, "expired_token", StringComparison.OrdinalIgnoreCase))
                throw new MicrosoftAuthException("登录代码已过期，请重新点击微软登录获取新代码。");
            throw new MicrosoftAuthException("微软登录失败：" + ErrorText(root, status));
        }

        progress?.Invoke("微软登录成功，正在验证 Xbox Live 与 Minecraft 档案…");
        return await ExchangeTokensAsync(msaAccessToken, refreshToken, ct).ConfigureAwait(false);
    }

    public async Task<MicrosoftAccount> EnsureFreshAsync(MicrosoftAccount account, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(account.AccessToken) && account.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
            return account;
        if (string.IsNullOrWhiteSpace(account.RefreshToken))
            throw new MicrosoftAuthException("微软登录已失效，请重新点击「微软登录」。");

        var (status, body) = await PostFormAsync(TokenEndpoint, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = account.RefreshToken,
            ["scope"] = Scope
        }, ct).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (status != HttpStatusCode.OK)
        {
            string error = GetString(root, "error");
            if (error == "invalid_grant" || error == "interaction_required")
                throw new MicrosoftAuthException("微软登录已过期或被撤销，请重新点击「微软登录」。");
            throw new MicrosoftAuthException("刷新微软登录失败：" + ErrorText(root, status));
        }

        string access = GetString(root, "access_token");
        string refresh = GetString(root, "refresh_token");
        if (string.IsNullOrEmpty(access))
            throw new MicrosoftAuthException("刷新微软登录失败：响应缺少访问令牌。");
        if (string.IsNullOrEmpty(refresh)) refresh = account.RefreshToken;
        _log?.Write("微软登录令牌已自动刷新。");
        return await ExchangeTokensAsync(access, refresh, ct).ConfigureAwait(false);
    }

    private async Task<MicrosoftAccount> ExchangeTokensAsync(string msaAccessToken, string refreshToken, CancellationToken ct)
    {
        string xblJson = JsonSerializer.Serialize(new
        {
            Properties = new Dictionary<string, object>
            {
                ["AuthMethod"] = "RPS",
                ["SiteName"] = "user.auth.xboxlive.com",
                ["RpsTicket"] = "d=" + msaAccessToken
            },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        });
        var (xblStatus, xblBody) = await PostJsonAsync(XboxLiveUserAuth, xblJson, null, ct).ConfigureAwait(false);
        using var xblDoc = JsonDocument.Parse(xblBody);
        var xblRoot = xblDoc.RootElement;
        if (xblStatus != HttpStatusCode.OK)
            throw new MicrosoftAuthException("Xbox Live 认证失败：" + ErrorText(xblRoot, xblStatus));
        string xblToken = GetString(xblRoot, "Token");
        string uhs = GetXuiString(xblRoot, "uhs");
        if (string.IsNullOrEmpty(xblToken) || string.IsNullOrEmpty(uhs))
            throw new MicrosoftAuthException("Xbox Live 认证响应不完整，请稍后重试。");

        string xstsJson = JsonSerializer.Serialize(new
        {
            Properties = new Dictionary<string, object>
            {
                ["SandboxId"] = "RETAIL",
                ["UserTokens"] = new[] { xblToken }
            },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        });
        var (xstsStatus, xstsBody) = await PostJsonAsync(XboxLiveXstsAuth, xstsJson, null, ct).ConfigureAwait(false);
        using var xstsDoc = JsonDocument.Parse(xstsBody);
        var xstsRoot = xstsDoc.RootElement;
        if (xstsStatus != HttpStatusCode.OK)
            throw new MicrosoftAuthException(XstsErrorText(xstsRoot, xstsStatus));
        string xstsToken = GetString(xstsRoot, "Token");
        string xuid = GetXuiString(xstsRoot, "xid");
        if (string.IsNullOrEmpty(xuid) && !string.IsNullOrEmpty(xstsToken)) xuid = JwtClaim(xstsToken, "xid");
        if (string.IsNullOrEmpty(xstsToken))
            throw new MicrosoftAuthException("Xbox Live 认证响应不完整，请稍后重试。");

        string mcLoginJson = JsonSerializer.Serialize(new
        {
            identityToken = $"XBL3.0 x={uhs};{xstsToken}"
        });
        var (mcStatus, mcBody) = await PostJsonAsync(MinecraftXboxLogin, mcLoginJson, null, ct).ConfigureAwait(false);
        using var mcDoc = JsonDocument.Parse(mcBody);
        var mcRoot = mcDoc.RootElement;
        if (mcStatus != HttpStatusCode.OK)
            throw new MicrosoftAuthException("Minecraft 登录失败：" + ErrorText(mcRoot, mcStatus));
        string mcAccessToken = GetString(mcRoot, "access_token");
        int expiresIn = Math.Max(60, GetInt(mcRoot, "expires_in", 86400));
        if (string.IsNullOrEmpty(mcAccessToken))
            throw new MicrosoftAuthException("Minecraft 登录响应缺少访问令牌。");

        var (profileStatus, profileBody) = await GetBearerAsync(MinecraftProfile, mcAccessToken, ct).ConfigureAwait(false);
        using var profileDoc = JsonDocument.Parse(profileBody);
        var profileRoot = profileDoc.RootElement;
        if (profileStatus == HttpStatusCode.NotFound)
        {
            // A 404 usually means the account has no Minecraft profile. Check
            // entitlements only for a clearer error; never reject a valid profile
            // because of a transient/empty entitlement response.
            try
            {
                var (entStatus, entBody) = await GetBearerAsync(MinecraftEntitlements, mcAccessToken, ct).ConfigureAwait(false);
                if (entStatus == HttpStatusCode.OK)
                {
                    using var entDoc = JsonDocument.Parse(entBody);
                    if (entDoc.RootElement.TryGetProperty("items", out var items) &&
                        items.ValueKind == JsonValueKind.Array && items.GetArrayLength() == 0)
                        throw new MicrosoftAuthException("此微软账号没有 Minecraft: Java Edition 的正版授权（未购买或未包含在 Game Pass 中）。");
                }
            }
            catch (MicrosoftAuthException)
            {
                throw;
            }
            catch
            {
                // Fall through to the profile error below.
            }
            throw new MicrosoftAuthException("此微软账号没有 Minecraft: Java Edition 档案。请确认已购买游戏，并在 minecraft.net 登录创建档案后再试。");
        }
        if (profileStatus != HttpStatusCode.OK)
            throw new MicrosoftAuthException("获取 Minecraft 档案失败：" + ErrorText(profileRoot, profileStatus));
        string profileId = GetString(profileRoot, "id");
        string profileName = GetString(profileRoot, "name");
        if (string.IsNullOrEmpty(profileId) || string.IsNullOrEmpty(profileName))
            throw new MicrosoftAuthException("Minecraft 档案缺少玩家名称或 UUID。");

        _log?.Write($"微软账号认证成功：{profileName}。");
        return new MicrosoftAccount
        {
            RefreshToken = refreshToken,
            AccessToken = mcAccessToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn),
            Uuid = profileId,
            Name = profileName,
            Xuid = xuid,
            ClientId = ClientId,
            UserType = "msa"
        };
    }

    private static async Task<(HttpStatusCode Status, string Body)> PostFormAsync(string url, Dictionary<string, string> form,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(form)
        };
        using var resp = await Net.Shared.SendAsync(req, timeout.Token).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return (resp.StatusCode, body);
    }

    private static async Task<(HttpStatusCode Status, string Body)> PostJsonAsync(string url, string json,
        string? bearer, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.TryAddWithoutValidation("x-xbl-contract-version", "1");
        if (!string.IsNullOrEmpty(bearer)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var resp = await Net.Shared.SendAsync(req, timeout.Token).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return (resp.StatusCode, body);
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetBearerAsync(string url, string accessToken,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var resp = await Net.Shared.SendAsync(req, timeout.Token).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        return (resp.StatusCode, body);
    }

    private static string XstsErrorText(JsonElement root, HttpStatusCode status)
    {
        long xerr = GetLong(root, "XErr");
        return xerr switch
        {
            2148916233 => "该微软账号还没有 Xbox 档案。请先在 https://www.xbox.com/ 登录并创建档案，再重试微软登录。",
            2148916235 => "该微软账号所在地区无法使用 Xbox Live。",
            2148916236 or 2148916237 => "该微软账号需要完成成人验证（https://aka.ms/12plus）后再试。",
            2148916238 => "该微软账号是儿童账号，需要加入 Microsoft 家庭并由家长批准后再试。",
            _ => "Xbox Live 认证失败：" + ErrorText(root, status)
        };
    }

    private static string GetXuiString(JsonElement root, string property)
    {
        try
        {
            if (root.TryGetProperty("DisplayClaims", out var claims) &&
                claims.TryGetProperty("xui", out var xui) &&
                xui.ValueKind == JsonValueKind.Array && xui.GetArrayLength() > 0)
                return GetString(xui[0], property);
        }
        catch { }
        return "";
    }

    private static string JwtClaim(string jwt, string claim)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2) return "";
            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            return GetString(doc.RootElement, claim);
        }
        catch
        {
            return "";
        }
    }

    private static string ErrorText(JsonElement root, HttpStatusCode status)
    {
        string description = GetString(root, "error_description");
        if (!string.IsNullOrEmpty(description)) return description;
        string message = GetString(root, "message");
        if (!string.IsNullOrEmpty(message)) return message;
        string error = GetString(root, "error");
        if (!string.IsNullOrEmpty(error)) return error;
        return $"HTTP {(int)status}";
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static int GetInt(JsonElement obj, string name, int fallback)
    {
        long value = GetLong(obj, name);
        return value > 0 ? (int)value : fallback;
    }

    private static long GetLong(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)) return number;
        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out number)) return number;
        return 0;
    }
}

/// <summary>Stores the signed-in account encrypted with the current user's Windows DPAPI key.</summary>
public static class MicrosoftAccountStore
{
    private static string AccountPath => Path.Combine(AppPaths.AppDataDirectory, "account.dat");

    public static MicrosoftAccount? Load()
    {
        try
        {
            if (!File.Exists(AccountPath)) return null;
            string text = File.ReadAllText(AccountPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) return null;
            byte[] protectedBytes = Convert.FromBase64String(text.Trim());
            byte[] plain = Dpapi.Unprotect(protectedBytes);
            return JsonSerializer.Deserialize<MicrosoftAccount>(plain);
        }
        catch
        {
            return null;
        }
    }

    public static bool Save(MicrosoftAccount account)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.AppDataDirectory);
            byte[] plain = JsonSerializer.SerializeToUtf8Bytes(account);
            byte[] encrypted = Dpapi.Protect(plain);
            File.WriteAllText(AccountPath, Convert.ToBase64String(encrypted), new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(AccountPath)) File.Delete(AccountPath);
        }
        catch
        {
            // Best effort.
        }
    }
}

internal static class Dpapi
{
    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static byte[] Protect(byte[] plain)
    {
        DataBlob input = Alloc(plain);
        try
        {
            if (!CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CRYPTPROTECT_UI_FORBIDDEN, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                return Copy(output);
            }
            finally
            {
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }
        finally
        {
            Free(input);
        }
    }

    public static byte[] Unprotect(byte[] encrypted)
    {
        DataBlob input = Alloc(encrypted);
        try
        {
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CRYPTPROTECT_UI_FORBIDDEN, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                return Copy(output);
            }
            finally
            {
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }
        finally
        {
            Free(input);
        }
    }

    private static DataBlob Alloc(byte[] data)
    {
        var blob = new DataBlob { cbData = data.Length, pbData = Marshal.AllocHGlobal(Math.Max(1, data.Length)) };
        if (data.Length > 0) Marshal.Copy(data, 0, blob.pbData, data.Length);
        return blob;
    }

    private static byte[] Copy(DataBlob blob)
    {
        var result = new byte[blob.cbData];
        if (blob.cbData > 0) Marshal.Copy(blob.pbData, result, 0, blob.cbData);
        return result;
    }

    private static void Free(DataBlob blob)
    {
        if (blob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(blob.pbData);
    }
}
