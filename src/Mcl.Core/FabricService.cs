using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mcl.Core;

/// <summary>
/// Creates a launchable Fabric client profile from an installed official
/// vanilla version. The profile is merged into a standalone version JSON so
/// the existing launcher/download pipeline can run it directly.
/// </summary>
public sealed class FabricService
{
    private readonly LogHub _log;
    private const string MetaBase = "https://meta.fabricmc.net/v2/versions/loader/";

    public FabricService(LogHub log)
    {
        _log = log;
    }

    public async Task<InstalledVersion> EnsureFabricAsync(string gameDir, InstalledVersion vanilla,
        CancellationToken ct = default, Action<string>? stage = null)
    {
        if (string.Equals(vanilla.Loader, "fabric", StringComparison.OrdinalIgnoreCase))
            return vanilla;
        if (!string.IsNullOrEmpty(vanilla.Loader) && !string.Equals(vanilla.Loader, "vanilla", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("当前目标版本不是官方原版，也不是 Fabric 版本。");
        if (!File.Exists(vanilla.JsonPath) || !File.Exists(vanilla.JarPath))
            throw new FileNotFoundException("官方原版版本文件不完整，请先重新安装该版本。");

        string baseVersion = string.IsNullOrWhiteSpace(vanilla.GameVersion) ? vanilla.Id : vanilla.GameVersion;
        stage?.Invoke($"查询 Fabric Loader（Minecraft {baseVersion}）…");
        string loaderVersion = await GetRecommendedLoaderAsync(baseVersion, ct).ConfigureAwait(false);
        return await BuildFabricVersionAsync(gameDir, vanilla, baseVersion, loaderVersion, null, ct, stage)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Rebuilds a Fabric version created by an older MCL build. The old merge
    /// key dropped platform/classifier libraries (for example LWJGL natives),
    /// causing "Failed to locate library: lwjgl.dll" at launch.
    /// </summary>
    public async Task<InstalledVersion> RepairIfNeededAsync(string gameDir, InstalledVersion fabric,
        CancellationToken ct = default, Action<string>? stage = null)
    {
        if (!string.Equals(fabric.Loader, "fabric", StringComparison.OrdinalIgnoreCase)) return fabric;
        JsonObject root;
        try
        {
            string text = await File.ReadAllTextAsync(fabric.JsonPath, Encoding.UTF8, ct).ConfigureAwait(false);
            root = JsonNode.Parse(text)?.AsObject() ?? throw new InvalidDataException("Fabric 版本 JSON 无法解析。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Write("检查 Fabric 版本库文件失败：" + ex.Message, "WARN");
            return fabric;
        }

        int schema = 0;
        if (root["mclFabricSchema"] is JsonValue schemaNode) schemaNode.TryGetValue(out schema);
        if (schema >= 2) return fabric;

        string baseVersion = root["mclFabricGameVersion"]?.GetValue<string>() ?? "";
        string loaderVersion = root["mclFabricLoader"]?.GetValue<string>() ?? "";
        if (string.IsNullOrWhiteSpace(baseVersion) || string.IsNullOrWhiteSpace(loaderVersion))
        {
            _log.Write($"Fabric 版本 {fabric.Id} 缺少创建信息，无法自动修复。", "WARN");
            return fabric;
        }

        string versionsDir = Path.Combine(gameDir, "versions");
        string parentDir = Path.Combine(versionsDir, MinecraftService.SafeName(baseVersion));
        string parentJson = Path.Combine(parentDir, MinecraftService.SafeName(baseVersion) + ".json");
        string parentJar = Path.Combine(parentDir, MinecraftService.SafeName(baseVersion) + ".jar");
        if (!File.Exists(parentJson) || !File.Exists(parentJar))
            throw new InvalidOperationException(
                $"Fabric 实例 {fabric.Id} 需要官方原版 {baseVersion} 来修复库文件，但找不到该官方版本。请重新安装 Minecraft {baseVersion} 后再启动。");

        var vanilla = new InstalledVersion
        {
            Id = baseVersion,
            Type = "release",
            Directory = parentDir,
            JsonPath = parentJson,
            JarPath = parentJar,
            GameVersion = baseVersion,
            Loader = "vanilla"
        };
        stage?.Invoke("修复 Fabric 实例的原版本地库…");
        var repaired = await BuildFabricVersionAsync(gameDir, vanilla, baseVersion, loaderVersion, fabric.Id, ct, stage)
            .ConfigureAwait(false);
        _log.Write($"已修复 Fabric 版本的本地库列表（补回 LWJGL 等平台库）：{fabric.Id}。");
        return repaired;
    }

    private async Task<InstalledVersion> BuildFabricVersionAsync(string gameDir, InstalledVersion vanilla,
        string baseVersion, string loaderVersion, string? fixedVersionId, CancellationToken ct, Action<string>? stage)
    {
        string profileUrl = $"{MetaBase}{Uri.EscapeDataString(baseVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json";
        string profileText = await GetStringAsync(profileUrl, ct).ConfigureAwait(false);
        stage?.Invoke("合并 Fabric 与官方原版启动参数…");

        string parentText = await File.ReadAllTextAsync(vanilla.JsonPath, Encoding.UTF8, ct).ConfigureAwait(false);
        var parent = JsonNode.Parse(parentText)?.AsObject()
                     ?? throw new InvalidDataException("官方版本 JSON 无法解析。");
        var child = JsonNode.Parse(profileText)?.AsObject()
                    ?? throw new InvalidDataException("Fabric 版本 JSON 无法解析。");

        string fabricId = !string.IsNullOrWhiteSpace(fixedVersionId)
            ? fixedVersionId!
            : child["id"]?.GetValue<string>() is { Length: > 0 } childId
                ? childId
                : $"fabric-loader-{loaderVersion}-{baseVersion}";
        string mainClass = child["mainClass"]?.GetValue<string>() ?? "";
        if (string.IsNullOrEmpty(mainClass))
            throw new InvalidDataException("Fabric 版本 JSON 缺少主类。");

        var merged = parent.DeepClone().AsObject();
        merged["id"] = fabricId;
        merged["mainClass"] = mainClass;
        merged["type"] = "fabric";
        merged.Remove("inheritsFrom");

        var childLibraries = new JsonArray();
        var childKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddLibraries(child["libraries"] as JsonArray, childLibraries, childKeys, dedupeWithinSource: true);
        var libraries = new JsonArray();
        foreach (var lib in childLibraries) libraries.Add(lib?.DeepClone());
        if (parent["libraries"] is JsonArray parentLibraries)
        {
            foreach (var lib in parentLibraries)
            {
                if (lib is not JsonObject parentLib) continue;
                string name = parentLib["name"]?.GetValue<string>() ?? "";
                // Only suppress a parent library when Fabric supplies the same
                // coordinate; keep every parent classifier/native entry.
                if (childKeys.Contains(LibraryKey(name))) continue;
                libraries.Add(parentLib.DeepClone());
            }
        }
        merged["libraries"] = libraries;

        var arguments = new JsonObject();
        foreach (string kind in new[] { "jvm", "game" })
        {
            var mergedArgs = new JsonArray();
            var parentArgs = parent["arguments"]?[kind] as JsonArray;
            var childArgs = child["arguments"]?[kind] as JsonArray;
            if (parentArgs != null)
                foreach (var item in parentArgs) mergedArgs.Add(item?.DeepClone());
            if (childArgs != null)
                foreach (var item in childArgs) mergedArgs.Add(item?.DeepClone());
            arguments[kind] = mergedArgs;
        }
        merged["arguments"] = arguments;
        merged["mclFabricGameVersion"] = baseVersion;
        merged["mclFabricLoader"] = loaderVersion;
        merged["mclFabric"] = true;
        merged["mclFabricSchema"] = 2;

        string versionsDir = Path.Combine(gameDir, "versions");
        string targetDir = Path.Combine(versionsDir, MinecraftService.SafeName(fabricId));
        Directory.CreateDirectory(targetDir);
        string targetJson = Path.Combine(targetDir, MinecraftService.SafeName(fabricId) + ".json");
        string targetJar = Path.Combine(targetDir, MinecraftService.SafeName(fabricId) + ".jar");
        stage?.Invoke("写入 Fabric 版本并复制原版客户端…");
        await File.WriteAllTextAsync(targetJson, merged.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false), ct).ConfigureAwait(false);
        if (!File.Exists(targetJar) || new FileInfo(targetJar).Length != new FileInfo(vanilla.JarPath).Length)
            File.Copy(vanilla.JarPath, targetJar, true);

        _log.Write($"已为 Minecraft {baseVersion} 安装 Fabric Loader {loaderVersion}：{fabricId}。");
        return new InstalledVersion
        {
            Id = fabricId,
            Type = "fabric",
            ReleaseTime = vanilla.ReleaseTime,
            Directory = targetDir,
            JsonPath = targetJson,
            JarPath = targetJar,
            GameVersion = baseVersion,
            Loader = "fabric",
            InstalledAt = DateTime.Now
        };
    }

    private static void AddLibraries(JsonArray? source, JsonArray target, HashSet<string> seen, bool dedupeWithinSource)
    {
        if (source == null) return;
        foreach (var item in source)
        {
            if (item is not JsonObject obj) continue;
            string name = obj["name"]?.GetValue<string>() ?? "";
            string key = LibraryKey(name);
            if (dedupeWithinSource && key.Length > 0 && !seen.Add(key)) continue;
            target.Add(obj.DeepClone());
        }
    }

    private static string LibraryKey(string mavenName)
    {
        string name = mavenName;
        int at = name.IndexOf('@');
        string extension = "";
        if (at >= 0)
        {
            extension = name[at..];
            name = name[..at];
        }
        string[] parts = name.Split(':');
        if (parts.Length < 2) return mavenName;
        string key = parts[0] + ":" + parts[1];
        // Include classifier (4th part) and any further qualifiers so that
        // e.g. org.lwjgl:lwjgl and org.lwjgl:lwjgl:natives-windows coexist.
        for (int i = 3; i < parts.Length; i++) key += ":" + parts[i];
        return key + extension;
    }

    private async Task<string> GetRecommendedLoaderAsync(string baseVersion, CancellationToken ct)
    {
        string url = MetaBase + Uri.EscapeDataString(baseVersion);
        string text;
        try
        {
            text = await GetStringAsync(url, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException($"Fabric 暂不支持 Minecraft {baseVersion}，或无法连接 Fabric 版本服务：{ex.Message}", ex);
        }

        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            throw new InvalidOperationException($"Fabric 暂不支持 Minecraft {baseVersion}。");

        string fallback = "";
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            if (!entry.TryGetProperty("loader", out var loader) || loader.ValueKind != JsonValueKind.Object) continue;
            string version = loader.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() ?? ""
                : "";
            if (string.IsNullOrEmpty(version)) continue;
            if (fallback.Length == 0) fallback = version;
            if (loader.TryGetProperty("stable", out var stable) && stable.ValueKind == JsonValueKind.True)
                return version;
        }
        if (fallback.Length > 0) return fallback;
        throw new InvalidOperationException($"Fabric 暂不支持 Minecraft {baseVersion}。");
    }

    private static async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        using var resp = await Net.Shared.GetAsync(url, timeout.Token).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("Fabric 版本服务没有该 Minecraft 版本的记录。");
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
    }
}
