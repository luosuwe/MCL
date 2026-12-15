using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mcl.Core;

/// <summary>Builds the JVM command line for an official Minecraft version (offline account).</summary>
public static class LaunchBuilder
{
    public static LaunchPlan Build(VersionDetails v, string gameDir, string versionDir, string jarPath,
        string javaExecutable, string launcherVersion, string username, int memoryMB,
        string? fabricModsFolder = null)
    {
        return Build(v, gameDir, versionDir, jarPath, javaExecutable, launcherVersion,
            new LaunchAccount
            {
                Username = username,
                Uuid = OfflineUuid(username),
                AccessToken = "0",
                UserType = "legacy",
                Xuid = "0",
                ClientId = "0",
                UserProperties = "{}",
                Online = false
            }, memoryMB, fabricModsFolder);
    }

    public static LaunchPlan Build(VersionDetails v, string gameDir, string versionDir, string jarPath,
        string javaExecutable, string launcherVersion, LaunchAccount account, int memoryMB,
        string? fabricModsFolder = null)
    {
        string username = account.Username;
        gameDir = Path.GetFullPath(gameDir);
        versionDir = Path.GetFullPath(versionDir);
        if (!File.Exists(jarPath))
            throw new FileNotFoundException("客户端核心文件不存在，请重新安装该版本。", jarPath);
        if (!File.Exists(javaExecutable))
            throw new FileNotFoundException("找不到 Java 可执行文件：" + javaExecutable, javaExecutable);

        var ctx = RuleContext.ForThisProcess();
        var activeLibraries = v.Libraries.Where(l => Rules.Evaluate(l.Rules, ctx)).ToList();
        string librariesDir = Path.Combine(gameDir, "libraries");

        var classpath = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        void AddClasspath(string path)
        {
            string full = Path.GetFullPath(path);
            if (!seen.Add(full)) return;
            classpath.Add(full);
            if (!File.Exists(full)) missing.Add(full);
        }

        AddClasspath(jarPath);
        foreach (var lib in activeLibraries)
        {
            if (lib.Artifact == null) continue;
            string rel = string.IsNullOrWhiteSpace(lib.Artifact.RelativePath)
                ? VersionDetails.MavenPath(lib.Name, "")
                : lib.Artifact.RelativePath;
            AddClasspath(MinecraftService.SafeCombine(librariesDir, rel));
        }
        if (missing.Count > 0)
        {
            string sample = string.Join(Environment.NewLine, missing.Take(6).Select(p => "  " + p));
            throw new FileNotFoundException(
                $"缺少 {missing.Count} 个游戏库文件，请重新安装或校对版本。{Environment.NewLine}{sample}");
        }

        string nativesDir = Path.Combine(versionDir, "natives");
        Directory.CreateDirectory(nativesDir);
        foreach (string sub in new[] { "java", "jna", "lwjgl", "netty" })
        {
            try { Directory.CreateDirectory(Path.Combine(nativesDir, sub)); } catch { }
        }

        string assetIndexName = v.EffectiveAssetIndexId;
        string assetsRoot = Path.Combine(gameDir, "assets");
        string gameAssets = assetsRoot;
        if (!string.IsNullOrEmpty(assetIndexName))
        {
            try
            {
                string indexPath = Path.Combine(assetsRoot, "indexes", MinecraftService.SafeName(assetIndexName) + ".json");
                if (File.Exists(indexPath))
                {
                    using var idxDoc = JsonDocument.Parse(File.ReadAllText(indexPath, Encoding.UTF8));
                    if (idxDoc.RootElement.TryGetProperty("virtual", out var virt) && virt.ValueKind == JsonValueKind.True)
                        gameAssets = Path.Combine(assetsRoot, "virtual", MinecraftService.SafeName(assetIndexName));
                }
            }
            catch
            {
                // Keep the default assets root; the game can still use the asset index.
            }
        }

        string uuid = account.Uuid;
        if (string.IsNullOrWhiteSpace(uuid))
            uuid = account.Online ? "" : OfflineUuid(username);
        string accessToken = string.IsNullOrWhiteSpace(account.AccessToken) ? "0" : account.AccessToken;
        string userType = string.IsNullOrWhiteSpace(account.UserType) ? (account.Online ? "msa" : "legacy") : account.UserType;
        string xuid = string.IsNullOrWhiteSpace(account.Xuid) ? "0" : account.Xuid;
        string clientId = string.IsNullOrWhiteSpace(account.ClientId) ? "0" : account.ClientId;
        string userProperties = string.IsNullOrWhiteSpace(account.UserProperties) ? "{}" : account.UserProperties;
        var placeholders = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_player_name"] = username,
            ["version_name"] = v.Id,
            ["game_directory"] = gameDir,
            ["assets_root"] = assetsRoot,
            ["game_assets"] = gameAssets,
            ["assets_index_name"] = assetIndexName,
            ["auth_uuid"] = uuid,
            ["auth_access_token"] = accessToken,
            ["auth_session"] = $"token:{accessToken}:{uuid}",
            ["profile_name"] = username,
            ["clientid"] = clientId,
            ["auth_xuid"] = xuid,
            ["user_type"] = userType,
            ["version_type"] = v.Type,
            ["user_properties"] = userProperties,
            ["natives_directory"] = nativesDir,
            ["launcher_name"] = "MCL",
            ["launcher_version"] = launcherVersion,
            ["classpath"] = string.Join(Path.PathSeparator, classpath),
            ["classpath_separator"] = Path.PathSeparator.ToString(),
            ["library_directory"] = librariesDir,
            ["resolution_width"] = "854",
            ["resolution_height"] = "480",
            ["quickPlayPath"] = "",
            ["quickPlaySingleplayer"] = "",
            ["quickPlayMultiplayer"] = "",
            ["quickPlayRealms"] = ""
        };

        var args = new List<string>();
        int memory = Math.Clamp(memoryMB, 256, 262144);
        args.Add("-Xms" + Math.Min(512, memory) + "M");
        args.Add("-Xmx" + memory + "M");
        if (!string.IsNullOrWhiteSpace(account.AuthlibAgentPath) &&
            !string.IsNullOrWhiteSpace(account.AuthServerUrl))
        {
            // PCL-style third-party authentication (authlib-injector).
            args.Add("-javaagent:" + account.AuthlibAgentPath + "=" + account.AuthServerUrl);
        }

        if (!string.IsNullOrWhiteSpace(v.LoggingConfigId))
        {
            string logConfig = Path.Combine(assetsRoot, "log_configs", MinecraftService.SafeName(v.LoggingConfigId!));
            if (File.Exists(logConfig))
            {
                args.Add("-Dlog4j.configurationFile=" + logConfig);
                args.Add("-Dlog4j2.formatMsgNoLookups=true");
            }
        }

        var jvmArgs = v.JvmArgs.ValueKind == JsonValueKind.Array
            ? EvaluateArguments(v.JvmArgs, ctx, placeholders)
            : new List<string>();
        if (jvmArgs.Count == 0)
        {
            jvmArgs.Add("-Djava.library.path=" + nativesDir);
            jvmArgs.Add("-Dminecraft.launcher.brand=MCL");
            jvmArgs.Add("-Dminecraft.launcher.version=" + launcherVersion);
            jvmArgs.Add("-cp");
            jvmArgs.Add(placeholders["classpath"]);
        }
        args.AddRange(jvmArgs);
        if (!string.IsNullOrWhiteSpace(fabricModsFolder))
            args.Add("-Dfabric.modsFolder=" + Path.GetFullPath(fabricModsFolder));
        args.Add(v.MainClass);
        if (NeedsVulkanImeFix(v.Id))
        {
            // Minecraft 26.3+ with the OpenGL backend lets the Windows IME capture
            // gameplay keys even when no text field is focused (MC-311297).
            // Vulkan does not have that problem, so prefer it for affected versions.
            args.Add("--graphicsBackend");
            args.Add("vulkan");
        }

        List<string> gameArgs;
        if (v.GameArgs.ValueKind == JsonValueKind.Array)
        {
            gameArgs = EvaluateArguments(v.GameArgs, ctx, placeholders);
        }
        else
        {
            gameArgs = SplitCommandLine(v.MinecraftArguments)
                .Select(token => ReplacePlaceholders(token, placeholders))
                .ToList();
        }
        args.AddRange(gameArgs);

        var psi = new ProcessStartInfo
        {
            FileName = javaExecutable,
            WorkingDirectory = gameDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = false,
            RedirectStandardError = false
        };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        return new LaunchPlan
        {
            StartInfo = psi,
            Arguments = args,
            VersionId = v.Id,
            JavaExecutable = javaExecutable,
            ArgumentDisplay = BuildSafeArgumentDisplay(args)
        };
    }

    private static string BuildSafeArgumentDisplay(List<string> args)
    {
        var parts = new List<string>(args.Count);
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg == "--accessToken" && i + 1 < args.Count)
            {
                parts.Add("--accessToken");
                parts.Add("<hidden>");
                i++;
                continue;
            }
            if (arg.StartsWith("--accessToken=", StringComparison.Ordinal))
            {
                parts.Add("--accessToken=<hidden>");
                continue;
            }
            parts.Add(QuoteForDisplay(arg));
        }
        return string.Join(" ", parts);
    }

    /// <summary>
    /// MC-311297: on the OpenGL backend Minecraft 26.3+ routes WASD and other
    /// gameplay keys into the Windows input method even with no text field open.
    /// Forcing the Vulkan backend avoids the SDL temporary-window IME cache bug.
    /// </summary>
    public static bool NeedsVulkanImeFix(string versionId)
    {
        if (string.IsNullOrWhiteSpace(versionId)) return false;
        var match = Regex.Match(versionId.Trim(), @"^(\d+)\.(\d+)");
        if (!match.Success) return false;
        if (!int.TryParse(match.Groups[1].Value, out int major) ||
            !int.TryParse(match.Groups[2].Value, out int minor))
            return false;
        return major == 26 && minor >= 3;
    }

    private static List<string> EvaluateArguments(JsonElement entries, RuleContext ctx, Dictionary<string, string> placeholders)
    {
        var result = new List<string>();
        if (entries.ValueKind != JsonValueKind.Array) return result;
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String)
            {
                result.Add(ReplacePlaceholders(entry.GetString() ?? "", placeholders));
                continue;
            }
            if (entry.ValueKind != JsonValueKind.Object) continue;
            JsonElement? rules = entry.TryGetProperty("rules", out var r) ? r : null;
            if (!Rules.Evaluate(rules, ctx)) continue;
            if (!entry.TryGetProperty("value", out var value)) continue;
            if (value.ValueKind == JsonValueKind.String)
            {
                result.Add(ReplacePlaceholders(value.GetString() ?? "", placeholders));
            }
            else if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var token in value.EnumerateArray())
                {
                    if (token.ValueKind == JsonValueKind.String)
                        result.Add(ReplacePlaceholders(token.GetString() ?? "", placeholders));
                }
            }
        }
        return result;
    }

    private static string ReplacePlaceholders(string token, Dictionary<string, string> placeholders)
    {
        if (!token.Contains("${", StringComparison.Ordinal)) return token;
        return Regex.Replace(token, @"\$\{([^}]+)\}", m =>
            placeholders.TryGetValue(m.Groups[1].Value, out string? value) ? value : "");
    }

    private static List<string> SplitCommandLine(string commandLine)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;
        char quote = '\0';
        foreach (char c in commandLine)
        {
            if (inQuotes)
            {
                if (c == quote) inQuotes = false;
                else current.Append(c);
            }
            else if (c == '"' || c == '\'')
            {
                inQuotes = true;
                quote = c;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }
        if (current.Length > 0) result.Add(current.ToString());
        return result;
    }

    public static string OfflineUuid(string username)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + username));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        string hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    private static string QuoteForDisplay(string arg)
    {
        return arg.Contains(' ') || arg.Contains('\t') ? "\"" + arg.Replace("\"", "\\\"") + "\"" : arg;
    }
}
