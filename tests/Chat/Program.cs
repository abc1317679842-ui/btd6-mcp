using BloonsAgent;
using System.Text.Json;

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
}

var room = ChatPacket.Room("match", "example");
var lobby = ChatPacket.Room("lobby", "example");
Check(room != lobby, "Different stages");
var original = new ChatPacket(Guid.NewGuid().ToString("N"), 2, "Cover camo by R24 🐒", room, 1);
var wire = original.Encode();
Check(ChatPacket.Decode(wire) == original, "Chat round-trip");
var invalid = new[] {
    wire[..^1], new byte[1537], "null"u8.ToArray(), "{}"u8.ToArray(),
    (original with { text = "<size=99>hi" }).Encode(),
    (original with { text = new string('z', 181) }).Encode(),
    (original with { text = "hello\nworld" }).Encode(),
    (original with { text = "\u202e" }).Encode(),
    (original with { player = 6 }).Encode(),
    (original with { kind = "ack" }).Encode(),
    (original with { kind = "unknown" }).Encode(),
    (original with { room = "" }).Encode(),
    (original with { to = 2 }).Encode(),
    (original with { nonce = "spoof" }).Encode()
};
foreach (var message in invalid) Check(ChatPacket.Decode(message) == null, "Rejected malformed chat");

var native = new NativeChat();
native.Begin(new[] { 1 }, 200);
var pong = original with { kind = "pong", player = 1, to = 2, text = "", route = "team", nonce = native.ProbeId! };
Check(!native.Confirm(pong with { nonce = original.nonce }, 205), "Stale probe");
Check(!native.Confirm(pong with { player = 3 }, 210), "Unexpected peer");
Check(!native.Confirm(pong, 6500), "Late response");
Check(native.Confirm(pong, 250) && native.Route(1,1) == "team", "Prioritize confirmed team route");
Check(native.Route(1,2) == "peer" && native.Route(1,3) == "helper", "Different retries");
Check(native.ProbeTimes(1)["team"] == 50, "Probe latency");
native.Begin(new[] { 1 }, 300);
native.Confirm(pong with { kind = "ready_ack", route = "peer" }, 320);
Check(native.ProbeTimes(1).Count == 0 && !native.Confirm(pong, 350), "Separate probe and control receipts");
native.Prune(Array.Empty<int>());
Check(native.Verified(1).Length == 0 && !native.Confirm(pong, 260), "Forget departed peer");
var wrapped = original with { route = "helper", relay = ChatPacket.Room("lobby-relay", "code") };
Check(NativeChat.Unwrap(NativeChat.Wrap(wrapped)) == wrapped, "Helper envelope round-trip");
Check(NativeChat.Unwrap(wire) == null && NativeChat.Unwrap("{}"u8.ToArray()) == null &&
    NativeChat.Unwrap("other mod"u8.ToArray()) == null, "Do not claim unrelated traffic");
Check(NativeChat.SameRoom(wrapped, lobby, wrapped.relay) && !NativeChat.SameRoom(wrapped, lobby, null) &&
    !NativeChat.SameRoom(wrapped, lobby, ChatPacket.Room("game-relay", "code")), "Independent relay scope");
var legacy = JsonSerializer.SerializeToUtf8Bytes(new {original.nonce,original.player,original.text,original.room,original.to,original.kind});
Check(ChatPacket.Decode(legacy) == original, "Compatibility with 1.1.0");
var mutable = new List<string> { "one", "two", "three" };
var snapshot = EmoteSnapshot.Read(() => mutable.Count, i => {
    if (i == 1 && mutable.Count == 3) mutable.RemoveAt(2);
    return mutable[i];
});
Check(snapshot.SequenceEqual(new[] { "one", "two" }), "Indexed snapshot retries a changing emote list");

var sender = new Delivery();
var receiver = new Delivery();
var attempts = new List<(int peer, int attempt)>();
var expired = new List<int>();
int visible = 0;
sender.Start(original, 0);
sender.Start(original with { to = 3 }, 0);
var ack = new ChatPacket(original.nonce, 1, "", room, 2, "ack");
Check(!sender.Acknowledge(ack with { room = lobby }) && !sender.Acknowledge(ack with { player = 4 })
    && !sender.Acknowledge(ack with { to = 3 }), "Foreign acknowledgements");
foreach (var t in new[] { 0, 5, 1999, 2000, 5000, 10999, 11000, 12000 })
{
    sender.Tick(t, (p, n) => {
        attempts.Add((p.to, n));
        if (p.to == 3) return;
        if (receiver.First(ChatPacket.Decode(p.Encode())!)) visible++;
        if (n >= 2) Check(sender.Acknowledge(ChatPacket.Decode(ack.Encode())!), "Retry acknowledgement");
    }, p => expired.Add(p.to));
}
Check(visible == 1 && attempts.Count == 5 && expired.SequenceEqual(new[] { 3 }) &&
    !sender.Queue.Any() && !sender.Acknowledge(ack), "Delivery, deduplication and expiry");

static Timeline Plan(string steps) => new(JsonSerializer.Deserialize<JsonElement>(steps), 5, 90);
var plan = Plan("""
    [{"op":"ability","id":17,"round":90,"frame":10,"bloon":"Ddt"},
     {"op":"aim","id":3,"points":[{"x":2,"y":-3}],"delay":4},
     {"op":"upgrade","id":5,"path":0,"round":98,"cash":3000}]
    """);
var ran = new List<string>();
void Tick(int t, int round, int frame, bool ready = true) =>
    plan.Tick(t, round, frame, true, s => !s.ready || ready, s => ran.Add(s.op));
Tick(10,90,5);
Tick(15,90,10,false);
Check(ran.Count == 0 && plan.Next?.bloon == "Ddt", "Wait for readiness");
Tick(16,90,11);
Tick(19,90,14);
Check(ran.Count == 1, "Delay");
Tick(20,90,15);
Tick(100,97,50);
Check(plan.Next?.cash == 3000, "Future round");
Tick(110,98,2);
Tick(111,98,3);
Check(plan.State == "submitted" && ran.SequenceEqual(new[] {"ability","aim","upgrade"}), "Ordered submission");
plan = Plan("""[{"op":"ability","id":5,"timeout":2}]""");
Tick(10,90,5,false);
Tick(13,90,8);
Check(plan.State == "timeout", "Timeout");
plan = Plan("""[{"op":"start","round":90}]""");
Tick(15,91,1);
Check(plan.State == "missed_round", "Round missed");
plan = Plan("""[{"op":"start"}]""");
plan.Stop("cancelled");
Tick(20,90,9);
Check(ran.Count == 3 && plan.Index == 0, "Cancellation");
foreach (var bad in new[] { "[]", """[{"op":"restart"}]""", """[{"op":"start","round":89}]""",
    """[{"op":"start"},{"op":"ability","id":5,"frame":2}]""",
    """[{"op":"aim","id":1,"points":[]}]""", """[{"op":"upgrade","id":1,"path":5}]""" })
{
    try { Plan(bad); throw new Exception("Invalid plan accepted"); }
    catch (ArgumentException) { }
}
var clock = new RoundState();
Check(RoundState.Start(6) == 6 && RoundState.Start(1) == 1 && RoundState.Start(0) == 1, "Display round");
Check(RoundState.Terminal("defeat", false) && RoundState.Terminal("victory", false) &&
    RoundState.Terminal("playing", true) && !RoundState.Terminal("playing", false), "Terminal phases");
clock.Begin(20829);
Check(clock.Frame(true, 20840) == 11 && clock.Frame(false, 20900) == 0, "Round frame vs cumulative time");
clock.Begin(21882);
Check(clock.Frame(true, 21884) == 2, "Next round resets frame");
clock.Reset();
Check(clock.Frame(true, 25) == 0 && clock.Frame(true, 29) == 4, "Late join");

var a = new Readiness();
var b = new Readiness();
int[] peers = { 2 };
string scope = ChatPacket.Room("settings", "Hard Clicks test");
a.Sync(scope);
b.Sync(scope);
a.Declare(true, 100);
ChatPacket? question = null, answer = null;
void Ask(long at)
{
    question = answer = null;
    a.Poll(1, peers, lobby, at, (p, _) => question = ChatPacket.Decode(p.Encode()));
    b.Receive(question!, 2, at, p => answer = ChatPacket.Decode(p.Encode()));
}
void Accept(long at) => Check(a.Receive(answer!, 1, at, _ => throw new Exception()), "Fresh answer");
Ask(100);
Check(b.Declared(2, 1, 100) == true && b.Status(2, 1, 100) == null &&
    b.Declared(2, 1, 12100) == null, "One-way declaration is visible but unconfirmed");
Accept(101);
Check(!a.All(1, peers, 102) && a.Status(1, 2, 102)?.ready == null, "No implicit readiness");
b.Declare(false, 200);
Ask(3100);
Accept(3101);
Check(a.Status(1, 2, 3102)?.ready == false, "Explicit not ready");
b.Declare(true, 5000);
Ask(6100);
var stale = answer!;
Check(!a.Receive(stale with { nonce = original.nonce }, 1, 6100, _ => { }), "Wrong nonce");
Accept(6101);
Check(a.All(1, peers, 6102) && !a.All(1, Array.Empty<int>(), 6102) &&
    !a.All(1, new[]{2,3}, 6102) && !a.All(1, peers, 18101), "Require fresh replies from all players");
Check(!a.Receive(stale, 1, 18102, _ => { }), "Replay cannot refresh readiness");
Ask(19000);
Check(!a.Receive(answer!, 1, 22000, _ => { }), "Late reply");
Ask(23000);
Accept(23001);
b.Declare(false, 23100);
b.Poll(2, new[]{1}, lobby, 23101, (p, _) => a.Receive(p, 1, 23101, _ => { }));
Check(!a.All(1, peers, 23102), "Withdrawal");
Ask(26000);
var delayed = answer! with { text = scope + "1" };
a.Receive(question! with { player = 2, to = 1, text = scope + "1" }, 1, 26001, _ => { });
a.Receive(question! with { player = 2, to = 1, text = scope + "0" }, 1, 26002, _ => { });
Check(!a.Receive(delayed, 1, 26003, _ => { }) && !a.All(1, peers, 26003), "In-flight positive after withdrawal");
a.Sync(room);
Check(a.Status(1, 1, 26500) == null && !a.Receive(stale, 1, 26500, _ => { }) &&
    a.Mismatches == 1 && b.Status(2, 2, 150000) == null, "Settings change and local lease");
Check(ChatPacket.Decode((stale with {text = "bad"}).Encode()) == null, "Malformed readiness");

var ledger = new CashLedger();
var donor = new CashLedger();
var notice = original with { kind = "cash", funds = new Funding(200, 14), text = "Camo" };
Check(ChatPacket.Decode(notice.Encode()) == notice &&
    ChatPacket.Decode((notice with { funds = new Funding(-1, 14) }).Encode()) == null &&
    ChatPacket.Decode((notice with { text = "<bad>" }).Encode()) == null, "Cash wire");
Check(ledger.Apply(notice, true, 100)?.receipt == "pending" &&
    ledger.Receipt(notice.nonce, 3, "delivered") == null &&
    ledger.Receipt(notice.nonce, 1, "delivered")?.status == "open", "Notice receipt is not a payment");
Check(donor.Apply(notice, false, 100)?.receipt == "received" &&
    donor.Apply(notice, false, 110) == null, "Deduplicate cash notice");
void RejectPayment(int to, int amount)
{
    try { donor.Reserve(notice.nonce, 1, to, amount, 200); throw new Exception("Invalid transfer allowed"); }
    catch (InvalidOperationException) { }
}
RejectPayment(3, 200);
RejectPayment(2, 201);
Check(donor.Reserve(notice.nonce, 1, 2, 140, 200).submittedAmount == 140, "Reserve partial payment");
RejectPayment(2, 60);
var close = original with { kind = "fulfilled", nonce = Guid.NewGuid().ToString("N"), text = notice.nonce };
Check(donor.Apply(close with {player = 3}, false, 300) == null &&
    donor.Apply(close, false, 310)?.status == "fulfilled", "Only requester can resolve");
var reordered = new CashLedger();
reordered.Apply(close, false, 110);
Check(reordered.Apply(notice, false, 120) == null, "Old notice cannot reopen a closed request");
Check(ledger.Snapshot(120100).Single().status == "expired", "Expire old requests");
var disconnected = new CashLedger();
disconnected.Apply(notice, false, 100);
disconnected.Disconnect(1, Array.Empty<int>());
Check(disconnected.Snapshot(200).Single().status == "disconnected", "Expire requests on peer departure");
Console.WriteLine("Native routes, emotes, chat, timeline, terminal phases, round clocks, two-peer readiness and cash ledger passed.");
var recovery = new RecoveryGuard("run", 100, "retry_last_round", 1000);
const string prompt = "Retry Last Round? Are you sure? Yes";
Check(!recovery.Matches("run", 100, 1100, 41, 50, "Restart game?", false) &&
    !recovery.Matches("run", 100, 1100, 41, 50, prompt, true) &&
    !recovery.Matches("run", 100, 1100, 41, 50, "Spend 100 to retry last round?", false),
    "Reject unrelated and paid dialogs");
Check(recovery.Matches("run", 100, 1100, 41, 50, prompt, false) &&
    recovery.Matches("run", 100, 1400, 41, 50, prompt, false), "Stable free retry");
Check(!recovery.Matches("run", 100, 1500, 42, 50, prompt, false) &&
    !recovery.Matches("run", 100, 1500, 41, 51, prompt, false) &&
    !recovery.Matches("run", 100, 1500, 41, 50, "Changed", false) &&
    !recovery.Matches("run", 101, 1500, 41, 50, prompt, false) &&
    !recovery.Matches("other", 100, 1500, 41, 50, prompt, false) &&
    recovery.Matches("run", 100, 90000, 41, 50, prompt, false), "Only the same bound prompt survives inspection");
Check(!new RecoveryGuard("run", 100, "retry_last_round", 1000).Matches(
    "run", 100, 16000, 41, 50, prompt, false), "Unbound prompt expires");
var localized = new RecoveryGuard("run", 100, "retry_last_round", 1000) { Callback = 17 };
Check(!localized.Matches("run", 100, 1100, 42, 18, prompt, false) &&
    localized.Matches("run", 100, 1100, 42, 17, "Reintentar ronda", false), "Native callback identity");
Check(RecoveryGuard.Restored("defeat", false, 1, false, false) &&
    !RecoveryGuard.Restored("defeat", true, 1, false, false) &&
    !RecoveryGuard.Restored("defeat", false, -35, false, false) &&
    !RecoveryGuard.Restored("defeat", false, 1, false, true) &&
    !RecoveryGuard.Restored("victory", false, 1, false, false) &&
    RecoveryGuard.Restored("victory", false, 1, true, false), "Recover host only after native reset");
var beforeRetry = new CashLedger();
beforeRetry.Apply(notice, false, 100);
beforeRetry.Invalidate();
Check(beforeRetry.Snapshot(200).Single().status == "rewound", "Old request cannot be funded after retry");
Console.WriteLine("Recovery, prompt identity, payment guards and rewound cash passed.");
var localizedMessages = new Dictionary<string, string> {
    ["GameContinuedTitle"] = "Round restored", ["GameContinuedDescription"] = "A teammate continued.",
    ["GameRestartedTitle"] = "Restarted", ["GameRestartedDescription"] = "A teammate restarted.",
    ["et_clickstitle"] = "CHIMPS", ["et_clicksdescription"] = "Rules for this mode.", ["OK"] = "Aceptar"
};
string Lookup(string id) => localizedMessages.GetValueOrDefault(id, id);
var info = new NoticeGuard.View("a", 101, 102, 103, "Popup", "Round restored", "A teammate continued.",
    "OK", false, false, false);
Check(NoticeGuard.Identify(info, true, "Clicks", Lookup) == "GameContinued" &&
    NoticeGuard.Identify(info with {title="Restarted", body="A teammate restarted.", label="Aceptar"},
        true, "Clicks", Lookup) == "GameRestarted", "Localized co-op notices");
var rules = info with { title="<b>CHIMPS</b>", body="Rules for this mode." };
Check(NoticeGuard.Identify(rules, false, "Clicks", Lookup) == "mode_rules" &&
    NoticeGuard.Identify(rules, false, "Easy", Lookup) == null, "Match current mode");
foreach (var bad in new[] {info with {payment=true}, info with {choice=true}, info with {spinner=true},
    info with {button=0}, info with {type="AccountPopup"}, info with {body="Buy a continue?"},
    info with {title="Unrelated"}, info with {label="Spend"}})
    Check(NoticeGuard.Identify(bad, true, "Clicks", Lookup) == null, "Refuse unrelated prompts");
var guard = new NoticeGuard();
var first = guard.Bind(info)!;
Check(guard.Bind(info) == first && !guard.Consume("other") && guard.Consume(first) &&
    guard.Bind(info) == null && !guard.Consume(first), "Consume once");
guard.Bind(null);
var second = guard.Bind(info)!;
Check(first != second && guard.Bind(info with {popup=104}) != second && !guard.Consume(second), "Replaced notice");
Check(RecoveryGuard.Restored("defeat", false, 1, false, resultScreen:false) &&
    NoticeGuard.Identify(info, true, "Clicks", Lookup) == "GameContinued", "P2 can recover with notice open");
Console.WriteLine("Co-op notices, safe acknowledgements and rejection cases passed.");
using var local = new RelayCodec(room);
using var remote = new RelayCodec(room);
using var other = new RelayCodec(lobby);
var frame = local.Seal(original);
var tampered = frame.ToArray();
tampered[^1] ^= 1;
Check(local.Label == remote.Label && local.Label != other.Label && other.Open(frame) == null &&
    remote.Open(tampered) == null && remote.Open(frame) == (original with { route = "cloud" }) &&
    remote.Open(frame) == null, "Ciphertext integrity, room isolation, replay");

if (args.Contains("--relay"))
{
    // Synthetic private room. Never read or transmit a real lobby code.
    var testRoom = ChatPacket.Room("lobby", Guid.NewGuid().ToString("N"));
    using var one = new CloudChat(testRoom);
    using var two = new CloudChat(testRoom);
    using var isolated = new CloudChat(ChatPacket.Room("match", testRoom));
    void Until(Func<bool> test, string step)
    {
        if (!SpinWait.SpinUntil(test, 14000))
            throw new Exception(step + JsonSerializer.Serialize(new[] { one.Status, two.Status, isolated.Status }));
    }
    Until(() => one.Connected && two.Connected && isolated.Connected, "Connect");
    ChatPacket Transfer(CloudChat source, CloudChat dest, ChatPacket p)
    {
        source.Send(p);
        ChatPacket? received = null;
        Until(() => dest.Read(out received), p.kind);
        Check(received == (p with {route = "cloud"}), "Relay " + p.kind);
        return received!;
    }
    var sample = original with { room = testRoom, text = "Synthetic relay check" };
    var messages = new Delivery();
    messages.Start(sample, Environment.TickCount64);
    var inbound = Transfer(two, one, sample);
    Check(messages.Acknowledge(Transfer(one, two, ack with {room = testRoom, nonce = inbound.nonce})),
        "Actual relay receipt");
    var requests = new CashLedger();
    Check(requests.Apply(Transfer(two, one, notice with {room = testRoom}), false, Environment.TickCount64)?.amount == 200,
        "Actual relay notice");
    var host = new Readiness();
    var guest = new Readiness();
    host.Sync(scope);
    guest.Sync(scope);
    host.Declare(true, Environment.TickCount64);
    guest.Declare(true, Environment.TickCount64);
    host.Poll(1, new[]{2}, testRoom, Environment.TickCount64, (p, _) => {
        var ask = Transfer(one, two, p);
        guest.Receive(ask, 2, Environment.TickCount64, response => {
            var reply = Transfer(two, one, response);
            host.Receive(reply, 1, Environment.TickCount64, _ => throw new Exception("Unexpected reply"));
        });
    });
    Check(host.All(1, new[]{2}, Environment.TickCount64), "Actual relay readiness handshake");
    var probe = new NativeChat();
    probe.Begin(new[]{2}, Environment.TickCount64);
    var ping = Transfer(one, two, new ChatPacket(probe.ProbeId!, 1, "", testRoom, 2, "probe"));
    var echo = Transfer(two, one, ping with {player = 2, to = 1, kind = "pong"});
    Check(probe.Confirm(echo, Environment.TickCount64) && probe.CloudVerified(2) &&
        probe.ProbeTimes(2).ContainsKey("cloud") && probe.Verified(2).Length == 0, "Cloud probe is independent");
    Thread.Sleep(300);
    Check(isolated.Received == 0 && isolated.Rejected == 0 && one.Received == 4 && two.Received == 3,
        "No loopback or cross-room traffic");
    Console.WriteLine("Live encrypted relay, chat, ack, cash notice, readiness and third-client isolation passed.");
}


Check(HeroPurchaseGuard.HeroPriceKnown(false,false,true,true,1000,true),"genuine visible MM price");
Check(!HeroPurchaseGuard.HeroPriceKnown(true,false,true,true,1000,true),"owned hero no price");
Check(!HeroPurchaseGuard.HeroPriceKnown(false,true,true,true,1000,true),"IAP never report MM price");
Check(!HeroPurchaseGuard.HeroPriceKnown(false,false,false,true,1000,true),"hidden price unknown");
Check(!HeroPurchaseGuard.HeroPriceKnown(false,false,true,false,1000,true),"mismatched price unknown");
Check(!HeroPurchaseGuard.HeroPriceKnown(false,false,true,true,0,true),"zero not inferred purchase");
Check(!HeroPurchaseGuard.HeroPriceKnown(false,false,true,true,1000,false),"native price not shown unknown");
Check(HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,true,true,true,true,5000,7400),"native affordable MM hero");
Check(!HeroPurchaseGuard.Eligible("Sauda","Other",false,false,true,true,true,true,5000,7400),"wrong displayed hero");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",true,false,true,true,true,true,5000,7400),"already owned");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,true,true,true,true,true,5000,7400),"IAP excluded");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,false,true,true,true,5000,7400),"unknown price rejected");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,true,false,true,true,5000,7400),"details price mismatch");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,true,true,false,true,5000,7400),"disabled purchase button");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,true,true,true,false,5000,7400),"unknown native binding");
Check(!HeroPurchaseGuard.Eligible("Sauda","Sauda",false,false,true,true,true,true,5000,4000),"insufficient balance");
var purchase = new HeroPurchaseGuard();
var offer = new HeroPurchaseGuard.Offer("Sauda",5000,7400,10,11,12,"native_purchase_handler");
var quote=purchase.Prepare(offer,100)!;
Check(!string.IsNullOrEmpty(quote),"quote created");
Check(!purchase.Consume(offer,"other",5000,7400,101),"wrong confirmation");
Check(!purchase.Consume(offer,""+quote,4999,7400,101),"caller expected price mismatch");
Check(!purchase.Consume(offer,quote,5000,7399,101),"caller expected balance mismatch");
Check(!purchase.Consume(offer with {Id="Other"},quote,5000,7400,101),"replacement hero");
Check(!purchase.Consume(offer with {Button=13},quote,5000,7400,101),"replacement native control");
Check(!purchase.Consume(offer with {Balance=7401},quote,5000,7400,101),"updated balance");
Check(!purchase.Consume(offer,quote,5000,7400,15100),"expiry");
purchase.Observe(11,true,"Sauda");
Check(!purchase.Consume(offer,quote,5000,7400,102),"screen replaced");
quote=purchase.Prepare(offer,200)!;purchase.Observe(10,false);
Check(!purchase.Consume(offer,quote,5000,7400,201),"overlaid screen");
quote=purchase.Prepare(offer,250)!;purchase.Observe(10,true,"Other");
Check(!purchase.Consume(offer,quote,5000,7400,251),"different displayed hero invalidates quote");
quote=purchase.Prepare(offer,300)!;purchase.Observe(10,true,"Sauda");
Check(purchase.Consume(offer,quote,5000,7400,301),"one exact quote submits");
Check(!purchase.Consume(offer,quote,5000,7400,302),"replay denied");
Check(purchase.Prepare(offer,303)==null,"unresolved native purchase blocks next quote");
Check(purchase.Status(false,7400)=="submitted_unverified","not owned remains uncertain");
Check(purchase.Status(true,7400)=="owned_balance_unverified","owned without price debit not verified");
Check(purchase.Status(true,2400)=="purchased","verified ownership and exact debit");
purchase.Finish(true,2400);Check(purchase.Pending==null,"receipt verified before new purchase");
Check(HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","HeroPurchaseSplash",true,true,false,false,false,true,true),"exact owned purchase splash");
Check(!HeroPurchaseGuard.Splash("Sauda","OtherUnlockUI","HeroPurchaseSplash",true,true,false,false,false,true,true),"different splash rejected");
Check(!HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","StoreScreen",true,true,false,false,false,true,true),"unrelated runtime type rejected");
Check(!HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","HeroPurchaseSplash",false,true,false,false,false,true,true),"not owned splash rejected");
Check(!HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","HeroPurchaseSplash",true,true,false,true,false,true,true),"popup splash blocked");
Check(!HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","HeroPurchaseSplash",true,true,false,false,false,false,true),"native action must exist");
Check(!HeroPurchaseGuard.Splash("Sauda","SaudaUnlockUI","HeroPurchaseSplash",true,true,false,false,false,true,false),"splash title mismatch");
Check(KnowledgeMenuGuard.PendingState(false,2,1000,500,2,1000)=="submitted_unverified","unchanged balances never prove cancellation even after timeout");
Check(KnowledgeMenuGuard.PendingState(false,2,1000,500,1,500)=="variance_frozen","debit without learned remains frozen");
Check(KnowledgeMenuGuard.PendingState(true,2,1000,500,2,1000)=="variance_frozen","learned without exact deduction remains frozen");
Check(KnowledgeMenuGuard.PendingState(true,2,1000,500,1,500)=="verified","verified learned and exact point/money deduction");
Check(KnowledgeMenuGuard.PendingState(true,2,1000,0,1,1000)=="verified","zero monetary cost still needs point deduction");
Check(KnowledgeMenuGuard.PriceMatches(1000,true,"1.000",null,"1.000"),"grouped native knowledge with unavailable managed culture");
Check(!KnowledgeMenuGuard.PriceMatches(1001,true,"1.000",null,"1.000"),"native knowledge model mismatch");
Check(KnowledgeMenuGuard.Eligible(false,true,2,2,1,500,500),"exact balance");
Check(!KnowledgeMenuGuard.Eligible(true,true,2,2,1,500,500),"already learned");
Check(!KnowledgeMenuGuard.Eligible(false,false,2,2,1,500,500),"missing prerequisite");
Check(!KnowledgeMenuGuard.Eligible(false,true,1,2,1,500,500),"missing investment");
Check(!KnowledgeMenuGuard.Eligible(false,true,2,2,0,500,500),"no points");
Check(!KnowledgeMenuGuard.Eligible(false,true,2,2,1,499,500),"insufficient funds");
Check(!KnowledgeMenuGuard.Eligible(false,true,2,2,1,float.NaN,0),"invalid balance");
Check(!KnowledgeMenuGuard.Eligible(false,true,2,2,1,500,-1),"invalid price");
Check(KnowledgeMenuGuard.Expected(1,500,500),"exact consent");
Check(!KnowledgeMenuGuard.Expected(1,499,500),"price mismatch");
Check(!KnowledgeMenuGuard.Expected(2,500,500),"point mismatch");
Check(KnowledgeMenuGuard.PriceMatches(0,false,null),"zero-cost control no price");
Check(!KnowledgeMenuGuard.PriceMatches(500,false,null),"hidden positive cost");
Check(KnowledgeMenuGuard.PriceMatches(500,true,"$500"),"visible MM price");
Check(KnowledgeMenuGuard.PriceMatches(1000,true,"<color=#444>1,000</color>"),"formatted price");
Check(!KnowledgeMenuGuard.PriceMatches(500,true,"buy now $500"),"unrelated text");
Check(!KnowledgeMenuGuard.PriceMatches(500,true,"$5.00"),"decimal ambiguity");
Check(!KnowledgeMenuGuard.PriceMatches(500,true,"$499"),"different price");
Check(!KnowledgeMenuGuard.PriceMatches(0,true,null),"missing actual label");
Check(ResourceNumberGuard.PriceMatches("1,000",1000,"en-US"),"English comma grouping");
Check(ResourceNumberGuard.PriceMatches("\uFF11\uFF0C\uFF10\uFF10\uFF10",1000,"zh-CN"),"Chinese fullwidth digits and grouping");
Check(ResourceNumberGuard.PriceMatches("1.000",1000,"de-DE"),"German dot grouping");
Check(ResourceNumberGuard.PriceMatches("1.000",1000,"de_DE"),"German underscore code");
Check(ResourceNumberGuard.PriceMatches("1\u202f000",1000,"fr-FR"),"French thin space grouping");
Check(ResourceNumberGuard.PriceMatches("1\u00a0000",1000,"ru-RU"),"Russian NBSP grouping");
Check(ResourceNumberGuard.PriceMatches("\u0661\u066c\u0660\u0660\u0660",1000,"ar-SA"),"Arabic regional digits");
Check(ResourceNumberGuard.PriceMatches("\u0e51\u0e50\u0e50\u0e50",1000,"th-TH"),"Thai regional digits");
Check(ResourceNumberGuard.PriceMatches("<color=#444>$1,000</color>",1000,"en"),"native cosmetic wrapper");
Check(ResourceNumberGuard.PriceMatches("1000",1000,null),"exact ungrouped regardless locale");
Check(!ResourceNumberGuard.PriceMatches("1,000",1000,"de-DE"),"German decimal comma not group");
Check(!ResourceNumberGuard.PriceMatches("1.000",1000,"en"),"English decimal dot not group");
Check(!ResourceNumberGuard.PriceMatches("1.000",1000,null),"unknown locale rejects ambiguous punctuation");
Check(!ResourceNumberGuard.PriceMatches("1,000",1000,null),"unknown locale rejects comma ambiguity");
Check(NativeNumberGuard.ExactNativePrice("2.500",2500,"2.500"),"German actual native hero quote");
Check(NativeNumberGuard.ExactNativePrice("3.000",3000,"3.000"),"German PatFusty actual native quote");
Check(NativeNumberGuard.ExactNativePrice("2,500",2500,"2,500"),"English exact native quote");
Check(NativeNumberGuard.ExactNativePrice("<color=#444>2,500</color>",2500,"2,500"),"exact native cosmetic wrapper");
Check(NativeNumberGuard.ExactNativePrice("1\u202f000",1000,"1\u202f000"),"French native quote");
Check(!NativeNumberGuard.ExactNativePrice("2.500",2500,"2,500"),"wrong locale punctuation rejected by native equivalence");
Check(!NativeNumberGuard.ExactNativePrice("2.500",2500,"2.501"),"wrong native model reference rejected");
Check(!NativeNumberGuard.ExactNativePrice("2.500",2501,"2.500"),"wrong model numeric value rejected");
Check(!NativeNumberGuard.ExactNativePrice("2.50",250,"2.50"),"decimal impostor rejected");
Check(!NativeNumberGuard.ExactNativePrice("-2,500",2500,"-2,500"),"negative impostor rejected");
Check(!NativeNumberGuard.ExactNativePrice("buy 2,500",2500,"buy 2,500"),"extra arbitrary words rejected");
Check(!NativeNumberGuard.ExactNativePrice("2,500.000",2500000,"2,500.000"),"mixed group separators rejected");
Check(!NativeNumberGuard.ExactNativePrice("2,\uff15\uff10\uff10",2500,"2,\uff15\uff10\uff10"),"mixed script rejected");
var resourceToken=new ResourceMenuToken();
var tkn=resourceToken.Bind("screen and selected cost",100)!;
Check(!resourceToken.Consume(tkn,"other screen",101),"resource token bound to current quote");
Check(resourceToken.Consume(tkn,"screen and selected cost",102),"resource token one use");
Check(!resourceToken.Consume(tkn,"screen and selected cost",103),"resource token replay rejected");


Check(EarnedResourceGate.Clear&&EarnedResourceGate.Owner==null,"resource gate initially clear");
Check(!EarnedResourceGate.TryAcquire("unknown"),"unknown resource owner rejected");
Check(EarnedResourceGate.TryAcquire("hero"),"one native hero submission acquires shared gate");
foreach(var competingOwner in new[]{"hero","knowledge","achievement","daily"})
    Check(!EarnedResourceGate.TryAcquire(competingOwner),"pending hero blocks "+competingOwner);
Check(!EarnedResourceGate.ReleaseVerified("hero",false)&&EarnedResourceGate.Owner=="hero","unknown hero outcome retains gate");
Check(!EarnedResourceGate.ReleaseVerified("knowledge",true)&&EarnedResourceGate.Owner=="hero","wrong owner cannot release");
Check(EarnedResourceGate.ReleaseVerified("hero",true)&&EarnedResourceGate.Clear,"exact verified hero releases");
Check(EarnedResourceGate.TryAcquire("knowledge")&&!EarnedResourceGate.TryAcquire("achievement"),"knowledge blocks achievement");
Check(EarnedResourceGate.ReleaseVerified("knowledge",true),"exact knowledge releases gate");
Check(EarnedResourceGate.TryAcquire("achievement")&&!EarnedResourceGate.TryAcquire("hero"),"achievement blocks hero");
Check(EarnedResourceGate.ReleaseVerified("achievement",true),"verified achievement releases");
Check(EarnedResourceGate.TryAcquire("daily")&&!EarnedResourceGate.TryAcquire("knowledge"),"daily blocks knowledge");
Check(EarnedResourceGate.ReleaseVerified("daily",true)&&EarnedResourceGate.Clear,"verified daily releases");
var pendingGateQuote=new HeroPurchaseGuard();
var gatedOffer=new HeroPurchaseGuard.Offer("Example",500,1000,10,11,12,"native_purchase_handler");
var gateConfirmation=pendingGateQuote.Prepare(gatedOffer,100)!;
Check(!pendingGateQuote.Consume(gatedOffer,gateConfirmation,500,1000,101,()=>false)&&pendingGateQuote.Pending==null,"failed cross-module gate acquisition never marks hero submitted");
Check(pendingGateQuote.Consume(gatedOffer,gateConfirmation,500,1000,102,()=>EarnedResourceGate.TryAcquire("hero"))&&pendingGateQuote.Pending!=null,"exact quote acquires gate atomically before submission");
Check(EarnedResourceGate.ReleaseVerified("hero",true),"test fixture verified gate release");
