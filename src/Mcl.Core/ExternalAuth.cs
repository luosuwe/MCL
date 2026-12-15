using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class ExternalAuthException : Exception
{
    public ExternalAuthException(string message) : base(message) { }
    public ExternalAuthException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>An account authenticated against a third-party Yggdrasil/authlib-injector server.</summary>
public sealed class ExternalAccount
{
    public string AuthServer { get; set; } = "";
    public string LoginName { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public string ClientToken { get; set; } = "";
    public string Uuid { get; set; } = "";
    public string Name { get; set; } = "";
    public string UserType { get; set; } = "msa";
}

/// <summary>PCL-style third-party "email login" via the Yggdrasil / authlib-injector protocol.</summary>
public sealed class ExternalAuthService
{
    private readonly LogHub? _log;

    public ExternalAuthService(LogHub? log = null)
    {
        _log = log;
    }

    public async Task<ExternalAccount> AuthenticateAsync(string authServer, string loginName, string password,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(loginName) || string.IsNullOrEmpty(password))
            throw new ExternalAuthException("请输入认证服务器的邮箱/用户名和密码。");

        string normalized = NormalizeServer(authServer);
        if (string.IsNullOrEmpty(normalized))
            throw new ExternalAuthException("请输入认证服务器地址（例如 https://littleskin.cn/api/yggdrasil）。");

        Exception? last = null;
        foreach (string server in ServerCandidates(normalized))
        {
            ct.ThrowIfCancellationRequested();
            var result = await PostJsonAsync(server + "/authserver/authenticate", new
            {
                agent = new { name = "Minecraft", version = 1 },
                username = loginName,
                password,
                requestUser = true,
                clientToken = Guid.NewGuid().ToString("N")
            }, ct).ConfigureAwait(false);

            if (result.Error != null)
            {
                last = result.Error;
                continue;
            }
            if (result.Status == HttpStatusCode.NotFound)
            {
                last = new ExternalAuthException("认证服务器地址下没有 Yggdrasil 接口，请确认地址是否完整。");
                continue;
            }

            using var doc = JsonDocument.Parse(result.Body);
            var root = doc.RootElement;
            if ((int)result.Status < 200 || (int)result.Status >= 300)
                throw new ExternalAuthException(AuthErrorText(root, result.Status));

            string accessToken = GetString(root, "accessToken");
            string clientToken = GetString(root, "clientToken");
            if (string.IsNullOrEmpty(clientToken)) clientToken = loginName + "-MCL";
            string uuid = "";
            string name = "";
            if (root.TryGetProperty("selectedProfile", out var selected) && selected.ValueKind == JsonValueKind.Object)
            {
                uuid = GetString(selected, "id");
                name = GetString(selected, "name");
            }
            if (string.IsNullOrEmpty(uuid) && root.TryGetProperty("availableProfiles", out var profiles) &&
                profiles.ValueKind == JsonValueKind.Array && profiles.GetArrayLength() > 0)
            {
                uuid = GetString(profiles[0], "id");
                name = GetString(profiles[0], "name");
            }
            if (string.IsNullOrEmpty(accessToken))
                throw new ExternalAuthException("认证服务器的响应中没有访问令牌。");
            if (string.IsNullOrEmpty(uuid) || string.IsNullOrEmpty(name))
                throw new ExternalAuthException("该账号在认证服务器上没有可用的游戏角色，请先在认证服务器网站创建角色。");

            _log?.Write($"外置认证登录成功：{name}（认证服务器：{server}）。");
            return new ExternalAccount
            {
                AuthServer = server,
                LoginName = loginName,
                AccessToken = accessToken,
                ClientToken = clientToken,
                Uuid = uuid,
                Name = name,
                UserType = "msa"
            };
        }
        throw last ?? new ExternalAuthException("认证服务器登录失败，请检查认证服务器地址、邮箱/用户名和密码。");
    }

    public async Task<ExternalAccount> EnsureValidAsync(ExternalAccount account, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(account.AuthServer) || string.IsNullOrWhiteSpace(account.AccessToken) ||
            string.IsNullOrWhiteSpace(account.ClientToken))
            throw new ExternalAuthException("外置登录信息不完整，请重新点击「邮箱登录（外置）」。");

        var result = await PostJsonAsync(account.AuthServer + "/authserver/validate", new
        {
            accessToken = account.AccessToken,
            clientToken = account.ClientToken
        }, ct).ConfigureAwait(false);

        if (result.Status is HttpStatusCode.NoContent or HttpStatusCode.OK)
            return account;
        if (result.Error != null)
            throw new ExternalAuthException(result.Error.Message);
        return await RefreshAsync(account, ct).ConfigureAwait(false);
    }

    public async Task<ExternalAccount> RefreshAsync(ExternalAccount account, CancellationToken ct = default)
    {
        var result = await PostJsonAsync(account.AuthServer + "/authserver/refresh", new
        {
            accessToken = account.AccessToken,
            clientToken = account.ClientToken,
            requestUser = true
        }, ct).ConfigureAwait(false);
        if (result.Error != null)
            throw new ExternalAuthException(result.Error.Message);
        if (result.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new ExternalAuthException("外置登录已失效，请重新点击「邮箱登录（外置）」登录。");

        using var doc = JsonDocument.Parse(result.Body);
        var root = doc.RootElement;
        if ((int)result.Status < 200 || (int)result.Status >= 300)
            throw new ExternalAuthException(AuthErrorText(root, result.Status));
        string access = GetString(root, "accessToken");
        if (string.IsNullOrEmpty(access))
            throw new ExternalAuthException("刷新外置登录响应缺少访问令牌。");
        account.AccessToken = access;
        string client = GetString(root, "clientToken");
        if (!string.IsNullOrEmpty(client)) account.ClientToken = client;
        if (root.TryGetProperty("selectedProfile", out var selected) && selected.ValueKind == JsonValueKind.Object)
        {
            string uuid = GetString(selected, "id");
            string name = GetString(selected, "name");
            if (!string.IsNullOrEmpty(uuid)) account.Uuid = uuid;
            if (!string.IsNullOrEmpty(name)) account.Name = name;
        }
        _log?.Write("外置登录令牌已刷新。");
        return account;
    }

    private static string NormalizeServer(string input)
    {
        string server = (input ?? "").Trim().Trim('"').TrimEnd('/');
        if (server.Length == 0) return "";
        if (!server.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !server.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            server = "https://" + server;
        return Uri.TryCreate(server, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? server
            : "";
    }

    private static IEnumerable<string> ServerCandidates(string server)
    {
        yield return server;
        if (Uri.TryCreate(server, UriKind.Absolute, out var uri) &&
            (string.IsNullOrEmpty(uri.AbsolutePath) || uri.AbsolutePath == "/") &&
            string.IsNullOrEmpty(uri.Query))
            yield return server + "/api/yggdrasil";
    }

    private static async Task<(HttpStatusCode Status, string Body, Exception? Error)> PostJsonAsync(
        string url, object payload, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(40));
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var resp = await Net.Shared.SendAsync(req, timeout.Token).ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            return (resp.StatusCode, body, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            return (0, "", new ExternalAuthException("认证服务器响应超时，请稍后重试。", ex));
        }
        catch (HttpRequestException ex)
        {
            return (0, "", new ExternalAuthException("连接认证服务器失败：" + ex.Message, ex));
        }
    }

    private static string AuthErrorText(JsonElement root, HttpStatusCode status)
    {
        string msg = GetString(root, "errorMessage");
        if (string.IsNullOrEmpty(msg)) msg = GetString(root, "error");
        if (string.IsNullOrEmpty(msg)) msg = GetString(root, "message");
        if (status == HttpStatusCode.Forbidden && string.IsNullOrEmpty(msg))
            return "邮箱/用户名或密码错误。";
        if (!string.IsNullOrEmpty(msg))
        {
            if (msg.Contains("Invalid credentials", StringComparison.OrdinalIgnoreCase))
                return "邮箱/用户名或密码错误。";
            return msg;
        }
        return "认证服务器返回错误 HTTP " + (int)status + "。";
    }

    private static string GetString(JsonElement obj, string name)
    {
        return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }
}

public static class ExternalAccountStore
{
    private static string AccountPath => Path.Combine(AppPaths.AppDataDirectory, "account-external.dat");

    public static ExternalAccount? Load()
    {
        try
        {
            if (!File.Exists(AccountPath)) return null;
            string text = File.ReadAllText(AccountPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) return null;
            byte[] protectedBytes = Convert.FromBase64String(text.Trim());
            byte[] plain = Dpapi.Unprotect(protectedBytes);
            return JsonSerializer.Deserialize<ExternalAccount>(plain);
        }
        catch
        {
            return null;
        }
    }

    public static bool Save(ExternalAccount account)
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

/// <summary>Downloads and caches the official authlib-injector Java agent.</summary>
public sealed class AuthlibInjectorService
{
    private const string MetaUrl = "https://authlib-injector.yushi.moe/artifact/latest.json";
    private const string MetaMirrorUrl = "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/latest.json";
    private readonly LogHub? _log;

    public AuthlibInjectorService(LogHub? log = null)
    {
        _log = log;
    }

    public async Task<string> EnsureAsync(CancellationToken ct = default)
    {
        string dir = Path.Combine(AppPaths.RuntimeDirectory, "authlib-injector");
        Directory.CreateDirectory(dir);
        string jar = Path.Combine(dir, "authlib-injector.jar");
        string versionFile = Path.Combine(dir, "version.txt");

        string version = "";
        string downloadUrl = "";
        string sha256 = "";
        try
        {
            string metadata = await FetchTextAsync(MetaUrl, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(metadata);
            ParseMetadata(doc.RootElement, out version, out downloadUrl, out sha256);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            try
            {
                string metadata = await FetchTextAsync(MetaMirrorUrl, ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(metadata);
                ParseMetadata(doc.RootElement, out version, out downloadUrl, out sha256);
            }
            catch (Exception mirrorEx) when (mirrorEx is not OperationCanceledException)
            {
                _log?.Write("获取 authlib-injector 版本信息失败：" + mirrorEx.Message, "WARN");
            }
        }

        if (!string.IsNullOrEmpty(version) && File.Exists(jar) && File.Exists(versionFile) &&
            string.Equals(File.ReadAllText(versionFile).Trim(), version, StringComparison.Ordinal))
        {
            string currentHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(jar, ct)));
            if (string.IsNullOrEmpty(sha256) || string.Equals(currentHash, sha256, StringComparison.OrdinalIgnoreCase))
                return jar;
        }

        if (string.IsNullOrEmpty(version) || string.IsNullOrEmpty(downloadUrl))
        {
            if (File.Exists(jar)) return jar;
            throw new InvalidOperationException("下载 authlib-injector 失败：无法取得下载地址。请检查网络后重试。");
        }

        var urls = new List<string> { downloadUrl };
        string mirror = downloadUrl.Replace("https://authlib-injector.yushi.moe/",
            "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/", StringComparison.OrdinalIgnoreCase);
        if (!string.Equals(mirror, downloadUrl, StringComparison.OrdinalIgnoreCase)) urls.Add(mirror);

        Exception? last = null;
        foreach (string url in urls)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                byte[] data = await FetchBytesAsync(url, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(sha256) &&
                    !string.Equals(Convert.ToHexString(SHA256.HashData(data)), sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("authlib-injector SHA-256 校验失败。");
                string temp = jar + ".tmp";
                await File.WriteAllBytesAsync(temp, data, ct);
                File.Move(temp, jar, true);
                await File.WriteAllTextAsync(versionFile, version, ct);
                _log?.Write($"authlib-injector 已就绪：{version}。");
                return jar;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
            }
        }

        if (File.Exists(jar))
        {
            _log?.Write("更新 authlib-injector 失败，继续使用本地缓存：" + last?.Message, "WARN");
            return jar;
        }
        throw new InvalidOperationException("下载 authlib-injector 失败：" + last?.Message, last);
    }

    private static void ParseMetadata(JsonElement root, out string version, out string downloadUrl, out string sha256)
    {
        version = root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        downloadUrl = root.TryGetProperty("download_url", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "" : "";
        sha256 = "";
        if (root.TryGetProperty("checksums", out var sums) && sums.ValueKind == JsonValueKind.Object &&
            sums.TryGetProperty("sha256", out var hash) && hash.ValueKind == JsonValueKind.String)
            sha256 = hash.GetString() ?? "";
    }

    private static async Task<string> FetchTextAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var resp = await Net.Shared.GetAsync(url, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
    }

    private static async Task<byte[]> FetchBytesAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(150));
        using var resp = await Net.Shared.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
    }
}
