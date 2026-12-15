using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mcl.Core;

public sealed class RuleContext
{
    public string OsName { get; init; } = "windows";
    public string OsVersion { get; init; } = Environment.OSVersion.Version.ToString();
    public string Arch { get; init; } = DetectArch();
    public Dictionary<string, bool> Features { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public static RuleContext ForThisProcess()
    {
        return new RuleContext
        {
            OsName = "windows",
            OsVersion = Environment.OSVersion.Version.ToString(),
            Arch = DetectArch(),
            Features = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
            {
                ["is_demo_user"] = false,
                ["has_custom_resolution"] = false,
                ["has_quick_plays_support"] = false,
                ["is_quick_play_singleplayer"] = false,
                ["is_quick_play_multiplayer"] = false,
                ["is_quick_play_realms"] = false
            }
        };
    }

    private static string DetectArch()
    {
        return RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "x86",
            Architecture.Arm64 => "arm64",
            _ => "amd64"
        };
    }
}

public static class Rules
{
    public static bool Evaluate(JsonElement? rules, RuleContext ctx)
    {
        if (rules is not { } array) return true;
        if (array.ValueKind != JsonValueKind.Array) return true;
        bool hasRules = false;
        bool allowed = false;
        foreach (var rule in array.EnumerateArray())
        {
            hasRules = true;
            if (!ConditionsMatch(rule, ctx)) continue;
            string action = GetString(rule, "action") ?? "allow";
            allowed = string.Equals(action, "allow", StringComparison.OrdinalIgnoreCase);
        }
        return !hasRules || allowed;
    }

    private static bool ConditionsMatch(JsonElement rule, RuleContext ctx)
    {
        if (rule.ValueKind != JsonValueKind.Object) return false;

        if (rule.TryGetProperty("os", out var os) && os.ValueKind == JsonValueKind.Object)
        {
            string? name = GetString(os, "name");
            if (!string.IsNullOrEmpty(name) && !string.Equals(name, ctx.OsName, StringComparison.OrdinalIgnoreCase))
                return false;

            string? arch = GetString(os, "arch");
            if (!string.IsNullOrEmpty(arch) && !ArchMatches(arch, ctx.Arch))
                return false;

            string? version = GetString(os, "version");
            if (!string.IsNullOrEmpty(version))
            {
                try
                {
                    if (!Regex.IsMatch(ctx.OsVersion, version)) return false;
                }
                catch (ArgumentException)
                {
                    return false;
                }
            }
        }

        if (rule.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in features.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.True && prop.Value.ValueKind != JsonValueKind.False)
                    continue;
                bool expected = prop.Value.GetBoolean();
                bool actual = ctx.Features.TryGetValue(prop.Name, out var val) && val;
                if (expected != actual) return false;
            }
        }
        return true;
    }

    private static bool ArchMatches(string ruleArch, string processArch)
    {
        return ruleArch.ToLowerInvariant() switch
        {
            "x86" or "i386" => processArch == "x86",
            "amd64" or "x86_64" or "x64" => processArch == "amd64",
            "arm64" or "aarch64" => processArch == "arm64",
            _ => string.Equals(ruleArch, processArch, StringComparison.OrdinalIgnoreCase)
        };
    }

    private static string? GetString(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}
