using System.Text.RegularExpressions;

namespace BloonsAgent;

// Only a single, free informational button can be acknowledged. Compare
// against the current game's own translations, never player-supplied phrases.
internal sealed class NoticeGuard
{
    internal sealed record View(string match, long popup, long button, long callback, string type,
        string title, string body, string label, bool payment, bool choice, bool spinner);
    private View? bound;
    private string? token;

    private static string Plain(string value) =>
        Regex.Replace(Regex.Replace(System.Net.WebUtility.HtmlDecode(value).Replace("\\n","\n"), "<[^>]*>", ""), @"\s+", " ").Trim();

    internal static bool SingleOk(bool usable, int count, bool exact, int activePopups) =>
        usable && count == 1 && exact && activePopups == 1;
    internal static string? Identify(View v, bool coop, string mode, Func<string, string> lookup,
        bool soloPlaying = false, int activePopups = 0, string? nativeDefaultOk = null,
        bool soloVictory = false, bool freeplay = false)
    {
        if (v.type != "Popup" || v.payment || v.choice || v.spinner || v.button == 0 ||
            v.title.Length > 300 || v.body.Length > 2000 || v.label.Length > 80) return null;
        bool Same(string value, string key)
        {
            string expected = lookup(key);
            return !string.IsNullOrWhiteSpace(expected) && expected != key && Plain(value) == Plain(expected);
        }
        string nativeOk = lookup("OK");
        if ((string.IsNullOrWhiteSpace(nativeOk) || Plain(v.label) != Plain(nativeOk)) &&
            (string.IsNullOrWhiteSpace(nativeDefaultOk) || Plain(v.label) != Plain(nativeDefaultOk))) return null;
        if (coop)
        {
            foreach (string key in new[] { "GameContinued", "GameRestarted" })
                if (Same(v.body, key + "Description") &&
                    (string.IsNullOrWhiteSpace(v.title) || Same(v.title, key + "Title"))) return key;
        }
        var id = mode.ToLowerInvariant();
        if ((id is "clicks" or "impoppable" or "halfcash" or "deflation" or "apopalypse") &&
            Same(v.title, "et_" + id + "title") && Same(v.body, "et_" + id + "description"))
            return "mode_rules";

        // Only explicitly listed informational introductions during ordinary solo play.
        // No universal confirmation, account prompts, progression choices or purchases.
        if (!coop && soloPlaying && activePopups == 1)
        {
            if (Same(v.title, "ChangeTargeting") && Same(v.body, "TargetingOptionFirstTimePopup"))
                return "bloon_tip_targeting";
            foreach (string key in new[] {
                "blackbloons", "camobloons", "camoreminder", "ceramicbloons", "fortifiedbloons",
                "leadbloons", "moabclassbloons", "purplebloons", "regrowbloons", "whitebloons", "bad", "zomg",
                "activatedabilities", "autostart", "aurabloon", "diamondbloon", "dynamitebloon",
                "glassbloon", "golden", "retributionbloon", "ringleaderbloon"
            })
                if (Same(v.title, "ft_" + key + "title") && Same(v.body, "ft_" + key + "description"))
                    return "bloon_tip_" + key;
        }
        if (!coop && activePopups == 1 && (soloPlaying || soloVictory))
        {
            bool Pair(string key) => Same(v.title, "ft_" + key + "title") && Same(v.body, "ft_" + key + "description");
            // Specific informational descriptions, not authorization to purchase, use a power,
            // spend XP or change the profile. The outer no-payment/no-choice checks still apply.
            foreach (string key in new[] {"bananafarm", "lowstamina", "monkeyknowledge", "monkeyteams",
                "paragon", "powers", "sandboxmode", "sheriffplaced", "trackremovable", "ultimatepower"})
                if (Pair(key)) return "progression_tip_" + key;

            if (Same(v.title, "ft_upgradesremindertitle"))
            {
                const string bodyKey = "ft_upgradesreminderdescription";
                string expected = lookup(bodyKey);
                if (!string.IsNullOrWhiteSpace(expected) && expected != bodyKey && expected.Contains("{INPUT_TYPE}") &&
                    expected.IndexOf("{INPUT_TYPE}", StringComparison.Ordinal) == expected.LastIndexOf("{INPUT_TYPE}", StringComparison.Ordinal))
                {
                    // Only exact native text substitutions, never a wildcard.
                    foreach (string key in new[] {"Click", "Tap", "Select"})
                    {
                        string input = lookup(key);
                        if (!string.IsNullOrWhiteSpace(input) && input.Length <= 40 && !input.Contains('{') &&
                            !input.Contains('}') && Plain(v.body) == Plain(expected.Replace("{INPUT_TYPE}", input)))
                            return "progression_tip_upgradesreminder";
                    }
                }
                if (Same(v.body, bodyKey)) return "progression_tip_upgradesreminder";
            }

            if (freeplay)
                foreach (string key in new[] {"freeplay", "challengefreeplay"})
                    if (Same(v.title, "et_" + key + "title") && Same(v.body, "et_" + key + "description"))
                        return "mode_rules_" + key;
        }
        return null;
    }

    public string? Bind(View? current)
    {
        if (current != bound)
        {
            bound = current;
            token = current == null ? null : Guid.NewGuid().ToString("N");
        }
        return token;
    }

    public bool Consume(string id)
    {
        if (token == null || id != token) return false;
        token = null;
        return true;
    }
}
