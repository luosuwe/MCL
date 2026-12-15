using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class MinecraftService
{
    public const string VersionManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    public const string AssetObjectsBaseUrl = "https://resources.download.minecraft.net/";

    private static readonly JsonSerializerOptions ManifestJsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly LogHub _log;
    private readonly string _manifestCachePath = Path.Combine(AppPaths.CacheDirectory, "version_manifest_v2.json");
    private readonly string _versionCacheDir = AppPaths.VersionsCacheDirectory;
    private readonly RuleContext _ruleContext = RuleContext.ForThisProcess();

    public MinecraftService(LogHub log)
    {
        _log = log;
    }

    public async Task<VersionManifest> GetManifestAsync(bool force, CancellationToken ct)
    {
        if (!force && File.Exists(_manifestCachePath))
        {
            try
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_manifestCachePath) < TimeSpan.FromHours(12))
                {
                    var cached = ParseManifest(File.ReadAllText(_manifestCachePath, Encoding.UTF8));
                    if (cached.Versions.Count > 0) return cached;
                }
            }
            catch
            {
                // Refresh from network below.
            }
        }

        try
        {
            byte[] bytes = await Net.FetchBytesAsync(VersionManifestUrl, null, _log, "官方版本清单", ct, 3, 35).ConfigureAwait(false);
            var manifest = ParseManifest(Encoding.UTF8.GetString(bytes));
            if (manifest.Versions.Count == 0) throw new InvalidDataException("官方版本清单为空");
            WriteFileAtomic(_manifestCachePath, bytes);
            return manifest;
        }
        catch
        {
            if (File.Exists(_manifestCachePath))
            {
                try
                {
                    var cached = ParseManifest(File.ReadAllText(_manifestCachePath, Encoding.UTF8));
                    if (cached.Versions.Count > 0)
                    {
                        _log.Write("无法连接 Mojang，已使用本地上次缓存的版本清单。", "WARN");
                        return cached;
                    }
                }
                catch
                {
                    // Report the original network error below.
                }
            }
            throw;
        }
    }

    private static VersionManifest ParseManifest(string json)
    {
        var manifest = JsonSerializer.Deserialize<VersionManifest>(json, ManifestJsonOptions) ?? new VersionManifest();
        manifest.Latest ??= new LatestInfo();
        manifest.Versions ??= new List<VersionEntry>();
        return manifest;
    }

    public async Task<VersionDetails> GetVersionDetailsAsync(VersionEntry entry, CancellationToken ct)
    {
        string cachePath = Path.Combine(_versionCacheDir, SafeName(entry.Id) + ".json");
        if (File.Exists(cachePath))
        {
            try
            {
                if (string.IsNullOrEmpty(entry.Sha1) ||
                    string.Equals(await Net.Sha1FileAsync(cachePath, ct).ConfigureAwait(false), entry.Sha1, StringComparison.OrdinalIgnoreCase))
                {
                    return VersionDetails.Parse(File.ReadAllText(cachePath, Encoding.UTF8));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Re-fetch below.
            }
        }

        byte[] bytes = await Net.FetchBytesAsync(entry.Url, entry.Sha1, _log, $"版本 {entry.Id} 的清单", ct, 3).ConfigureAwait(false);
        string text = Encoding.UTF8.GetString(bytes);
        var details = VersionDetails.Parse(text);
        WriteFileAtomic(cachePath, bytes);
        return details;
    }

    public InstalledVersion GetInstalledVersion(string gameDir, string id)
    {
        var all = GetInstalledVersions(gameDir);
        return all.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException($"未找到已安装的版本：{id}");
    }

    public List<InstalledVersion> GetInstalledVersions(string gameDir)
    {
        var result = new List<InstalledVersion>();
        string versionsDir = Path.Combine(gameDir, "versions");
        if (!Directory.Exists(versionsDir)) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Directory.EnumerateDirectories(versionsDir))
        {
            IEnumerable<string> jsonFiles;
            try { jsonFiles = Directory.EnumerateFiles(dir, "*.json"); }
            catch { continue; }
            foreach (string file in jsonFiles)
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file, Encoding.UTF8));
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) continue;
                    if (!root.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String) continue;
                    if (!root.TryGetProperty("mainClass", out var mcEl) || mcEl.ValueKind != JsonValueKind.String) continue;
                    string? inherits = root.TryGetProperty("inheritsFrom", out var inh) && inh.ValueKind == JsonValueKind.String ? inh.GetString() : null;
                    string mclLoader = root.TryGetProperty("mclLoader", out var ml) && ml.ValueKind == JsonValueKind.String
                        ? ml.GetString() ?? "" : "";
                    string mclGameVersion = root.TryGetProperty("mclGameVersion", out var mg) && mg.ValueKind == JsonValueKind.String
                        ? mg.GetString() ?? "" : "";
                    string fabricGameVersion = root.TryGetProperty("mclFabricGameVersion", out var fg) && fg.ValueKind == JsonValueKind.String ? fg.GetString() ?? "" : "";
                    string fabricLoader = root.TryGetProperty("mclFabricLoader", out var fl) && fl.ValueKind == JsonValueKind.String ? fl.GetString() ?? "" : "";
                    string loader = !string.IsNullOrWhiteSpace(mclLoader)
                        ? mclLoader.Trim().ToLowerInvariant()
                        : !string.IsNullOrWhiteSpace(fabricLoader) ? "fabric" : "";
                    if (string.IsNullOrEmpty(loader) && !string.IsNullOrEmpty(inherits)) continue;
                    if (string.IsNullOrEmpty(loader)) loader = "vanilla";

                    string id = idEl.GetString() ?? "";
                    if (id.Length == 0 || !seen.Add(id)) continue;
                    string dirName = Path.GetFileName(dir);

                    string? jarName = root.TryGetProperty("jar", out var jarEl) && jarEl.ValueKind == JsonValueKind.String ? jarEl.GetString() : null;
                    string jarPath = !string.IsNullOrEmpty(jarName)
                        ? Path.Combine(dir, jarName)
                        : Path.Combine(dir, dirName + ".jar");
                    if (!File.Exists(jarPath))
                    {
                        string alt = Path.Combine(dir, Path.GetFileNameWithoutExtension(file) + ".jar");
                        if (File.Exists(alt)) jarPath = alt;
                        else continue;
                    }

                    string type = root.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String ? typeEl.GetString() ?? "release" : "release";
                    string releaseTime = root.TryGetProperty("releaseTime", out var relEl) && relEl.ValueKind == JsonValueKind.String ? relEl.GetString() ?? "" : "";
                    string gameVersion = !string.IsNullOrWhiteSpace(mclGameVersion)
                        ? mclGameVersion
                        : !string.IsNullOrWhiteSpace(fabricGameVersion)
                            ? fabricGameVersion
                            : loader == "vanilla"
                                ? id
                                : !string.IsNullOrWhiteSpace(inherits) ? inherits! : id;
                    result.Add(new InstalledVersion
                    {
                        Id = id,
                        Type = type,
                        ReleaseTime = releaseTime,
                        Directory = dir,
                        JsonPath = file,
                        JarPath = jarPath,
                        GameVersion = gameVersion,
                        Loader = loader,
                        InstalledAt = File.GetLastWriteTime(file)
                    });
                }
                catch
                {
                    // Ignore unreadable or non-Minecraft JSON files in the game directory.
                }
            }
        }
        result.Sort((a, b) =>
        {
            int c = b.ReleaseDate.CompareTo(a.ReleaseDate);
            return c != 0 ? c : b.InstalledAt.CompareTo(a.InstalledAt);
        });
        return result;
    }

    public void DeleteVersion(InstalledVersion version, string gameDir)
    {
        string versionsRoot = Path.GetFullPath(Path.Combine(gameDir, "versions"));
        string dir = Path.GetFullPath(version.Directory);
        if (!IsWithin(versionsRoot, dir) || string.Equals(versionsRoot, dir, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("拒绝删除版本目录之外的路径。");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        _log.Write($"已删除版本：{version.Id}");
    }

    /// <summary>Downloads and installs every file of an official version into the game directory.</summary>
    public async Task<InstalledVersion> InstallVersionAsync(VersionDetails v, VersionEntry? entry, string gameDir,
        int threads, bool verifyExistingByHash, IProgress<DownloadProgress>? progress, Action<string>? stage,
        CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(v.InheritsFrom))
            throw new NotSupportedException("仅支持 Mojang 官方原版版本；该版本使用了 inheritsFrom（整合/加载器版本）。");
        if (string.IsNullOrWhiteSpace(v.Id) || string.IsNullOrWhiteSpace(v.MainClass))
            throw new InvalidDataException("版本清单缺少 id 或 mainClass。");
        if (string.IsNullOrWhiteSpace(v.ClientUrl))
            throw new InvalidDataException("该版本没有官方客户端下载地址。");

        string safeId = SafeName(v.Id);
        string versionDir = Path.Combine(gameDir, "versions", safeId);
        string jarPath = Path.Combine(versionDir, safeId + ".jar");
        string jsonPath = Path.Combine(versionDir, safeId + ".json");
        Directory.CreateDirectory(versionDir);
        var downloads = new DownloadManager(threads, _log);

        AssetIndexData? assetIndex = null;
        if (!string.IsNullOrWhiteSpace(v.AssetIndexUrl))
        {
            stage?.Invoke("获取资源索引…");
            string indexId = SafeName(v.EffectiveAssetIndexId);
            string indexPath = Path.Combine(gameDir, "assets", "indexes", indexId + ".json");
            var indexTask = new DownloadItem
            {
                Url = v.AssetIndexUrl!,
                Sha1 = v.AssetIndexSha1 ?? "",
                Size = v.AssetIndexSize,
                Destination = indexPath,
                DisplayName = $"资源索引 {v.EffectiveAssetIndexId}"
            };
            await downloads.DownloadAllAsync(new[] { indexTask }, null, verifyExistingByHash, ct).ConfigureAwait(false);
            assetIndex = AssetIndexData.Parse(await File.ReadAllTextAsync(indexPath, Encoding.UTF8, ct).ConfigureAwait(false));
        }

        var tasks = BuildDownloadTasks(v, gameDir, versionDir, jarPath, assetIndex, out _);
        stage?.Invoke($"下载游戏文件（{tasks.Count} 个）…");
        await downloads.DownloadAllAsync(tasks, progress, verifyExistingByHash, ct).ConfigureAwait(false);

        stage?.Invoke("解压本地库并整理资源…");
        ExtractNatives(v, gameDir, versionDir, clean: true);
        EnsureNativeSubdirectories(versionDir);
        if (assetIndex != null)
        {
            try
            {
                CopyVirtualAssets(assetIndex, gameDir, v.EffectiveAssetIndexId);
            }
            catch (Exception ex)
            {
                _log.Write("整理旧版虚拟资源时出现警告：" + ex.Message, "WARN");
            }
        }

        WriteFileAtomic(jsonPath, Encoding.UTF8.GetBytes(v.RawJson));

        var installed = new InstalledVersion
        {
            Id = v.Id,
            Type = v.Type,
            ReleaseTime = entry?.ReleaseTime ?? VersionDetails.GetString(v.Root, "releaseTime") ?? "",
            Directory = versionDir,
            JsonPath = jsonPath,
            JarPath = jarPath,
            InstalledAt = DateTime.Now
        };
        _log.Write($"Minecraft {v.Id} 游戏文件已安装到：{versionDir}");
        return installed;
    }

    /// <summary>Quickly validates/fetches missing files before starting an installed version.</summary>
    public async Task PrepareForLaunchAsync(InstalledVersion installed, string gameDir, int threads,
        bool verifyExistingByHash, IProgress<DownloadProgress>? progress, Action<string>? stage, CancellationToken ct)
    {
        if (!File.Exists(installed.JsonPath))
            throw new FileNotFoundException("版本清单文件不存在，请重新安装该版本。", installed.JsonPath);
        var v = VersionDetails.Parse(await File.ReadAllTextAsync(installed.JsonPath, Encoding.UTF8, ct).ConfigureAwait(false));
        if (!string.IsNullOrEmpty(v.InheritsFrom))
            throw new NotSupportedException("仅支持官方的原版版本。");
        if (!File.Exists(installed.JarPath))
            throw new FileNotFoundException("客户端核心文件不存在，请重新安装该版本。", installed.JarPath);

        var downloads = new DownloadManager(threads, _log);
        AssetIndexData? assetIndex = null;
        if (!string.IsNullOrWhiteSpace(v.AssetIndexUrl))
        {
            string indexId = SafeName(v.EffectiveAssetIndexId);
            string indexPath = Path.Combine(gameDir, "assets", "indexes", indexId + ".json");
            bool needIndex = !File.Exists(indexPath) ||
                             (v.AssetIndexSize > 0 && new FileInfo(indexPath).Length != v.AssetIndexSize);
            if (!needIndex && verifyExistingByHash && !string.IsNullOrWhiteSpace(v.AssetIndexSha1))
                needIndex = !string.Equals(await Net.Sha1FileAsync(indexPath, ct).ConfigureAwait(false), v.AssetIndexSha1, StringComparison.OrdinalIgnoreCase);

            if (needIndex)
            {
                stage?.Invoke("补全资源索引…");
                var indexTask = new DownloadItem
                {
                    Url = v.AssetIndexUrl!,
                    Sha1 = v.AssetIndexSha1 ?? "",
                    Size = v.AssetIndexSize,
                    Destination = indexPath,
                    DisplayName = $"资源索引 {v.EffectiveAssetIndexId}"
                };
                await downloads.DownloadAllAsync(new[] { indexTask }, null, verifyExistingByHash, ct).ConfigureAwait(false);
            }
            assetIndex = AssetIndexData.Parse(await File.ReadAllTextAsync(indexPath, Encoding.UTF8, ct).ConfigureAwait(false));
        }

        var tasks = BuildDownloadTasks(v, gameDir, installed.Directory, installed.JarPath, assetIndex, out var nativeLibs);
        stage?.Invoke("校对游戏文件…");
        await downloads.DownloadAllAsync(tasks, progress, verifyExistingByHash, ct).ConfigureAwait(false);

        string nativesDir = Path.Combine(installed.Directory, "natives");
        bool hasNatives = nativeLibs.Any(l => SelectNativeClassifierKey(l) != null);
        bool nativesEmpty = !Directory.Exists(nativesDir) ||
                            !Directory.EnumerateFileSystemEntries(nativesDir).Any();
        if (hasNatives && nativesEmpty)
        {
            stage?.Invoke("解压本地库…");
            ExtractNatives(v, gameDir, installed.Directory, clean: false);
        }
        Directory.CreateDirectory(nativesDir);
        EnsureNativeSubdirectories(installed.Directory);
        if (assetIndex != null)
        {
            try { CopyVirtualAssets(assetIndex, gameDir, v.EffectiveAssetIndexId); }
            catch (Exception ex) { _log.Write("整理旧版虚拟资源时出现警告：" + ex.Message, "WARN"); }
        }
    }

    private List<DownloadItem> BuildDownloadTasks(VersionDetails v, string gameDir, string versionDir, string jarPath,
        AssetIndexData? assetIndex, out List<LibraryDef> nativeLibs)
    {
        var tasks = new List<DownloadItem>();
        tasks.Add(new DownloadItem
        {
            Url = v.ClientUrl!,
            Sha1 = v.ClientSha1 ?? "",
            Size = v.ClientSize,
            Destination = jarPath,
            DisplayName = $"客户端 {SafeName(v.Id)}.jar"
        });

        string librariesDir = Path.GetFullPath(Path.Combine(gameDir, "libraries"));
        var activeLibraries = v.Libraries.Where(l => Rules.Evaluate(l.Rules, _ruleContext)).ToList();
        nativeLibs = new List<LibraryDef>();

        foreach (var lib in activeLibraries)
        {
            if (lib.Artifact != null && !string.IsNullOrWhiteSpace(lib.Artifact.Url))
            {
                string dest = SafeCombine(librariesDir, lib.Artifact.RelativePath);
                tasks.Add(new DownloadItem
                {
                    Url = lib.Artifact.Url,
                    Sha1 = lib.Artifact.Sha1,
                    Size = lib.Artifact.Size,
                    Destination = dest,
                    DisplayName = "库 " + lib.Name
                });
            }

            string? nativeKey = SelectNativeClassifierKey(lib);
            if (nativeKey != null)
            {
                nativeLibs.Add(lib);
                if (lib.Classifiers.TryGetValue(nativeKey, out var art) && !string.IsNullOrWhiteSpace(art.Url))
                {
                    string dest = SafeCombine(librariesDir, art.RelativePath);
                    tasks.Add(new DownloadItem
                    {
                        Url = art.Url,
                        Sha1 = art.Sha1,
                        Size = art.Size,
                        Destination = dest,
                        DisplayName = $"本地库 {lib.Name}:{nativeKey}"
                    });
                }
            }
        }

        if (assetIndex != null)
        {
            string objectsDir = Path.Combine(gameDir, "assets", "objects");
            foreach (var kv in assetIndex.Objects)
            {
                var obj = kv.Value;
                if (obj.Hash.Length < 2) continue;
                string prefix = obj.Hash[..2];
                string dest = Path.Combine(objectsDir, prefix, obj.Hash);
                tasks.Add(new DownloadItem
                {
                    Url = AssetObjectsBaseUrl + prefix + "/" + obj.Hash,
                    Sha1 = obj.Hash,
                    Size = obj.Size,
                    Destination = dest,
                    DisplayName = "资源 " + kv.Key
                });
            }
        }

        if (!string.IsNullOrWhiteSpace(v.AssetIndexUrl) && !string.IsNullOrWhiteSpace(v.EffectiveAssetIndexId))
        {
            tasks.Add(new DownloadItem
            {
                Url = v.AssetIndexUrl!,
                Sha1 = v.AssetIndexSha1 ?? "",
                Size = v.AssetIndexSize,
                Destination = Path.Combine(gameDir, "assets", "indexes", SafeName(v.EffectiveAssetIndexId) + ".json"),
                DisplayName = $"资源索引 {v.EffectiveAssetIndexId}"
            });
        }

        if (!string.IsNullOrWhiteSpace(v.LoggingConfigUrl) && !string.IsNullOrWhiteSpace(v.LoggingConfigId))
        {
            tasks.Add(new DownloadItem
            {
                Url = v.LoggingConfigUrl!,
                Sha1 = v.LoggingConfigSha1 ?? "",
                Size = v.LoggingConfigSize,
                Destination = Path.Combine(gameDir, "assets", "log_configs", SafeName(v.LoggingConfigId!)),
                DisplayName = $"日志配置 {v.LoggingConfigId}"
            });
        }
        return tasks;
    }

    private void ExtractNatives(VersionDetails v, string gameDir, string versionDir, bool clean)
    {
        string nativesDir = Path.GetFullPath(Path.Combine(versionDir, "natives"));
        var nativeLibs = v.Libraries
            .Where(l => Rules.Evaluate(l.Rules, _ruleContext))
            .Where(l => SelectNativeClassifierKey(l) != null)
            .ToList();
        if (nativeLibs.Count == 0)
        {
            Directory.CreateDirectory(nativesDir);
            return;
        }

        if (clean && Directory.Exists(nativesDir))
        {
            try { Directory.Delete(nativesDir, true); }
            catch (Exception ex)
            {
                throw new IOException("无法清理 natives 目录，请先关闭正在运行的游戏后重试：" + ex.Message, ex);
            }
        }
        Directory.CreateDirectory(nativesDir);

        string librariesDir = Path.GetFullPath(Path.Combine(gameDir, "libraries"));
        foreach (var lib in nativeLibs)
        {
            string? key = SelectNativeClassifierKey(lib);
            if (key == null || !lib.Classifiers.TryGetValue(key, out var art)) continue;
            string jarPath = SafeCombine(librariesDir, art.RelativePath);
            if (!File.Exists(jarPath))
            {
                _log.Write($"本地库文件缺失，跳过解压：{jarPath}", "WARN");
                continue;
            }

            var excludes = new List<string>(lib.ExtractExclude) { "META-INF/" };
            try
            {
                using var zip = ZipFile.OpenRead(jarPath);
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith('/') || string.IsNullOrWhiteSpace(name)) continue;
                    if (excludes.Any(ex => !string.IsNullOrEmpty(ex) && name.StartsWith(ex, StringComparison.OrdinalIgnoreCase))) continue;
                    string target = SafeCombine(nativesDir, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, true);
                }
            }
            catch (Exception ex)
            {
                throw new IOException($"解压本地库失败（{Path.GetFileName(jarPath)}）：{ex.Message}", ex);
            }
        }
    }

    private static void EnsureNativeSubdirectories(string versionDir)
    {
        string nativesDir = Path.Combine(versionDir, "natives");
        foreach (string sub in new[] { "java", "jna", "lwjgl", "netty" })
        {
            try { Directory.CreateDirectory(Path.Combine(nativesDir, sub)); } catch { }
        }
    }

    private void CopyVirtualAssets(AssetIndexData index, string gameDir, string indexId)
    {
        if (!index.Virtual && !index.MapToResources) return;
        string objectsDir = Path.Combine(gameDir, "assets", "objects");
        string virtualDir = Path.GetFullPath(Path.Combine(gameDir, "assets", "virtual", SafeName(indexId)));
        string resourcesDir = Path.GetFullPath(Path.Combine(gameDir, "resources"));
        int copied = 0;
        foreach (var kv in index.Objects)
        {
            string rel = kv.Key.Replace('\\', '/');
            if (rel.StartsWith('/') || rel.Contains(':')) continue;
            string[] segments = rel.Split('/');
            if (segments.Any(s => s == ".." || s == "." || s.Length == 0)) continue;
            string src = Path.Combine(objectsDir, kv.Value.Hash[..2], kv.Value.Hash);
            if (!File.Exists(src)) continue;
            if (index.Virtual)
            {
                string dest = SafeCombine(virtualDir, rel);
                if (CopyIfNeeded(src, dest)) copied++;
            }
            if (index.MapToResources)
            {
                string dest = SafeCombine(resourcesDir, rel);
                if (CopyIfNeeded(src, dest)) copied++;
            }
        }
        if (copied > 0) _log.Write($"已整理旧版虚拟资源 {copied} 个。");
    }

    private static bool CopyIfNeeded(string src, string dest)
    {
        try
        {
            var s = new FileInfo(src);
            var d = new FileInfo(dest);
            if (d.Exists && d.Length == s.Length) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src, dest, true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? SelectNativeClassifierKey(LibraryDef lib)
    {
        if (!lib.Natives.TryGetValue("windows", out var template) || string.IsNullOrWhiteSpace(template)) return null;
        string arch = Environment.Is64BitProcess ? "64" : "32";
        string key = template.Replace("${arch}", arch);
        if (lib.Classifiers.ContainsKey(key)) return key;
        if (lib.Classifiers.ContainsKey("natives-windows")) return "natives-windows";
        return null;
    }

    public static string SafeCombine(string root, string relative)
    {
        string rootFull = Path.GetFullPath(root);
        string rel = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(Path.Combine(rootFull, rel));
        if (!IsWithin(rootFull, full))
            throw new InvalidDataException("非法的文件路径：" + relative);
        return full;
    }

    public static bool IsWithin(string root, string path)
    {
        string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string p = Path.GetFullPath(path);
        return p.StartsWith(r, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    public static string SafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "_";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c);
        string result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length == 0 || result == "." || result == "..") return "_";
        return result;
    }

    public static void WriteFileAtomic(string path, byte[] bytes)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }
}
