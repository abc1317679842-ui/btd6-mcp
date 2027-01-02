using System;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
namespace BloonsAgent;
internal static class KnowledgeMenuGuard
{
    internal static bool Eligible(bool learned,bool prereqs,int invested,int required,int points,float money,int cost)
        => !learned&&prereqs&&invested>=required&&required>=0&&points>=1&&cost>=0&&float.IsFinite(money)&&money>=cost;
    internal static bool Expected(int points,int money,int price)=>points==1&&money==price&&price>=0;
    internal static string PendingState(bool learned,int beforePoints,float beforeMoney,int cost,int points,float money) =>
        learned && points==beforePoints-1 && money==beforeMoney-cost ? "verified" :
        learned || points!=beforePoints || money!=beforeMoney ? "variance_frozen" : "submitted_unverified";
    internal static bool PriceMatches(int cost,bool visible,string? label,string? language="en-US",string? nativeFormatted=null)
        => cost>=0 && (!visible ? cost==0 : (NativeNumberGuard.ExactNativePrice(label,cost,nativeFormatted)||ResourceNumberGuard.PriceMatches(label,cost,language)));
}
