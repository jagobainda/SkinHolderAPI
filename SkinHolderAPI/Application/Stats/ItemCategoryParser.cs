using SkinHolderAPI.DTOs.Stats;
using System.Text.RegularExpressions;

namespace SkinHolderAPI.Application.Stats;

public static partial class ItemCategoryParser
{
    private static readonly Dictionary<string, string> WearCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Factory New"] = "FN",
        ["Minimal Wear"] = "MW",
        ["Field-Tested"] = "FT",
        ["Well-Worn"] = "WW",
        ["Battle-Scarred"] = "BS"
    };

    private static readonly HashSet<string> Agents = new(StringComparer.OrdinalIgnoreCase)
    {
        "Brazilian 1st Battalion", "Elite Crew", "FBI", "FBI HRT", "FBI Sniper", "FBI SWAT", "Gendarmerie Nationale",
        "Guerrilla Warfare", "KSK", "NSWC SEAL", "NZSAS", "Phoenix", "SAS", "Sabre", "Sabre Footsoldier",
        "SEAL Frogman", "SWAT", "The Professionals", "TACP Cavalry", "USAF TACP", "USAF TACP Cavalry"
    };

    private static readonly HashSet<string> Weapons = new(StringComparer.OrdinalIgnoreCase)
    {
        "AK-47", "AUG", "AWP", "CZ75-Auto", "Desert Eagle", "Dual Berettas", "FAMAS", "Five-SeveN", "G3SG1", "Galil AR",
        "Glock-18", "M249", "M4A1-S", "M4A4", "MAC-10", "MAG-7", "MP5-SD", "MP7", "MP9", "Negev", "Nova", "P2000", "P250",
        "P90", "PP-Bizon", "R8 Revolver", "Sawed-Off", "SCAR-20", "SG 553", "SSG 08", "Tec-9", "UMP-45", "USP-S", "XM1014", "Zeus x27"
    };

    public static ItemCategoryDto Parse(string marketHashName)
    {
        var name = marketHashName.Trim();
        var star = RemovePrefix(ref name, "★ ");
        var statTrak = RemovePrefix(ref name, "StatTrak™ ");
        var souvenir = RemovePrefix(ref name, "Souvenir ") || name.EndsWith(" Souvenir Package", StringComparison.OrdinalIgnoreCase);
        var parts = name.Split(" | ", 2, StringSplitOptions.TrimEntries);
        var family = parts[0];
        var suffix = parts.Length == 2 ? parts[1] : "";
        var type = Classify(name, family, suffix, star);
        var weapon = type is "knife" or "weaponSkin" ? family : null;

        var openParen = name.LastIndexOf(" (", StringComparison.Ordinal);
        var wear = (type is "knife" or "gloves" or "weaponSkin") && openParen >= 0 && name.EndsWith(')')
            ? WearCodes.GetValueOrDefault(name[(openParen + 2)..^1])
            : null;

        return new ItemCategoryDto(type, wear, statTrak, souvenir, weapon);
    }

    private static string Classify(string name, string family, string suffix, bool star)
    {
        if (star)
            return family.Contains("Gloves", StringComparison.OrdinalIgnoreCase) || family.Equals("Hand Wraps", StringComparison.OrdinalIgnoreCase)
                ? "gloves"
                : "knife";

        return family.ToLowerInvariant() switch
        {
            "sticker" => "sticker",
            "patch" => "patch",
            "sealed graffiti" or "graffiti" => "graffiti",
            "music kit" => "musicKit",
            "charm" => "charm",
            _ when Weapons.Contains(family) => "weaponSkin",
            _ when Agents.Contains(suffix) => "agent",
            _ when name.Contains("Capsule", StringComparison.OrdinalIgnoreCase) || name == family && MajorCapsulePattern().IsMatch(name) => "capsule",
            _ when name.EndsWith(" Package", StringComparison.OrdinalIgnoreCase)
                || name.Contains(" Case", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(" Key", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(" Pack", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(" Container", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(" Box", StringComparison.OrdinalIgnoreCase) => "container",
            _ => "other"
        };
    }

    [GeneratedRegex(@"^.+ [0-9]{4} (?:Legends|(?:Returning |Minor )?Challengers|Contenders)(?: \((?:Holo/Foil|Foil)\))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MajorCapsulePattern();

    private static bool RemovePrefix(ref string name, string prefix)
    {
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        name = name[prefix.Length..];
        return true;
    }
}
