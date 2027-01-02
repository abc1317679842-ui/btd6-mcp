using Il2CppAssets.Scripts.Unity.Menu;
using Il2CppAssets.Scripts.Unity.UI_New.Main;
using Il2CppAssets.Scripts.Unity.UI_New.Main.HeroSelect;
using UnityEngine.UI;
namespace BloonsAgent;
public sealed partial class Agent
{
    private static readonly HeroPurchaseGuard heroPurchase = new();
    private static int? HeroMoney()
    {
        if(Game.Player==null)return null; float v=Game.Player.GetMonkeyMoney();
        return float.IsFinite(v)&&v>=0&&v<=int.MaxValue&&v==MathF.Truncate(v)?(int?)v:null;
    }
    private static string? NativeHeroPurchaseRoute(HeroUpgradeDetails screen, Button? button)
    {
        if(!Usable(button)) return null;
        var e=button!.onClick;
        // HeroDetailsUI has no serialized PurchaseHero listener in the installed scene.
        // Use the exact public native UI handler only for the genuine displayed buy button;
        // any ambiguous or foreign persistent event blocks rather than submitting both routes.
        return e.GetPersistentEventCount()==0?"native_purchase_handler":
            e.GetPersistentEventCount()==1&&e.GetPersistentMethodName(0)==nameof(HeroUpgradeDetails.PurchaseHero)&&ResourcePtr(e.GetPersistentTarget(0))==ResourcePtr(screen)?"persistent_button":null;
    }
    private static void ObserveHeroPurchase()
    {
        if(!heroPurchase.HasQuote) return;
        try { var screen=CurrentMenu?.TryCast<HeroUpgradeDetails>();heroPurchase.Observe(ResourcePtr(screen),!Ready&&!Popup&&!MenuBusy&&Menu=="HeroDetailsUI",screen?.DisplayedHeroId); }
        catch { heroPurchase.Observe(0,false); }
    }
    private object ResourceHeroMenu(JsonElement j)
    {
        var action = Arg(j,"action");
        if(action=="purchase_status")
        {
            var pending=heroPurchase.Pending;
            if(pending==null) return new { status="no_pending_purchase",resourceOwner=EarnedResourceGate.Owner };
            var owned=Game.Player.HasUnlockedHero(pending.Id,true);var currentBalance=HeroMoney();
            var status=heroPurchase.Status(owned,currentBalance);
            var result=new {status,id=pending.Id,price=pending.Price,balanceBefore=pending.Balance,monkeyMoney=currentBalance,owned,menu=Menu};
            if(status=="purchased") EarnedResourceGate.ReleaseVerified("hero",true);
            heroPurchase.Finish(owned,currentBalance);return result;
        }
        Require(!Ready && phase == "menu" && !Popup && MenuManager.instance != null && !MenuManager.instance.IsTransitioning &&
            !MenuManager.instance.IsClosingOrOpeningMenu, "Wait for a clear menu");
        var menu = CurrentMenu;
        if(menu?.TryCast<HeroPurchaseSplash>() is { } splash)
        {
            var screenName=Menu;
            string heroId=screenName.EndsWith("UnlockUI",StringComparison.Ordinal)?screenName[..^"UnlockUI".Length]:"";
            bool owned=!string.IsNullOrEmpty(heroId)&&Game.Player.HasUnlockedHero(heroId,true);
            var actualName=ResourceText(splash.heroName?.text);var expectedName=ResourceText(GameMenu.Locs?.GetText(heroId));
            bool titleMatches=!string.IsNullOrWhiteSpace(actualName)&&actualName==expectedName;
            var controls=ResourceBoundButtons(splash,nameof(HeroPurchaseSplash.MenuClicked));
            bool canDismiss=HeroPurchaseGuard.Splash(heroId,screenName,splash.GetIl2CppType().Name,owned,ResourceVisible(splash),MenuBusy,Popup,Ready,controls.Length==1,titleMatches);
            if(action=="list") return new {menu=screenName,displayed=heroId,heroName=actualName,owned,canDismissPurchase=canDismiss};
            Require(action=="dismiss_purchase"&&Arg(j,"id")==heroId&&canDismiss,"Only the exact visible owned hero reward may be dismissed");
            splash.MenuClicked();return new {submitted=action,id=heroId};
        }
        var main = menu?.TryCast<MainMenu>();
        if (action == "open" && main != null) { Require(ResourceMainReady(),"Return to clear ordinary main menu"); Press(main.heroesBtn); return new { submitted = action }; }
        var screen = menu?.TryCast<HeroUpgradeDetails>() ?? throw new InvalidOperationException("Open Heroes from the main menu first");
        Require(Menu=="HeroDetailsUI"&&!screen.isStillLoading&&!screen.isAnimatingWithCallback&&ResourceVisible(screen),"Wait for the ordinary Hero details screen");
        if (action == "back") { MenuManager.instance!.Back(); return new { submitted = action }; }
        float rawBalance=Game.Player.GetMonkeyMoney();float? balance=float.IsFinite(rawBalance)&&rawBalance>=0?rawBalance:null;
        var choices=screen.heroButtons.ToList().Where(b=>b!=null&&ResourceVisible(b)&&!string.IsNullOrWhiteSpace(b.HeroId)).Select(b=>{
            string heroId=b.HeroId;bool owned=Game.Player.HasUnlockedHero(heroId,true);
            bool lockedPrice=ResourceVisible(b.lockedMonkeyMoneyCostText),normalPrice=ResourceVisible(b.monkeyMoneyCostText);
            bool displayedMatches=lockedPrice&&ResourceMonkeyMoneyMatches(b.lockedMonkeyMoneyCostText.text,b.mmCost)||normalPrice&&ResourceMonkeyMoneyMatches(b.monkeyMoneyCostText.text,b.mmCost);
            bool priceKnown=HeroPurchaseGuard.HeroPriceKnown(owned,b.isIapOnly,lockedPrice||normalPrice,displayedMatches,b.mmCost,b.ShowMonkeyMoneyCost());
            int? price=priceKnown?b.mmCost:null;int? level=b.heroUnlockLevel>0?b.heroUnlockLevel:null;
            string requirement=owned?"owned":b.isIapOnly?"iap_only":priceKnown?"monkey_money":level!=null&&b.PlayerLevel<level?"player_level":"unknown";
            return new { id=heroId,name=ResourceText(GameMenu.Locs?.GetText(heroId)),owned, purchased=b.hasPurchasedHero,
                isIapOnly=b.isIapOnly,unlockLevel=level,playerLevel=b.PlayerLevel,requirement,monkeyMoneyPrice=price,
                affordable=priceKnown&&balance!=null?(bool?)(balance>=price):null };
        }).ToArray();
        if(action=="list")
        {
            var tiers=screen.heroUpgrades==null?Array.Empty<object>():screen.heroUpgrades.ToList().Where(u=>u!=null&&ResourceVisible(u)).Select(u=>(object)new {
                index=u.HeroIndex,levelText=ResourceText(u.upgradeIndex?.text),description=ResourceText(u.descriptions?.text,800) }).ToArray();
            var shown=choices.Where(h=>h.id==screen.DisplayedHeroId).ToArray();
            int price=shown.Length==1?shown[0].monkeyMoneyPrice??0:0;int money=HeroMoney()??-1;
            bool shownPrice=ResourceVisible(screen.purchaseCost)&&ResourceMonkeyMoneyMatches(screen.purchaseCost.text,price);
            bool buyVisible=Usable(screen.buyHeroButton)&&Visible(screen.buyHeroContainer);
            string? route=NativeHeroPurchaseRoute(screen,screen.buyHeroButton);
            bool canPrepare=shown.Length==1&&HeroPurchaseGuard.Eligible(shown[0].id,screen.DisplayedHeroId,shown[0].owned||shown[0].purchased,
                shown[0].isIapOnly,shown[0].requirement=="monkey_money",shownPrice,buyVisible,route!=null,price,money)&&EarnedResourceGate.Clear&&HeroPurchaseGuard.CanSpend(heroPurchase.Pending!=null,knowledgePending!=null);
            return new { choices,displayed=screen.DisplayedHeroId,canSelect=Usable(screen.selectButton),
                purchaseOffer=new {id=screen.DisplayedHeroId,price=price>0?(int?)price:null,monkeyMoney=money>=0?(int?)money:null,
                    detailPriceMatches=shownPrice,buyVisible,route,canPrepare,resourceOwner=EarnedResourceGate.Owner},
                selected=choices.Any(h=>h.id==screen.DisplayedHeroId&&h.owned)&&ResourceVisible(screen.selectedText)&&!Usable(screen.selectButton),monkeyMoney=balance,
                heroName=ResourceText(screen.heroName?.text),description=ResourceText(screen.heroDescription?.text,800),tiers };
        }
        var id = Arg(j, "id");
        var matching=choices.Where(h=>h.id==id).ToArray();
        Require(matching.Length==1,"Choose exactly one visible hero from list");
        var candidate=matching[0];
        if(action is "prepare_purchase" or "purchase")
        {
            Require(EarnedResourceGate.Clear&&HeroPurchaseGuard.CanSpend(heroPurchase.Pending!=null,knowledgePending!=null),"Finish verifying the previous earned resource transaction first");
            var heroButton=screen.heroButtons.ToList().Where(b=>b!=null&&ResourceVisible(b)&&b.HeroId==id).ToArray();
            int price=candidate.monkeyMoneyPrice??0;int money=HeroMoney()??-1;
            bool shownPrice=ResourceVisible(screen.purchaseCost)&&ResourceMonkeyMoneyMatches(screen.purchaseCost.text,price);
            bool buttonVisible=Usable(screen.buyHeroButton)&&Visible(screen.buyHeroContainer);
            string? route=NativeHeroPurchaseRoute(screen,screen.buyHeroButton);
            Require(heroButton.Length==1&&HeroPurchaseGuard.Eligible(id,screen.DisplayedHeroId,candidate.owned||candidate.purchased,candidate.isIapOnly,
                candidate.requirement=="monkey_money",shownPrice,buttonVisible,route!=null,price,money),"No exact visible affordable native Monkey Money purchase offer; no purchase submitted");
            var offer=new HeroPurchaseGuard.Offer(id,price,money,ResourcePtr(screen),ResourcePtr(screen.buyHeroButton),ResourcePtr(heroButton[0]),route!);
            if(action=="prepare_purchase")
            {
                var confirmation=heroPurchase.Prepare(offer,Environment.TickCount64);
                Require(confirmation!=null,"A prior purchase is unresolved; inspect purchase_status");
                return new {status="purchase_quote",id,name=candidate.name,price,monkeyMoney=money,confirmation,expiresSeconds=15};
            }
            Require(j.TryGetProperty("expected_price",out var ep)&&ep.TryGetInt32(out int expectedPrice)&&
                j.TryGetProperty("expected_balance",out var eb)&&eb.TryGetInt32(out int expectedBalance)&&
                heroPurchase.Consume(offer,Arg(j,"confirmation"),expectedPrice,expectedBalance,Environment.TickCount64,()=>EarnedResourceGate.TryAcquire("hero")),"Stale offer, changed price or balance, or missing exact one-time confirmation");
            if(route=="persistent_button") Press(screen.buyHeroButton);
            else screen.PurchaseHero();
            return new {submitted=action,id,price,balanceBefore=money,status="submitted_unverified"};
        }
        Require(action=="preview"&&(candidate.owned||candidate.requirement=="monkey_money"),"Choose an unlocked or visibly Monkey Money-priced hero to preview");
        screen.HeroButtonClicked(id);
        return new { submitted = action, id };
    }
}
