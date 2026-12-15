using System.Text.Json.Serialization;

namespace Mcl.Core;

public sealed class LatestInfo
{
    public string Release { get; set; } = "";
    public string Snapshot { get; set; } = "";
}

public sealed class VersionEntry
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Url { get; set; } = "";
    public string Time { get; set; } = "";
    public string ReleaseTime { get; set; } = "";
    public string Sha1 { get; set; } = "";
    public int ComplianceLevel { get; set; }

    [JsonIgnore]
    public DateTime ReleaseDate =>
        DateTimeOffset.TryParse(ReleaseTime, out var d) ? d.LocalDateTime : DateTime.MinValue;
}

public sealed class VersionManifest
{
    public LatestInfo Latest { get; set; } = new();
    public List<VersionEntry> Versions { get; set; } = new();
}

public sealed class DownloadItem
{
    public string Url { get; set; } = "";
    public string Sha1 { get; set; } = "";
    public long Size { get; set; }
    public string Destination { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public readonly record struct DownloadProgress(
    long TotalBytes,
    long DoneBytes,
    int FilesTotal,
    int FilesDone,
    string CurrentFile)
{
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)DoneBytes / TotalBytes, 0, 1);
}

public sealed class InstalledVersion
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string ReleaseTime { get; set; } = "";
    public string Directory { get; set; } = "";
    public string JsonPath { get; set; } = "";
    public string JarPath { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string Loader { get; set; } = "";
    public DateTime InstalledAt { get; set; }

    [JsonIgnore]
    public DateTime ReleaseDate =>
        DateTimeOffset.TryParse(ReleaseTime, out var d) ? d.LocalDateTime : DateTime.MinValue;
}

public sealed class AppConfig
{
    public string GameDirectory { get; set; } = "";
    public string ModsDirectory { get; set; } = "";
    public string Username { get; set; } = "Player";
    public int MemoryMB { get; set; } = 0;
    public bool UseOfficialJava { get; set; } = true;
    public string CustomJavaPath { get; set; } = "";
    public int DownloadThreads { get; set; } = 16;
    public string LastVersion { get; set; } = "";
    public string LanguageCode { get; set; } = "zh_cn";

    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            GameDirectory = AppPaths.DefaultGameDirectory,
            Username = "Player",
            MemoryMB = DefaultMemoryMB(),
            UseOfficialJava = true,
            DownloadThreads = 16,
            LanguageCode = "zh_cn"
        };
    }

    public static int DefaultMemoryMB()
    {
        long system = SystemInfo.TotalPhysicalMemoryMB;
        int value = system >= 12288 ? 4096 : system >= 6144 ? 2048 : 1024;
        return Math.Max(512, Math.Min(value, MaxMemoryMB(system)));
    }

    public static int MaxMemoryMB(long systemMB = 0)
    {
        if (systemMB <= 0) systemMB = SystemInfo.TotalPhysicalMemoryMB;
        long usable = systemMB - 1024;
        if (usable < 1024) usable = 1024;
        return (int)(usable / 256 * 256);
    }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(GameDirectory))
            GameDirectory = AppPaths.DefaultGameDirectory;
        GameDirectory = Path.GetFullPath(GameDirectory);
        ModsDirectory ??= "";
        if (!string.IsNullOrWhiteSpace(ModsDirectory))
            ModsDirectory = Path.GetFullPath(ModsDirectory);
        if (string.IsNullOrWhiteSpace(Username))
            Username = "Player";
        Username = Username.Trim();
        if (Username.Length > 16) Username = Username[..16];

        int max = MaxMemoryMB();
        if (MemoryMB <= 0) MemoryMB = DefaultMemoryMB();
        MemoryMB = Math.Clamp(MemoryMB / 256 * 256, 512, max);
        DownloadThreads = Math.Clamp(DownloadThreads, 1, 64);
        CustomJavaPath ??= "";
        LastVersion ??= "";
        LanguageCode = GameLanguages.Find(LanguageCode).Id;
    }
}

public sealed class JavaRuntimeInfo
{
    public string Component { get; set; } = "";
    public string VersionName { get; set; } = "";
    public string JavaExecutable { get; set; } = "";
    public string JavawExecutable { get; set; } = "";
    public string RuntimeDirectory { get; set; } = "";
    public int MajorVersion { get; set; }
}

public sealed class LaunchPlan
{
    public System.Diagnostics.ProcessStartInfo StartInfo { get; set; } = new();
    public List<string> Arguments { get; set; } = new();
    public string VersionId { get; set; } = "";
    public string JavaExecutable { get; set; } = "";
    public string ArgumentDisplay { get; set; } = "";
}

/// <summary>Identity used for one launch: either an offline name or a Microsoft session.</summary>
public sealed class LaunchAccount
{
    public string Username { get; set; } = "";
    public string Uuid { get; set; } = "";
    public string AccessToken { get; set; } = "0";
    public string UserType { get; set; } = "legacy";
    public string Xuid { get; set; } = "0";
    public string ClientId { get; set; } = "0";
    public string UserProperties { get; set; } = "{}";
    public bool Online { get; set; }
    public string AuthlibAgentPath { get; set; } = "";
    public string AuthServerUrl { get; set; } = "";
}
