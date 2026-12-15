using System.Net;
using System.Security.Cryptography;

namespace Mcl.Core;

public static class Net
{
    public static HttpClient Shared { get; } = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(20),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 128,
            AllowAutoRedirect = true
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MCL/1.0 (Minecraft Launcher; local)");
        return client;
    }

    public static bool Sha1Equals(byte[] data, string expectedSha1)
    {
        if (string.IsNullOrWhiteSpace(expectedSha1)) return true;
        return string.Equals(Convert.ToHexString(SHA1.HashData(data)), expectedSha1, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<string> Sha1FileAsync(string path, CancellationToken ct = default)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA1.HashDataAsync(fs, ct));
    }

    /// <summary>Fetch a small metadata document with retries and optional SHA-1 verification.</summary>
    public static async Task<byte[]> FetchBytesAsync(string url, string? expectedSha1, LogHub? log, string what,
        CancellationToken ct, int attempts = 3, int timeoutSeconds = 40)
    {
        Exception? last = null;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                using var resp = await Shared.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
                resp.EnsureSuccessStatusCode();
                byte[] bytes = await resp.Content.ReadAsByteArrayAsync(timeoutCts.Token);
                if (!string.IsNullOrWhiteSpace(expectedSha1) && !Sha1Equals(bytes, expectedSha1))
                    throw new InvalidDataException($"SHA-1 校验失败: {what}");
                return bytes;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                last = new TimeoutException($"请求超时: {what}");
                log?.Write($"获取{what}超时，第 {attempt}/{attempts} 次尝试", "WARN");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
            {
                last = ex;
                log?.Write($"获取{what}失败（{attempt}/{attempts}）：{ex.Message}", "WARN");
            }

            if (attempt < attempts)
            {
                try { await Task.Delay(TimeSpan.FromMilliseconds(600 * attempt * attempt), ct); }
                catch (OperationCanceledException) { throw; }
            }
        }
        throw new InvalidOperationException($"获取{what}失败：{last?.Message}", last);
    }
}
