using System.Diagnostics;
using Mcl.Core;

namespace Mcl.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        string command = args[0].ToLowerInvariant();
        var options = ParseOptions(args.Skip(1).ToArray(), out var positional);
        using var log = new LogHub();
        var config = AppPaths.LoadConfig(log);
        string gameDir = Path.GetFullPath(options.GetValueOrDefault("game-dir", config.GameDirectory));
        int threads = ParseInt(options.GetValueOrDefault("threads"), config.DownloadThreads);
        bool verify = options.ContainsKey("verify");
        bool noJava = options.ContainsKey("no-java");
        var ct = CancellationToken.None;
        var progress = new ConsoleProgress();
        var stage = new Action<string>(text => { progress.NewLine(); Console.WriteLine("== " + text); });
        var mc = new MinecraftService(log);
        var javaSvc = new JavaRuntimeService(log);

        try
        {
            switch (command)
            {
                case "manifest":
                {
                    var manifest = await mc.GetManifestAsync(options.ContainsKey("refresh"), ct);
                    Console.WriteLine($"最新正式版: {manifest.Latest.Release}");
                    Console.WriteLine($"最新快照:   {manifest.Latest.Snapshot}");
                    Console.WriteLine($"版本总数:   {manifest.Versions.Count}");
                    Console.WriteLine($"缓存目录:   {AppPaths.CacheDirectory}");
                    foreach (var v in manifest.Versions.Take(10))
                        Console.WriteLine($"  {v.Id,-28} {v.Type,-10} {v.ReleaseDate:yyyy-MM-dd}");
                    return 0;
                }
                case "installed":
                {
                    var list = mc.GetInstalledVersions(gameDir);
                    Console.WriteLine($"游戏目录: {gameDir}");
                    if (list.Count == 0) Console.WriteLine("（没有已安装的官方版本）");
                    foreach (var v in list)
                        Console.WriteLine($"  {v.Id,-28} {v.Type,-10} {v.ReleaseDate:yyyy-MM-dd}  {v.Directory}");
                    return 0;
                }
                case "install":
                {
                    if (positional.Count == 0) return Error("缺少版本号，例如: MCL-CLI install 1.21.5");
                    string id = positional[0];
                    var manifest = await mc.GetManifestAsync(false, ct);
                    var entry = manifest.Versions.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (entry == null)
                    {
                        manifest = await mc.GetManifestAsync(true, ct);
                        entry = manifest.Versions.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
                    }
                    if (entry == null) return Error("官方版本清单中没有该版本：" + id);

                    var details = await mc.GetVersionDetailsAsync(entry, ct);
                    Console.WriteLine($"版本: {details.Id}  类型: {details.Type}  Java: {details.JavaMajor} ({details.JavaComponent})");
                    Console.WriteLine($"游戏目录: {gameDir}");
                    var installed = await mc.InstallVersionAsync(details, entry, gameDir, threads, true, progress, stage, ct);
                    progress.NewLine();
                    if (!noJava)
                    {
                        progress.Reset();
                        var java = await javaSvc.EnsureAsync(details, threads, progress, stage, ct);
                        progress.NewLine();
                        Console.WriteLine($"Java: {java.VersionName} ({java.JavaExecutable})");
                    }
                    var language = GameLanguages.Find(options.GetValueOrDefault("lang", config.LanguageCode));
                    string appliedCode = GameLanguages.Apply(gameDir, details, language);
                    Console.WriteLine($"语言: {language.DisplayName} (lang:{appliedCode}) 已写入 options.txt");
                    Console.WriteLine($"安装完成: {installed.JsonPath}");
                    return 0;
                }
                case "prepare":
                {
                    if (positional.Count == 0) return Error("缺少版本号");
                    var installed = mc.GetInstalledVersion(gameDir, positional[0]);
                    await mc.PrepareForLaunchAsync(installed, gameDir, threads, verify, progress, stage, ct);
                    progress.NewLine();
                    Console.WriteLine("文件校对完成。");
                    return 0;
                }
                case "launch":
                {
                    if (positional.Count == 0) return Error("缺少版本号");
                    string id = positional[0];
                    string username = options.GetValueOrDefault("username", config.Username).Trim();
                    if (username.Length == 0 || username.Length > 16 || username.Any(char.IsWhiteSpace))
                        return Error("玩家名称需为 1-16 个字符，且不能包含空白字符。");
                    int memory = ParseInt(options.GetValueOrDefault("memory"), config.MemoryMB);
                    var installed = mc.GetInstalledVersion(gameDir, id);
                    await mc.PrepareForLaunchAsync(installed, gameDir, threads, verify, progress, stage, ct);
                    progress.NewLine();
                    var details = VersionDetails.Parse(await File.ReadAllTextAsync(installed.JsonPath, ct));
                    if (!File.Exists(Path.Combine(gameDir, "options.txt")))
                    {
                        var defaultLanguage = GameLanguages.Find(config.LanguageCode);
                        GameLanguages.Apply(gameDir, details, defaultLanguage);
                    }
                    JavaRuntimeInfo java;
                    string? customJava = options.GetValueOrDefault("java");
                    if (!string.IsNullOrWhiteSpace(customJava))
                    {
                        java = await javaSvc.InspectCustomJavaAsync(customJava, ct);
                    }
                    else
                    {
                        progress.Reset();
                        java = await javaSvc.EnsureAsync(details, threads, progress, stage, ct);
                        progress.NewLine();
                    }
                    if (java.MajorVersion > 0 && details.JavaMajor > 0 && java.MajorVersion < details.JavaMajor)
                        return Error($"Minecraft {id} 需要 Java {details.JavaMajor} 或更高版本，当前 Java 为 {java.MajorVersion}。");
                    var plan = LaunchBuilder.Build(details, gameDir, installed.Directory, installed.JarPath,
                        java.JavaExecutable, "1.0.10", username, memory,
                        string.Equals(installed.Loader, "fabric", StringComparison.OrdinalIgnoreCase)
                            ? (string.IsNullOrWhiteSpace(config.ModsDirectory)
                                ? Path.Combine(gameDir, "mods")
                                : Path.GetFullPath(config.ModsDirectory))
                            : null);
                    Console.WriteLine($"启动 Minecraft {id}，玩家 {username}，内存 {memory} MB");
                    Console.WriteLine($"Java: {java.VersionName} ({java.JavaExecutable})");
                    Console.WriteLine("命令: " + plan.ArgumentDisplay);
                    using var proc = new Process { StartInfo = plan.StartInfo };
                    if (!proc.Start()) return Error("无法启动 Java 进程。");
                    Console.WriteLine($"游戏进程已启动，PID={proc.Id}，等待退出…");
                    await proc.WaitForExitAsync(ct);
                    Console.WriteLine($"游戏已退出，退出码 {proc.ExitCode}");
                    return proc.ExitCode;
                }
                default:
                    return Error("未知命令: " + command);
            }
        }
        catch (Exception ex)
        {
            progress.NewLine();
            Console.Error.WriteLine("错误: " + ex.Message);
            log.Write("CLI 失败：" + ex, "ERROR");
            return 1;
        }
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine("错误: " + message);
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            MCL-CLI — 官方 Minecraft 下载 / 启动命令行工具

            用法:
              MCL-CLI manifest [--refresh]
              MCL-CLI installed [--game-dir DIR]
              MCL-CLI install <版本号> [--game-dir DIR] [--threads N] [--no-java]
              MCL-CLI prepare <版本号> [--game-dir DIR] [--threads N] [--verify]
              MCL-CLI launch <版本号> [--game-dir DIR] [--username NAME] [--memory MB] [--threads N] [--java EXE] [--verify]

            说明:
              install 下载 Mojang 官方版本文件与对应官方 Java 运行时；launch 会自动补全缺失文件后启动。
              默认游戏目录来自 MCL 配置（首次运行为可执行文件旁的 .minecraft）。
            """);
    }

    private static Dictionary<string, string> ParseOptions(string[] args, out List<string> positional)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        positional = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.StartsWith("--", StringComparison.Ordinal))
            {
                string key = a[2..];
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    options[key] = args[++i];
                }
                else
                {
                    options[key] = "1";
                }
            }
            else
            {
                positional.Add(a);
            }
        }
        return options;
    }

    private static int ParseInt(string? value, int fallback)
    {
        return int.TryParse(value, out int n) ? n : fallback;
    }
}

internal sealed class ConsoleProgress : IProgress<DownloadProgress>
{
    private readonly object _gate = new();
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private int _lastPercent = -1;
    private DateTime _lastPrint = DateTime.MinValue;
    private bool _lineOpen;

    public void Report(DownloadProgress value)
    {
        lock (_gate)
        {
            int percent = (int)Math.Floor(value.Fraction * 100);
            var now = DateTime.UtcNow;
            if (percent == _lastPercent && (now - _lastPrint).TotalMilliseconds < 250) return;
            _lastPercent = percent;
            _lastPrint = now;
            _lineOpen = true;
            int width = 28;
            int filled = (int)Math.Round(value.Fraction * width);
            string bar = new string('#', Math.Clamp(filled, 0, width)).PadRight(width, '-');
            Console.Write($"\r[{bar}] {percent,3}%  {SystemInfo.FormatBytes(value.DoneBytes)} / {SystemInfo.FormatBytes(value.TotalBytes)}  {value.FilesDone}/{value.FilesTotal}   ");
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _lastPercent = -1;
            _lastPrint = DateTime.MinValue;
        }
    }

    public void NewLine()
    {
        lock (_gate)
        {
            if (_lineOpen)
            {
                Console.WriteLine();
                _lineOpen = false;
            }
            _lastPercent = -1;
        }
    }
}
