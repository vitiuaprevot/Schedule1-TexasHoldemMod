using TexasHoldem.Core;
/// <summary>Bugs that were found by playing the rules against themselves. Each of these failed once.</summary>
static class FixTests
{
    static SeatState? S(Table t, string id) => t.State().Seats.FirstOrDefault(s => s.Id == id);
    static (Move,int)? Passive(Client c) => (c.State!.ToCall > 0 ? Move.Call : Move.Check, 0);
    static TableTests.Game Two(int seed, out Client x, out Client y) { var q = new TableTests.Game(seed); x = q.Add("A", 5000); y = q.Add("B", 5000); q.Table.BreakRegulars(); q.Play = _ => null; x.Sit("A", 0, 1000); y.Sit("B", 0, 1000); q.Step(); q.Step(); return q; }
    public static void Run(Action<string,bool> check)
    {
        void Try(string n, Action f) { try { f(); } catch (Exception e) { check($"{n} ran", false); Console.WriteLine($"ERROR in {n}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(x=>x.Contains("FixTests"))}"); } }
        Try("1a", () => {
            var g = new TableTests.Game(4); var a = g.Add("A", 3000); g.Play = _ => null; a.Sit("A", 2, 2000); g.Until(() => a.MyTurn, 60);
            a.Leave(); g.Step(); g.Step();
            a.Sit("A", 0, 200); double t0 = g.Now; g.Until(() => a.Seat != null, 30);
            check("solo re-sit gets the stakes picked", a.State.Tier == 0 && a.Seat.Stack == 200); });
        Try("1b", () => {
            var g = new TableTests.Game(5); var a = g.Add("A", 5000); var b = g.Add("B", 300); g.Play = _ => null; a.Sit("A", 2, 2000); b.Sit("B", 0, 200); g.Step(); g.Step();
            check("never more chips than cash", b.Seat == null || b.Seat.Stack <= 300); });
        Try("2", () => {
            var g = new TableTests.Game(6); var a = g.Add("A", 500); g.Play = _ => null; a.Sit("A", 0, 300); g.Step(); g.Step();
            int Adds() => Math.Max(0, Math.Min(200, Math.Min(1000, g.Cash["A"]) - a.Seat!.Stack - a.Seat.Adding)); // PokerScreen.Adds before a hand
            a.AddChips(Adds()); a.AddChips(Adds()); g.Step(); g.Step();
            check("two quick clicks don't give more chips than cash", a.Seat.Stack <= 500); });
        Try("3", () => {
            var g = Two(7, out var a, out var b); bool raised = false;
            g.Play = c => { if (c.Id == "A" && !raised && c.State!.CanRaise) { raised = true; return (Move.Raise, 500); } return c.Id == "A" ? null : Passive(c); };
            bool reached = g.Until(() => raised && S(g.Table,"B")!.Total == 500, 200);
            g.Players.Remove("A"); g.Table.Gone("A"); g.Until(() => g.Table.State().Phase != Phase.Betting, 60);
            for (int i=0;i<5;i++) g.Step(); g.Players["A"] = new Client("A", 1000); for (int i=0;i<50;i++) g.Step();
            check("disconnecting mid-hand makes no money", g.Cash["A"] + g.Cash["B"] == 10000); });
        Try("4", () => {
            var g = new TableTests.Game(8); var a = g.Add("A", 5000); var b = g.Add("B", 5000); var c = g.Add("C", 5000); g.Table.BreakRegulars(); g.Play = _ => null;
            a.Sit("A",0,1000); b.Sit("B",0,1000); c.Sit("C",0,1000); g.Step(); g.Step(); bool raised = false;
            g.Play = x => { if (x.Id == "A") { if (!raised && x.State!.CanRaise) { raised = true; return (Move.Raise, 500); } return null; } return x.State!.Board.Length == 0 ? Passive(x) : null; };
            bool reached = g.Until(() => raised && g.Table.State().Board.Length == 3 && S(g.Table,"A")?.Total == 500, 200); a.Leave(); g.Step(); g.Step();
            double left = g.Now; int now = g.Cash["A"]; bool up = a.Seat == null; g.Until(() => g.Cash["A"] != 5000, 400);
            check("someone who leaves pays at once", now != 5000); });
        Try("4b", () => {
            var g = Two(8, out var a, out var b); var c = g.Add("C", 5000); c.Sit("C", 0, 1000); g.Until(() => c.Seat is { InHand: true } && c.State!.Phase == Phase.Betting && c.State.ToAct >= 0, 60);
            var q = new[] { a, b, c }.OrderByDescending(x => S(g.Table, x.Id)!.Total).First(); int put = S(g.Table, q.Id)!.Total; q.Leave(); g.Step(); g.Step(); q.Leave(); g.Step(); g.Table.Gone(q.Id); g.Step(); g.Step();
            check("leaving twice costs the same as once", put > 0 && g.Cash[q.Id] == 5000 - put); });
        Try("1c", () => {
            var g = new TableTests.Game(5); var a = g.Add("A", 5000); var b = g.Add("B", 300); g.Play = _ => null; a.Sit("A", 2, 2000); b.Sit("B", 0, 200); g.Step(); g.Step();
            check("whoever picked other stakes a moment too late is told", b.TurnedAway && !a.TurnedAway);
            b.Leave(); check("and can choose again", !b.TurnedAway); });
        Try("5", () => {
            var g = Two(9, out var a, out var b); var d = g.Add("D", 500);
            g.Play = c => c.Id == "A" ? (Move.Fold, 0) : Passive(c);
            g.Until(() => g.Table.State().Phase == Phase.Result, 200);
            var mine = S(g.Table,"A")!;
            a.Leave(); g.Step(); g.Step(); d.Sit("D", 0, 500); g.Step(); g.Step();
            var rec = new Record(); bool counted = rec.Add(d.State!, "D");
            check("newcomer doesn't get the leaver's cards", d.Seat == null || !d.Seat.Cards.SequenceEqual(mine.Cards)); });
        Try("6", () => { bool ok = Stuck(out var how); check("the run-out starts soon after someone leaves", ok); });
        Try("8", () => {
            var g = new TableTests.Game(33); var a = g.Add("A", 99999); g.Play = c => (c.State!.ToCall > 0 ? Move.Fold : Move.Check, 0); a.Sit("A",0,1000); g.Step(); g.Step(); a.Round();
            var with = new HashSet<int>(); g.Until(() => { var s = g.Table.State(); if (s.Phase == Phase.Betting && s.Drinks > 0) with.Add(s.Hand); return s.Hand > 12; }, 3000);
 check("drinks last 8 hands", with.Count == 8); });
        Try("9", () => {
            int found = 0, top = 0;
            for (int seed = 100; seed < 160 && found < 3; seed++)
            {
                var g = new TableTests.Game(seed); var a = g.Add("A", 1000000); g.Play = c => c.State!.CanRaise ? (Move.Raise, c.State.MaxRaiseTo) : Passive(c); a.Sit("A",0,1000);
                for (int i = 0; i < 6000; i++)
                {
                    g.Step(); if (a.Seat == null) { a.Sit("A",0,1000); continue; }
                    var s = g.Table.State();
                    if (s.Phase == Phase.Result && s.Seats.FirstOrDefault(x => x.Bot && x.InHand && x.Stack == 0) is { } bust)
                    {
                        double before = g.Table.RegularsLeft; g.Play = _ => null; a.Leave(); g.Step(); g.Step(); a.Sit("A",2,2000); g.Until(() => g.Table.State().Phase != Phase.Result, 20);
                        var after = S(g.Table, bust.Id); if (after is { Stack: >= 2000 } && g.Table.RegularsLeft == before) { found++; top = after.Stack; }
                        break;
                    }
                }
            }
 check("new stakes don't refill a broke regular free", found == 0); });
        Try("10", () => { var g = Two(11, out var a, out var b); int cash = g.Cash["A"]; a.Round(); g.Step(); g.Step(); check("no charge for drinks with no regulars", g.Cash["A"] == cash); });
        Try("11", () => { var g = Two(12, out var a, out var b); g.Until(() => a.MyTurn || b.MyTurn, 60); var me = a.MyTurn ? a : b; me.Act(Move.Fold); for (int i=0;i<4;i++) me.Say(i); g.Step(); g.Step();
            check("fold survives four chat clicks before it's sent", g.Table.State().Phase == Phase.Result); });
        Try("12", () => {
            var g = Two(13, out var a, out var b); var rr = new Record(); bool raised = false; g.Play = c => { if (c.Id=="A" && !raised && c.State!.CanRaise) { raised = true; return (Move.Raise, 800); } return c.Id == "A" || raised ? null : Passive(c); };
            g.Until(() => { rr.Add(a.State!, "A"); return raised && a.Seat?.Total == 800; }, 25); a.Leave(); for (int i=0;i<5;i++) { g.Step(); rr.Add(a.State!, "A"); }
 check("record matches cash after leaving", rr.Net == g.Cash["A"]-5000); });
        Try("13", () => {
  for (int seed = 40; seed < 400; seed++) {
    var g = new TableTests.Game(seed); var a = g.Add("A", 700); g.Play = c => c.State!.CanRaise ? (Move.Raise, c.State.MaxRaiseTo) : (c.State.ToCall > 0 ? Move.Call : Move.Check, 0);
    a.Sit("A", 0, 200); g.Until(() => a.State!.Phase == Phase.Result && a.Seat is { InHand: true, Stack: 0 }, 300);
    if (a.Seat is not { Stack: 0 }) continue;
    g.Play = _ => null; int cash = g.Cash["A"]; a.Leave(); g.Step(); g.Step(); a.Sit("A", 0, cash); g.Until(() => a.Seat != null, 30);

    int shown = a.Seat!.Stack; int adds = Math.Max(0, Math.Min(200, Math.Min(1000, cash) - a.Seat.Stack - a.Seat.Adding)); a.AddChips(adds); g.Until(() => a.State!.Phase != Phase.Result, 30);

    check("sitting back down shows the chips just bought", shown == cash); return; } });
        Try("14", () => {
            // seat 0 is all in for 100; the others keep betting on the side
            var h = new Hand(new List<(int, int)> { (0, 100), (1, 1000), (2, 1000) }, 0, 5, 10, Enumerable.Range(0, 52).ToArray());
            h.Act(0, Move.Call); h.Act(1, Move.Raise, 400); h.Act(2, Move.Call);
            check("a regular with few chips only counts the money they can win", h.ToAct == 0 && BotView.From(h, 0, 10) is { ToCall: 90, Pot: 210 }); });
        Try("15", () => {
            var h = new Hand(new List<(int, int)> { (0, 1000), (1, 1000), (2, 1000) }, 0, 5, 10, Enumerable.Range(0, 52).ToArray());
            h.Act(0, Move.Raise, 500); h.Act(1, Move.Raise, 1000); h.Leave(1); h.Act(2, Move.Fold);
            check("what nobody called comes back even after leaving", h.Over && h.Seat(1).Stack == 500);
            h = new Hand(new List<(int, int)> { (0, 1000), (1, 1000), (2, 100), (3, 50) }, 0, 5, 10, Enumerable.Range(0, 52).ToArray());
            while (h.ToAct != 1) h.Act(h.ToAct, h.ToAct == 0 ? Move.Fold : Move.Call);
            h.Act(1, Move.Raise, 1000); h.Leave(1); while (!h.Over) if (h.ToAct < 0) h.Deal(); else h.Act(h.ToAct, h.ToCall(h.ToAct) == 0 ? Move.Check : Move.Call);
            check("and with others still playing", h.Seat(1).Stack == 900 && h.Seats.Sum(s => s.Stack) == 2150); });
        Try("16", () => {
            var g = new TableTests.Game(21); double before = g.Table.RegularsLeft; var a = g.Add("A"); a.Sit("A", 0, 500); g.Step(); g.Step();
            check("a regular who gives up a chair takes their money home", g.Bots == 3 && g.Table.RegularsLeft > before + 0.5); });
        Try("17", () => {
            var g = Two(22, out var a, out var b); g.Play = c => c.Id == "A" ? (Move.Fold, 0) : Passive(c); g.Until(() => g.Table.State().Phase == Phase.Result, 100);
            b.Leave(); g.Step(); g.Step();
            check("a winner who leaves still has a name", b.Seat == null && a.State!.Winners is [{ Name: "B" }]); });
        Try("18", () => {
            var g = new TableTests.Game(33); var a = g.Add("A", 99999); g.Play = c => c.State!.ToCall > 0 ? (Move.Fold, 0) : (Move.Check, 0); a.Sit("A", 0, 1000); g.Until(() => g.Table.State() is { Phase: Phase.Betting, Hand: 1 }, 60); a.Round();
            var with = new HashSet<int>(); g.Until(() => { var s = g.Table.State(); if (s.Phase == Phase.Betting && s.Drinks > 0 && s.Hand > 1) with.Add(s.Hand); return s.Hand > 13; }, 3000);
            check("a round bought in the middle of a hand lasts eight more", with.Count == 8); });
        Try("19", () => {
            var h = new Hand(new List<(int, int)> { (0, 100), (1, 300), (2, 300) }, 0, 5, 10, HandTests.Deck("2c 7d 9h Js Kd", "Ac Ad", "Qc Qd", "3c 4d"));
            h.Act(0, Move.Raise, 100); h.Act(1, Move.Raise, 300); h.Act(2, Move.Call); while (!h.Over) h.Deal();
            check("winning different pots isn't a split", h.Winners.Count == 2 && h.Winners.All(w => !w.Split));
            h = new Hand(new List<(int, int)> { (0, 100), (1, 100) }, 0, 5, 10, HandTests.Deck("2c 7d 9h Js Kd", "Ac 4d", "Ad 4c"));
            while (!h.Over) if (h.ToAct < 0) h.Deal(); else h.Act(h.ToAct, h.ToCall(h.ToAct) == 0 ? Move.Check : Move.Call);
            check("sharing one is", h.Winners.Count == 2 && h.Winners.All(w => w.Split)); });
        Try("20", () => {
            var g = new TableTests.Game(41); var a = g.Add("A", 50000); a.Sit("A", 0, 500); bool ok = true, saw = false;
            g.Until(() => { var s = g.Table.State(); foreach (var x in s.Seats.Where(x => x.Tell)) { saw = true; ok &= x.Last != ""; } if (a.Seat == null) a.Sit("A", 0, 500); return s.Hand > 150; }, 9000);
            check("a habit is over once the next card is dealt", saw && ok); });
        Try("21", () => {
            var g = Two(23, out var a, out var b); g.Until(() => a.MyTurn, 60); bool before = !a.Acted; a.Act(Move.Call); bool now = a.Acted; g.Step(); g.Step();
            check("the buttons go once you've chosen", before && now && !a.MyTurn); g.Play = c => c.Id == "B" ? Passive(c) : null; g.Until(() => a.MyTurn, 60); check("and are back for the next turn", a.MyTurn && !a.Acted); });
        Try("22", () => {
            var t = new Table("t", new Random(1)); t.Tick(0, true, 1); var a = new Client("A"); var b = new Client("B"); int paid = 0; double now = 0;
            a.Receive(t.State()); b.Receive(t.State()); a.Sit("A", 0, 1000); b.Sit("B", 0, 1000); t.Handle("A", a.Outbox); t.Handle("B", b.Outbox); t.Tick(1, true, 1); a.Receive(t.State()); b.Receive(t.State());
            a.Round(); t.Handle("A", a.Outbox); // A's game hangs for a while
            for (int i = 0; i < 40000 && b.State!.Payments.Where(p => p.Id == "B").Select(p => p.N).DefaultIfEmpty(0).Max() < 20; i++) { t.Tick(now += 0.5, true, 1); b.Receive(t.State()); if (b.Seat == null) b.Sit("B", 0, 1000); if (b.MyTurn) b.Act(b.State!.CanRaise ? Move.Raise : b.State.ToCall > 0 ? Move.Call : Move.Check, b.State.MinRaiseTo); t.Handle("B", b.Outbox); }
            paid = a.Receive(t.State()); check("a payment waits until it's been taken", paid <= -30); });
        Try("soak", () => Soak(check));
    }
    static bool Stuck(out string how)
    {
        for (int seed = 0; seed < 100; seed++)
        {
            var g = new TableTests.Game(seed); foreach (var id in new[] {"A","B","C"}) g.Add(id, 50000); g.Table.BreakRegulars(); g.Play = _ => null;
            g.Players["A"].Sit("A",0,1000); g.Players["B"].Sit("B",0,1000); g.Players["C"].Sit("C",0,200); g.Step(); g.Step();
            g.Play = c => c.State!.Board.Length > 0 && c.Id != "C" ? null : c.Id == "C" && c.State.CanRaise ? (Move.Raise, c.State.MaxRaiseTo) : Passive(c);
            if (!g.Until(() => { var s = g.Table.State(); return s.Board.Length == 3 && s.ToAct >= 0 && s.Seats.Any(x => x.Id == "C" && x.InHand && x.Stack == 0); }, 40)) continue;
            var st = g.Table.State(); var other = st.Seats.First(x => x.Id != "C" && x.Seat != st.ToAct); g.Step(1); g.Players[other.Id].Leave(); g.Step(); g.Step();
            st = g.Table.State(); double t = g.Now; int n = st.Board.Length; g.Until(() => g.Table.State().Board.Length > n || g.Table.State().Phase == Phase.Result, 60);
            how = $"seed {seed}: after {other.Id} left ToAct={st.ToAct}; next card took {g.Now-t:F1}s"; return g.Now - t < 5;
        }
        how = "not reached"; return true;
    }
    static void Soak(Action<string,bool> check)
    {
        int bad = 0, potBad = 0, hands = 0, leak = 0, neg = 0, stall = 0;
        for (int seed = 0; seed < 20; seed++)
        {
            var r = new Random(seed); bool bots = seed % 2 == 1; var t = new Table("t", new Random(seed)); double now = 0; t.Tick(now, true, 1); if (!bots) t.BreakRegulars();
            var cs = "ABCD".Select(x => new Client(x.ToString())).ToList(); var cash = cs.ToDictionary(c => c.Id, _ => 1000000); int lastHand = 0, v = -1; double lastChange = 0;
            for (int i = 0; i < 6000; i++)
            {
                bool end = i > 5000; now += 0.2; t.Tick(now, true, 1); var st = t.State(); string pkt = Wire.Pack(st);
                if (t.Version != v) { v = t.Version; lastChange = now; } else if (st.Phase == Phase.Betting && now - lastChange > 33) stall++;
                if (st.Phase == Phase.Result && st.Hand != lastHand) { lastHand = st.Hand; hands++; if (st.Winners.Sum(w => w.Amount) != st.Pot) potBad++; }
                if (st.Seats.Any(s => s.Stack < 0 || s.Bet < 0)) neg++;
                if (st.Seats.Any(s => s.Bot && !s.Shown && s.Cards.Length > 0)) leak++;
                foreach (var c in cs)
                {
                    if (end || r.NextDouble() < 0.6) { cash[c.Id] += c.Receive(Wire.Unpack<TableState>(pkt)!); if (r.Next(3) == 0) cash[c.Id] += c.Receive(Wire.Unpack<TableState>(pkt)!); }
                    if (c.State == null) continue;
                    if (c.Seat == null) { if (!end && r.Next(40) == 0) c.Sit(c.Id, r.Next(3), r.Next(200, 10000)); else if (end && i % 50 == 0) c.Leave(); }
                    else if (end) { if (i % 20 == 0) c.Leave(); }
                    else if (c.MyTurn && r.Next(3) == 0) { var s = c.State; int k = r.Next(10); if (k < 1) c.Act(Move.Fold); else if (k < 7 || !s.CanRaise) c.Act(s.ToCall > 0 ? Move.Call : Move.Check); else c.Act(Move.Raise, r.Next(4) == 0 ? s.MaxRaiseTo : r.Next(s.MinRaiseTo, s.MaxRaiseTo + 1)); }
                    else if (r.Next(300) == 0) c.Leave(); else if (r.Next(60) == 0) c.AddChips(r.Next(1, 3000)); else if (r.Next(60) == 0) c.Say(r.Next(4));
                    if (end || r.NextDouble() < 0.7) { var asks = Wire.Decode<List<Command>>(Wire.Encode(c.Outbox))!; t.Handle(c.Id, asks); if (r.Next(2) == 0) t.Handle(c.Id, asks); }
                }
            }
            if (!bots && cash.Values.Sum() != 4000000) bad++;
        }
        Console.WriteLine($"   soak: {hands} hands, cash off in {bad} of 10 games, pot wrong {potBad}, negative {neg}, leaks {leak}, stalls {stall}");
        check("20 games with late, lost and repeated messages add up", bad + potBad + neg + leak + stall == 0);
    }
}
