using Il2CppAssets.Scripts.Models.Store.Loot;
using Il2CppAssets.Scripts.Unity.UI_New.Rewards;

namespace BloonsAgent;

public sealed partial class Agent
{
    private object AchievementRewardMenu(JsonElement j,bool submit)
    {
        long now=Environment.TickCount64;
        var achievement=pendingAchievement;
        var rewards=CurrentMenu?.TryCast<RewardsScreen>();
        bool clear=!Ready&&phase=="menu"&&!Popup&&!AchievementMenuBusy&&Menu=="RewardsUI"&&AchievementVisible(rewards)&&Game.Player!=null;
        if(!clear||achievement==null||rewards==null)
        {
            achievementRewardConfirmation.Clear();
            Require(!submit,"No identified achievement reward is open");
            return new {menu=Menu,ready=false};
        }
        bool claimed=Game.Player!.GetAchievementClaimed(achievement.id);
        bool verified=AchievementGuard.ReceiptWithPoints(claimed,achievement.before,Game.Player.GetMonkeyMoney(),
            achievement.expectedMoney,now-achievement.submitted,achievement.pointsBefore,Game.Player.Data.KnowledgePoints,achievement.knowledge)=="verified_profile_money_and_points";
        var inventory=AchievementInventory();
        verified=verified&&AchievementGuard.InventoryObserved(achievement.fingerprint,achievement.powerBefore,inventory.powers,achievement.instaBefore,inventory.instas);
        var loot=rewards.combinedLootSet;
        string? actual=loot==null?null:AchievementGuard.RewardFingerprint(loot.GetMonkeyMoney(),loot.GetKnowledgePoints(),
            loot.ToList().Select(x=>x==null?("",0,false):(x.GetIl2CppType().Name,x.GetQuantity(),x.isLimitedTimeItem)));
        bool route=AchievementGuard.RewardAllowed(achievement.fingerprint,actual,verified,
            !achievementRewardAway&&achievementRewardScreen==AchievementPtr(rewards),
            !rewards.IsCurrentlyAnimatingAllLoot&&now-lastAchievementPress>=350,now,achievement.submitted+60000);
        var panel=rewards.activePanel;
        bool shown=Visible(rewards.summaryScreen),controls=Visible(rewards.controlsObject);
        bool sameClosed=achievementRewardPanel!=0&&achievementRewardIndex==rewards.lootIndex;
        bool panelReady=route&&panel!=null&&AchievementGuard.RewardPanelAllowed(achievement.fingerprint,AchievementPtr(panel),AchievementPtr(rewards.genericRewardPanel),
            AchievementPtr(rewards.powerRewardPanel),AchievementPtr(rewards.instaMonkeyRewardPanel),Visible(rewards.powerRewardPanel?.iapBackground),
            AchievementVisible(panel),panel.interactable,sameClosed);
        bool summaryReady=Usable(rewards.summaryOkButton)&&AchievementGuard.ButtonStageAllowed(AchievementPtr(rewards.summaryOkButton),rewards.lootIndex,achievementRewardControl,achievementRewardControlIndex);
        bool nextReady=Usable(rewards.nextBtn)&&AchievementGuard.ButtonStageAllowed(AchievementPtr(rewards.nextBtn),rewards.lootIndex,achievementRewardControl,achievementRewardControlIndex);
        string? stage=AchievementGuard.SelectRewardStage(route,shown,summaryReady,panelReady,sameClosed,controls,nextReady);
        var button=stage=="summary"?rewards.summaryOkButton:rewards.nextBtn;
        long control=stage=="panel"?AchievementPtr(panel):AchievementPtr(button);
        var view=new AchievementRewardConfirmation.View(achievement.id,AchievementPtr(rewards),control,rewards.lootIndex,stage,actual);
        if(submit)
        {
            Require(achievementRewardConfirmation.Consume(view,Arg(j,"confirmation"),now),"Stale or unavailable achievement reward; refresh reward_state");
            lastAchievementPress=now;
            if(stage=="panel"&&panel!=null){achievementRewardPanel=AchievementPtr(panel);achievementRewardIndex=rewards.lootIndex;panel.Close();}
            else if(stage is "summary" or "reveal"){achievementRewardControl=control;achievementRewardControlIndex=rewards.lootIndex;Press(button);}
            else throw new InvalidOperationException("No native reward stage");
            return new {submitted=stage,id=achievement.id};
        }
        return new {menu=Menu,id=achievement.id,verified,expected=achievement.fingerprint,actual,stage,lootIndex=rewards.lootIndex,
            confirmation=achievementRewardConfirmation.Bind(view,now)};
    }
}
