using System.Collections.Concurrent;
using Mcl.Core;

namespace Mcl.App;

/// <summary>
/// Modrinth icons are often WebP, which GDI+ cannot decode. Modrinth also
/// exposes every project icon as a PNG at /data/{projectId}/icon.png, so use
/// that canonical URL, cache decoded images in memory and on disk.
/// </summary>
internal static class ModIconCache
{
    private static readonly ConcurrentDictionary<string, Image> Memory = new(StringComparer.OrdinalIgnoreCase);
    private static string CacheDirectory = Path.Combine(AppPaths.CacheDirectory, "modrinth-icons");

    public static void Configure(string gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory)) return;
        try
        {
            CacheDirectory = Path.Combine(Path.GetFullPath(gameDirectory), ".mcl", "cache", "modrinth-icons");
        }
        catch
        {
            CacheDirectory = Path.Combine(AppPaths.CacheDirectory, "modrinth-icons");
        }
    }

    public static string IconUrl(string projectId)
    {
        return $"https://cdn.modrinth.com/data/{Uri.EscapeDataString(projectId)}/icon.png";
    }

    public static Image? GetCached(string projectId)
    {
        if (string.IsNullOrEmpty(projectId)) return null;
        if (Memory.TryGetValue(projectId, out var image)) return image;
        try
        {
            string path = CachePath(projectId);
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var source = Image.FromStream(fs);
            var copy = new Bitmap(source);
            Memory[projectId] = copy;
            return copy;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<Image?> GetAsync(string projectId, CancellationToken ct = default)
    {
        var cached = GetCached(projectId);
        if (cached != null) return cached;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(18));
            byte[] bytes = await Net.Shared.GetByteArrayAsync(IconUrl(projectId), timeout.Token).ConfigureAwait(false);
            using var ms = new MemoryStream(bytes);
            using var source = Image.FromStream(ms);
            var copy = new Bitmap(source);
            try
            {
                Directory.CreateDirectory(CacheDirectory);
                string path = CachePath(projectId);
                string temp = path + ".tmp";
                await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
                File.Move(temp, path, true);
            }
            catch
            {
                // Memory cache still works if the disk write fails.
            }
            Memory[projectId] = copy;
            return copy;
        }
        catch
        {
            return null;
        }
    }

    private static string CachePath(string projectId)
    {
        var safe = new string(projectId.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        if (safe.Length == 0) safe = "icon";
        return Path.Combine(CacheDirectory, safe + ".png");
    }
}
