using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mcl.Core;

/// <summary>
/// When a mod is force-installed outside its declared Minecraft version range,
/// widen the version constraint in its loader metadata so the loader can try
/// to load it. The original jar is replaced atomically; the caller logs the
/// override. Code-level API mismatches can still prevent the mod from working.
/// </summary>
internal static class ModCompatibilityPatch
{
    public static bool AllowGameVersion(string jarPath, string loader, string gameVersion)
    {
        string temp = jarPath + ".mcl-patch-" + Guid.NewGuid().ToString("N");
        bool changed = false;
        try
        {
            using (var input = ZipFile.OpenRead(jarPath))
            using (var output = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var entry in input.Entries)
                {
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        output.CreateEntry(entry.FullName);
                        continue;
                    }
                    var targetEntry = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                    using var source = entry.Open();
                    using var destination = targetEntry.Open();
                    if (string.Equals(entry.FullName, "fabric.mod.json", StringComparison.OrdinalIgnoreCase) &&
                        loader is "fabric" or "quilt")
                    {
                        string text = ReadAll(source);
                        string patched = PatchFabricJson(text);
                        destination.Write(Encoding.UTF8.GetBytes(patched));
                        changed |= !string.Equals(text, patched, StringComparison.Ordinal);
                    }
                    else if (string.Equals(entry.FullName, "quilt.mod.json", StringComparison.OrdinalIgnoreCase) &&
                             loader == "quilt")
                    {
                        string text = ReadAll(source);
                        string patched = PatchQuiltJson(text);
                        destination.Write(Encoding.UTF8.GetBytes(patched));
                        changed |= !string.Equals(text, patched, StringComparison.Ordinal);
                    }
                    else if (loader is "forge" or "neoforge" &&
                             (string.Equals(entry.FullName, "META-INF/mods.toml", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(entry.FullName, "META-INF/neoforge.mods.toml", StringComparison.OrdinalIgnoreCase)))
                    {
                        string text = ReadAll(source);
                        string patched = PatchToml(text);
                        destination.Write(Encoding.UTF8.GetBytes(patched));
                        changed |= !string.Equals(text, patched, StringComparison.Ordinal);
                    }
                    else
                    {
                        source.CopyTo(destination);
                    }
                }
            }
            if (changed) File.Move(temp, jarPath, true);
            else try { File.Delete(temp); } catch { }
            return changed;
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    private static string ReadAll(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, true);
        return reader.ReadToEnd();
    }

    private static string PatchFabricJson(string text)
    {
        var root = JsonNode.Parse(text)?.AsObject();
        if (root == null) return text;
        if (root["depends"] is not JsonObject depends)
        {
            depends = new JsonObject();
            root["depends"] = depends;
        }
        depends["minecraft"] = "*";
        return root.ToJsonString();
    }

    private static string PatchQuiltJson(string text)
    {
        var root = JsonNode.Parse(text)?.AsObject();
        if (root == null) return text;
        if (root["quilt_loader"] is not JsonObject quilt) return text;
        if (quilt["depends"] is not JsonArray depends)
        {
            depends = new JsonArray();
            quilt["depends"] = depends;
        }
        bool found = false;
        foreach (var item in depends)
        {
            if (item is JsonObject dependency &&
                string.Equals(dependency["id"]?.GetValue<string>(), "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                dependency["versions"] = "*";
                found = true;
            }
        }
        if (!found)
            depends.Add(new JsonObject { ["id"] = "minecraft", ["versions"] = "*" });
        return root.ToJsonString();
    }

    private static string PatchToml(string text)
    {
        // Covers the standard [[dependencies.<modid>]] blocks used by Forge and
        // NeoForge. Version checks are widened to accept any release.
        var pattern = new Regex(
            "(?s)(\\[\\[dependencies\\.[^\\]\\r\\n]+\\]\\].*?modId\\s*=\\s*\"minecraft\".*?versionRange\\s*=\\s*\")[^\"]*(\")",
            RegexOptions.IgnoreCase);
        return pattern.Replace(text, "$1[1.0,)$2");
    }
}
