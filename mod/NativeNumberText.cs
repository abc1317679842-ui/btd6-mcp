using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppNinjaKiwi.Localization;
namespace BloonsAgent;

internal static class NativeNumberText
{
    internal static string? Language()
    {
        var locs=GameMenu.Locs;
        var cultureName=locs?.cultureInfo?.Name;
        if(!string.IsNullOrWhiteSpace(cultureName)) return cultureName;
        if(locs!=null && locs.ActiveLanguage!=Il2CppNinjaKiwi.Localization.Language.Unknown)
            return LanguageEnumUtils.IETFTag(locs.ActiveLanguage);
        return null;
    }
    internal static string? Formatted(int value) => GameMenu.Locs?.FormatInt(value,"N0");
    internal static bool XpMatches(string? label,int value) =>
        NativeNumberGuard.XpMatches(label,value,Language(),
            GameMenu.Locs?.TryGetTextActiveLanguage("XP",out var xp)==true?xp:null,
            GameMenu.Locs?.TryGetTextActiveLanguage("Unlock Message",out var title)==true?title:null,
            Formatted(value));
}
