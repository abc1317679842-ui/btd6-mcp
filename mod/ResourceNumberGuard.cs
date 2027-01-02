namespace BloonsAgent;
internal static class ResourceNumberGuard
{
    internal static bool PriceMatches(string? input,int expected,string? language)
    {
        if(expected<0)return false;string? s=NativeNumberGuard.Unwrap(input);if(s==null)return false;
        bool prefix=s.Length>0 && (s[0] is '$' or '\uff04' or '\u00a5' or '\uffe5');
        bool suffix=s.Length>0 && (s[^1] is '$' or '\uff04' or '\u00a5' or '\uffe5');
        if(prefix&&suffix)return false;
        if(prefix)s=s[1..].Trim();
        if(suffix)s=s[..^1].Trim();
        return NativeNumberGuard.TryInteger(s,language,out var v)&&v==expected;
    }
}
