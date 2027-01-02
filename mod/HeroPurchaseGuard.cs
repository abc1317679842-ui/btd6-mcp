namespace BloonsAgent;

internal sealed class HeroPurchaseGuard
{
    internal sealed record Offer(string Id, int Price, int Balance, long Screen, long Button, long HeroButton, string Route);
    private Offer? quoted;
    private string? token;
    private long issued;
    internal Offer? Pending { get; private set; }
    internal bool HasQuote => quoted != null;
    internal static bool CanSpend(bool heroPending,bool knowledgePending) => !heroPending && !knowledgePending;
    internal static bool HeroPriceKnown(bool owned,bool iapOnly,bool visible,bool matches,int price,bool nativeShowsMoney) => !owned&&!iapOnly&&visible&&matches&&price>0&&nativeShowsMoney;
    internal static bool Eligible(string id, string shown, bool owned, bool iap, bool priceKnown,
        bool detailPriceMatches, bool nativeButton, bool nativeBinding, int price, int balance) =>
        !string.IsNullOrEmpty(id) && id == shown && !owned && !iap && priceKnown && detailPriceMatches &&
        nativeButton && nativeBinding && price > 0 && balance >= price;
    internal string? Prepare(Offer offer, long now)
    {
        if (Pending != null || offer.Price <= 0 || offer.Balance < offer.Price || offer.Screen == 0 || offer.Button == 0 || offer.HeroButton == 0 || offer.Route is not ("persistent_button" or "native_purchase_handler") || string.IsNullOrEmpty(offer.Id)) return null;
        quoted=offer;issued=now;token=Guid.NewGuid().ToString("N");return token;
    }
    internal void Observe(long screen, bool clear, string? shown = null)
    {
        if (!clear || (quoted != null && (quoted.Screen != screen || quoted.Id != shown))) { quoted=null;token=null; }
    }
    internal bool Consume(Offer current, string confirmation, int price, int balance, long now, Func<bool>? acquire=null)
    {
        if(Pending != null || quoted != current || token == null || token != confirmation || now < issued || now - issued >= 15000 || price != current.Price || balance != current.Balance) return false;
        if(acquire!=null&&!acquire()) return false;
        Pending=current;quoted=null;token=null;return true;
    }
    internal string Status(bool owned, int? balance) => Pending == null ? "no_pending_purchase" :
        owned && balance == Pending.Balance-Pending.Price ? "purchased" : owned ? "owned_balance_unverified" : "submitted_unverified";
    internal void Finish(bool owned, int? balance) { if(Status(owned,balance)=="purchased") Pending=null; }
    internal static bool Splash(string id,string screen,string type,bool owned,bool visible,bool busy,bool popup,bool inMatch,bool nativeButton,bool titleMatches) =>
        !string.IsNullOrEmpty(id) && screen == id+"UnlockUI" && type=="HeroPurchaseSplash" && owned && visible && !busy && !popup && !inMatch && nativeButton && titleMatches;
}
