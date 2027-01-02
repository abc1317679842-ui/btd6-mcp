using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
namespace BloonsAgent;
internal static class NativeNumberGuard
{
    private static readonly Dictionary<string,string> LanguageAliases=new(StringComparer.OrdinalIgnoreCase) {
        ["English"]="en-US",["ChineseSimplified"]="zh-CN",["SimplifiedChinese"]="zh-CN",["ChineseTraditional"]="zh-TW",
        ["TraditionalChinese"]="zh-TW",["Chinese"]="zh-CN",["Japanese"]="ja-JP",["Korean"]="ko-KR",
        ["German"]="de-DE",["French"]="fr-FR",["Spanish"]="es-ES",["SpanishLatinAmerica"]="es-MX",
        ["Portuguese"]="pt-BR",["PortugueseBrazil"]="pt-BR",["BrazilianPortuguese"]="pt-BR",["Italian"]="it-IT",
        ["Russian"]="ru-RU",["Polish"]="pl-PL",["Dutch"]="nl-NL",["Turkish"]="tr-TR",["Arabic"]="ar-SA",
        ["Thai"]="th-TH",["Danish"]="da-DK",["Swedish"]="sv-SE",["Norwegian"]="nb-NO",["Finnish"]="fi-FI",
        ["zh-Hans"]="zh-CN",["zh-Hant"]="zh-TW",["zh_CN"]="zh-CN",["zh_TW"]="zh-TW",["es_419"]="es-MX",
        ["pt_BR"]="pt-BR",["es_MX"]="es-MX",
    };
    private static CultureInfo? Culture(string? language)
    {
        if(string.IsNullOrWhiteSpace(language))return null;
        var code=language.Trim();
        if(LanguageAliases.TryGetValue(code,out var alias))code=alias;
        else code=code.Replace('_','-');
        try { return CultureInfo.GetCultureInfo(code); } catch(CultureNotFoundException) { return null; }
    }
    internal static string? Unwrap(string? input)
    {
        if(string.IsNullOrWhiteSpace(input)||input.Length>160)return null;
        string value=input.Trim();
        // Only balanced, known cosmetic TMP wrappers enclosing the entire value.
        for(int i=0;i<6 && value.StartsWith("<",StringComparison.Ordinal);i++)
        {
            var m=Regex.Match(value,@"^<(color=#[0-9a-fA-F]{3,8}|b|i|size=[0-9]{1,3}%?)>(.*)</(color|b|i|size)>$",RegexOptions.Singleline|RegexOptions.CultureInvariant);
            if(!m.Success||m.Groups[1].Value.Split('=')[0]!=m.Groups[3].Value)return null;
            value=m.Groups[2].Value.Trim();
        }
        return value.Contains('<')||value.Contains('>')?null:value;
    }
    private static bool IsGroup(char c, string? language)
    {
        var culture=Culture(language);
        if(culture==null)return c is '\u00a0' or '\u202f' or '\u066c' or '\u2009';
        var number=culture.NumberFormat;
        string group=number.NumberGroupSeparator, decimalSep=number.NumberDecimalSeparator;
        char n=c switch { '\uff0c'=>',','\uff0e'=>'.',_=>c };
        if(number.NumberDecimalSeparator==n.ToString())return false;
        if(group==n.ToString())return true;
        // Unicode space variants replace ordinary locale-space grouping, never punctuation.
        if(group.Length==1&&char.IsWhiteSpace(group[0]) && c is ' ' or '\u00a0' or '\u202f' or '\u2009')return true;
        if(group is "'" or "\u2019" && c is '\'' or '\u2019')return true;
        // Native Arabic grouping with Arabic-Indic digits has a dedicated non-decimal separator.
        return c=='\u066c' && culture.TwoLetterISOLanguageName=="ar";
    }
    internal static bool TryInteger(string? label,string? language,out int value)
    {
        value=0;string? text=Unwrap(label);
        if(text==null||text.Length==0)return false;
        int? digitBase=null; char? separator=null;var groups=new List<int>();int groupLength=0;
        long n=0;
        foreach(char c in text)
        {
            int d=CharUnicodeInfo.GetDecimalDigitValue(c);
            if(d>=0)
            {
                int b=c-d;
                if(digitBase.HasValue&&digitBase.Value!=b)return false;
                digitBase=b;groupLength++;n=n*10+d;if(n>int.MaxValue)return false;
            }
            else
            {
                if(!IsGroup(c,language)||groupLength==0)return false;
                if(separator!=null&&separator.Value!=c)return false;
                separator=c;groups.Add(groupLength);groupLength=0;
            }
        }
        if(groupLength==0)return false;
        if(separator!=null)
        {
            groups.Add(groupLength);
            // BTD6-supported locale formatting uses conventional 3-digit groups.
            if(groups[0]<1||groups[0]>3||groups.Skip(1).Any(x=>x!=3))return false;
            int first=CharUnicodeInfo.GetDecimalDigitValue(text[0]); if(first==0)return false;
        }
        value=(int)n;return true;
    }
     // The UI's actual native FormatInt(value,"N0") is stronger evidence than managed
    // CultureInfo (which may be unavailable/invariant in the mod runtime). Compare the
    // entire displayed price to that native formatted integer, never concatenate
    // digits out of arbitrary display strings or accept a different representation.
    internal static bool ExactNativePrice(string? input,int expected,string? nativeFormatted)
    {
        if(expected<0)return false;
        string? s=Unwrap(input),reference=Unwrap(nativeFormatted);
        if(s==null||reference==null||!string.Equals(s,reference,StringComparison.Ordinal))return false;
        if(TryInteger(reference,null,out var plain)&&plain==expected)return true;
        // Separators only qualify on exact match to the trusted native formatter.
        // Validate single 3-digit groups and one uniform digit script independently.
        var separator=reference.Where(c=>CharUnicodeInfo.GetDecimalDigitValue(c)<0).Distinct().ToArray();
        if(separator.Length!=1||separator[0] is not (',' or '.' or '\uff0c' or '\uff0e' or ' ' or '\u00a0' or '\u202f' or '\u2009' or '\u066c' or '\'' or '\u2019'))return false;
        var groups=reference.Split(separator[0]);
        if(groups.Length<2||groups[0].Length<1||groups[0].Length>3||CharUnicodeInfo.GetDecimalDigitValue(groups[0][0])<=0||
            groups.Skip(1).Any(g=>g.Length!=3)||groups.Any(g=>g.Any(c=>CharUnicodeInfo.GetDecimalDigitValue(c)<0)))return false;
        return TryInteger(string.Concat(groups),null,out var result)&&result==expected;
    }
    internal static bool XpMatches(string? input,int expected,string? language,string? localizedXp=null,string? unlockMessage=null,string? nativeFormatted=null)
    {
        if(expected<=0)return false;string? s=Unwrap(input);if(s==null)return false;
        // Actual native selected-upgrade heading is Locs["Unlock Message"].
        // Recognize only the exact current language text, once at the start.
        if(!string.IsNullOrWhiteSpace(unlockMessage))
        {
            string heading=unlockMessage.Trim();
            if(heading.Length<=100&&!heading.Any(c=>char.IsDigit(c)||c is '<' or '>' or '$' or '-' or '+')&&
                s.StartsWith(heading,StringComparison.Ordinal))
                s=s[heading.Length..].Trim();
        }
        foreach(var marker in new[]{"XP",localizedXp}.Where(m=>!string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.Ordinal))
        {
            if(marker!.Length>32||marker.Any(c=>char.IsDigit(c)||c is '<' or '>' or '$' or '-' or '+'))continue;
            if(s.EndsWith(marker,StringComparison.Ordinal)) { s=s[..^marker.Length].Trim(); break; }
            if(s.StartsWith(marker,StringComparison.Ordinal)){s=s[marker.Length..].Trim(); break;}
        }
        return ExactNativePrice(s,expected,nativeFormatted)||(TryInteger(s,language,out var v)&&v==expected);
    }
}
