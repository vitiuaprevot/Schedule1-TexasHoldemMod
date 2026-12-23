using TexasHoldem.Core;

static class ExtrasTests
{
    public static void Run(Action<string, bool> check)
    {
        // giving a bluff away
        var random = new Random(5);
        BotView View(string cards) => new(cards.Split(' ').Select(Cards.Parse).ToArray(), "Ah Ks 9d".Split(' ').Select(Cards.Parse).ToArray(), 60, 0, 0, 20, 1000, true, 10, 1);
        var nothing = Enumerable.Range(0, 300).Select(_ => Bot.Decide(View("7c 2h"), Regulars.Bluffer, random)).Where(d => d.Move == Move.Raise).ToList();
        var good = Enumerable.Range(0, 300).Select(_ => Bot.Decide(View("Ac As"), Regulars.Bluffer, random)).Where(d => d.Move == Move.Raise).ToList();
        check("a bet with nothing is known to be a bluff", nothing.Count > 20 && nothing.All(d => d.Bluff));
        check("a bet with three aces isn't", good.Count > 20 && good.All(d => !d.Bluff));

        var g = new TableTests.Game(31); var a = g.Add("A", 1_000_000); a.Sit("Ann", 0, 1000);
        int tells = 0, raises = 0; var said = new HashSet<string>(); int turn = 0; bool onlyRegulars = true;
        for (int i = 0; i < 60000; i++)
        {
            g.Step();
            if (a.Seat == null) a.Sit("Ann", 0, 1000);
            if (i % 4000 == 0) g.Day++;
            var s = g.Table.State();
            foreach (var x in s.Seats) { if (x.Says != "") said.Add(x.Says); if (x.Tell && !x.Bot) onlyRegulars = false; }
            if (s.Turn == turn) continue;
            turn = s.Turn;
            tells += s.Seats.Count(x => x.Tell); raises += s.Seats.Count(x => x.Bot && (x.Last.StartsWith("Bet") || x.Last.StartsWith("Raise")));
        }
        Console.WriteLine($"      {said.Count} different lines said, {tells} tells while {raises} bets stood");
        check("regulars sometimes give something away, but not always", tells > 20 && tells < raises * 0.6);
        check("only regulars do", onlyRegulars);
        check("regulars talk, and not always the same", said.Count > 15);
        check("every line fits in a bubble", said.All(x => x.Length <= 48));

        // chat
        g = new(32); a = g.Add("A"); var b = g.Add("B"); a.Say(1); g.Step();
        check("someone who isn't sitting can't chat", g.Table.State().Seats.All(s => s.Says != Talk.Quick[1]));
        a.Sit("Ann", 0, 500); g.Step(); g.Step(); a.Say(1); g.Step(); g.Step();
        check("what I say shows up at my seat for everyone", b.State!.Seats.First(s => s.Id == "A") is { Says: var line, SaidNo: > 0 } && line == Talk.Quick[1]);
        int no = b.State.Seats.First(s => s.Id == "A").SaidNo;
        g.Step(2); a.Say(1); g.Step(); g.Step();
        check("saying the same again counts again", b.State!.Seats.First(s => s.Id == "A").SaidNo > no);
        a.Say(99); a.Say(-1); g.Step(); g.Step();
        check("lines that don't exist are ignored", b.State!.Seats.First(s => s.Id == "A").Says == Talk.Quick[1]);

        // a round of drinks
        g = new(33); a = g.Add("A"); a.Sit("Ann", 0, 500); g.Step(); g.Step();
        int cash = g.Cash["A"], stack = a.Seat!.Stack;
        a.Round(); g.Step(); g.Step();
        check("a round costs three big blinds in cash, not chips", g.Cash["A"] == cash - 30 && a.Seat!.Stack == stack && a.State!.Drinks == Table.RoundLasts);
        a.Round(); g.Step(); g.Step();
        check("a second round has to wait until they've finished", g.Cash["A"] == cash - 30);
        check("drinks wear off after some hands", g.Until(() => { if (a.Seat == null) a.Sit("Ann", 0, 500); return g.Table.State().Hand > Table.RoundLasts + 1; }, 2000) && g.Table.State().Drinks == 0);
        check("drinks make a regular play more hands and bluff more", Regulars.All.All(r => r.Style.Tipsy() is var t && t.Enter < r.Style.Enter && t.Bluff > r.Style.Bluff && t.Stick > r.Style.Stick));

        bool echo = false;
        for (int seed = 40; seed < 80; seed++)
        {
            var bar = new TableTests.Game(seed); var p = bar.Add("A"); p.Sit("Ann", 0, 500); bar.Step(); bar.Step(); p.Round(); bar.Step(); bar.Step();
            var lines = bar.Table.State().Seats.Where(s => s.Says != "").Select(s => s.Says).ToList();
            echo |= lines.Distinct().Count() < lines.Count;
        }
        check("nobody says what someone else just said", !echo);

        // adding chips
        g = new(34); a = g.Add("A"); a.Sit("Ann", 0, 500); g.Step(); g.Step();
        a.AddChips(200); g.Step(); g.Step();
        check("chips added before a hand are there at once", a.Seat is { Stack: 700, Adding: 0 } && g.Cash["A"] == 5000);
        a.AddChips(5000); g.Step(); g.Step();
        check("never above the limit", a.Seat is { Stack: 1000 });
        g = new(35); a = g.Add("A"); a.Sit("Ann", 0, 300); g.Play = c => (Move.Fold, 0); g.Until(() => a.MyTurn, 60);
        int during = a.Seat!.Stack; a.AddChips(200); g.Step();
        g.Table.Handle("A", Wire.Decode<List<Command>>(Wire.Encode(a.Outbox))!);
        check("chips added in a hand wait for the next one", g.Table.State().Seats.First(s => s.Id == "A") is { Adding: 200 } me && me.Stack <= during);
        int hand = g.Table.State().Hand; g.Until(() => g.Table.State().Phase == Phase.Result); int after = g.Table.State().Seats.First(s => s.Id == "A").Stack;
        g.Until(() => g.Table.State().Phase == Phase.Waiting);
        check("and then they arrive", g.Table.State().Seats.First(s => s.Id == "A") is { Adding: 0 } now && now.Stack == after + 200);
        g = new(36); a = g.Add("A", 100000); g.Play = c => (c.State!.CanRaise ? Move.Raise : c.State.ToCall > 0 ? Move.Call : Move.Check, c.State.MaxRaiseTo);
        a.Sit("Ann", 0, 200); bool stayed = false;
        for (int i = 0; i < 40000 && !stayed; i++)
        {
            g.Step();
            if (a.Seat == null) { a.Sit("Ann", 0, 200); continue; }
            if (g.Table.State().Phase == Phase.Betting && a.Seat.Adding == 0 && a.Outbox.LastOrDefault()?.Kind != "add") a.AddChips(200);
            if (a.State!.Phase == Phase.Result && a.Seat is { Stack: 0, Adding: 200 }) { g.Until(() => g.Table.State().Phase != Phase.Result); stayed = g.Table.State().Seats.Any(s => s.Id == "A" && s.Stack == 200); break; }
        }
        check("someone who lost everything stays if they'd already added chips", stayed);

        g = new(36); a = g.Add("A", 100000); g.Play = c => (c.State!.CanRaise ? Move.Raise : c.State.ToCall > 0 ? Move.Call : Move.Check, c.State.MaxRaiseTo);
        double wait = 0, afterwards = 99;
        for (int i = 0; i < 40000 && wait == 0; i++)
        {
            g.Step();
            if (a.Seat == null) { a.Sit("Ann", 0, 200); continue; }
            if (a.State!.Phase != Phase.Result || a.Seat.Stack > 0) continue;
            double from = g.Now; g.Until(() => g.Now > from + 9.5);
            if (g.Table.State().Phase != Phase.Result) break;
            wait = g.Now - from; a.AddChips(200); from = g.Now; g.Until(() => g.Table.State().Phase != Phase.Result, 30); afterwards = g.Now - from;
        }
        check("someone who lost everything gets 12 seconds to add chips", wait > 9);
        check("and the game goes on soon after they do", afterwards < 3 && g.Table.State().Seats.Any(x => x.Id == "A" && x.Stack > 0));

        // chance of winning
        double Chance(string cards, string board, int others) => Bot.Chance(cards.Split(' ').Select(Cards.Parse).ToArray(), board == "" ? [] : board.Split(' ').Select(Cards.Parse).ToArray(), others, new Random(1), 4000);
        check("two aces beat one unknown hand about 85% of the time", Math.Abs(Chance("Ac Ad", "", 1) - 0.852) < 0.03);
        check("and three unknown hands about 64%", Math.Abs(Chance("Ac Ad", "", 3) - 0.64) < 0.03);
        check("the best possible hand always wins", Chance("Ac Kc", "Qc Jc Tc 2d 3h", 3) == 1);

        double Against(string cards, string board, int others, string shown) => Bot.Chance(cards.Split(' ').Select(Cards.Parse).ToArray(), board.Split(' ').Select(Cards.Parse).ToArray(), others, new Random(1), 4000, shown.Split(' ').Select(Cards.Parse).ToArray());
        check("cards everyone can see count: sevens against kings with one card to come", Math.Abs(Against("5s 7d", "Tc 7c Kh 6s", 1, "Kd 9c") - 0.11) < 0.04);
        check("and the rest stay unknown", Against("Ac Ad", "2c 7h 9s", 2, "Kc Kd") is > 0.6 and < 0.9);

        // my record
        var record = new Record();
        var state = new TableState { Table = "t", Hand = 1, Phase = Phase.Betting, Seats = { new SeatState { Seat = 0, Id = "A", InHand = true, Total = 50 }, new SeatState { Seat = 1, Id = "B", InHand = true, Total = 50 } } };
        check("nothing counts before a hand is over", !record.Add(state, "A") && record.Hands == 0);
        state.Phase = Phase.Result; state.Winners.Add(new Win(0, 100, "Flush"));
        check("a won hand counts", record.Add(state, "A") && record is { Hands: 1, Won: 1, Net: 50, BestPot: 100 });
        check("only once", !record.Add(state, "A") && record.Hands == 1);
        state.Hand = 2; state.Winners[0] = new Win(1, 100, "");
        check("a lost one too", record.Add(state, "A") && record is { Hands: 2, Won: 1, Net: 0, BestPot: 100 });
        state.Hand = 3; state.Seats[0].InHand = false;
        check("but not one I wasn't in", !record.Add(state, "A") && record.Hands == 2);
        var gone = new Record();
        state = new TableState { Table = "u", Hand = 1, Phase = Phase.Betting, Seats = { new SeatState { Seat = 0, Id = "A", InHand = true, Total = 30 } } };
        gone.Add(state, "A"); state.Seats.Clear(); state.Payments.Add(new Payment(1, "A", -30, true));
        check("walking out of a hand counts as losing it", gone.Add(state, "A") && gone is { Hands: 1, Won: 0, Net: -30 } && !gone.Add(state, "A") && gone.Hands == 1);
        check("a record comes back from its text", Record.From(record.ToString()) is { Hands: 2, Won: 1, Net: 0, BestPot: 100 } && Record.From("what") is { Hands: 0 } && Record.From(null) is { Hands: 0 });
    }
}
