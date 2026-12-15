using System.Text.Json;

namespace Mcl.Core;

public sealed class LibraryArtifact
{
    public string Url { get; set; } = "";
    public string Sha1 { get; set; } = "";
    public long Size { get; set; }
    public string RelativePath { get; set; } = "";
}

public sealed class LibraryDef
{
    public string Name { get; set; } = "";
    public JsonElement? Rules { get; set; }
    public LibraryArtifact? Artifact { get; set; }
    public Dictionary<string, LibraryArtifact> Classifiers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Natives { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> ExtractExclude { get; set; } = new();
}

public sealed class VersionDetails
{
    public string RawJson { get; set; } = "";
    public JsonElement Root { get; set; }
    public string Id { get; set; } = "";
    public string Type { get; set; } = "release";
    public string MainClass { get; set; } = "";
    public string Assets { get; set; } = "";
    public string MinecraftArguments { get; set; } = "";
    public string? InheritsFrom { get; set; }

    public string? AssetIndexId { get; set; }
    public string? AssetIndexUrl { get; set; }
    public string? AssetIndexSha1 { get; set; }
    public long AssetIndexSize { get; set; }

    public string? ClientUrl { get; set; }
    public string? ClientSha1 { get; set; }
    public long ClientSize { get; set; }

    public string JavaComponent { get; set; } = "";
    public int JavaMajor { get; set; }

    public string? LoggingConfigId { get; set; }
    public string? LoggingConfigUrl { get; set; }
    public string? LoggingConfigSha1 { get; set; }
    public long LoggingConfigSize { get; set; }

    public bool HasModernArguments { get; set; }
    public JsonElement JvmArgs { get; set; }
    public JsonElement GameArgs { get; set; }
    public List<LibraryDef> Libraries { get; set; } = new();

    public string EffectiveAssetIndexId => !string.IsNullOrWhiteSpace(AssetIndexId) ? AssetIndexId! : Assets;

    public static VersionDetails Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement.Clone();
        var v = new VersionDetails
        {
            RawJson = json,
            Root = root,
            Id = GetString(root, "id") ?? "",
            Type = GetString(root, "type") ?? "release",
            MainClass = GetString(root, "mainClass") ?? "",
            Assets = GetString(root, "assets") ?? "",
            MinecraftArguments = GetString(root, "minecraftArguments") ?? "",
            InheritsFrom = GetString(root, "inheritsFrom")
        };

        if (root.TryGetProperty("assetIndex", out var ai) && ai.ValueKind == JsonValueKind.Object)
        {
            v.AssetIndexId = GetString(ai, "id");
            v.AssetIndexUrl = GetString(ai, "url");
            v.AssetIndexSha1 = GetString(ai, "sha1");
            v.AssetIndexSize = GetLong(ai, "size");
        }

        if (root.TryGetProperty("downloads", out var downloads) && downloads.ValueKind == JsonValueKind.Object &&
            downloads.TryGetProperty("client", out var client) && client.ValueKind == JsonValueKind.Object)
        {
            v.ClientUrl = GetString(client, "url");
            v.ClientSha1 = GetString(client, "sha1");
            v.ClientSize = GetLong(client, "size");
        }

        if (root.TryGetProperty("javaVersion", out var java) && java.ValueKind == JsonValueKind.Object)
        {
            v.JavaComponent = GetString(java, "component") ?? "";
            v.JavaMajor = (int)GetLong(java, "majorVersion");
        }
        if (v.JavaMajor == 0 && !string.IsNullOrEmpty(v.JavaComponent))
            v.JavaMajor = JavaRuntimeService.MajorForComponent(v.JavaComponent);

        if (root.TryGetProperty("logging", out var logging) && logging.ValueKind == JsonValueKind.Object &&
            logging.TryGetProperty("client", out var logClient) && logClient.ValueKind == JsonValueKind.Object &&
            logClient.TryGetProperty("file", out var logFile) && logFile.ValueKind == JsonValueKind.Object)
        {
            v.LoggingConfigId = GetString(logFile, "id");
            v.LoggingConfigUrl = GetString(logFile, "url");
            v.LoggingConfigSha1 = GetString(logFile, "sha1");
            v.LoggingConfigSize = GetLong(logFile, "size");
        }

        if (root.TryGetProperty("arguments", out var arguments) && arguments.ValueKind == JsonValueKind.Object)
        {
            if (arguments.TryGetProperty("game", out var game) && game.ValueKind == JsonValueKind.Array)
            {
                v.GameArgs = game.Clone();
                v.HasModernArguments = true;
            }
            if (arguments.TryGetProperty("jvm", out var jvm) && jvm.ValueKind == JsonValueKind.Array)
            {
                v.JvmArgs = jvm.Clone();
                v.HasModernArguments = true;
            }
        }

        if (root.TryGetProperty("libraries", out var libraries) && libraries.ValueKind == JsonValueKind.Array)
        {
            foreach (var lib in libraries.EnumerateArray())
            {
                if (lib.ValueKind != JsonValueKind.Object) continue;
                v.Libraries.Add(ParseLibrary(lib));
            }
        }

        return v;
    }

    private static LibraryDef ParseLibrary(JsonElement lib)
    {
        var result = new LibraryDef { Name = GetString(lib, "name") ?? "" };
        if (lib.TryGetProperty("rules", out var rules) && rules.ValueKind == JsonValueKind.Array)
            result.Rules = rules.Clone();

        string baseUrl = GetString(lib, "url") ?? "https://libraries.minecraft.net/";
        if (!baseUrl.EndsWith('/')) baseUrl += "/";

        JsonElement downloads = default;
        bool hasDownloads = lib.TryGetProperty("downloads", out downloads) && downloads.ValueKind == JsonValueKind.Object;
        bool hasClassifiers = false;
        JsonElement classifiers = default;
        if (hasDownloads && downloads.TryGetProperty("classifiers", out classifiers) && classifiers.ValueKind == JsonValueKind.Object)
            hasClassifiers = true;
        else if (lib.TryGetProperty("classifiers", out classifiers) && classifiers.ValueKind == JsonValueKind.Object)
            hasClassifiers = true;
        else
            hasClassifiers = false;

        if (lib.TryGetProperty("natives", out var natives) && natives.ValueKind == JsonValueKind.Object)
        {
            foreach (var n in natives.EnumerateObject())
            {
                if (n.Value.ValueKind == JsonValueKind.String)
                    result.Natives[n.Name] = n.Value.GetString() ?? "";
            }
        }

        if (hasDownloads && downloads.TryGetProperty("artifact", out var artifact) && artifact.ValueKind == JsonValueKind.Object)
        {
            result.Artifact = ParseArtifact(artifact, result.Name, "", baseUrl);
        }
        else if (!hasClassifiers && result.Natives.Count == 0 && !string.IsNullOrEmpty(result.Name))
        {
            // Legacy library entries: name + url, with no downloads block.
            string rel = MavenPath(result.Name, "");
            result.Artifact = new LibraryArtifact
            {
                Url = baseUrl + rel,
                RelativePath = rel
            };
        }

        if (hasClassifiers)
        {
            foreach (var c in classifiers.EnumerateObject())
            {
                if (c.Value.ValueKind != JsonValueKind.Object) continue;
                var art = ParseArtifact(c.Value, result.Name, c.Name, baseUrl);
                if (art != null) result.Classifiers[c.Name] = art;
            }
        }

        if (lib.TryGetProperty("extract", out var extract) && extract.ValueKind == JsonValueKind.Object &&
            extract.TryGetProperty("exclude", out var exclude) && exclude.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in exclude.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.String)
                    result.ExtractExclude.Add(e.GetString() ?? "");
            }
        }
        return result;
    }

    private static LibraryArtifact? ParseArtifact(JsonElement artifact, string libraryName, string classifier, string baseUrl)
    {
        if (artifact.ValueKind != JsonValueKind.Object) return null;
        string rel = GetString(artifact, "path") ?? MavenPath(libraryName, classifier);
        string url = GetString(artifact, "url") ?? "";
        if (string.IsNullOrEmpty(url))
            url = baseUrl + rel.Replace('\\', '/');
        return new LibraryArtifact
        {
            Url = url,
            Sha1 = GetString(artifact, "sha1") ?? "",
            Size = GetLong(artifact, "size"),
            RelativePath = rel.Replace('\\', '/')
        };
    }

    public static string MavenPath(string name, string classifier)
    {
        string ext = "jar";
        int at = name.LastIndexOf('@');
        if (at >= 0)
        {
            ext = name[(at + 1)..];
            name = name[..at];
        }
        string[] parts = name.Split(':');
        if (parts.Length < 3)
            return name.Replace(':', '/') + "." + ext;
        string group = parts[0].Replace('.', '/');
        string artifact = parts[1];
        string version = parts[2];
        if (string.IsNullOrEmpty(classifier) && parts.Length > 3) classifier = parts[3];
        if (parts.Length > 4) ext = parts[4];
        string file = artifact + "-" + version + (string.IsNullOrEmpty(classifier) ? "" : "-" + classifier) + "." + ext;
        return $"{group}/{artifact}/{version}/{file}";
    }

    internal static string? GetString(JsonElement obj, string name)
    {
        return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    internal static long GetLong(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long l)) return l;
        return 0;
    }
}

public sealed class AssetObject
{
    public string Hash { get; set; } = "";
    public long Size { get; set; }
}

public sealed class AssetIndexData
{
    public bool Virtual { get; set; }
    public bool MapToResources { get; set; }
    public Dictionary<string, AssetObject> Objects { get; set; } = new(StringComparer.Ordinal);

    public static AssetIndexData Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var data = new AssetIndexData();
        if (root.TryGetProperty("virtual", out var virt) && virt.ValueKind == JsonValueKind.True) data.Virtual = true;
        if (root.TryGetProperty("map_to_resources", out var map) && map.ValueKind == JsonValueKind.True) data.MapToResources = true;
        if (root.TryGetProperty("objects", out var objects) && objects.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in objects.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                string hash = VersionDetails.GetString(prop.Value, "hash") ?? "";
                long size = VersionDetails.GetLong(prop.Value, "size");
                if (hash.Length >= 2)
                    data.Objects[prop.Name] = new AssetObject { Hash = hash, Size = size };
            }
        }
        return data;
    }
}
