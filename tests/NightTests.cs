using TexasHoldem.Core;
using Game = TableTests.Game;

/// <summary>Poker night, and the bugs found while making it.</summary>
static class NightTests
{
    const int Night = Table.NightTier, BuyIn = Table.NightBuyIn;

    static (Move, int)? Shove(Client c) => (c.State!.CanRaise ? Move.Raise : c.State.ToCall > 0 ? Move.Call : Move.Check, c.State.MaxRaiseTo);

    public static void Run(Action<string, bool> check)
    {
        // starting
        var g = new Game(41); var a = g.Add("A", 50000);
        g.Play = _ => null;
        a.Sit("Ann", Night, BuyIn); g.Step(); g.Step();
        check("poker night: I sit down with the same chips as everyone", a.Seat is { Stack: BuyIn } && a.State!.Seats.Count == 4 && a.State.Seats.All(s => s.Stack == BuyIn));
        check("nothing is paid before it starts", g.Cash["A"] == 50000 && a.State!.Night is { Started: false } && !a.State.NightDone);
        g.Until(() => a.State!.Hand == 1, 20); g.Step();
        check("the buy-in is paid when the first hand starts", g.Cash["A"] == 50000 - BuyIn && a.State!.Night is { Started: true, Pot: 4 * BuyIn, Small: 50, Big: 100, Up: 4 });
        check("no more chips and no way in once it's on", !Joins(g, "B", Night) && !Joins(g, "C", 0) && g.Players["B"].TurnedAway && g.Players["C"].TurnedAway && Same(g, a));

        // many whole nights: they end, and the money's right
        int wins = 0, losses = 0; bool ended = true, money = true, once = true, up = true, small = true; double longest = 0;
        for (int seed = 100; seed < 160; seed++)
        {
            g = new Game(seed); a = g.Add("A", 50000); var random = new Random(seed);
            g.Play = c => random.Next(3) == 0 ? Shove(c) : (c.State!.ToCall > 0 ? Move.Call : Move.Check, 0);
            a.Sit("Ann", Night, BuyIn);
            int big = 0; double from = g.Now; string winner = "";
            g.Until(() => a.Seat != null, 5);
            ended &= g.Until(() =>
            {
                if (a.State!.Night is { } n) { up &= n.Big >= big && (a.State.Hand > 4 || n.Big == 100) && (a.State.Hand < 21 || n.Big > 1000); big = n.Big; if (n.Winner != "") winner = n.Winner; }
                small &= Wire.Pack(a.State).Length < 2000;
                return a.Seat == null;
            }, 3600);
            longest = Math.Max(longest, g.Now - from);
            g.Until(() => g.Table.State().Night == null, 60);
            int net = g.Cash["A"] - 50000;
            money &= winner == "Ann" ? net == 3 * BuyIn : net == -BuyIn;
            if (winner == "Ann") wins++; else losses++;
            var s = g.Table.State();
            once &= s.NightDone && s.Tier == 0;
            a.Sit("Ann", Night, BuyIn); g.Step(); g.Step(); once &= a.Seat == null && a.TurnedAway; a.Leave(); g.Step(); g.Step();
            a.Sit("Ann", 0, 500); g.Step(); g.Step(); once &= a.Seat is { Stack: 500 };
        }
        Console.WriteLine($"      {wins} nights won, {losses} lost, the longest took {longest / 60:F0} minutes");
        check("every night ends", ended && wins > 0 && losses > 0);
        check("the winner takes the pot, everyone else is only out their buy-in", money);
        check("one night a day, and normal games after it", once);
        check("the blinds go up", up);
        check("a night's messages are small enough to send", small);

        // two players
        g = new Game(42) { Company = 2 }; a = g.Add("A", 50000); var b = g.Add("B", 50000); g.Play = _ => null;
        a.Sit("Ann", Night, BuyIn); g.Until(() => g.Now > 20);
        check("it waits for a friend", a.State!.Hand == 0 && a.State.Night is { Started: false, Waiting: true } && g.Cash["A"] == 50000);
        b.Sit("Bob", Night, BuyIn); g.Until(() => a.State!.Hand == 1, 10); g.Step();
        check("and starts once they're in", b.Seat != null && a.State!.Seats.Count == 4 && g.Cash["A"] == 50000 - BuyIn && g.Cash["B"] == 50000 - BuyIn);
        g.Play = Shove;
        check("with two players the night ends too", g.Until(() => g.Table.State().Night == null, 3600));
        int total = g.Cash["A"] + g.Cash["B"] - 100000;
        check("and pays one pot at most", total == 2 * BuyIn || total == -2 * BuyIn);
        g = new Game(43) { Company = 2 }; a = g.Add("A", 50000); a.Sit("Ann", Night, BuyIn);
        check("but not forever", g.Until(() => a.State!.Hand == 1, 60) && g.Now > 40);

        // leaving
        g = new Game(44) { Company = 2 }; a = g.Add("A", 50000); b = g.Add("B", 50000); g.Play = _ => null;
        a.Sit("Ann", Night, BuyIn); b.Sit("Bob", Night, BuyIn); g.Until(() => a.State!.Hand == 1, 10); g.Step();
        g.Table.Gone("B"); g.Step();
        check("whoever leaves loses their buy-in and nothing more", g.Cash["B"] == 50000 - BuyIn && a.State!.Seats.All(s => s.Id != "B") && a.Seat != null);
        a.Leave(); g.Until(() => g.Table.State().Night == null, 60); g.Until(() => g.Table.State().Phase == Phase.Idle, 60);
        check("when everyone's gone, the night is over", g.Table.State() is { Tier: 0, NightDone: true } && g.Cash["A"] == 50000 - BuyIn);
        g = new Game(45); a = g.Add("A", 50000); a.Sit("Ann", Night, BuyIn); g.Step(); g.Step(); a.Leave(); g.Step(); g.Step();
        check("getting up before it starts is free, and it can still be played", g.Cash["A"] == 50000 && g.Table.State() is { NightDone: false, Tier: 0, Night: null });

        // the last two, one of them walks out
        bool paid = false, once2 = true;
        for (int seed = 200; seed < 260 && !paid; seed++)
        {
            g = new Game(seed) { Company = 2 }; a = g.Add("A", 50000); b = g.Add("B", 50000); var random = new Random(seed); g.Play = c => random.Next(6) == 0 ? Shove(c) : (c.State!.ToCall > 0 ? random.Next(3) == 0 ? Move.Call : Move.Fold : Move.Check, 0);
            a.Sit("Ann", Night, BuyIn); b.Sit("Bob", Night, BuyIn); g.Until(() => a.State!.Hand == 1, 10);
            bool two = g.Until(() => a.State!.Night == null || a.State.Seats.All(s => s.Id is "A" or "B") && a.State.Seats.Count == 2 && a.State.Phase is Phase.Waiting or Phase.Betting && a.State.Seats.All(s => s.Stack + s.Total > 0), 3600) && a.State!.Night is { Winner: "" };
            if (!two) continue;
            b.Leave(); g.Step(); g.Step(); g.Step();
            paid = g.Cash["A"] == 50000 - BuyIn + 4 * BuyIn;
            a.Leave(); g.Until(() => g.Table.State().Night == null, 60); g.Until(() => g.Table.State().Phase == Phase.Idle, 60);
            once2 &= g.Cash["A"] == 50000 - BuyIn + 4 * BuyIn;
        }
        check("if the last opponent walks out, the pot is mine at once", paid);
        check("and only once, even if I leave straight away", once2);

        // closing time, and things that don't apply
        g = new Game(46); a = g.Add("A", 50000); g.Play = c => (c.State!.ToCall > 0 ? Move.Fold : Move.Check, 0); a.Sit("Ann", Night, BuyIn); g.Until(() => a.State!.Hand == 1, 10); g.Open = false;
        int at = a.State!.Hand; g.Until(() => a.State!.Hand > at || a.Seat == null, 200);
        check("closing time doesn't end a night", a.State!.Hand > at);
        g = new Game(47); a = g.Add("A", 50000); g.Play = _ => null; a.Sit("Ann", Night, BuyIn); g.Until(() => a.State!.Hand == 1, 10); g.Step();
        a.AddChips(1000); g.Step(); g.Step();
        check("chips can't be added", a.Seat is { Adding: 0 } && !a.Busy);
        int before = g.Cash["A"]; a.Round(); g.Step(); g.Step();
        check("a round of drinks still costs cash", g.Cash["A"] == before - 300);
        g.Table.AllowNight(); g.Step();
        check("the test key allows another night", !g.Table.State().NightDone);

        // my record
        var record = new Record();
        g = new Game(48); a = g.Add("A", 50000); g.Play = Shove; record.Add(g.Table.State(), "A"); a.Sit("Ann", Night, BuyIn);
        g.Until(() => { record.Add(a.State!, "A"); return a.State!.NightDone && a.State.Night == null; }, 3600);
        check("a night counts in the record by what it paid", record.Net == g.Cash["A"] - 50000 && record.Hands == 0 && record.BestPot == (record.Net > 0 ? 4 * BuyIn : 0));

        // ---- bugs ----
        // paid twice after coming back
        var state = new TableState { Table = "t", Payments = { new Payment(3, "A", -10) } };
        var back = new Client("A"); back.Receive(state);
        check("someone coming back says what they've already seen", back.Outbox is [{ Kind: "here", To: 3 }]);

        // leaving in the same moment the hand ended
        bool same = true; int tried = 0;
        for (int seed = 300; seed < 340; seed++)
        {
            g = new Game(seed) { Company = 1 }; a = g.Add("A", 50000); g.Play = c => Two(c) ? null : (c.State!.ToCall > 0 ? Move.Call : Move.Check, 0); record = new Record(); record.Add(g.Table.State(), "A");
            a.Sit("Ann", 0, 1000);
            if (!g.Until(() => { record.Add(a.State!, "A"); return a.MyTurn && Two(a); }, 200)) continue;
            record.Add(a.State!, "A");
            tried++; a.Act(Move.Fold); a.Leave();
            for (int i = 0; i < 5; i++) { g.Step(); record.Add(a.State!, "A"); }
            same &= record.Net == g.Cash["A"] - 50000;
        }
        check("folding and leaving at once still counts as a loss", tried > 3 && same);

        // chips nobody could call
        var h = new Hand([(0, 1000), (1, 200)], 0, 5, 10, Cards.Shuffle(new Random(1)));
        h.Act(0, Move.Raise, 1000); h.Act(1, Move.Call);
        check("chips nobody could call come back before the cards are dealt", h.Pot == 400 && h.Seat(0).Stack == 800 && !h.Over);
        while (!h.Over) h.Deal();
        check("and only once", h.Seats.Sum(s => s.Stack) == 1200);

        // several short all-ins that add up to a raise
        h = new Hand([(0, 1000), (1, 150), (2, 200), (3, 1000)], 0, 5, 10, Cards.Shuffle(new Random(1)));
        h.Act(3, Move.Raise, 100); h.Act(0, Move.Call); h.Act(1, Move.Raise, 150);
        check("short all-ins that add up to a raise let me raise again", h.Act(2, Move.Raise, 200) && h.ToAct == 3 && h.CanRaise(3));
        h = new Hand([(0, 1000), (1, 150), (2, 1000), (3, 1000)], 0, 5, 10, Cards.Shuffle(new Random(1)));
        h.Act(3, Move.Raise, 100); h.Act(0, Move.Fold); h.Act(1, Move.Raise, 150); h.Act(2, Move.Call);
        check("one that's too small doesn't", h.ToAct == 3 && !h.CanRaise(3));

        // drinks at other stakes
        g = new Game(49); a = g.Add("A", 50000); a.Sit("Ann", 0, 500); g.Step(); g.Step(); a.Round(); g.Step(); g.Step();
        a.Leave(); g.Step(); g.Step(); g.Until(() => g.Table.State().Phase == Phase.Idle, 60); a.Sit("Ann", 2, 5000); g.Step(); g.Step();
        check("a cheap round doesn't last at higher stakes", a.State!.Drinks == 0 && a.State.Tier == 2);
    }

    static bool Two(Client c) => c.State!.Seats.Count(s => s.InHand && !s.Folded) == 2;

    static bool Joins(Game g, string id, int tier)
    {
        var c = g.Add(id, 50000); c.Sit(id, tier, BuyIn);
        for (int i = 0; i < 30; i++) g.Step();
        return c.Seat != null;
    }

    static bool Same(Game g, Client a) => a.State!.Seats.Count(s => !s.Bot) == 1;
}
