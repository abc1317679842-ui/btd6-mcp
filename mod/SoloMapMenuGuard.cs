using System.Text.RegularExpressions;

namespace BloonsAgent;

// A menu token is valid for one exact native snapshot and one explicit action.
internal sealed class SoloMapMenuGuard
{
    private string? signature, token;
    private long screen, issued;
    private bool popup;
    internal bool Bound => token != null;
    internal string? Bind(string? current, long pointer, bool currentPopup, long now)
    {
        if (current == null || pointer == 0) { Clear(); return null; }
        if (signature != current || screen != pointer || popup != currentPopup || now < issued || now - issued >= 15000)
        { signature = current; screen = pointer; popup = currentPopup; issued = now; token = Guid.NewGuid().ToString("N"); }
        return token;
    }
    internal void Observe(long pointer, bool currentPopup, bool busy, bool inMatch)
    { if (Bound && (pointer != screen || currentPopup != popup || busy || inMatch)) Clear(); }
    internal bool Consume(string current, long pointer, bool currentPopup, string confirmation, long now)
    {
        if (token == null || token != confirmation || signature != current || screen != pointer || popup != currentPopup || now < issued || now - issued >= 15000) return false;
        Clear(); return true;
    }
    private void Clear() { signature = token = null; screen = 0; }

    internal static (int? current, int? required, int? remaining) InterpretCount(string? text)
    {
        // Only an unambiguous visible fraction is interpreted; raw native fields remain available.
        var match = Regex.Match(text ?? "", @"^\s*([0-9]+)\s*/\s*([0-9]+)\s*$");
        if (!match.Success || !int.TryParse(match.Groups[1].Value,out int count) || !int.TryParse(match.Groups[2].Value,out int required) || required <= 0)
            return (null,null,null);
        return (count,required,Math.Max(0,required-count));
    }
    internal static int? PageMapCount(bool searching,int? selectedCount,int? categoryCount)
    {
        int? selected=selectedCount>=0?selectedCount:null,category=categoryCount>=0?categoryCount:null;
        if(searching)return selected;
        return selected.HasValue&&category.HasValue?Math.Max(selected.Value,category.Value):selected??category;
    }
    internal static bool ExactNativeOk(bool objectVisible,long expected,int candidates,long actual,bool usable) =>
        objectVisible && expected!=0 && candidates==1 && actual==expected && usable;
    internal static bool CategoryNotice(bool expected,string type,int activeCount,bool cash,bool cancel,bool spinner,bool usable) =>
        expected && type=="MapDifficultyUnlockPopup" && activeCount==1 && !cash && !cancel && !spinner && usable;
    internal static bool ExactButtonBinding(string expected,string method,long target,long screen,int count) =>
        count==1 && screen!=0 && target==screen && method==expected;
    internal static string CanonicalMode(string difficulty,string mode) => mode==difficulty || mode=="Standard"?"Standard":mode;
    internal static bool KnownMode(string difficulty,string mode)
    {
        string native=CanonicalMode(difficulty,mode);
        return difficulty switch {
            "Easy" => native is "Standard" or "PrimaryOnly" or "Deflation" or "Sandbox",
            "Medium" => native is "Standard" or "MilitaryOnly" or "Reverse" or "Apopalypse" or "Sandbox",
            "Hard" => native is "Standard" or "MagicOnly" or "DoubleMoabHealth" or "HalfCash" or "AlternateBloonsRounds" or "Impoppable" or "Clicks" or "Sandbox",
            _ => false
        };
    }
    internal static bool CanSelectMap(bool categoryUnlocked,bool standard,bool unlocked,bool saved,bool usable) =>
        categoryUnlocked&&standard&&unlocked&&!saved&&usable;
    internal static bool CanSelectMode(bool canonical,bool mapUnlocked,bool noSave,bool unlocked,bool usable) =>
        canonical&&mapUnlocked&&noSave&&unlocked&&usable;
}