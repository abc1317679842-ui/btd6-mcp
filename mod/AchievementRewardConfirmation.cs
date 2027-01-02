namespace BloonsAgent;

internal sealed class AchievementRewardConfirmation
{
    internal sealed record View(int id,long screen,long control,int index,string? stage,string? fingerprint);
    private View? bound;
    private string? token;
    private long expires;
    private static bool Valid(View v)=>v.id>=0&&v.screen!=0&&v.control!=0&&v.stage is "summary" or "panel" or "reveal"&&v.fingerprint!=null;
    internal string? Bind(View v,long now)
    {
        if(!Valid(v)){Clear();return null;}
        if(bound!=v||now>=expires){bound=v;token=Guid.NewGuid().ToString("N");expires=now+15000;}
        return token;
    }
    internal bool Consume(View v,string value,long now)
    {
        if(!Valid(v)||bound!=v||token!=value||now>=expires)return false;
        Clear();return true;
    }
    internal void Clear(){bound=null;token=null;expires=0;}
}
