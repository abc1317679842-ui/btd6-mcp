using Il2CppAssets.Scripts.Unity.Menu;
using UnityEngine.UI;
namespace BloonsAgent;
public sealed partial class Agent
{
    private static bool ResourceVisible(Component? value) => value!=null&&value.gameObject.activeInHierarchy;
    private static bool ResourceMainReady() => !Ready&&!Popup&&!MenuBusy&&
        CurrentMenu?.TryCast<Il2CppAssets.Scripts.Unity.UI_New.Main.MainMenu>() is {} main&&
        Menu is "MainMenu" or "MainMenuUi"&&ResourceVisible(main)&&Usable(main.playBtn)&&
        !main.isStillLoading&&!main.isAnimatingWithCallback&&!main.isUnderMaintenance&&!main.hasPendingSaveWarning&&!main.isShowingPopups;
    private static bool ResourceMonkeyMoneyMatches(string? label,int value) => value>0 && (NativeNumberGuard.ExactNativePrice(label,value,NativeNumberText.Formatted(value)) || ResourceNumberGuard.PriceMatches(label,value,NativeNumberText.Language()));
    private static long ResourcePtr(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? value) => value?.Pointer.ToInt64() ?? 0;
    private static string ResourceText(string? value,int limit=200) => value==null?"":SafeLabel(value,limit)??"";
    private static Button[] ResourceBoundButtons(GameMenu screen,string expected)
    {
        var scene=screen.gameObject.scene;
        var roots=scene.IsValid()&&scene.isLoaded?scene.GetRootGameObjects().ToList():new List<GameObject>{screen.gameObject};
        return roots.Where(r=>r!=null&&r.activeInHierarchy).SelectMany(r=>r.GetComponentsInChildren<Button>(false).ToList())
            .Where(Usable).GroupBy(ResourcePtr).Select(g=>g.First()).Where(b=>b.onClick.GetPersistentEventCount()==1 &&
                b.onClick.GetPersistentMethodName(0)==expected && ResourcePtr(b.onClick.GetPersistentTarget(0))==ResourcePtr(screen)).ToArray();
    }
}
