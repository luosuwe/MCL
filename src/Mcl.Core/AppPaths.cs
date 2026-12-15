using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public static class AppPaths
{
    private static readonly Lazy<string> DefaultGame = new(ResolveDefaultGameDirectory);

    public static string BaseDirectory { get; } = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static string AppDataDirectory { get; } = ResolveWritableDirectory(
        CombineIfRooted(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MCL"),
        Path.Combine(BaseDirectory, "data"));
    public static string LocalDataDirectory { get; } = ResolveWritableDirectory(
        CombineIfRooted(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCL"),
        Path.Combine(BaseDirectory, "data", "local"));
    public static string ConfigPath => Path.Combine(AppDataDirectory, "config.json");
    public static string LogsDirectory { get; } = EnsureDirectory(Path.Combine(AppDataDirectory, "logs"));
    public static string CacheDirectory { get; } = EnsureDirectory(Path.Combine(LocalDataDirectory, "cache"));
    public static string RuntimeDirectory { get; } = EnsureDirectory(Path.Combine(LocalDataDirectory, "runtime"));
    public static string VersionsCacheDirectory { get; } = EnsureDirectory(Path.Combine(CacheDirectory, "versions"));
    public static string DefaultGameDirectory => DefaultGame.Value;

    private static string EnsureDirectory(string path)
    {
        try { Directory.CreateDirectory(path); } catch { }
        return path;
    }

    private static string ResolveWritableDirectory(string preferred, string fallback)
    {
        fallback = Path.GetFullPath(fallback);
        foreach (string candidate in new[] { preferred, fallback })
        {
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".mcl-write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllBytes(probe, Array.Empty<byte>());
                File.Delete(probe);
                return Path.GetFullPath(candidate);
            }
            catch
            {
                // Try the next location.
            }
        }
        return fallback;
    }

    private static string CombineIfRooted(string basePath, string child)
    {
        return !string.IsNullOrWhiteSpace(basePath) && Path.IsPathRooted(basePath)
            ? Path.Combine(basePath, child)
            : "";
    }

    private static string ResolveDefaultGameDirectory()
    {
        // PCL-style portable layout: prefer a .minecraft folder next to the executable.
        try
        {
            Directory.CreateDirectory(BaseDirectory);
            string probe = Path.Combine(BaseDirectory, ".mcl-write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, Array.Empty<byte>());
            File.Delete(probe);
            return Path.Combine(BaseDirectory, ".minecraft");
        }
        catch
        {
            return Path.Combine(AppDataDirectory, "minecraft");
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static AppConfig LoadConfig(LogHub? log = null)
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8), JsonOptions);
                if (cfg != null)
                {
                    cfg.Normalize();
                    return cfg;
                }
            }
        }
        catch (Exception ex)
        {
            log?.Write("读取配置失败，已使用默认配置：" + ex.Message, "WARN");
        }

        var fallback = AppConfig.CreateDefault();
        fallback.Normalize();
        return fallback;
    }

    public static void SaveConfig(AppConfig config)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            string temp = ConfigPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(config, JsonOptions), new UTF8Encoding(false));
            File.Move(temp, ConfigPath, true);
        }
        catch
        {
            // Configuration persistence is best-effort; don't interrupt gameplay.
        }
    }
}
