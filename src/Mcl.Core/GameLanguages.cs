using System.Text;
using System.Text.Json;

namespace Mcl.Core;

public sealed record LanguageOption(string Id, string DisplayName, string ModernCode, string LegacyCode);

/// <summary>Minecraft language selection stored in options.txt, with asset-based legacy code detection.</summary>
public static class GameLanguages
{
    public static readonly IReadOnlyList<LanguageOption> All = new List<LanguageOption>
    {
        new("zh_cn", "简体中文（中国大陆）", "zh_cn", "zh_CN"),
        new("zh_tw", "繁體中文（台灣）", "zh_tw", "zh_TW"),
        new("en_us", "English (United States)", "en_us", "en_US"),
        new("en_gb", "English (United Kingdom)", "en_gb", "en_GB"),
        new("ja_jp", "日本語", "ja_jp", "ja_JP"),
        new("ko_kr", "한국어", "ko_kr", "ko_KR"),
        new("de_de", "Deutsch", "de_de", "de_DE"),
        new("fr_fr", "Français", "fr_fr", "fr_FR"),
        new("es_es", "Español (España)", "es_es", "es_ES"),
        new("es_mx", "Español (México)", "es_mx", "es_MX"),
        new("pt_br", "Português (Brasil)", "pt_br", "pt_BR"),
        new("pt_pt", "Português (Portugal)", "pt_pt", "pt_PT"),
        new("ru_ru", "Русский", "ru_ru", "ru_RU"),
        new("it_it", "Italiano", "it_it", "it_IT"),
        new("pl_pl", "Polski", "pl_pl", "pl_PL"),
        new("tr_tr", "Türkçe", "tr_tr", "tr_TR"),
        new("nl_nl", "Nederlands", "nl_nl", "nl_NL"),
        new("ar_sa", "العربية", "ar_sa", "ar_SA"),
        new("th_th", "ไทย", "th_th", "th_TH"),
        new("vi_vn", "Tiếng Việt", "vi_vn", "vi_VN"),
        new("id_id", "Bahasa Indonesia", "id_id", "id_ID"),
        new("uk_ua", "Українська", "uk_ua", "uk_UA"),
        new("cs_cz", "Čeština", "cs_cz", "cs_CZ"),
        new("sv_se", "Svenska", "sv_se", "sv_SE"),
        new("nb_no", "Norsk bokmål", "nb_no", "nb_NO"),
        new("da_dk", "Dansk", "da_dk", "da_DK"),
        new("fi_fi", "Suomi", "fi_fi", "fi_FI"),
        new("el_gr", "Ελληνικά", "el_gr", "el_GR"),
        new("hu_hu", "Magyar", "hu_hu", "hu_HU"),
        new("ro_ro", "Română", "ro_ro", "ro_RO")
    };

    public static LanguageOption Default => All[0];

    public static LanguageOption Find(string? idOrCode)
    {
        if (!string.IsNullOrWhiteSpace(idOrCode))
        {
            string key = idOrCode.Trim();
            var found = All.FirstOrDefault(l =>
                string.Equals(l.Id, key, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.ModernCode, key, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.LegacyCode, key, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
        }
        return Default;
    }

    /// <summary>Chooses the modern (1.11+) or legacy (pre-1.11) language code from the asset index.</summary>
    public static string ResolveCode(string gameDir, string assetIndexId, LanguageOption option)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(assetIndexId))
            {
                string indexPath = Path.Combine(gameDir, "assets", "indexes", MinecraftService.SafeName(assetIndexId) + ".json");
                if (File.Exists(indexPath))
                {
                    string text = File.ReadAllText(indexPath, Encoding.UTF8);
                    if (HasLanguageAsset(text, option.ModernCode)) return option.ModernCode;
                    if (HasLanguageAsset(text, option.LegacyCode)) return option.LegacyCode;
                    // English is implicit in legacy versions (no en_us.lang asset), so detect the index era.
                    if (text.Contains("\"minecraft/lang/zh_CN.lang\"", StringComparison.Ordinal) ||
                        text.Contains("\"minecraft/lang/zh_cn.lang\"", StringComparison.Ordinal) ||
                        text.Contains("\"minecraft/lang/ja_JP.lang\"", StringComparison.Ordinal))
                        return option.LegacyCode;
                }
            }
        }
        catch
        {
            // Fall back to the modern language code.
        }
        return option.ModernCode;
    }

    private static bool HasLanguageAsset(string indexText, string code)
    {
        return indexText.Contains($"\"minecraft/lang/{code}.json\"", StringComparison.Ordinal) ||
               indexText.Contains($"\"minecraft/lang/{code}.lang\"", StringComparison.Ordinal);
    }

    /// <summary>Resolves a language for the version and writes/updates options.txt in the game directory.</summary>
    public static string Apply(string gameDir, VersionDetails version, LanguageOption option)
    {
        string code = ResolveCode(gameDir, version.EffectiveAssetIndexId, option);
        ApplyToOptions(gameDir, code);
        return code;
    }

    public static void ApplyToOptions(string gameDir, string languageCode)
    {
        Directory.CreateDirectory(gameDir);
        string path = Path.Combine(gameDir, "options.txt");
        List<string> lines;
        if (File.Exists(path))
        {
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8).ToList();
            }
            catch
            {
                lines = new List<string>();
            }
        }
        else
        {
            lines = new List<string>();
        }

        bool found = false;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("lang:", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = "lang:" + languageCode;
                found = true;
            }
        }
        if (!found) lines.Add("lang:" + languageCode);
        MinecraftService.WriteFileAtomic(path, new UTF8Encoding(false).GetBytes(string.Join("\n", lines) + "\n"));
    }
}
