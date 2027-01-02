namespace BloonsAgent;
internal sealed class ResourceMenuToken
{
    private string? bound,token;private long expires;
    internal string? Bind(string? signature,long now)
    {
        if(signature!=bound || token!=null&&now>=expires){bound=signature;token=signature==null?null:Guid.NewGuid().ToString("N");expires=now+15000;}
        return token;
    }
    internal bool Consume(string expected,string signature,long now)
    {
        if(bound!=signature||token==null||token!=expected||now>=expires)return false;
        token=null;return true;
    }
}
