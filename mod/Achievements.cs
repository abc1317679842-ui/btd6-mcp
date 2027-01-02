using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Achievements;

namespace BloonsAgent;

public sealed partial class Agent
{
    private static bool AchievementVisible(Component? value)=>value!=null&&value.gameObject.activeInHierarchy;
    private static bool AchievementMenuBusy=>MenuManager.instance==null||MenuManager.instance.IsTransitioning||MenuManager.instance.IsClosingOrOpeningMenu||
        CurrentMenu?.isStillLoading==true||CurrentMenu?.isAnimatingWithCallback==true;
    private static bool AchievementMainReady()=>Menu is "MainMenu" or "MainMenuUi"&&CurrentMenu?.TryCast<MainMenu>() is {} native&&
        AchievementVisible(native)&&!Ready&&!Popup&&!AchievementMenuBusy&&!native.isUnderMaintenance&&!native.hasPendingSaveWarning&&!native.isShowingPopups;
    private readonly AchievementGuard achievementGuard=new();
    private readonly AchievementRewardConfirmation achievementRewardConfirmation=new();
    private static long AchievementPtr(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase? value)=>value?.Pointer.ToInt64()??0;
    private sealed record PendingAchievement(int id,int expectedMoney,int knowledge,float before,int pointsBefore,long submitted,string? fingerprint,long powerBefore,long instaBefore);
    private long achievementRewardScreen,achievementRewardPanel,achievementRewardControl; private int achievementRewardIndex=-1,achievementRewardControlIndex=-1; private bool achievementRewardAway;
    private PendingAchievement? pendingAchievement;
    private object? lastAchievementReceipt;
    private long lastAchievementPress,achievementNextStableProbe;
    private readonly AchievementGuard.StableTracker achievementStable = new();
    private static (long powers,long instas) AchievementInventory()
    {
        var data=Game.Player?.Data;
        if(data==null)return (-1,-1);
        long powers=-1,instas=-1;
        try { if(data.powersData!=null){long sum=0;foreach(var x in data.powersData.Values)sum+=x.Quantity;powers=sum;} }catch{}
        try { if(data.instaTowers!=null){long sum=0;foreach(var group in data.instaTowers.Values)foreach(var x in group.ToList())sum+=x.Quantity;instas=sum;} }catch{}
        return (powers,instas);
    }
    private bool AchievementPageReady(AchievementsScreen? screen)
        => !Ready&&phase=="menu"&&!Popup&&!AchievementMenuBusy&&Menu=="AchievementsUI"&&screen!=null&&AchievementVisible(screen)&&
           !screen.isClosed&&!screen.isStillLoading&&!screen.isAnimatingWithCallback&&(screen.achievementLoadingTask==null||
           screen.achievementLoadingTask.IsCompleted&&!screen.achievementLoadingTask.IsFaulted&&!screen.achievementLoadingTask.IsCanceled);
    private static bool NativeAchievementClaimed(AchievementsScreen screen,int id)
    {
        if(screen.achievementPanels==null)return false;
        var panels=screen.achievementPanels.ToList().Where(x=>x!=null&&AchievementVisible(x)&&x.GetActiveAchievement()?.Id==id).ToArray();
        return panels.Length==1&&panels[0].GetActiveAchievement().Claimed&&AchievementVisible(panels[0].claimedGroup)&&!AchievementVisible(panels[0].claimGroup);
    }
    private void ObserveAchievementContext()
    {
        if(pendingAchievement is {} p)
        {
            var stablePage=CurrentMenu?.TryCast<AchievementsScreen>();
            long now=Environment.TickCount64;
            if(!AchievementPageReady(stablePage)||achievementStable.Screen!=0&&achievementStable.Screen!=AchievementPtr(stablePage))
            { achievementStable.Clear(); achievementNextStableProbe=0; }
            else if(now>=achievementNextStableProbe)
            {
                achievementNextStableProbe=now+100;
                // This is the only observer of native claimed-panel stability; sample while a receipt is pending only.
                achievementStable.Observe(AchievementPtr(stablePage),NativeAchievementClaimed(stablePage!,p.id),now);
            }
            if(!Ready&&phase=="menu"&&Menu=="RewardsUI"&&CurrentMenu is {} rewardMenu)
            {
                if(!achievementRewardAway && achievementRewardScreen==0)achievementRewardScreen=AchievementPtr(rewardMenu);
                else if(achievementRewardScreen!=AchievementPtr(rewardMenu))achievementRewardAway=true;
            }
            else if(Menu!="AchievementsUI" && Menu!="" && !AchievementMenuBusy) achievementRewardAway=true;
        }
        if(Ready||phase!="menu"||Popup||Menu!="RewardsUI"||achievementRewardAway)achievementRewardConfirmation.Clear();
        long bound=achievementGuard.BoundScreen;
        if(bound==0) return;
        if(Ready || phase!="menu" || Popup || AchievementMenuBusy || Menu!="AchievementsUI" ||
            CurrentMenu?.TryCast<AchievementsScreen>() is not { } screen || AchievementPtr(screen)!=bound ||
            !AchievementVisible(screen) || screen.isClosed || screen.isStillLoading || screen.isAnimatingWithCallback ||
            screen.achievementLoadingTask!=null && (!screen.achievementLoadingTask.IsCompleted || screen.achievementLoadingTask.IsFaulted || screen.achievementLoadingTask.IsCanceled))
            achievementGuard.Clear();
    }
    private object AchievementsMenu(JsonElement j)
    {
        string action=Arg(j,"action");
        if(action is "reward_state" or "next_reward") return AchievementRewardMenu(j,action=="next_reward");
        long now=Environment.TickCount64;
        bool ordinary=!Ready && phase=="menu" && !Popup && !AchievementMenuBusy && Game.Player!=null &&
            now-lastAchievementPress>=350;
        var menu=CurrentMenu;
        var screen=menu?.TryCast<AchievementsScreen>();
        float balance=Game.Player?.GetMonkeyMoney()??float.NaN;
        int points=Game.Player?.Data?.KnowledgePoints??-1;
        string? pendingStatus=null;
        if(pendingAchievement!=null && !Ready && Game.Player!=null)
        {
            var p=pendingAchievement!;
            bool profile=Game.Player.GetAchievementClaimed(p.id);
            pendingStatus=AchievementGuard.ReceiptWithPoints(profile,p.before,balance,p.expectedMoney,now-p.submitted,p.pointsBefore,points,p.knowledge);
            var inventory=AchievementInventory();
            bool inventoryVerified=AchievementGuard.InventoryObserved(p.fingerprint,p.powerBefore,inventory.powers,p.instaBefore,inventory.instas);
            lastAchievementReceipt=new { id=p.id,claimStatus=pendingStatus,profileClaimed=profile,
                beforeMoney=p.before,afterMoney=float.IsFinite(balance)?(float?)balance:null,
                expectedMonkeyMoney=p.expectedMoney,expectedKnowledge=p.knowledge,pointsBefore=p.pointsBefore,pointsAfter=points,otherRewardsVerified=inventoryVerified,powersBefore=p.powerBefore,powersAfter=inventory.powers,instasBefore=p.instaBefore,instasAfter=inventory.instas };
            bool clearReturn=ordinary&&(Menu=="AchievementsUI"&&screen!=null&&AchievementVisible(screen)&&!screen.isClosed&&!screen.isStillLoading&&!screen.isAnimatingWithCallback || AchievementMainReady());
            bool verified=pendingStatus=="verified_profile_money_and_points"&&(p.fingerprint==null||inventoryVerified);
            bool stableReturn=AchievementGuard.StableVerifiedReturn(verified,AchievementPageReady(screen)&&achievementStable.Screen==AchievementPtr(screen),
                screen!=null&&NativeAchievementClaimed(screen,p.id),now-p.submitted,achievementStable.Age(now));
            if(stableReturn||AchievementGuard.CanReleaseReceipt(verified,clearReturn,p.fingerprint!=null,achievementRewardScreen!=0,achievementRewardAway,now,p.submitted+60000))
            {
                if(EarnedResourceGate.ReleaseVerified("achievement",verified)) pendingAchievement=null;
            }
        }
        bool pageContext=Menu=="AchievementsUI" && screen!=null && AchievementVisible(screen) && !screen.isClosed &&
            !screen.isStillLoading && !screen.isAnimatingWithCallback;
        bool isPage=pageContext && (screen!.achievementLoadingTask==null || screen.achievementLoadingTask.IsCompleted &&
            !screen.achievementLoadingTask.IsFaulted && !screen.achievementLoadingTask.IsCanceled);
        if(action=="open")
        {
            achievementGuard.Clear();
            Require(ordinary && pendingAchievement==null && AchievementMainReady() && menu?.TryCast<MainMenu>() is { },"Open achievements from clear ordinary main menu");
            var main=menu!.TryCast<MainMenu>()!;
            Require(Usable(main.achievementsBtn),"Native achievement button unavailable");
            lastAchievementPress=now;Press(main.achievementsBtn);
            return new { submitted="open",menu=Menu };
        }
        if(action=="back")
        {
            achievementGuard.Clear();
            Require(ordinary && pageContext && pendingAchievement==null,"Wait for the clear ordinary achievements screen");
            lastAchievementPress=now;MenuManager.instance.Back();
            return new { submitted="back" };
        }
        Require(action is "list" or "claim","Unknown achievements action");
        var inventoryBaseline=AchievementInventory();
        var rows=new List<(AchievementGuard.View view,string? name, string[] lootTypes,float progress,int goal,bool coop, string? legend, AchievementPanel panel)>();
        if(ordinary && isPage && screen!.achievementPanels!=null)
        {
            foreach(var panel in screen.achievementPanels.ToList())
            {
                if(panel==null || !AchievementVisible(panel)) continue;
                var a=panel.GetActiveAchievement();
                if(a==null || !a.Visible || a.achievementModel==null) continue;
                var model=a.achievementModel;
                var loot=a.GetLootSet();
                int money=loot?.GetMonkeyMoney()??-1, knowledge=loot?.GetKnowledgePoints()??-1;
                var items=loot?.ToList()??new List<Il2CppAssets.Scripts.Models.Store.Loot.BaseLoot>();
                string[] lootTypes=items.Where(x=>x!=null).Select(x=>x.GetIl2CppType().Name).ToArray();
                string? fingerprint=loot==null?null:AchievementGuard.RewardFingerprint(money,knowledge,
                    items.Select(x=>x==null?("",0,false):(x.GetIl2CppType().Name,x.GetQuantity(),x.isLimitedTimeItem)));
                bool allLootKnown=fingerprint!=null&&AchievementGuard.InventoryBaselineKnown(fingerprint,inventoryBaseline.powers,inventoryBaseline.instas);
                string? legend=model.legendsName;
                bool ordinaryAchievement=string.IsNullOrEmpty(legend) && !lootTypes.Any(x=>x.Contains("Legend",StringComparison.OrdinalIgnoreCase));
                var button=panel.claimButton;
                bool binding=false;
                if(button!=null)
                {
                    int n=button.onClick.GetPersistentEventCount();
                    binding=Enumerable.Range(0,n).Any(i=>AchievementGuard.ExactBinding(
                        button.onClick.GetPersistentMethodName(i),AchievementPtr(button.onClick.GetPersistentTarget(i)),AchievementPtr(panel),n));
                }
                var view=new AchievementGuard.View(a.Id,AchievementPtr(screen),AchievementPtr(panel),AchievementPtr(button),money,knowledge,items.Count,
                    a.WasAchieved,a.Claimed,Game.Player!.GetAchievementClaimed(a.Id),AchievementVisible(panel),AchievementVisible(panel.claimGroup),
                    AchievementVisible(panel.claimedGroup),Usable(button),binding,ordinaryAchievement,
                    (pendingAchievement==null)&&EarnedResourceGate.Clear&&points>=0&&allLootKnown,balance,fingerprint,
                    AchievementGuard.LootCount(fingerprint,"power")>0?inventoryBaseline.powers:-1,
                    AchievementGuard.LootCount(fingerprint,"insta")>0?inventoryBaseline.instas:-1,points);
                rows.Add((view,SafeLabel(panel.titleText?.text??"",300),lootTypes,a.CurrentProgress,a.Goal,model.isCoop,legend,panel));
            }
        }
        // Duplicate visible IDs never produce a claim token.
        var unique=rows.GroupBy(x=>x.view.id).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
        if(action=="claim")
        {
            Require(ordinary && isPage && (pendingAchievement==null)&&EarnedResourceGate.Clear,"Claim unavailable while menu is unclear or previous receipt pending");
            int id=j.GetProperty("id").GetInt32();
            var found=unique.Where(x=>x.view.id==id).ToArray();
            Require(found.Length==1 && AchievementGuard.CanClaim(found[0].view),"Actual earned, unclaimed ordinary achievement not available");
            var row=found[0];string confirmation=Arg(j,"confirmation");
            Require(achievementGuard.Consume(row.view,confirmation,now),"Stale achievement confirmation; refresh list");
            // The fresh native claim token is already bound to the exact known reward fingerprint and relevant inventory baseline.
            achievementRewardScreen=achievementRewardPanel=achievementRewardControl=0; achievementRewardIndex=achievementRewardControlIndex=-1; achievementRewardAway=false;
            achievementStable.Clear(); achievementNextStableProbe=0;
            achievementRewardConfirmation.Clear();
            Require(EarnedResourceGate.TryAcquire("achievement"),"Another earned resource receipt is pending");
            pendingAchievement=new PendingAchievement(id,row.view.money,row.view.knowledge,balance,points,now,row.view.fingerprint,row.view.powerBaseline,row.view.instaBaseline);
            lastAchievementPress=now;Press(row.panel.claimButton);
            return new { submitted="claim",id,expectedMonkeyMoney=row.view.money,expectedKnowledge=row.view.knowledge,
                verification="Refresh achievements list for profile claim and balance; never repeat a submitted claim" };
        }
        var tokens=achievementGuard.Bind(unique.Select(x=>x.view),now);
        return new { menu=Menu,menuType=menu?.GetIl2CppType().Name,phase,busy=!ordinary,popup=Popup,
            pageReady=ordinary&&isPage,canOpen=ordinary&&pendingAchievement==null&&AchievementMainReady(),
            canBack=ordinary&&pageContext&&pendingAchievement==null,monkeyMoney=float.IsFinite(balance)?(float?)balance:null,
            receipt=lastAchievementReceipt,pending=pendingAchievement?.id,
            searchActive=screen!=null && !string.IsNullOrWhiteSpace(screen.searchField?.text),
            choices=unique.Select(x=>new { id=x.view.id,name=x.name,progress=float.IsFinite(x.progress)?(float?)x.progress:null,goal=x.goal,
                achieved=x.view.achieved,claimed=x.view.claimed,profileClaimed=x.view.profileClaimed, ordinary=x.view.ordinary,
                coop=x.coop,legend=x.legend,monkeyMoney=x.view.money,knowledgePoints=x.view.knowledge,lootTypes=x.lootTypes,
                nativeClaimVisible=x.view.claimVisible,nativeClaimedVisible=x.view.claimedVisible,
                nativeClaimEnabled=x.view.enabled,nativeBinding=x.view.exactBinding,rewardFingerprint=x.view.fingerprint,
                rewardSupported=x.view.fingerprint!=null&&AchievementGuard.InventoryBaselineKnown(x.view.fingerprint,x.view.powerBaseline,x.view.instaBaseline),
                canClaim=tokens.ContainsKey(x.view.id),confirmation=tokens.GetValueOrDefault(x.view.id) }).ToArray(),
            coverage="only actual active loaded achievement panels; not all uninstantiated/filtered achievement catalog" };
    }
}
