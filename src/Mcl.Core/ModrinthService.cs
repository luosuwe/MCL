using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class ModrinthException : Exception
{
    public ModrinthException(string message) : base(message) { }
    public ModrinthException(string message, Exception inner) : base(message, inner) { }
}

public sealed class ModrinthSearchHit
{
    public string ProjectId { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "";
    public string IconUrl { get; set; } = "";
    public long Downloads { get; set; }
    public long Follows { get; set; }
    public string[] Categories { get; set; } = Array.Empty<string>();
}

public sealed class ModrinthSearchResult
{
    public List<ModrinthSearchHit> Hits { get; set; } = new();
    public int Offset { get; set; }
    public int Limit { get; set; }
    public int TotalHits { get; set; }
}

public sealed class ModrinthDependency
{
    public string VersionId { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string DependencyType { get; set; } = "";
}

public sealed class ModrinthFile
{
    public string Url { get; set; } = "";
    public string Filename { get; set; } = "";
    public bool Primary { get; set; }
    public long Size { get; set; }
    public string Sha1 { get; set; } = "";
    public string Sha512 { get; set; } = "";
}

public sealed class ModrinthVersionInfo
{
    public string Id { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public string VersionNumber { get; set; } = "";
    public string VersionType { get; set; } = "";
    public string DatePublished { get; set; } = "";
    public List<string> Loaders { get; set; } = new();
    public List<string> GameVersions { get; set; } = new();
    public List<ModrinthDependency> Dependencies { get; set; } = new();
    public List<ModrinthFile> Files { get; set; } = new();
}

public sealed class ModrinthProjectInfo
{
    public string Id { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Body { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string IssuesUrl { get; set; } = "";
    public string WikiUrl { get; set; } = "";
    public long Downloads { get; set; }
    public long Follows { get; set; }
    public string[] Categories { get; set; } = Array.Empty<string>();
    public string[] GameVersions { get; set; } = Array.Empty<string>();
    public string[] Loaders { get; set; } = Array.Empty<string>();
}

public sealed class ModrinthInstallProgress
{
    public long DoneBytes { get; set; }
    public long TotalBytes { get; set; }
    public int FilesDone { get; set; }
    public int FilesTotal { get; set; }
    public string CurrentFile { get; set; } = "";
    public double Fraction => TotalBytes > 0
        ? Math.Clamp(DoneBytes / (double)TotalBytes, 0, 1)
        : FilesTotal > 0 ? Math.Clamp(FilesDone / (double)FilesTotal, 0, 1) : 0;
}

public sealed class ModrinthInstallItem
{
    public string ProjectId { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string FileName { get; set; } = "";
}

public sealed class ModrinthInstallResult
{
    public List<ModrinthInstallItem> Items { get; set; } = new();
    public bool UsedFallbackVersion { get; set; }
    public List<string> Files => Items.Select(i => i.FileName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Modrinth public API client: search, compatible file lookup and installing mods with required dependencies.</summary>
public sealed class ModrinthService
{
    private const string ApiRoot = "https://api.modrinth.com/v2";
    private readonly LogHub? _log;

    public ModrinthService(LogHub? log = null)
    {
        _log = log;
    }

    public async Task<ModrinthSearchResult> SearchAsync(string query, string gameVersion, string loader = "fabric",
        int limit = 12, int offset = 0, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 50);
        offset = Math.Max(0, offset);
        bool keywordSearch = !string.IsNullOrWhiteSpace(query);
        string index = keywordSearch ? "relevance" : "downloads";
        // This is a full Modrinth mod library: both the popular listing and
        // keyword search cover every mod project. Version/loader compatibility
        // is resolved only when installing a selected project.
        string facets = JsonSerializer.Serialize(new[] { new[] { "project_type:mod" } });
        string url = $"{ApiRoot}/search?query={Uri.EscapeDataString((query ?? "").Trim())}" +
                     $"&limit={limit}&offset={offset}&index={index}&facets={Uri.EscapeDataString(facets)}";
        string text = await GetTextAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var result = new ModrinthSearchResult
        {
            Offset = GetInt(root, "offset", offset),
            Limit = GetInt(root, "limit", limit),
            TotalHits = GetInt(root, "total_hits", 0)
        };
        if (root.TryGetProperty("hits", out var hits) && hits.ValueKind == JsonValueKind.Array)
        {
            foreach (var h in hits.EnumerateArray())
            {
                if (h.ValueKind != JsonValueKind.Object) continue;
                string projectId = GetString(h, "project_id");
                if (string.IsNullOrEmpty(projectId)) projectId = GetString(h, "id");
                if (string.IsNullOrEmpty(projectId)) continue;
                var hit = new ModrinthSearchHit
                {
                    ProjectId = projectId,
                    Slug = GetString(h, "slug"),
                    Title = GetString(h, "title"),
                    Description = GetString(h, "description"),
                    Author = GetString(h, "author"),
                    IconUrl = GetString(h, "icon_url"),
                    Downloads = GetLong(h, "downloads"),
                    Follows = GetLong(h, "follows")
                };
                if (h.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<string>();
                    foreach (var c in cats.EnumerateArray())
                        if (c.ValueKind == JsonValueKind.String) list.Add(c.GetString() ?? "");
                    hit.Categories = list.ToArray();
                }
                result.Hits.Add(hit);
            }
        }
        return result;
    }

    public async Task<ModrinthProjectInfo> GetProjectAsync(string projectId, CancellationToken ct = default)
    {
        string text = await GetTextAsync($"{ApiRoot}/project/{Uri.EscapeDataString(projectId)}", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var info = new ModrinthProjectInfo
        {
            Id = GetString(root, "id"),
            Slug = GetString(root, "slug"),
            Title = GetString(root, "title"),
            Description = GetString(root, "description"),
            Body = GetString(root, "body"),
            SourceUrl = GetString(root, "source_url"),
            IssuesUrl = GetString(root, "issues_url"),
            WikiUrl = GetString(root, "wiki_url"),
            Downloads = GetLong(root, "downloads"),
            Follows = GetLong(root, "followers")
        };
        info.Categories = ReadStringArray(root, "categories");
        info.GameVersions = ReadStringArray(root, "game_versions");
        info.Loaders = ReadStringArray(root, "loaders");
        return info;
    }

    public async Task<ModrinthVersionInfo?> GetLatestCompatibleVersionAsync(string projectId, string gameVersion,
        string loader, CancellationToken ct = default)
    {
        string loaders = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loader }));
        string versions = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { gameVersion }));
        string url = $"{ApiRoot}/project/{Uri.EscapeDataString(projectId)}/version?loaders={loaders}&game_versions={versions}";
        string text = await GetTextAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        var versionsList = new List<ModrinthVersionInfo>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var v = ParseVersion(item);
            if (v.Files.Count == 0) continue;
            if (v.Loaders.Count > 0 && !v.Loaders.Any(l => string.Equals(l, loader, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (v.GameVersions.Count > 0 && !v.GameVersions.Any(g => string.Equals(g, gameVersion, StringComparison.OrdinalIgnoreCase)))
                continue;
            versionsList.Add(v);
        }
        return versionsList.OrderByDescending(v => v.DatePublished, StringComparer.Ordinal).FirstOrDefault();
    }

    public async Task<string?> FindCompatibleLoaderAsync(string projectId, string gameVersion,
        IEnumerable<string> preferredLoaders, CancellationToken ct = default)
    {
        var loaders = preferredLoaders
                     .Where(l => !string.IsNullOrWhiteSpace(l))
                     .Select(l => l.Trim().ToLowerInvariant())
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Where(l => l is "fabric" or "quilt" or "neoforge" or "forge")
                     .ToList();
        foreach (string loader in loaders)
        {
            var version = await GetLatestCompatibleVersionAsync(projectId, gameVersion, loader, ct).ConfigureAwait(false);
            if (version != null) return loader;
        }
        // The user's mod library is meant to install any mod, so if no file
        // declares the selected Minecraft version, choose a loader that has
        // any published file and let the installer fall back to its latest file.
        foreach (string loader in loaders)
            if (await GetLatestVersionForLoaderAsync(projectId, loader, ct).ConfigureAwait(false) != null)
                return loader;
        return null;
    }

    public async Task<ModrinthVersionInfo?> GetLatestVersionForLoaderAsync(string projectId, string loader,
        CancellationToken ct = default)
    {
        string loaders = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loader }));
        string url = $"{ApiRoot}/project/{Uri.EscapeDataString(projectId)}/version?loaders={loaders}";
        string text = await GetTextAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        var versionsList = new List<ModrinthVersionInfo>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var v = ParseVersion(item);
            if (v.Files.Count == 0) continue;
            if (v.Loaders.Count > 0 && !v.Loaders.Any(l => string.Equals(l, loader, StringComparison.OrdinalIgnoreCase)))
                continue;
            versionsList.Add(v);
        }
        return versionsList.OrderByDescending(v => v.DatePublished, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>Looks up a locally downloaded mod file by SHA-1 on Modrinth.</summary>
    public async Task<ModrinthVersionInfo?> LookupVersionByHashAsync(string sha1, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sha1)) return null;
        try
        {
            string text = await GetTextAsync(
                $"{ApiRoot}/version_file/{Uri.EscapeDataString(sha1.Trim().ToLowerInvariant())}?algorithm=sha1",
                ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            var version = ParseVersion(doc.RootElement);
            return string.IsNullOrEmpty(version.Id) ? null : version;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public async Task<ModrinthVersionInfo> GetVersionByIdAsync(string versionId, CancellationToken ct = default)
    {
        string text = await GetTextAsync($"{ApiRoot}/version/{Uri.EscapeDataString(versionId)}", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        var v = ParseVersion(doc.RootElement);
        if (string.IsNullOrEmpty(v.Id)) throw new ModrinthException("Modrinth 版本响应不完整。");
        return v;
    }

    private sealed record ResolvedFile(ModrinthVersionInfo Version, ModrinthFile File, bool CompatibilityOverride = false);

    private sealed class ResolveState
    {
        public bool UsedFallback;
    }

    /// <summary>
    /// Resolve and download a mod plus all required dependencies into modsDir,
    /// reporting byte-level progress to the caller.
    /// </summary>
    public async Task<ModrinthInstallResult> InstallProjectAsync(string projectId, string gameVersion, string loader,
        string modsDir, IProgress<ModrinthInstallProgress>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(modsDir);
        var resolved = new List<ResolvedFile>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var state = new ResolveState();
        await ResolveRecursiveAsync(projectId, null, gameVersion, loader, resolved, visited, state, 0, ct)
            .ConfigureAwait(false);
        long totalBytes = resolved.Sum(r => Math.Max(0, r.File.Size));
        long doneBytes = 0;
        int filesDone = 0;
        int filesTotal = resolved.Count;
        long lastReport = 0;
        string currentFile = resolved.Count > 0 ? resolved[0].File.Filename : "";

        void Report(string file, bool force)
        {
            long now = Environment.TickCount64;
            if (!force && now - lastReport < 70) return;
            lastReport = now;
            progress?.Report(new ModrinthInstallProgress
            {
                DoneBytes = doneBytes,
                TotalBytes = Math.Max(totalBytes, doneBytes),
                FilesDone = filesDone,
                FilesTotal = filesTotal,
                CurrentFile = file
            });
        }

        var result = new ModrinthInstallResult { UsedFallbackVersion = state.UsedFallback };
        Report(currentFile, true);
        foreach (var item in resolved)
        {
            ct.ThrowIfCancellationRequested();
            string fileName = SafeFileName(item.File.Filename, item.Version.Id + ".jar");
            string target = Path.Combine(modsDir, fileName);
            if (File.Exists(target) && await FileMatchesAsync(target, item.File, ct).ConfigureAwait(false))
            {
                doneBytes += Math.Max(0, item.File.Size);
                filesDone++;
                _log?.Write($"模组已存在，跳过：{item.Version.Name} → {fileName}");
            }
            else
            {
                currentFile = fileName;
                Report(currentFile, true);
                long before = doneBytes;
                long readBytes = await DownloadFileWithProgressAsync(item.File, target, n =>
                {
                    doneBytes += n;
                    Report(fileName, false);
                }, ct).ConfigureAwait(false);
                doneBytes = before + Math.Max(item.File.Size, readBytes);
                filesDone++;
                _log?.Write($"模组已安装：{item.Version.Name} → {fileName}");
            }
            if (item.CompatibilityOverride)
            {
                try
                {
                    if (ModCompatibilityPatch.AllowGameVersion(target, loader, gameVersion))
                        _log?.Write($"已放宽 {fileName} 的 Minecraft 版本声明以尝试在 {gameVersion} 上加载。", "WARN");
                }
                catch (Exception ex)
                {
                    _log?.Write($"放宽 {fileName} 的版本声明时出错：{ex.Message}", "WARN");
                }
            }
            result.Items.Add(new ModrinthInstallItem
            {
                ProjectId = item.Version.ProjectId,
                ProjectName = item.Version.Name,
                FileName = fileName
            });
            Report(currentFile, true);
        }
        return result;
    }

    private async Task ResolveRecursiveAsync(string? projectId, string? versionId, string gameVersion, string loader,
        List<ResolvedFile> resolved, HashSet<string> visited, ResolveState state, int depth, CancellationToken ct)
    {
        if (depth > 10) throw new ModrinthException("模组依赖层级过深，已停止自动安装。");
        ModrinthVersionInfo? version;
        if (!string.IsNullOrEmpty(versionId))
            version = await GetVersionByIdAsync(versionId!, ct).ConfigureAwait(false);
        else
            version = await GetLatestCompatibleVersionAsync(projectId!, gameVersion, loader, ct).ConfigureAwait(false);
        bool compatibilityOverride = false;
        if (version == null)
        {
            if (!string.IsNullOrEmpty(projectId))
            {
                version = await GetLatestVersionForLoaderAsync(projectId!, loader, ct).ConfigureAwait(false);
                if (version != null)
                {
                    state.UsedFallback = true;
                    compatibilityOverride = true;
                    _log?.Write($"模组 {version.Name} 未声明支持 Minecraft {gameVersion}，已按最新 {loader} 版本强制安装。", "WARN");
                }
            }
            if (version == null)
                throw new ModrinthException("该模组没有适用于 Minecraft " + gameVersion + " / " + loader + " 的文件。");
        }

        string key = !string.IsNullOrEmpty(version.ProjectId) ? version.ProjectId : projectId ?? version.Id;
        if (!visited.Add(key)) return;
        var file = version.Files.FirstOrDefault(f => f.Primary) ??
                   version.Files.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f.Url));
        if (file == null) throw new ModrinthException("模组版本没有可下载的文件。");
        resolved.Add(new ResolvedFile(version, file, compatibilityOverride));

        foreach (var dep in version.Dependencies)
        {
            if (!string.Equals(dep.DependencyType, "required", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(dep.VersionId) && string.IsNullOrEmpty(dep.ProjectId)) continue;
            await ResolveRecursiveAsync(dep.ProjectId, dep.VersionId, gameVersion, loader, resolved, visited,
                state, depth + 1, ct).ConfigureAwait(false);
        }
    }

    private async Task<long> DownloadFileWithProgressAsync(ModrinthFile file, string target,
        Action<long> onBytes, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        using var resp = await Net.Shared.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + ".tmp";
        long totalRead = 0;
        try
        {
            await using (var stream = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            await using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920,
                             FileOptions.Asynchronous))
            {
                byte[] buffer = new byte[81920];
                while (true)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), timeout.Token).ConfigureAwait(false);
                    if (read <= 0) break;
                    await fs.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                    totalRead += read;
                    onBytes(read);
                }
            }

            if (!string.IsNullOrEmpty(file.Sha512))
            {
                await using var fs = File.OpenRead(temp);
                if (!string.Equals(Convert.ToHexString(await SHA512.HashDataAsync(fs, ct).ConfigureAwait(false)),
                        file.Sha512, StringComparison.OrdinalIgnoreCase))
                    throw new ModrinthException("模组文件 SHA-512 校验失败：" + file.Filename);
            }
            else if (!string.IsNullOrEmpty(file.Sha1))
            {
                await using var fs = File.OpenRead(temp);
                if (!string.Equals(Convert.ToHexString(await SHA1.HashDataAsync(fs, ct).ConfigureAwait(false)),
                        file.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new ModrinthException("模组文件 SHA-1 校验失败：" + file.Filename);
            }
            File.Move(temp, target, true);
            return totalRead;
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    private static async Task<bool> FileMatchesAsync(string path, ModrinthFile file, CancellationToken ct)
    {
        try
        {
            if (file.Size > 0 && new FileInfo(path).Length != file.Size) return false;
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (!string.IsNullOrEmpty(file.Sha512))
                return string.Equals(Convert.ToHexString(await SHA512.HashDataAsync(fs, ct).ConfigureAwait(false)),
                    file.Sha512, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(file.Sha1))
                return string.Equals(Convert.ToHexString(await SHA1.HashDataAsync(fs, ct).ConfigureAwait(false)),
                    file.Sha1, StringComparison.OrdinalIgnoreCase);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static ModrinthVersionInfo ParseVersion(JsonElement e)
    {
        var v = new ModrinthVersionInfo
        {
            Id = GetString(e, "id"),
            ProjectId = GetString(e, "project_id"),
            Name = GetString(e, "name"),
            VersionNumber = GetString(e, "version_number"),
            VersionType = GetString(e, "version_type"),
            DatePublished = GetString(e, "date_published")
        };
        if (e.ValueKind != JsonValueKind.Object) return v;
        if (e.TryGetProperty("loaders", out var loaders) && loaders.ValueKind == JsonValueKind.Array)
            foreach (var l in loaders.EnumerateArray())
                if (l.ValueKind == JsonValueKind.String) v.Loaders.Add(l.GetString() ?? "");
        if (e.TryGetProperty("game_versions", out var games) && games.ValueKind == JsonValueKind.Array)
            foreach (var g in games.EnumerateArray())
                if (g.ValueKind == JsonValueKind.String) v.GameVersions.Add(g.GetString() ?? "");
        if (e.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in deps.EnumerateArray())
            {
                if (d.ValueKind != JsonValueKind.Object) continue;
                v.Dependencies.Add(new ModrinthDependency
                {
                    VersionId = GetString(d, "version_id"),
                    ProjectId = GetString(d, "project_id"),
                    DependencyType = GetString(d, "dependency_type")
                });
            }
        }
        if (e.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in files.EnumerateArray())
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                var file = new ModrinthFile
                {
                    Url = GetString(f, "url"),
                    Filename = GetString(f, "filename"),
                    Primary = f.TryGetProperty("primary", out var p) && p.ValueKind == JsonValueKind.True,
                    Size = GetLong(f, "size")
                };
                if (f.TryGetProperty("hashes", out var hashes) && hashes.ValueKind == JsonValueKind.Object)
                {
                    file.Sha1 = GetString(hashes, "sha1");
                    file.Sha512 = GetString(hashes, "sha512");
                }
                v.Files.Add(file);
            }
        }
        return v;
    }

    private static async Task<string> GetTextAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var resp = await Net.Shared.GetAsync(url, timeout.Token).ConfigureAwait(false);
        string text = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            throw new ModrinthException("Modrinth 请求过于频繁，请稍后再试。");
        if (!resp.IsSuccessStatusCode)
            throw new ModrinthException($"Modrinth 请求失败：HTTP {(int)resp.StatusCode}");
        return text;
    }

    private static string SafeFileName(string name, string fallback)
    {
        string result = Path.GetFileName((name ?? "").Replace('\\', '/').Trim());
        return string.IsNullOrWhiteSpace(result) ? fallback : result;
    }

    private static string[] ReadStringArray(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        var result = new List<string>();
        foreach (var item in value.EnumerateArray())
            if (item.ValueKind == JsonValueKind.String) result.Add(item.GetString() ?? "");
        return result.ToArray();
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
        long l = GetLong(obj, name);
        return l != 0 ? (int)Math.Min(int.MaxValue, l) : fallback;
    }

    private static long GetLong(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long l)) return l;
        return 0;
    }
}
