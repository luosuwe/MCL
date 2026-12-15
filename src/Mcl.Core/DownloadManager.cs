using System.Collections.Concurrent;
using System.Net.Http;

namespace Mcl.Core;

/// <summary>Concurrent, resumable and SHA-1 verified downloader for Mojang CDN files.</summary>
public sealed class DownloadManager
{
    private readonly HttpClient _http;
    private readonly int _threads;
    private readonly LogHub _log;

    public DownloadManager(int threads, LogHub log, HttpClient? http = null)
    {
        _threads = Math.Clamp(threads, 1, 64);
        _log = log;
        _http = http ?? Net.Shared;
    }

    public async Task DownloadAllAsync(IReadOnlyList<DownloadItem> tasks, IProgress<DownloadProgress>? progress,
        bool verifyExistingByHash, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var unique = new Dictionary<string, DownloadItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var task in tasks)
        {
            if (string.IsNullOrWhiteSpace(task.Url) || string.IsNullOrWhiteSpace(task.Destination)) continue;
            string full = Path.GetFullPath(task.Destination);
            if (!unique.ContainsKey(full))
                unique[full] = task;
        }

        var items = unique.Values.ToList();
        long totalBytes = items.Sum(i => Math.Max(0, i.Size));
        long doneBytes = 0;
        int doneFiles = 0;
        string currentFile = "";
        long lastReport = 0;
        var progressGate = new object();

        void Report(bool force)
        {
            lock (progressGate)
            {
                long now = Environment.TickCount64;
                if (!force && now - lastReport < 80) return;
                lastReport = now;
                progress?.Report(new DownloadProgress(
                    Math.Max(totalBytes, Interlocked.Read(ref doneBytes)),
                    Interlocked.Read(ref doneBytes),
                    items.Count,
                    Volatile.Read(ref doneFiles),
                    Volatile.Read(ref currentFile)));
            }
        }

        // Validate files already on disk. Full installs verify SHA-1; launch preparation trusts matching sizes
        // so opening the launcher does not re-hash hundreds of megabytes every time.
        var missing = new ConcurrentBag<DownloadItem>();
        await Parallel.ForEachAsync(items, new ParallelOptions
        {
            MaxDegreeOfParallelism = _threads,
            CancellationToken = ct
        }, async (item, token) =>
        {
            if (await IsExistingValidAsync(item, verifyExistingByHash, token).ConfigureAwait(false))
            {
                Interlocked.Add(ref doneBytes, Math.Max(0, item.Size));
                Interlocked.Increment(ref doneFiles);
            }
            else
            {
                missing.Add(item);
            }
        }).ConfigureAwait(false);

        Report(true);
        if (missing.IsEmpty)
        {
            _log.Write($"文件校验完成：{items.Count} 个文件均完整。");
            Interlocked.Exchange(ref doneBytes, Math.Max(totalBytes, items.Count == 0 ? 0 : doneBytes));
            Report(true);
            return;
        }

        _log.Write($"文件检查完成：{items.Count - missing.Count}/{items.Count} 个已存在，需下载 {missing.Count} 个（{SystemInfo.FormatBytes(missing.Sum(i => Math.Max(0, i.Size)))}）。");

        await Parallel.ForEachAsync(missing, new ParallelOptions
        {
            MaxDegreeOfParallelism = _threads,
            CancellationToken = ct
        }, async (item, token) =>
        {
            await DownloadOneAsync(item,
                (delta) => Interlocked.Add(ref doneBytes, delta),
                () => Interlocked.Increment(ref doneFiles),
                file => Volatile.Write(ref currentFile, file),
                () => Report(false),
                token).ConfigureAwait(false);
        }).ConfigureAwait(false);

        Volatile.Write(ref currentFile, "");
        Report(true);
    }

    private static async Task<bool> IsExistingValidAsync(DownloadItem item, bool verifyHash, CancellationToken ct)
    {
        try
        {
            if (!File.Exists(item.Destination)) return false;
            var fi = new FileInfo(item.Destination);
            if (item.Size > 0)
            {
                if (fi.Length != item.Size) return false;
            }
            else
            {
                if (fi.Length <= 0) return false;
                // Without a known size/hash we can only accept the existing file.
                if (string.IsNullOrEmpty(item.Sha1)) return true;
            }

            if (!verifyHash || string.IsNullOrEmpty(item.Sha1)) return true;
            string actual = await Net.Sha1FileAsync(item.Destination, ct).ConfigureAwait(false);
            return string.Equals(actual, item.Sha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    private async Task DownloadOneAsync(DownloadItem item, Action<long> addDone, Action incFile,
        Action<string> setCurrent, Action report, CancellationToken ct)
    {
        const int maxAttempts = 4;
        Exception? last = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            string temp = item.Destination + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            long attemptBytes = 0;
            bool moved = false;
            try
            {
                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromMinutes(12));
                var token = attemptCts.Token;
                // One buffer per attempt: an abandoned stalled read may still reference it briefly after we abort.
                byte[] buffer = new byte[131072];
                setCurrent(item.DisplayName);

                using var req = new HttpRequestMessage(HttpMethod.Get, item.Url);
                // Do not wait forever for a CDN node to send response headers.
                using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                headerCts.CancelAfter(TimeSpan.FromSeconds(45));
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, headerCts.Token).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    throw new HttpRequestException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode);

                string? dir = Path.GetDirectoryName(item.Destination);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                await using (var src = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                await using (var dst = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                 131072, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    while (true)
                    {
                        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                        Task<int> readTask = src.ReadAsync(buffer.AsMemory(0, buffer.Length), readCts.Token).AsTask();
                        Task delayTask = Task.Delay(TimeSpan.FromSeconds(35), readCts.Token);
                        Task finished = await Task.WhenAny(readTask, delayTask).ConfigureAwait(false);
                        if (!ReferenceEquals(finished, readTask))
                        {
                            if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
                            // Do not rely on the HTTP stream honoring cancellation: abort the request and
                            // dispose the response by leaving the using scopes, which closes the connection.
                            readCts.Cancel();
                            attemptCts.Cancel();
                            _ = readTask.ContinueWith(t => _ = t.Exception, CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default);
                            throw new IOException("读取数据超时（连接长时间无响应）");
                        }
                        int n = await readTask.ConfigureAwait(false);
                        readCts.Cancel();
                        if (n <= 0) break;
                        await dst.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                        Interlocked.Add(ref attemptBytes, n);
                        addDone(n);
                        report();
                    }
                    await dst.FlushAsync(token).ConfigureAwait(false);
                }

                var fi = new FileInfo(temp);
                long actualLength = fi.Length;
                if (item.Size > 0 && actualLength != item.Size)
                    throw new InvalidDataException($"文件大小不匹配（期望 {item.Size} 字节，实际 {actualLength} 字节）");

                if (!string.IsNullOrWhiteSpace(item.Sha1))
                {
                    string actual = await Net.Sha1FileAsync(temp, token).ConfigureAwait(false);
                    if (!string.Equals(actual, item.Sha1, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"SHA-1 校验失败（期望 {item.Sha1}，实际 {actual}）");
                }

                File.Move(temp, item.Destination, true);
                moved = true;
                addDone(-attemptBytes); // final accounting uses the expected file size
                addDone(Math.Max(0, item.Size > 0 ? item.Size : actualLength));
                incFile();
                report();
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDelete(temp);
                addDone(-attemptBytes);
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
                                           or OperationCanceledException or UnauthorizedAccessException)
            {
                last = ex;
                TryDelete(temp);
                if (!moved) addDone(-attemptBytes);
                bool timeout = ex is OperationCanceledException;
                if (attempt == maxAttempts)
                    throw new IOException($"下载失败：{item.DisplayName}：{ex.Message}" + (timeout ? "（超时）" : ""), ex);
                _log.Write($"下载 {item.DisplayName} 失败（{attempt}/{maxAttempts}）：{ex.Message}" + (timeout ? "（超时）" : ""), "WARN");
                await Task.Delay(TimeSpan.FromMilliseconds(600 * attempt * attempt), ct).ConfigureAwait(false);
            }
        }
        throw new IOException($"下载失败：{item.DisplayName}：{last?.Message}", last);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
