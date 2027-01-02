using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Knowledge;
using UnityEngine.UI;

namespace BloonsAgent;

public sealed partial class Agent
{
        readonly ResourceMenuToken knowledgeGuard = new();
    private string knowledgeContext="";
    private void ObserveKnowledgeBinding()
    {
        var menu=CurrentMenu;
        string context="";
        try
        {
            if(!Ready&&phase=="menu"&&!Popup&&!MenuBusy&&ResourceVisible(menu)&&
                Menu is "MainMenu" or "MainMenuUi" or "KnowledgeMainUI" or "KnowledgeSkillTreeUI")
                context=Menu+":"+ResourcePtr(menu);
        }
        catch { }
        if(context==""||context!=knowledgeContext)
        {
            knowledgeGuard.Bind(null,Environment.TickCount64);
            knowledgeContext=context;
        }
    }
    private sealed record KnowledgePending(string id,int points,float money,int cost,long submittedAt);
    private KnowledgePending? knowledgePending;
    private object? knowledgeLastResult;
    private object KnowledgeMenu(JsonElement j,bool submit)
    {
        var menu=CurrentMenu; string screen=Menu;
        long now=Environment.TickCount64;
        bool blocked=Ready||phase!="menu"||Popup||MenuBusy||!ResourceVisible(menu)||
            menu?.isStillLoading==true||menu?.isAnimatingWithCallback==true||now-lastMenuPress<350;
        var actions=new Dictionary<string,Action>(StringComparer.Ordinal);
        var identities=new List<string>();
        var rows=new List<object>();
        var player=Game.Player;
        int points=player?.Data?.KnowledgePoints??-1;
        float money=player?.GetMonkeyMoney()??-1;
        var models=Game.instance?.model?.allKnowledge?.ToList() ?? new();
        string? selected=null; int? page=null;
        if(knowledgePending is { } pending && player != null)
        {
            bool learned=player.HasKnowledge(pending.id);
            // An asynchronous native purchase may complete long after an initial read.
            // Neither a timeout nor unchanged balances are evidence of cancellation.
            string outcome=KnowledgeMenuGuard.PendingState(learned,pending.points,pending.money,pending.cost,points,money);
            knowledgeLastResult=new {pending.id,learned,pointsBefore=pending.points,pointsAfter=points,
                moneyBefore=pending.money,moneyAfter=money,verified=outcome=="verified",outcome};
            if(outcome=="verified") { EarnedResourceGate.ReleaseVerified("knowledge",true); knowledgePending=null; }
        }
        void Add(string id,Button? button)
        {
            if(!Usable(button))return;
            actions[id]=()=>Press(button);
            identities.Add(id+":"+ResourcePtr(button));
        }
        void Back(){actions["back"]=()=>MenuManager.instance.Back();identities.Add("back:"+ResourcePtr(menu));}
        if(!blocked&&ResourceMainReady()&&(screen=="MainMenu"||screen=="MainMenuUi")&&menu?.TryCast<MainMenu>() is {} main)
            Add("open",main.knowledgeBtn);
        else if(!blocked&&screen=="KnowledgeMainUI"&&menu?.TryCast<KnowledgeMain>() is {} root)
        {
            var branches=root.knowledgeButtons?.ToList();
            if(branches!=null)for(int i=0;i<branches.Count;i++)
            {
                var go=branches[i];
                var button=go!=null&&go.activeInHierarchy?go.GetComponent<Button>()??go.GetComponentInChildren<Button>():null;
                if(!Usable(button))continue;
                string id="open_branch:"+i;
                rows.Add(new { id, name=ResourceText(go!.name),index=i });
                Add(id,button);
            }
            Back();
        }
        else if(!blocked&&screen=="KnowledgeSkillTreeUI"&&menu?.TryCast<KnowledgeSkillTree>() is {} tree&&tree.initialized)
        {
            page=tree.currPage;
            selected=tree.currSelectedBtn?.KnowledgeID;
            if(tree.allPages!=null&&page>=0&&page<tree.allPages.Count&&tree.allPages[page.Value]!=null)
            {
                var pageRoot=tree.allPages[page.Value];
                var buttons=tree.allSkillBtns?.ToList().Where(b=>b!=null&&ResourceVisible(b)&&b.transform.IsChildOf(pageRoot)&&!string.IsNullOrWhiteSpace(b.KnowledgeID)).ToArray()??Array.Empty<KnowledgeSkillBtn>();
                foreach(var b in buttons)
                {
                    string id=b.KnowledgeID;
                    var found=models.Where(m=>m!=null&&m.name==id).ToArray();
                    if(buttons.Count(x=>x.KnowledgeID==id)!=1||found.Length!=1)continue;
                    var model=found[0];
                    bool learned=player?.HasKnowledge(id)==true;
                    var requirements=model.prerequisiteIds?.ToArray()??Array.Empty<string>();
                    bool prereqs=player!=null&&requirements.All(x=>player.HasKnowledge(x));
                    int invested=models.Count(m=>m!=null&&m.category==model.category&&player?.HasKnowledge(m.name)==true);
                    bool costPaid=player?.Data?.paidForKnowledge?.Contains(id)==true;
                    int cost=costPaid?0:model.monkeyMoneyCost;
                    bool exactSelected=selected==id&&ResourcePtr(tree.currSelectedBtn)==ResourcePtr(b);
                    bool moneyVisible=exactSelected&&Visible(tree.selectedPanelMMObj);
                    bool priceMatches=KnowledgeMenuGuard.PriceMatches(cost,moneyVisible,moneyVisible?tree.selectedPanelMMTxt?.text:null,NativeNumberText.Language(),NativeNumberText.Formatted(cost));
                    bool eligible=KnowledgeMenuGuard.Eligible(learned,prereqs,invested,model.investmentRequired,points,money,cost);
                    bool canLearn=EarnedResourceGate.Clear&&HeroPurchaseGuard.CanSpend(heroPurchase.Pending!=null,knowledgePending!=null)&&eligible&&exactSelected&&priceMatches&&Usable(tree.selectedPanelAddPointsBtn);
                    rows.Add(new { id, name=exactSelected?ResourceText(tree.selectedPanelTitleTxt?.text):ResourceText(GameMenu.Locs?.GetText(id)),
                        category=model.category.ToString(),learned,eligible,prerequisites=requirements, prerequisitesMet=prereqs,
                        invested,requiredInvested=model.investmentRequired, pointsCost=1, monkeyMoneyCost=cost, originalMonkeyMoneyCost=model.monkeyMoneyCost,
                        costPaid, selected=exactSelected, canSelect=!exactSelected&&Usable(b.button),canLearn,nativeState=b.CurrState.ToString(),
                        selectedDescription=exactSelected?ResourceText(tree.selectedPanelDescTxt?.text,1200):null,
                        selectedPrerequisites=exactSelected?ResourceText(tree.selectedPanelPrereqTxt?.text):null, priceVisible=moneyVisible,priceMatches });
                    if(!exactSelected)Add("select:"+id,b.button);
                    if(canLearn)
                    {
                        string action="learn:"+id;
                        actions[action]=()=>{
                            Require(KnowledgeMenuGuard.Expected(j.GetProperty("expected_points").GetInt32(),j.GetProperty("expected_monkey_money").GetInt32(),cost),"Expected knowledge point or Monkey Money cost differs");
                            Require(EarnedResourceGate.TryAcquire("knowledge"),"Previous earned resource transaction unresolved");
                            knowledgePending=new KnowledgePending(id,points,money,cost,now);
                            Press(tree.selectedPanelAddPointsBtn);
                        };
                        identities.Add(action+":"+ResourcePtr(tree.selectedPanelAddPointsBtn)+":"+ResourcePtr(b));
                    }
                }
                Add("previous_branch",tree.pageLeftBtn);
                Add("next_branch",tree.pageRightBtn);
            }
            Back();
        }
        knowledgeContext=screen+":"+ResourcePtr(menu);
        string signature=JsonSerializer.Serialize(new { screen, pointer=ResourcePtr(menu),points,money,page,selected,rows,actions=identities.OrderBy(x=>x).ToArray() });
        if(blocked||actions.Count==0)knowledgeGuard.Bind(null,now);
        if(!submit)
        {
            string? token=blocked||actions.Count==0?null:knowledgeGuard.Bind(signature,now);
            return new { screen, blocked,points,monkeyMoney=money,page,selected, choices=rows,
                pending=knowledgePending,lastResult=knowledgeLastResult,resourceOwner=EarnedResourceGate.Owner,actions=token==null?Array.Empty<string>():actions.Keys.ToArray(),confirmation=token };
        }
        var actionKey=Arg(j,"action");
        Require(!blocked&&actions.TryGetValue(actionKey,out _),"Unknown or unavailable knowledge action; refresh state");
        Require(knowledgeGuard.Consume(Arg(j,"confirmation"),signature,now),"Stale knowledge token; refresh state");
        lastMenuPress=now;
        actions[actionKey]();
        return new { submitted=actionKey, verified=false };
    }
}
