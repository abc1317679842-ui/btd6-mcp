using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.DailyRewards;
using Il2CppAssets.Scripts.Unity.UI_New.Main.WorldItems;
using Il2CppAssets.Scripts.Unity.UI_New;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace BloonsAgent;

public sealed partial class Agent
{
    private readonly RewardMenuNavigationGuard rewardNav=new();
    private long rewardNavPress;
    private static long RewardNavPtr(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? value)=>value?.Pointer.ToInt64()??0;
    private static bool RewardNavVisible(Component? value)=>value!=null&&value.gameObject.activeInHierarchy;
    private static bool RewardNavBusy=>MenuManager.instance==null||MenuManager.instance.IsTransitioning||MenuManager.instance.IsClosingOrOpeningMenu||
        CurrentMenu?.isStillLoading==true||CurrentMenu?.isAnimatingWithCallback==true;
    private static T[] RewardNavWorld<T>(MainMenu main) where T:Behaviour
    {
        var ui=main.gameObject.scene;
        var world=SceneManager.GetSceneByName("MainMenuWorld");
        return new[]{ui,world}.Where(s=>s.IsValid()&&s.isLoaded).Distinct().SelectMany(s=>s.GetRootGameObjects().ToList())
            .Where(r=>r!=null&&r.activeInHierarchy).SelectMany(r=>r.GetComponentsInChildren<T>(false).ToList())
            .Where(x=>x!=null&&x.isActiveAndEnabled&&RewardNavVisible(x)).GroupBy(RewardNavPtr).Select(g=>g.First()).ToArray();
    }
    private static UnityEngine.UI.Selectable[] NativeCalendarBack(DailyRewardsScreen daily)
    {
        var scene=daily.gameObject.scene;
        if(!scene.IsValid()||!scene.isLoaded)return Array.Empty<UnityEngine.UI.Selectable>();
        var roots=scene.GetRootGameObjects().ToList().Where(r=>r!=null&&r.activeInHierarchy).ToArray();
        bool Bound(Button.ButtonClickedEvent e)=>e!=null&&Enumerable.Range(0,e.GetPersistentEventCount()).Count(i=>
            e.GetPersistentMethodName(i)==nameof(DailyRewardsScreen.BackClicked)&&RewardNavPtr(e.GetPersistentTarget(i))==RewardNavPtr(daily))==1;
        return roots.SelectMany(r=>r.GetComponentsInChildren<Button>(false).ToList()).Where(b=>Usable(b)&&Bound(b.onClick)).Cast<UnityEngine.UI.Selectable>()
            .Concat(roots.SelectMany(r=>r.GetComponentsInChildren<Lightbox>(false).ToList()).Where(b=>Usable(b)&&Bound(b.onClick)).Cast<UnityEngine.UI.Selectable>())
            .GroupBy(RewardNavPtr).Select(g=>g.First()).OrderBy(RewardNavPtr).ToArray();
    }
    private void ObserveRewardNavigation()
    {
        if(Ready||phase!="menu"||Popup||RewardNavBusy||rewardNav.Screen!=0&&rewardNav.Screen!=RewardNavPtr(CurrentMenu))rewardNav.Clear();
    }
    private object RewardNavigation(JsonElement j)
    {
        string action=Arg(j,"action"),screen=Menu;
        long now=Environment.TickCount64;
        var menu=CurrentMenu;
        bool clear=!Ready&&phase=="menu"&&!Popup&&!RewardNavBusy&&RewardNavVisible(menu)&&Game.Player?.Data!=null&&now-rewardNavPress>=350;
        var choices=new List<object>();
        var actions=new Dictionary<string,(long ptr,Action invoke)>(StringComparer.Ordinal);
        object? state=null;
        void Add(string key,Component? control,Action invoke){if(control!=null)actions.Add(key,(RewardNavPtr(control),invoke));}
        if(clear && (screen is "MainMenu" or "MainMenuUi")&&menu?.TryCast<MainMenu>() is {} main&&
            !main.isUnderMaintenance&&!main.hasPendingSaveWarning&&!main.isShowingPopups)
        {
            var chest=RewardNavWorld<OpenChest>(main);
            bool? readyFlag=chest.Length==1?chest[0].isChestReady:null;
            bool? readyNative=chest.Length==1?chest[0].IsChestReady():null;
            if(RewardMenuNavigationGuard.CanOpenCalendar(chest.Length,readyFlag,readyNative))Add("open_daily_calendar",chest[0],chest[0].OpenDailyRewardUI);
            var goal=Game.instance?.towerGoalUnlockManager;
            var boxes=RewardNavWorld<OpenGiftbox>(main).Where(b=>b.IsInteractable()&&Visible(b.container)).ToArray();
            bool giftReady=goal?.IsGiftboxReadyToOpen()==true;
            if(goal!=null&&RewardMenuNavigationGuard.CanOpenGift(boxes.Length,goal.IsThereAnUnachievedGoal(),giftReady))Add("open_tower_gift",boxes[0],boxes[0].OnInteract);
            state=new {dailyChestCount=chest.Length,dailyReady=readyFlag==readyNative?readyFlag:null,dailyIndex=Game.Player!.Data.dailyRewardIndex,
                giftCount=boxes.Length,giftReady,selected=Game.Player.Data.selectedTowerForUnlockProgression,
                progress=goal?.HasCurrentGoal()==true?(int?)goal.GetProgressForCurrentGoal():null,
                required=goal?.HasCurrentGoal()==true?(int?)goal.GetCurrentGoal():null};
        }
        else if(clear&&screen=="DailyRewardUI"&&menu?.TryCast<DailyRewardsScreen>() is {} daily)
        {
            var controls=NativeCalendarBack(daily);
            string previous=MenuManager.instance?.GetPreviousMenuName()??"";
            if(RewardMenuNavigationGuard.CalendarRoute(daily.gameObject.scene.name,previous,controls.Length))
                Add("back_calendar",daily,daily.BackClicked);
            var items=daily.GetComponentsInChildren<DailyRewardItem>(false).ToList().Where(x=>x!=null&&RewardNavVisible(x)&&x.loot!=null)
                .Select(x=>new {date=SafeLabel(x.date?.text??"",80),active=Visible(x.active),name=SafeLabel(x.loot.GetTitle()??"",300),type=x.loot.GetIl2CppType().Name,quantity=x.loot.GetQuantity()}).ToArray();
            state=new {index=Game.Player!.Data.dailyRewardIndex,items};
        }
        else if(clear&&screen=="TowerGiftBoxUI"&&menu?.TryCast<TowerGiftBoxScreen>() is {} gift)
        {
            var selected=Game.Player!.Data.selectedTowerForUnlockProgression??"";
            var highlighted=gift.currentlyHighlighted?.towerId??"";
            var panels=gift.panels.ToList().Where(p=>p!=null&&RewardNavVisible(p)&&!string.IsNullOrWhiteSpace(p.towerId)&&RewardNavPtr(p.towerGiftBoxScreen)==RewardNavPtr(gift)).ToArray();
            foreach(var panel in panels)
            {
                string id=panel.towerId;
                if(panels.Count(p=>p.towerId==id)!=1)continue;
                bool owned=Game.Player.HasUnlockedTower(id),locked=Visible(panel.isLockedObject),highlight=RewardNavPtr(panel)==RewardNavPtr(gift.currentlyHighlighted);
                var manager=Game.instance?.towerGoalUnlockManager;
                int? current=null,required=null;
                if(manager!=null&&manager.GetGoalDefForTowerId(id) is {} def&&def.towerId==id&&def.goal!=null){current=manager.GetProgressForTower(id);required=def.goal.ValueInt;}
                choices.Add(new {id,owned,locked,selected=selected==id,highlighted=highlight,current,required,remaining=RewardMenuNavigationGuard.Remaining(current,required)});
                                bool ordinaryGoal=manager!=null&&manager.IsThereAnUnachievedGoal()&&!manager.IsGiftboxReadyToOpen()&&RewardMenuNavigationGuard.Unfinished(current,required);
                // Typed native button fields with a unique visible panel identity. Never invoke getNow, payment or debug actions.
                if(ordinaryGoal&&RewardMenuNavigationGuard.CanSelect(owned,locked,highlight,Usable(panel.button))&&
                    RewardMenuNavigationGuard.DistinctControl(RewardNavPtr(panel.button),RewardNavPtr(gift.getNowButton),RewardNavPtr(gift.selectButton))&&
                    panels.Count(other=>RewardNavPtr(other.button)==RewardNavPtr(panel.button))==1)
                    Add("highlight:"+id,panel.button,panel.OnClicked);
                if(ordinaryGoal&&highlight&&id!=selected&&RewardMenuNavigationGuard.CanSelect(owned,locked,false,Usable(gift.selectButton))&&
                    RewardMenuNavigationGuard.DistinctControl(RewardNavPtr(gift.selectButton),RewardNavPtr(gift.getNowButton),RewardNavPtr(panel.button))&&
                    panels.All(other=>RewardNavPtr(other.button)!=RewardNavPtr(gift.selectButton)))
                    Add("select:"+id,gift.selectButton,gift.OnSelectButton);
            }
            if(gift.gameObject.scene.name=="TowerGiftBoxUI"&&RewardMenuNavigationGuard.IsMainRoute(MenuManager.instance?.GetPreviousMenuName()??""))
                Add("back_gift",gift,gift.BackClicked);
            state=new {selected,highlighted};
        }
        if(action!="state")
        {
            Require(actions.TryGetValue(action,out var a)&&rewardNav.Consume(RewardNavPtr(menu),action,a.ptr,Arg(j,"confirmation"),now),"Unknown, stale or unavailable ordinary reward navigation");
            rewardNavPress=now;a.invoke();return new {submitted=action};
        }
        return new {menu=screen,ready=clear&&state!=null,state,choices,actions=actions.Keys.ToArray(),
            confirmation=rewardNav.Bind(RewardNavPtr(menu),actions.Select(x=>(x.Key,x.Value.ptr)),now)};
    }
}
