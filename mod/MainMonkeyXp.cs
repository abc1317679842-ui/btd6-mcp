using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.Scenes;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.MonkeySelect;
using Il2CppAssets.Scripts.Unity.UI_New.Upgrade;
using UnityEngine.UI;

namespace BloonsAgent;

public sealed partial class Agent
{
    private bool MainXpContext(GameMenu? menu) => Game.Player!=null&&TowerXpGuard.MainContext(Ready,phase=="menu",Popup,
        MenuBusy||menu?.isStillLoading==true||menu?.isAnimatingWithCallback==true,XpVisible(menu),
        InGameData.Editable?.selectedCoopMode==true,InGameData.Editable?.selectedCouchMode==true);

    // Own the narrow native main-screen readiness predicate here, independent of any other PR.
    private bool MainXpReady(MainMenu main) => TowerXpGuard.MainXpReady(MainXpContext(main)&&XpPtr(CurrentMenu)==XpPtr(main),
        Menu,main.GetIl2CppType().Name,Usable(main.playBtn),Usable(main.monkeysBtn),
        main.isUnderMaintenance,main.hasPendingSaveWarning,main.isShowingPopups,Game.Player!=null);
    private bool MainXpScope()
    {
        var menu = CurrentMenu;
        return TowerXpGuard.MainScope(Ready, phase == "menu", Popup,
            MenuBusy || menu?.isStillLoading == true || menu?.isAnimatingWithCallback == true,
            XpVisible(menu), Menu, menu?.GetIl2CppType().Name ?? "",
            InGameData.Editable?.selectedCoopMode==true,InGameData.Editable?.selectedCouchMode==true) &&
            menu?.TryCast<UpgradeScreen>() != null && Game.Player!=null;
    }

    private object MainMonkeyMenu(JsonElement j)
    {
        Require(MainXpContext(CurrentMenu), "Clear ordinary, non-co-op main-menu context required");
        string action = Arg(j, "action");
        var current = CurrentMenu;
        if (action == "open" && current?.TryCast<MainMenu>() is { } main)
        {
            Require(MainXpReady(main), "Wait for a clear ordinary main menu and usable native Monkeys button");
            Press(main.monkeysBtn);
            return new { submitted = action };
        }
        if (action == "back" && MainXpScope())
        {
            MenuManager.instance.Back();
            return new { submitted = action };
        }
        var screen = current?.TryCast<MonkeySelectMenu>() ??
            throw new InvalidOperationException("Open Monkeys from main first");
        Require(Menu == "MonkeySelectUI" && screen.GetIl2CppType().Name=="MonkeySelectMenu" && MainXpContext(screen), "Wait for native ordinary MonkeySelectUI");
        if (action == "back")
        {
            MenuManager.instance.Back();
            return new { submitted = action };
        }
        var groups = screen.monkeyGroupButtons.ToList().Where(g => g != null && XpVisible(g) &&
            !string.IsNullOrWhiteSpace(g.groupName)).ToArray();
        var items = screen.towerButtons.ToList().Where(t => t != null && XpVisible(t) &&
            !string.IsNullOrWhiteSpace(t.towerId) && XpPtr(t.owner) == XpPtr(screen)).ToArray();
        if (action == "list")
        {
            return new {
                groups = groups.Select(g => new { id = g.groupName, selected = Visible(g.highlight), usable = Usable(g.button) }).ToArray(),
                choices = items.Select(t => {
                    bool owned = Game.Player.HasUnlockedTower(t.towerId, true);
                    float? xp = null;
                    if (owned)
                    {
                        float value = Game.Player.GetTowerXP(t.towerId);
                        if (float.IsFinite(value) && value >= 0) xp = value;
                    }
                    return new { id = t.towerId, category = t.towerSet.ToString(), owned, xp };
                }).ToArray(),
                previous = Usable(screen.buttonLeft), next = Usable(screen.buttonRight)
            };
        }
        if (action is "previous" or "next")
        {
            Press(action == "previous" ? screen.buttonLeft : screen.buttonRight);
            return new { submitted = action };
        }
        string id = Arg(j, "id");
        if (action == "group")
        {
            var found = groups.Where(g => g.groupName == id && Usable(g.button)).ToArray();
            Require(found.Length == 1, "Choose a visible group ID");
            Press(found[0].button);
            return new { submitted = action, id };
        }
        Require(action == "inspect", "Unknown monkey menu action");
        var options = items.Where(t => t.towerId == id && Game.Player.HasUnlockedTower(id, true)).ToArray();
        Require(options.Length == 1, "Choose a visible owned monkey ID");
        var item = options[0];
        // The native MonkeySelect button is bound to this exact visible item's OnClick.
        // Do not invoke purchase/key/locked controls or make a speculative selection.
        var buttons = item.GetComponentsInChildren<Button>(false).ToList();
        var parent = item.GetComponentInParent<Button>();
        if (parent != null) buttons.Add(parent);
        var native = buttons.Where(Usable).GroupBy(XpPtr).Select(g => g.First()).Where(b =>
            Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i =>
                b.onClick.GetPersistentMethodName(i) == nameof(MonkeyButton.OnClick) &&
                XpPtr(b.onClick.GetPersistentTarget(i)) == XpPtr(item))).ToArray();
        Require(native.Length == 1, "Native visible owned monkey button not identified");
        item.OnClick();
        return new { submitted = action, id };
    }
}
