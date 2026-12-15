using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed class ModInstallRecord
{
    public string Name { get; set; } = "";
    public List<string> Files { get; set; } = new();
    public DateTime InstalledAt { get; set; }
}

public sealed class ModUninstallResult
{
    public List<string> RemovedFiles { get; set; } = new();
    public List<string> RemainingFiles { get; set; } = new();
}

public sealed class ModUninstallProgress
{
    public string CurrentFile { get; set; } = "";
    public int FilesDone { get; set; }
    public int FilesTotal { get; set; }
}

/// <summary>
/// Persists which Modrinth projects are installed in a mods folder. The
/// metadata lives next to the mods themselves (&lt;modsDir&gt;/.mcl-installed.json).
/// </summary>
public static class ModInstallStore
{
    private sealed class StoreData
    {
        public Dictionary<string, ModInstallRecord> Projects { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    public static string StorePath(string modsDir) =>
        Path.Combine(modsDir, ".mcl-installed.json");

    public static Dictionary<string, ModInstallRecord> Load(string modsDir)
    {
        var result = new Dictionary<string, ModInstallRecord>(StringComparer.OrdinalIgnoreCase);
        try
        {
            string path = StorePath(modsDir);
            if (!File.Exists(path)) return result;
            var data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(path, Encoding.UTF8));
            if (data?.Projects == null) return result;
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

    public static HashSet<string> LoadProjectIds(string modsDir)
    {
        return Load(modsDir).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static bool Record(string modsDir, IEnumerable<ModrinthInstallItem> items)
    {
        try
        {
            Directory.CreateDirectory(modsDir);
            var current = Load(modsDir);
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
            return Save(modsDir, current);
        }
        catch
        {
            return false;
        }
    }

    public static ModUninstallResult Uninstall(string modsDir, string projectId,
        IProgress<ModUninstallProgress>? progress = null)
    {
        var result = new ModUninstallResult();
        try
        {
            var current = Load(modsDir);
            if (!current.TryGetValue(projectId, out var record)) return result;
            var remaining = new List<string>();
            int total = record.Files.Count;
            int done = 0;
            foreach (string file in record.Files)
            {
                progress?.Report(new ModUninstallProgress
                {
                    CurrentFile = Path.GetFileName(file),
                    FilesDone = done,
                    FilesTotal = total
                });
                string path = Path.Combine(modsDir, Path.GetFileName(file));
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        result.RemovedFiles.Add(file);
                    }
                }
                catch
                {
                    remaining.Add(file);
                }
                done++;
                progress?.Report(new ModUninstallProgress
                {
                    CurrentFile = Path.GetFileName(file),
                    FilesDone = done,
                    FilesTotal = total
                });
            }
            if (remaining.Count > 0)
            {
                record.Files = remaining;
                current[projectId] = record;
            }
            else
            {
                current.Remove(projectId);
            }
            Save(modsDir, current);
            result.RemainingFiles = remaining;
        }
        catch
        {
            // The caller reports whatever could not be removed.
        }
        return result;
    }

    private static bool Save(string modsDir, Dictionary<string, ModInstallRecord> projects)
    {
        try
        {
            string path = StorePath(modsDir);
            string temp = path + ".tmp";
            var data = new StoreData { Projects = projects };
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
