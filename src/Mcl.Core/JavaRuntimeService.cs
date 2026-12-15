using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mcl.Core;

/// <summary>Downloads and manages the official Mojang Java runtimes shipped through the launcher's runtime manifest.</summary>
public sealed class JavaRuntimeService
{
    public const string RuntimeAllUrl = "https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";

    private readonly LogHub _log;
    private readonly string _allCachePath = Path.Combine(AppPaths.CacheDirectory, "java_runtime_all.json");

    public JavaRuntimeService(LogHub log)
    {
        _log = log;
    }

    public static int MajorForComponent(string? component)
    {
        return (component ?? "").ToLowerInvariant() switch
        {
            "jre-legacy" => 8,
            "java-runtime-alpha" => 16,
            "java-runtime-beta" or "java-runtime-gamma" or "java-runtime-gamma-snapshot" => 17,
            "java-runtime-delta" => 21,
            "java-runtime-epsilon" => 25,
            _ => 0
        };
    }

    private static string DefaultComponentForMajor(int major)
    {
        return major switch
        {
            <= 8 => "jre-legacy",
            16 => "java-runtime-alpha",
            17 => "java-runtime-gamma",
            21 => "java-runtime-delta",
            25 => "java-runtime-epsilon",
            _ => ""
        };
    }

    private async Task<byte[]> GetAllJsonAsync(CancellationToken ct)
    {
        if (File.Exists(_allCachePath))
        {
            try
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_allCachePath) < TimeSpan.FromHours(6))
                    return await File.ReadAllBytesAsync(_allCachePath, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }
        try
        {
            byte[] bytes = await Net.FetchBytesAsync(RuntimeAllUrl, null, _log, "Java 运行时目录", ct, 3).ConfigureAwait(false);
            MinecraftService.WriteFileAtomic(_allCachePath, bytes);
            return bytes;
        }
        catch when (File.Exists(_allCachePath))
        {
            _log.Write("无法连接 Mojang，使用缓存的 Java 运行时目录。", "WARN");
            return await File.ReadAllBytesAsync(_allCachePath, ct).ConfigureAwait(false);
        }
    }

    private static string SelectPlatform(JsonElement allRoot)
    {
        var candidates = new List<string>();
        if (RuntimeInformation.ProcessArchitecture == Architecture.X86)
        {
            candidates.Add("windows-x86");
        }
        else if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            candidates.Add("windows-arm64");
            candidates.Add("windows-x64");
        }
        else
        {
            candidates.Add("windows-x64");
        }
        candidates.Add("windows-x64");
        foreach (string candidate in candidates)
        {
            if (allRoot.TryGetProperty(candidate, out var el) && el.ValueKind == JsonValueKind.Object)
                return candidate;
        }
        throw new InvalidDataException("官方 Java 运行时清单中没有适用于当前 Windows 平台的条目。");
    }

    private static bool TryResolveEntry(JsonElement platformEl, string component, out string versionName,
        out string manifestUrl, out string manifestSha1)
    {
        versionName = "";
        manifestUrl = "";
        manifestSha1 = "";
        if (!platformEl.TryGetProperty(component, out var list) || list.ValueKind != JsonValueKind.Array)
            return false;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!item.TryGetProperty("manifest", out var manifest) || manifest.ValueKind != JsonValueKind.Object) continue;
            string? url = VersionDetails.GetString(manifest, "url");
            if (string.IsNullOrWhiteSpace(url)) continue;
            manifestUrl = url;
            manifestSha1 = VersionDetails.GetString(manifest, "sha1") ?? "";
            if (item.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.Object)
                versionName = VersionDetails.GetString(ver, "name") ?? "";
            return true;
        }
        return false;
    }

    private static string FindComponentByMajor(JsonElement platformEl, int major)
    {
        string? fallback = null;
        foreach (var prop in platformEl.EnumerateObject())
        {
            if (!TryResolveEntry(platformEl, prop.Name, out string versionName, out _, out _)) continue;
            if (ParseMajorFromName(versionName) != major) continue;
            if (!prop.Name.Contains("snapshot", StringComparison.OrdinalIgnoreCase)) return prop.Name;
            fallback ??= prop.Name;
        }
        return fallback ?? "";
    }

    /// <summary>Ensures the Java runtime required by the version exists locally.</summary>
    public async Task<JavaRuntimeInfo> EnsureAsync(VersionDetails version, int threads,
        IProgress<DownloadProgress>? progress, Action<string>? stage, CancellationToken ct)
    {
        int wantedMajor = version.JavaMajor;
        string component = version.JavaComponent;
        if (wantedMajor <= 0) wantedMajor = MajorForComponent(component);
        if (wantedMajor <= 0 && string.IsNullOrEmpty(component)) wantedMajor = 8;
        if (string.IsNullOrEmpty(component)) component = DefaultComponentForMajor(wantedMajor);

        byte[] allBytes = await GetAllJsonAsync(ct).ConfigureAwait(false);
        using var allDoc = JsonDocument.Parse(allBytes);
        string platform = SelectPlatform(allDoc.RootElement);
        var platformEl = allDoc.RootElement.GetProperty(platform);

        if (!TryResolveEntry(platformEl, component, out string versionName, out string manifestUrl, out string manifestSha1))
        {
            string byMajor = FindComponentByMajor(platformEl, wantedMajor);
            if (string.IsNullOrEmpty(byMajor) || !TryResolveEntry(platformEl, byMajor, out versionName, out manifestUrl, out manifestSha1))
                throw new InvalidOperationException($"未找到适用于 Minecraft 版本所需的 Java {wantedMajor} 官方运行时（组件 {component}）。");
            _log.Write($"组件 {component} 不在官方目录中，已改用 {byMajor}（Java {wantedMajor}）。", "WARN");
            component = byMajor;
        }

        string runtimeRoot = Path.Combine(AppPaths.RuntimeDirectory, component, platform);
        string markerPath = Path.Combine(runtimeRoot, ".mcl-java.json");
        string javawPath = Path.Combine(runtimeRoot, "bin", "javaw.exe");
        string javaPath = Path.Combine(runtimeRoot, "bin", "java.exe");
        if (File.Exists(markerPath) && File.Exists(javawPath))
        {
            try
            {
                using var markerDoc = JsonDocument.Parse(await File.ReadAllTextAsync(markerPath, Encoding.UTF8, ct).ConfigureAwait(false));
                string? markerSha = VersionDetails.GetString(markerDoc.RootElement, "manifestSha1");
                if (string.Equals(markerSha, manifestSha1, StringComparison.OrdinalIgnoreCase))
                {
                    return new JavaRuntimeInfo
                    {
                        Component = component,
                        VersionName = versionName,
                        JavaExecutable = javawPath,
                        JavawExecutable = javawPath,
                        RuntimeDirectory = runtimeRoot,
                        MajorVersion = wantedMajor > 0 ? wantedMajor : ParseMajorFromName(versionName)
                    };
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        _log.Write($"准备官方 Java 运行时：{component} / {platform}（{versionName}）");
        byte[] manifestBytes = await Net.FetchBytesAsync(manifestUrl, manifestSha1, _log,
            $"{component} 运行时清单", ct, 3).ConfigureAwait(false);

        var tasks = new List<DownloadItem>();
        using (var manifestDoc = JsonDocument.Parse(manifestBytes))
        {
            if (!manifestDoc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Java 运行时清单缺少 files 字段。");

            foreach (var prop in files.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                string type = VersionDetails.GetString(prop.Value, "type") ?? "file";
                string target = MinecraftService.SafeCombine(runtimeRoot, prop.Name);
                if (type == "directory")
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                if (type == "link")
                {
                    _log.Write($"跳过运行时链接条目：{prop.Name}", "WARN");
                    continue;
                }
                if (!prop.Value.TryGetProperty("downloads", out var downloads) ||
                    !downloads.TryGetProperty("raw", out var raw) || raw.ValueKind != JsonValueKind.Object)
                    continue;
                string? url = VersionDetails.GetString(raw, "url");
                if (string.IsNullOrWhiteSpace(url)) continue;
                tasks.Add(new DownloadItem
                {
                    Url = url,
                    Sha1 = VersionDetails.GetString(raw, "sha1") ?? "",
                    Size = VersionDetails.GetLong(raw, "size"),
                    Destination = target,
                    DisplayName = "Java " + prop.Name
                });
            }
        }

        Directory.CreateDirectory(runtimeRoot);
        stage?.Invoke($"下载官方 Java {versionName} 运行时（{tasks.Count} 个文件）…");
        var dm = new DownloadManager(threads, _log);
        await dm.DownloadAllAsync(tasks, progress, true, ct).ConfigureAwait(false);

        if (!File.Exists(javawPath))
        {
            string? found = Directory.Exists(runtimeRoot)
                ? Directory.EnumerateFiles(runtimeRoot, "javaw.exe", SearchOption.AllDirectories).FirstOrDefault()
                : null;
            if (found != null) javawPath = found;
        }
        if (!File.Exists(javawPath))
            throw new IOException($"Java 运行时安装不完整：未找到 {javawPath}");

        var marker = new
        {
            component,
            platform,
            version = versionName,
            manifestSha1,
            installedAt = DateTime.UtcNow.ToString("O")
        };
        MinecraftService.WriteFileAtomic(markerPath, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(marker)));
        _log.Write($"官方 Java 运行时已安装：{versionName}");

        int major = wantedMajor > 0 ? wantedMajor : ParseMajorFromName(versionName);
        return new JavaRuntimeInfo
        {
            Component = component,
            VersionName = versionName,
            JavaExecutable = javawPath,
            JavawExecutable = javawPath,
            RuntimeDirectory = runtimeRoot,
            MajorVersion = major
        };
    }

    /// <summary>Validates a user-selected Java executable by running <c>java -version</c>.</summary>
    public async Task<JavaRuntimeInfo> InspectCustomJavaAsync(string path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("尚未在设置中指定自定义 Java 可执行文件。");
        string exe = Path.GetFullPath(path.Trim().Trim('"'));
        if (!File.Exists(exe))
            throw new FileNotFoundException("自定义 Java 可执行文件不存在：" + exe, exe);

        string consoleExe = exe;
        if (string.Equals(Path.GetFileName(exe), "javaw.exe", StringComparison.OrdinalIgnoreCase))
        {
            string sibling = Path.Combine(Path.GetDirectoryName(exe)!, "java.exe");
            if (File.Exists(sibling)) consoleExe = sibling;
        }

        var psi = new ProcessStartInfo
        {
            FileName = consoleExe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-version");

        using var proc = new Process { StartInfo = psi };
        if (!proc.Start()) throw new InvalidOperationException("无法启动自定义 Java 进行版本检测。");
        Task<string> outTask = proc.StandardOutput.ReadToEndAsync(ct);
        Task<string> errTask = proc.StandardError.ReadToEndAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            string text = (await outTask.ConfigureAwait(false)) + "\n" + (await errTask.ConfigureAwait(false));
            var (major, versionName) = ParseJavaVersionOutput(text);
            if (major <= 0)
                throw new InvalidOperationException("无法识别该 Java 的版本，请选择有效的 java.exe 或 javaw.exe。");
            return new JavaRuntimeInfo
            {
                Component = "custom",
                VersionName = versionName,
                JavaExecutable = exe,
                JavawExecutable = exe,
                RuntimeDirectory = Path.GetDirectoryName(exe) ?? "",
                MajorVersion = major
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
            throw new TimeoutException("检测自定义 Java 版本超时。");
        }
    }

    private static (int Major, string VersionName) ParseJavaVersionOutput(string text)
    {
        var m = Regex.Match(text, "version\\s+\"([^\"]+)\"");
        if (!m.Success) return (0, "");
        string versionName = m.Groups[1].Value;
        string[] parts = versionName.Split('.', '_', '-');
        int major;
        if (parts.Length >= 2 && parts[0] == "1" && int.TryParse(parts[1], out major))
        {
            // Java 8 and earlier: 1.8.0_381
        }
        else if (!int.TryParse(parts[0], out major))
        {
            return (0, versionName);
        }
        return (major, versionName);
    }

    private static int ParseMajorFromName(string versionName)
    {
        var m = Regex.Match(versionName, @"^(\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out int major) ? major : 0;
    }
}
