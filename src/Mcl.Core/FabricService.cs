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
        string profileUrl = $"{MetaBase}{Uri.EscapeDataString(baseVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json";
        string profileText = await GetStringAsync(profileUrl, ct).ConfigureAwait(false);
        stage?.Invoke("合并 Fabric 与官方原版启动参数…");

        string parentText = await File.ReadAllTextAsync(vanilla.JsonPath, Encoding.UTF8, ct).ConfigureAwait(false);
        var parent = JsonNode.Parse(parentText)?.AsObject()
                     ?? throw new InvalidDataException("官方版本 JSON 无法解析。");
        var child = JsonNode.Parse(profileText)?.AsObject()
                    ?? throw new InvalidDataException("Fabric 版本 JSON 无法解析。");

        string fabricId = child["id"]?.GetValue<string>() is { Length: > 0 } childId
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

        var libraries = new JsonArray();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddLibraries(child["libraries"] as JsonArray, libraries, seen);
        AddLibraries(parent["libraries"] as JsonArray, libraries, seen);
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

    private static void AddLibraries(JsonArray? source, JsonArray target, HashSet<string> seen)
    {
        if (source == null) return;
        foreach (var item in source)
        {
            if (item is not JsonObject obj) continue;
            string name = obj["name"]?.GetValue<string>() ?? "";
            string key = LibraryKey(name);
            if (key.Length > 0 && !seen.Add(key)) continue;
            target.Add(obj.DeepClone());
        }
    }

    private static string LibraryKey(string mavenName)
    {
        string[] parts = mavenName.Split(':');
        return parts.Length >= 2 ? parts[0] + ":" + parts[1] : mavenName;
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
