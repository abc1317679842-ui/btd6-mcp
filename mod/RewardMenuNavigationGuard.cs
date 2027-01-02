namespace BloonsAgent;
internal sealed class RewardMenuNavigationGuard
{
    internal static bool IsMainRoute(string previous)=>previous is "MainMenu" or "MainMenuUi";
    internal static bool CalendarRoute(string scene,string previous,int count)=>count>=0&&scene=="DailyRewardUI"&&IsMainRoute(previous);
    internal static bool CanOpenCalendar(int count,bool? flag,bool? native)=>count==1&&flag==false&&native==false;
    internal static bool CanOpenGift(int count,bool unfinished,bool ready)=>count==1&&unfinished&&!ready;
    internal static bool Unfinished(int? current,int? required)=>current.HasValue&&required.HasValue&&current.Value>=0&&required.Value>current.Value;
    internal static bool DistinctControl(long selected,long paid,long other)=>selected!=0&&paid!=0&&other!=0&&selected!=paid&&selected!=other;
    internal static bool CanSelect(bool owned,bool locked,bool already,bool usable)=>!owned&&!locked&&!already&&usable;
    internal static int? Remaining(int? current,int? required)=>current.HasValue&&required.HasValue&&current.Value>=0&&required.Value>0?Math.Max(0,required.Value-current.Value):null;
    private Dictionary<string,long> choices=new(StringComparer.Ordinal);
    internal long Screen {get;private set;}
    private string? token;
    private long expires;
    internal string? Bind(long screen,IEnumerable<(string action,long control)> actions,long now)
    {
        Clear();
        if(screen==0)return null;
        var valid=actions.Where(x=>x.control!=0).GroupBy(x=>x.action).Where(g=>g.Count()==1).Select(g=>g.Single()).ToDictionary(x=>x.action,x=>x.control,StringComparer.Ordinal);
        if(valid.Count==0)return null;
        choices=valid;Screen=screen;expires=now+15000;token=Guid.NewGuid().ToString("N");return token;
    }
    internal bool Consume(long screen,string action,long control,string value,long now)
    {
        if(Screen!=screen||control==0||token!=value||now>=expires||!choices.TryGetValue(action,out long expected)||expected!=control)return false;
        Clear();return true;
    }
    internal void Clear(){choices.Clear();Screen=0;token=null;expires=0;}
}
