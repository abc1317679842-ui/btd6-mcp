namespace BloonsAgent;

internal sealed class AchievementGuard
{
    internal sealed record View(int id,long screen,long panel,long button,int money,int knowledge,int lootCount,
        bool achieved,bool claimed,bool profileClaimed,bool visible,bool claimVisible,bool claimedVisible,
        bool enabled,bool exactBinding,bool ordinary,bool ready,double balance,string? fingerprint,long powerBaseline,long instaBaseline,int pointsBaseline);
    internal static bool CanClaim(View v) => v.id>=0 && v.screen!=0 && v.panel!=0 && v.button!=0 &&
        v.achieved && !v.claimed && !v.profileClaimed && v.visible && v.claimVisible && !v.claimedVisible &&
        v.enabled && v.exactBinding && v.ordinary && v.ready && v.money>=0 && v.knowledge>=0 && v.lootCount>0 &&
        double.IsFinite(v.balance) && v.balance>=0 && v.pointsBaseline>=0 && LootCount(v.fingerprint,"mm")==v.money &&
        LootCount(v.fingerprint,"knowledge")==v.knowledge && InventoryBaselineKnown(v.fingerprint,v.powerBaseline,v.instaBaseline);
    internal static bool ExactBinding(string? method,long target,long panel,int listeners) =>
        method=="Claim" && panel!=0 && panel==target && listeners==1;

    private sealed record Entry(View view,string token,long expires);
    private readonly Dictionary<int,Entry> entries=new();
    internal Dictionary<int,string> Bind(IEnumerable<View> views,long now)
    {
        var valid=views.Where(CanClaim).GroupBy(v=>v.id).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
        var next=new Dictionary<int,Entry>();
        foreach(var v in valid)
        {
            if(entries.TryGetValue(v.id,out var old) && old.view==v && now<old.expires)
                next[v.id]=old;
            else next[v.id]=new(v,Guid.NewGuid().ToString("N"),now+15000);
        }
        entries.Clear();
        foreach(var pair in next) entries[pair.Key]=pair.Value;
        return entries.ToDictionary(x=>x.Key,x=>x.Value.token);
    }
    internal bool Consume(View v,string token,long now)
    {
        if(!CanClaim(v)||!entries.TryGetValue(v.id,out var entry)||entry.view!=v||entry.token!=token||now>=entry.expires) return false;
        // Consume the entire view set after a claim. No token for another item survives.
        entries.Clear();return true;
    }
    internal long BoundScreen => entries.Count==0 ? 0 : entries.Values.First().view.screen;
    internal void Clear()=>entries.Clear();
    internal static string Receipt(bool profileClaimed,double before,double after,int expectedMoney,long elapsed)
    {
        if(!profileClaimed) return elapsed>=10000?"unconfirmed_review":"pending";
        if(!double.IsFinite(before)||!double.IsFinite(after)||before<0||after<0||expectedMoney<0) return "balance_unavailable_review";
        return Math.Abs(after-before-expectedMoney)<=0.51 ? "verified_profile_and_money" : elapsed>=10000 ? "claimed_balance_mismatch_review" : "pending_balance";
    }
    internal static string ReceiptWithPoints(bool profile,double before,double balance,int money,long elapsed,int beforePoints,int points,int expectedPoints)
    {
        var status=Receipt(profile,before,balance,money,elapsed);
        if(status!="verified_profile_and_money")return status;
        return beforePoints>=0&&expectedPoints>=0&&(long)points==(long)beforePoints+expectedPoints?"verified_profile_money_and_points":"claimed_points_mismatch_review";
    }
    // Only exact, known ordinary resource rewards may be dismissed automatically.
    internal static string? RewardFingerprint(int money,int points,IEnumerable<(string type,int quantity,bool limited)> entries)
    {
        var list=entries.ToArray();
        if(list.Length==0||list.Any(x=>x.quantity<=0||x.limited||x.type is not ("MonkeyMoneyLoot" or "KnowledgePointsLoot" or "PowerLoot" or "RandomPowerLoot" or "InstaMonkeyLoot" or "RandomInstaMonkeyLoot")))return null;
        if(list.Where(x=>x.type=="MonkeyMoneyLoot").Sum(x=>(long)x.quantity)!=money||
           list.Where(x=>x.type=="KnowledgePointsLoot").Sum(x=>(long)x.quantity)!=points)return null;
                var categories=new Dictionary<string,string>(StringComparer.Ordinal){{"MonkeyMoneyLoot","mm"},{"KnowledgePointsLoot","knowledge"},{"PowerLoot","power"},{"RandomPowerLoot","power"},{"InstaMonkeyLoot","insta"},{"RandomInstaMonkeyLoot","insta"}};
        return string.Join(";",list.GroupBy(x=>categories[x.type]).OrderBy(x=>x.Key,StringComparer.Ordinal).Select(g=>g.Key+":"+g.Sum(x=>(long)x.quantity)));
    }
    internal static bool RewardAllowed(string? expected,string? actual,bool verified,bool correctRoute,bool stable,long now,long expiry)
        => expected!=null&&expected==actual&&verified&&correctRoute&&stable&&now<expiry;
    internal static bool PanelAllowed(long panel,long generic,bool visible,bool interactable,bool alreadySubmitted)
        => panel!=0&&panel==generic&&visible&&interactable&&!alreadySubmitted;    // The previously paid/earned resource state must already be exactly verified.
    // A grace timeout only permits release of a confirmed receipt on a clear native return, never an unconfirmed claim.
    internal static bool CanReleaseReceipt(bool verified,bool clearReturn,bool fingerprintKnown,bool rewardSeen,bool away,long now,long expiry)
        => verified&&clearReturn&&(!fingerprintKnown||rewardSeen||away||now>=expiry);
    internal static bool ButtonStageAllowed(long control,int index,long submittedControl,int submittedIndex)
        => control!=0&&(control!=submittedControl||index!=submittedIndex);
    internal static long LootCount(string? fingerprint,string category)
    {
        if(fingerprint==null)return -1;
        foreach(string entry in fingerprint.Split(';'))
        {
            var pair=entry.Split(':');
            if(pair.Length!=2||!long.TryParse(pair[1],out long count)||count<=0)return -1;
            if(pair[0]==category)return count;
        }
        return 0;
    }
    internal static bool InventoryBaselineKnown(string? fingerprint,long powers,long instas)
    {
        long expectedPowers=LootCount(fingerprint,"power"),expectedInstas=LootCount(fingerprint,"insta");
        return expectedPowers>=0&&expectedInstas>=0&&(expectedPowers==0||powers>=0)&&(expectedInstas==0||instas>=0);
    }
    internal static bool InventoryObserved(string? fingerprint,long powerBefore,long powerAfter,long instaBefore,long instaAfter)
    {
        long powers=LootCount(fingerprint,"power"),instas=LootCount(fingerprint,"insta");
        return powers>=0&&instas>=0&&(powers==0||powerBefore>=0&&powerAfter>=powerBefore&&powerAfter-powerBefore==powers)&&
            (instas==0||instaBefore>=0&&instaAfter>=instaBefore&&instaAfter-instaBefore==instas);
    }
    internal static bool StableVerifiedReturn(bool verified,bool clearNativePage,bool nativeClaimed,long elapsed,long stableAge)
        => verified&&clearNativePage&&nativeClaimed&&elapsed>=1200&&stableAge>=650;
    internal static bool RewardPanelAllowed(string? fingerprint,long panel,long generic,long power,long insta,bool powerIapVisible,
        bool visible,bool interactable,bool alreadySubmitted)
        => panel!=0&&(panel==generic||panel==power&&!powerIapVisible&&LootCount(fingerprint,"power")>0||
            panel==insta&&LootCount(fingerprint,"insta")>0)&&visible&&interactable&&!alreadySubmitted;
    internal sealed class StableTracker
    {
        internal long Screen {get;private set;}
        private long since;
        internal void Observe(long screen,bool nativeClaimed,long now)
        {
            if(screen==0||!nativeClaimed){Clear();return;}
            if(Screen!=screen||now<since){Screen=screen;since=now;}
        }
        internal long Age(long now)=>Screen!=0&&now>=since?now-since:0;
        internal void Clear(){Screen=0;since=0;}
    }
    // A visible next control may reveal a panel; once the real panel becomes interactive,
    // close that distinct stage even if the next control still exists but has already been submitted.
    internal static string? SelectRewardStage(bool routeAllowed,bool summaryVisible,bool summaryReady,
        bool panelReady,bool panelAlreadyClosed,bool controlsVisible,bool nextReady)
    {
        if(!routeAllowed)return null;
        if(summaryVisible)return summaryReady?"summary":null;
        if(panelReady)return "panel";
        if(panelAlreadyClosed)return null;
        return controlsVisible&&nextReady?"reveal":null;
    }
}
