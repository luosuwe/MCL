using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class ModInstallRecord
{
    public string Name { get; set; } = "";
    public List<string> Files { get; set; } = new();
    public DateTime InstalledAt { get; set; }
}

/// <summary>
/// Persists which Modrinth projects are installed in the game directory's
/// mods folder. The metadata lives next to the mods themselves
/// (&lt;gameDir&gt;/mods/.mcl-installed.json).
/// </summary>
public static class ModInstallStore
{
    private sealed class StoreData
    {
        public Dictionary<string, ModInstallRecord> Projects { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    public static string StorePath(string gameDir) =>
        Path.Combine(gameDir, "mods", ".mcl-installed.json");

    public static Dictionary<string, ModInstallRecord> Load(string gameDir)
    {
        var result = new Dictionary<string, ModInstallRecord>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string path = StorePath(gameDir);
            if (!File.Exists(path)) return result;
            var data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(path, Encoding.UTF8));
            if (data?.Projects == null) return result;
            string modsDir = Path.Combine(gameDir, "mods");
            foreach (var kv in data.Projects)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                var existing = kv.Value.Files
                    .Where(f => !string.IsNullOrWhiteSpace(f))
                    .Select(f => Path.GetFileName(f))
                    .Where(f => File.Exists(Path.Combine(modsDir, f)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (existing.Count == 0) continue;
                kv.Value.Files = existing;
                result[kv.Key] = kv.Value;
            }
        }
        catch
        {
            // Corrupted/unreadable metadata simply means no mod is marked installed.
        }
        return result;
    }

    public static HashSet<string> LoadProjectIds(string gameDir)
    {
        return Load(gameDir).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static bool Record(string gameDir, IEnumerable<ModrinthInstallItem> items)
    {
        try
        {
            string modsDir = Path.Combine(gameDir, "mods");
            Directory.CreateDirectory(modsDir);
            var current = Load(gameDir);
            foreach (var group in items
                         .Where(i => !string.IsNullOrWhiteSpace(i.ProjectId) && !string.IsNullOrWhiteSpace(i.FileName))
                         .GroupBy(i => i.ProjectId, StringComparer.OrdinalIgnoreCase))
            {
                var files = group.Select(i => Path.GetFileName(i.FileName))
                    .Where(f => !string.IsNullOrWhiteSpace(f))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (files.Count == 0) continue;
                if (current.TryGetValue(group.Key, out var old))
                {
                    foreach (string oldFile in old.Files)
                    {
                        if (files.Contains(oldFile, StringComparer.OrdinalIgnoreCase)) continue;
                        try { File.Delete(Path.Combine(modsDir, Path.GetFileName(oldFile))); } catch { }
                    }
                }
                current[group.Key] = new ModInstallRecord
                {
                    Name = group.First().ProjectName,
                    Files = files,
                    InstalledAt = DateTime.UtcNow
                };
            }
            string path = StorePath(gameDir);
            string temp = path + ".tmp";
            var data = new StoreData { Projects = current };
            File.WriteAllText(temp, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
            File.Move(temp, path, true);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
