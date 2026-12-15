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
        // Popular listing is filtered to installable mods for the current
        // version/loader. Keyword search intentionally searches the whole mod
        // catalog and returns every project matching the keyword/terms.
        string facets = keywordSearch
            ? JsonSerializer.Serialize(new[] { new[] { "project_type:mod" } })
            : JsonSerializer.Serialize(new[]
            {
                new[] { "project_type:mod" },
                new[] { "versions:" + gameVersion },
                new[] { "categories:" + loader }
            });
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

    public async Task<ModrinthVersionInfo> GetVersionByIdAsync(string versionId, CancellationToken ct = default)
    {
        string text = await GetTextAsync($"{ApiRoot}/version/{Uri.EscapeDataString(versionId)}", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text);
        var v = ParseVersion(doc.RootElement);
        if (string.IsNullOrEmpty(v.Id)) throw new ModrinthException("Modrinth 版本响应不完整。");
        return v;
    }

    /// <summary>
    /// Download a mod and all required dependencies into modsDir.
    /// Returns installed file names. Existing files with matching hashes are skipped.
    /// </summary>
    public async Task<List<string>> InstallProjectAsync(string projectId, string gameVersion, string loader,
        string modsDir, CancellationToken ct = default, Action<string>? progress = null)
    {
        Directory.CreateDirectory(modsDir);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var installed = new List<string>();
        await InstallRecursiveAsync(projectId, null, gameVersion, loader, modsDir, visited, installed, progress, 0, ct)
            .ConfigureAwait(false);
        return installed;
    }

    private async Task InstallRecursiveAsync(string? projectId, string? versionId, string gameVersion, string loader,
        string modsDir, HashSet<string> visited, List<string> installed, Action<string>? progress, int depth, CancellationToken ct)
    {
        if (depth > 10) throw new ModrinthException("模组依赖层级过深，已停止自动安装。");
        ModrinthVersionInfo? version;
        if (!string.IsNullOrEmpty(versionId))
            version = await GetVersionByIdAsync(versionId!, ct).ConfigureAwait(false);
        else
            version = await GetLatestCompatibleVersionAsync(projectId!, gameVersion, loader, ct).ConfigureAwait(false);
        if (version == null)
            throw new ModrinthException("该模组没有适用于 Minecraft " + gameVersion + " / " + loader + " 的文件。");

        string key = !string.IsNullOrEmpty(version.ProjectId) ? version.ProjectId : projectId ?? version.Id;
        if (!visited.Add(key)) return;
        var file = version.Files.FirstOrDefault(f => f.Primary) ??
                   version.Files.FirstOrDefault(f => !string.IsNullOrWhiteSpace(f.Url));
        if (file == null) throw new ModrinthException("模组版本没有可下载的文件。");
        string fileName = SafeFileName(file.Filename, version.Id + ".jar");
        string target = Path.Combine(modsDir, fileName);
        progress?.Invoke($"模组文件：{version.Name} → {fileName}");
        await DownloadFileAsync(file, target, ct).ConfigureAwait(false);
        if (!installed.Contains(fileName, StringComparer.OrdinalIgnoreCase)) installed.Add(fileName);
        _log?.Write($"模组已安装：{version.Name} → {fileName}");

        foreach (var dep in version.Dependencies)
        {
            if (!string.Equals(dep.DependencyType, "required", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(dep.VersionId) && string.IsNullOrEmpty(dep.ProjectId)) continue;
            await InstallRecursiveAsync(dep.ProjectId, dep.VersionId, gameVersion, loader, modsDir, visited, installed,
                progress, depth + 1, ct).ConfigureAwait(false);
        }
    }

    private async Task DownloadFileAsync(ModrinthFile file, string target, CancellationToken ct)
    {
        if (File.Exists(target) && await FileMatchesAsync(target, file, ct).ConfigureAwait(false)) return;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(180));
        using var resp = await Net.Shared.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        byte[] bytes = await resp.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(file.Sha512) &&
            !string.Equals(Convert.ToHexString(SHA512.HashData(bytes)), file.Sha512, StringComparison.OrdinalIgnoreCase))
            throw new ModrinthException("模组文件 SHA-512 校验失败：" + file.Filename);
        if (!string.IsNullOrEmpty(file.Sha1) &&
            !string.Equals(Convert.ToHexString(SHA1.HashData(bytes)), file.Sha1, StringComparison.OrdinalIgnoreCase))
            throw new ModrinthException("模组文件 SHA-1 校验失败：" + file.Filename);

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
        File.Move(temp, target, true);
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
