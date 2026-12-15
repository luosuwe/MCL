using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Mcl.Core;

/// <summary>
/// Installs and prepares launchable profiles for Fabric, Quilt, Forge and
/// NeoForge. Fabric and Quilt use profile JSON from their meta services;
/// Forge/NeoForge use their official installers, then the generated profile is
/// merged with the official version so the existing launch pipeline can use it.
/// </summary>
public sealed class LoaderService
{
    private readonly LogHub _log;
    private readonly FabricService _fabric;

    public static readonly string[] InstallOrder = { "fabric", "quilt", "neoforge", "forge" };

    public LoaderService(LogHub log)
    {
        _log = log;
        _fabric = new FabricService(log);
    }

    public static string Normalize(string? loader)
    {
        string value = (loader ?? "").Trim().ToLowerInvariant();
        return value is "fabric" or "quilt" or "neoforge" or "forge" ? value : "vanilla";
    }

    public static bool IsLoader(string? loader)
    {
        string value = Normalize(loader);
        return value is "fabric" or "quilt" or "neoforge" or "forge";
    }

    public static string DisplayName(string? loader) => Normalize(loader) switch
    {
        "fabric" => "Fabric",
        "quilt" => "Quilt",
        "neoforge" => "NeoForge",
        "forge" => "Forge",
        _ => "官方原版"
    };

    public async Task<InstalledVersion> EnsureLoaderAsync(string gameDir, InstalledVersion vanilla,
        string loader, string javaExecutable, CancellationToken ct = default, Action<string>? stage = null)
    {
        loader = Normalize(loader);
        if (!IsLoader(loader))
            throw new InvalidOperationException("未知的模组加载器：" + loader);
        if (!File.Exists(vanilla.JsonPath) || !File.Exists(vanilla.JarPath))
            throw new FileNotFoundException("安装加载器需要先安装对应的 Mojang 官方原版版本。");
        if (loader == "fabric")
            return await _fabric.EnsureFabricAsync(gameDir, vanilla, ct, stage).ConfigureAwait(false);
        if (loader == "quilt")
            return await EnsureQuiltAsync(gameDir, vanilla, ct, stage).ConfigureAwait(false);
        return await EnsureInstallerLoaderAsync(gameDir, vanilla, loader, javaExecutable, ct, stage).ConfigureAwait(false);
    }

    private async Task<InstalledVersion> EnsureQuiltAsync(string gameDir, InstalledVersion vanilla,
        CancellationToken ct, Action<string>? stage)
    {
        string baseVersion = string.IsNullOrWhiteSpace(vanilla.GameVersion) ? vanilla.Id : vanilla.GameVersion;
        stage?.Invoke($"查询 Quilt Loader（Minecraft {baseVersion}）…");
        string listUrl = $"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(baseVersion)}";
        string listText;
        try
        {
            listText = await GetStringAsync(listUrl, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Quilt Loader 目前没有 Minecraft {baseVersion} 的安装配置。", ex);
        }
        string? loaderVersion = null;
        try
        {
            using var listDoc = JsonDocument.Parse(listText);
            if (listDoc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in listDoc.RootElement.EnumerateArray())
                {
                    string version = item.TryGetProperty("loader", out var loaderEl) &&
                                     loaderEl.TryGetProperty("version", out var versionEl)
                        ? versionEl.GetString() ?? ""
                        : "";
                    if (version.Length > 0) { loaderVersion = version; break; }
                }
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Quilt Loader 版本列表解析失败。", ex);
        }
        if (string.IsNullOrEmpty(loaderVersion))
            throw new InvalidOperationException($"Quilt Loader 没有支持 Minecraft {baseVersion} 的版本。");
        stage?.Invoke("合并 Quilt 与官方原版启动参数…");
        string profileUrl =
            $"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(baseVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json";
        string profileText = await GetStringAsync(profileUrl, ct).ConfigureAwait(false);
        return await MergeAndWriteProfileAsync(gameDir, vanilla, baseVersion, "quilt", loaderVersion,
            profileText, null, ct, stage).ConfigureAwait(false);
    }

    private async Task<InstalledVersion> EnsureInstallerLoaderAsync(string gameDir, InstalledVersion vanilla,
        string loader, string javaExecutable, CancellationToken ct, Action<string>? stage)
    {
        if (string.IsNullOrWhiteSpace(javaExecutable) || !File.Exists(javaExecutable))
            throw new InvalidOperationException($"安装 {DisplayName(loader)} 需要可用的 Java 运行时。");
        string baseVersion = string.IsNullOrWhiteSpace(vanilla.GameVersion) ? vanilla.Id : vanilla.GameVersion;
        stage?.Invoke($"查询 {DisplayName(loader)} 版本（Minecraft {baseVersion}）…");
        (string loaderVersion, List<string> installerUrls) = loader == "forge"
            ? await ResolveForgeAsync(baseVersion, ct).ConfigureAwait(false)
            : await ResolveNeoForgeAsync(baseVersion, ct).ConfigureAwait(false);

        string installerDir = Path.Combine(gameDir, "downloads", "loaders");
        Directory.CreateDirectory(installerDir);
        string fileName = loader + "-" + loaderVersion + "-installer.jar";
        string installerPath = Path.Combine(installerDir, fileName);
        if (!File.Exists(installerPath) || new FileInfo(installerPath).Length < 1024)
        {
            stage?.Invoke($"下载 {DisplayName(loader)} 安装器…");
            Exception? lastError = null;
            bool downloaded = false;
            foreach (string url in installerUrls)
            {
                try
                {
                    await DownloadFileAsync(url, installerPath, ct).ConfigureAwait(false);
                    downloaded = true;
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    lastError = ex;
                }
            }
            if (!downloaded)
                throw new InvalidOperationException($"下载 {DisplayName(loader)} 安装器失败：{lastError?.Message}");
        }

        EnsureLauncherProfiles(gameDir);
        if (loader == "neoforge")
        {
            stage?.Invoke("准备 NeoForge 安装库…");
            await PrefetchEmbeddedLibrariesAsync(installerPath, gameDir, ct, stage).ConfigureAwait(false);
            // NeoForge's Minecraft patcher expects this output directory to
            // exist before it starts writing the patched client jar.
            Directory.CreateDirectory(Path.Combine(gameDir, "libraries", "net", "neoforged",
                "minecraft-client-patched", loaderVersion));
        }

        string? embeddedId = await ReadEmbeddedVersionIdAsync(installerPath, ct).ConfigureAwait(false);
        stage?.Invoke($"运行 {DisplayName(loader)} 安装器…");
        await RunInstallerAsync(javaExecutable, installerPath, gameDir, loader, ct).ConfigureAwait(false);

        string? profilePath = null;
        string? profileId = null;
        if (!string.IsNullOrWhiteSpace(embeddedId))
        {
            string id = embeddedId!;
            string candidate = Path.Combine(gameDir, "versions", MinecraftService.SafeName(id),
                MinecraftService.SafeName(id) + ".json");
            if (File.Exists(candidate)) { profilePath = candidate; profileId = id; }
        }
        if (profilePath == null)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(gameDir, "versions"), "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
                    var root = doc.RootElement;
                    if (root.TryGetProperty("inheritsFrom", out var inh) && inh.GetString() == baseVersion)
                    {
                        profilePath = file;
                        profileId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                        break;
                    }
                }
                catch { }
            }
        }
        if (profilePath == null)
            throw new InvalidOperationException($"{DisplayName(loader)} 安装器已完成，但没有找到生成的版本配置。");

        stage?.Invoke($"合并 {DisplayName(loader)} 与原版启动配置…");
        string profileText = await File.ReadAllTextAsync(profilePath, ct).ConfigureAwait(false);
        return await MergeAndWriteProfileAsync(gameDir, vanilla, baseVersion, loader, loaderVersion,
            profileText, profileId, ct, stage).ConfigureAwait(false);
    }

    private static async Task<(string Version, List<string> InstallerUrls)> ResolveForgeAsync(string baseVersion,
        CancellationToken ct)
    {
        string metadata = await GetStringAsync(
            "https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml", ct).ConfigureAwait(false);
        var doc = XDocument.Parse(metadata);
        var versions = doc.Descendants("version").Select(e => e.Value)
            .Where(v => v.StartsWith(baseVersion + "-", StringComparison.OrdinalIgnoreCase)).ToList();
        if (versions.Count == 0)
            throw new InvalidOperationException($"Forge 还没有 Minecraft {baseVersion} 的版本。");
        string best = versions[0];
        foreach (string candidate in versions)
        {
            if (CompareNumericVersions(candidate[(baseVersion.Length + 1)..], best[(baseVersion.Length + 1)..]) > 0)
                best = candidate;
        }
        string url = $"https://maven.minecraftforge.net/net/minecraftforge/forge/{Uri.EscapeDataString(best)}/forge-{Uri.EscapeDataString(best)}-installer.jar";
        return (best[baseVersion.Length..].TrimStart('-'), new List<string> { url });
    }

    private static async Task<(string Version, List<string> InstallerUrls)> ResolveNeoForgeAsync(string baseVersion,
        CancellationToken ct)
    {
        string[] mirrors =
        {
            "https://neoforged.forgecdn.net/releases/net/neoforged/neoforge/maven-metadata.xml",
            "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml"
        };
        string? metadata = null;
        Exception? lastError = null;
        foreach (string url in mirrors)
        {
            try { metadata = await GetStringAsync(url, ct).ConfigureAwait(false); break; }
            catch (Exception ex) when (ex is not OperationCanceledException) { lastError = ex; }
        }
        if (metadata == null)
            throw new InvalidOperationException("读取 NeoForge 版本列表失败：" + lastError?.Message);
        var doc = XDocument.Parse(metadata);
        var versions = doc.Descendants("version").Select(e => e.Value)
            .Where(v => v.StartsWith(baseVersion + ".", StringComparison.OrdinalIgnoreCase)).ToList();
        var preferred = versions.Where(v => !v.Contains("alpha", StringComparison.OrdinalIgnoreCase) &&
                                           !v.Contains("snapshot", StringComparison.OrdinalIgnoreCase)).ToList();
        if (preferred.Count > 0) versions = preferred;
        if (versions.Count == 0)
            throw new InvalidOperationException($"NeoForge 还没有 Minecraft {baseVersion} 的版本。");
        string best = versions[0];
        foreach (string candidate in versions)
            if (CompareNumericVersions(candidate, best) > 0) best = candidate;
        string ver = Uri.EscapeDataString(best);
        return (best, new List<string>
        {
            $"https://neoforged.forgecdn.net/releases/net/neoforged/neoforge/{ver}/neoforge-{ver}-installer.jar",
            $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{ver}/neoforge-{ver}-installer.jar"
        });
    }

    private static int CompareNumericVersions(string a, string b)
    {
        static int[] Parts(string value)
        {
            int i = 0;
            while (i < value.Length && (char.IsDigit(value[i]) || value[i] == '.')) i++;
            return value[..i].Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => int.TryParse(p, out int n) ? n : 0).ToArray();
        }
        int[] pa = Parts(a), pb = Parts(b);
        int count = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < count; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    private async Task PrefetchEmbeddedLibrariesAsync(string installerJar, string gameDir,
        CancellationToken ct, Action<string>? stage)
    {
        var artifacts = new Dictionary<string, (string Url, string Sha1)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var zip = ZipFile.OpenRead(installerJar);
            foreach (string entryName in new[] { "version.json", "install_profile.json" })
            {
                var entry = zip.GetEntry(entryName);
                if (entry == null) continue;
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                using var doc = JsonDocument.Parse(await reader.ReadToEndAsync().ConfigureAwait(false));
                if (!doc.RootElement.TryGetProperty("libraries", out var libs) || libs.ValueKind != JsonValueKind.Array) continue;
                foreach (var lib in libs.EnumerateArray())
                {
                    if (!lib.TryGetProperty("downloads", out var downloads) || !downloads.TryGetProperty("artifact", out var artifact)) continue;
                    string path = artifact.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
                    string url = artifact.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                    string sha1 = artifact.TryGetProperty("sha1", out var s) ? s.GetString() ?? "" : "";
                    if (path.Length == 0 || url.Length == 0) continue;
                    artifacts[path] = (url, sha1);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Write("NeoForge 安装库清单读取失败：" + ex.Message, "WARN");
            return;
        }
        string librariesDir = Path.Combine(gameDir, "libraries");
        int done = 0;
        foreach (var kv in artifacts)
        {
            ct.ThrowIfCancellationRequested();
            string target = Path.Combine(librariesDir, kv.Key.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target)) { done++; continue; }
            var urls = new List<string>();
            string original = kv.Value.Url;
            const string neoPrefix = "https://maven.neoforged.net/releases/";
            if (original.StartsWith(neoPrefix, StringComparison.OrdinalIgnoreCase))
                urls.Add("https://neoforged.forgecdn.net/releases/" + original[neoPrefix.Length..]);
            urls.Add(original);
            bool ok = false;
            foreach (string url in urls.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string temp = target + ".tmp";
                    await DownloadFileAsync(url, temp, ct).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(kv.Value.Sha1))
                    {
                        await using var stream = File.OpenRead(temp);
                        string hash = Convert.ToHexString(await SHA1.HashDataAsync(stream, ct).ConfigureAwait(false));
                        if (!string.Equals(hash, kv.Value.Sha1, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("SHA-1 不匹配");
                    }
                    File.Move(temp, target, true);
                    ok = true;
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
            }
            done++;
            if (done % 5 == 0 || done == artifacts.Count)
                stage?.Invoke($"预下载 NeoForge 库（{done}/{artifacts.Count}）…");
            if (!ok) _log.Write("NeoForge 安装库预下载失败：" + kv.Key, "WARN");
        }
    }

    private static async Task<string?> ReadEmbeddedVersionIdAsync(string installerJar, CancellationToken ct)
    {
        try
        {
            using var zip = ZipFile.OpenRead(installerJar);
            var entry = zip.GetEntry("version.json");
            if (entry == null) return null;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            using var doc = JsonDocument.Parse(await reader.ReadToEndAsync().ConfigureAwait(false));
            return doc.RootElement.TryGetProperty("id", out var id) ? id.GetString() : null;
        }
        catch { return null; }
    }

    private static void EnsureLauncherProfiles(string gameDir)
    {
        string path = Path.Combine(gameDir, "launcher_profiles.json");
        if (File.Exists(path))
        {
            try
            {
                using var _ = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
                return;
            }
            catch
            {
                try { File.Move(path, path + ".mcl-backup", true); } catch { }
            }
        }
        File.WriteAllText(path, "{\"profiles\":{}}", new UTF8Encoding(false));
    }

    private async Task RunInstallerAsync(string javaExecutable, string installerJar, string gameDir,
        string loader, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var psi = new ProcessStartInfo
        {
            FileName = javaExecutable,
            WorkingDirectory = gameDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("-jar");
        psi.ArgumentList.Add(installerJar);
        psi.ArgumentList.Add("--installClient");
        psi.ArgumentList.Add(gameDir);
        using var process = new Process { StartInfo = psi };
        if (!process.Start()) throw new InvalidOperationException($"{DisplayName(loader)} 安装器启动失败。");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            throw new InvalidOperationException($"{DisplayName(loader)} 安装器超时或已取消。");
        }
        string output = await stdout.ConfigureAwait(false);
        string error = await stderr.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            string combined = (output + "\n" + error).Trim();
            string tail = combined.Length > 1400 ? combined[^1400..] : combined;
            throw new InvalidOperationException($"{DisplayName(loader)} 安装器失败（退出码 {process.ExitCode}）：\n{tail}");
        }
        _log.Write($"{DisplayName(loader)} 安装器运行完成。");
    }

    private async Task<InstalledVersion> MergeAndWriteProfileAsync(string gameDir, InstalledVersion vanilla,
        string baseVersion, string loader, string loaderVersion, string profileText, string? fixedId,
        CancellationToken ct, Action<string>? stage)
    {
        JsonObject parent;
        JsonObject child;
        try
        {
            parent = JsonNode.Parse(await File.ReadAllTextAsync(vanilla.JsonPath, ct).ConfigureAwait(false))?.AsObject()
                     ?? throw new InvalidDataException("官方原版版本 JSON 无法解析。");
            child = JsonNode.Parse(profileText)?.AsObject()
                    ?? throw new InvalidDataException("加载器版本 JSON 无法解析。");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("加载器版本 JSON 无法解析。", ex);
        }
        string childId = child["id"]?.GetValue<string>() ?? "";
        string id = !string.IsNullOrWhiteSpace(fixedId) ? fixedId! :
            childId.Length > 0 ? childId : $"{loader}-{loaderVersion}-{baseVersion}";
        string mainClass = child["mainClass"]?.GetValue<string>() ?? "";
        if (string.IsNullOrEmpty(mainClass))
            throw new InvalidDataException("加载器版本 JSON 缺少主类。");

        var merged = parent.DeepClone().AsObject();
        merged["id"] = id;
        merged["mainClass"] = mainClass;
        merged["type"] = child["type"]?.GetValue<string>() is { Length: > 0 } type ? type : "release";
        merged.Remove("inheritsFrom");
        merged.Remove("jar");

        var childLibs = new JsonArray();
        var childKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (child["libraries"] is JsonArray childArray)
            foreach (var lib in childArray)
            {
                if (lib is not JsonObject obj) continue;
                string key = LibraryKey(obj["name"]?.GetValue<string>() ?? "");
                if (key.Length > 0 && !childKeys.Add(key)) continue;
                childLibs.Add(obj.DeepClone());
            }
        var libraries = new JsonArray();
        foreach (var lib in childLibs) libraries.Add(lib?.DeepClone());
        if (parent["libraries"] is JsonArray parentArray)
            foreach (var lib in parentArray)
            {
                if (lib is not JsonObject obj) continue;
                if (childKeys.Contains(LibraryKey(obj["name"]?.GetValue<string>() ?? ""))) continue;
                libraries.Add(obj.DeepClone());
            }
        merged["libraries"] = libraries;

        var arguments = new JsonObject();
        foreach (string kind in new[] { "jvm", "game" })
        {
            var mergedArgs = new JsonArray();
            if (parent["arguments"]?[kind] is JsonArray parentArgs)
                foreach (var arg in parentArgs) mergedArgs.Add(arg?.DeepClone());
            if (child["arguments"]?[kind] is JsonArray childArgs)
                foreach (var arg in childArgs) mergedArgs.Add(arg?.DeepClone());
            arguments[kind] = mergedArgs;
        }
        merged["arguments"] = arguments;
        if (child["minecraftArguments"] is JsonValue legacyArgs)
            merged["minecraftArguments"] = legacyArgs.DeepClone();
        if (child["logging"] != null) merged["logging"] = child["logging"]!.DeepClone();

        merged["mclLoader"] = loader;
        merged["mclGameVersion"] = baseVersion;
        merged["mclLoaderVersion"] = loaderVersion;
        merged["mclLoaderSchema"] = 1;

        string targetDir = Path.Combine(gameDir, "versions", MinecraftService.SafeName(id));
        Directory.CreateDirectory(targetDir);
        string targetJson = Path.Combine(targetDir, MinecraftService.SafeName(id) + ".json");
        string targetJar = Path.Combine(targetDir, MinecraftService.SafeName(id) + ".jar");
        await File.WriteAllTextAsync(targetJson, merged.ToJsonString(new JsonSerializerOptions { WriteIndented = false }),
            new UTF8Encoding(false), ct).ConfigureAwait(false);
        if (!File.Exists(targetJar))
            File.Copy(vanilla.JarPath, targetJar, true);
        _log.Write($"已安装 {DisplayName(loader)} Loader {loaderVersion}：{id}。");
        return new InstalledVersion
        {
            Id = id,
            Type = "release",
            Directory = targetDir,
            JsonPath = targetJson,
            JarPath = targetJar,
            GameVersion = baseVersion,
            Loader = loader,
            InstalledAt = DateTime.Now
        };
    }

    private static string LibraryKey(string mavenName)
    {
        string name = mavenName;
        int at = name.IndexOf('@');
        string extension = "";
        if (at >= 0) { extension = name[at..]; name = name[..at]; }
        string[] parts = name.Split(':');
        if (parts.Length < 2) return mavenName;
        string key = parts[0] + ":" + parts[1];
        for (int i = 3; i < parts.Length; i++) key += ":" + parts[i];
        return key + extension;
    }

    private static async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        using var resp = await Net.Shared.GetAsync(url, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
    }

    private static async Task DownloadFileAsync(string url, string target, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using var resp = await Net.Shared.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        string temp = target + ".tmp";
        await using (var stream = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
        await using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            await stream.CopyToAsync(file, 81920, timeout.Token).ConfigureAwait(false);
        }
        File.Move(temp, target, true);
    }
}
