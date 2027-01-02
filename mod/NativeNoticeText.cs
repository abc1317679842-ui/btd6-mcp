using Il2CppAssets.Scripts.Unity.UI_New.Popups;
namespace BloonsAgent;

// Verify native resource existence so missing-key echoes are not translations.
internal static class NativeNoticeText
{
    internal static string Raw(string key)
    {
        var locs=PopupScreen.Locs;
        if(locs==null)return "";
        if(locs.TryGetTextActiveLanguage(key,out var current)&&!string.IsNullOrWhiteSpace(current))return current;

        return "";
    }
    internal static string Displayed(string key)
    {
        var locs=PopupScreen.Locs;
        if(locs==null||string.IsNullOrWhiteSpace(Raw(key)))return "";
        return locs.GetText(key)??"";
    }
    internal static string DefaultText(string key)
    {
        var locs=PopupScreen.Locs;
        return locs!=null&&locs.TryGetTextEnglish(key,out var value)&&!string.IsNullOrWhiteSpace(value)?value:"";
    }
    internal static string DefaultOk()
    {
        var locs=PopupScreen.Locs;
        return locs!=null&&locs.TryGetTextEnglish("OK",out var value)&&!string.IsNullOrWhiteSpace(value)?value:"";
    }
}
