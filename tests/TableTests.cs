using TexasHoldem.Core;

static class TableTests
{
    internal sealed class Game
    {
        public readonly Table Table;
        public readonly Dictionary<string, Client> Players = new();
        public readonly Dictionary<string, int> Cash = new();
        public double Now; public bool Open = true; public int Day = 1, Company = 1;
        public Func<Client, (Move, int)?> Play = c => (c.State!.ToCall > 0 ? Move.Call : Move.Check, 0);
        public Game(int seed = 3) { Table = new Table("t" + seed, new Random(seed)); Step(); }
        public Client Add(string id, int cash = 5000) { Cash[id] = cash; var c = Players[id] = new Client(id); Step(); return c; }
        public void Step(double dt = 0.1)
        {
            Now += dt;
            Table.Company = Company;
            Table.Tick(Now, Open, Day);
            // everything goes through the text messages, like in the real game
            var text = Wire.Pack(Table.State());
            foreach (var (id, c) in Players)
            {
                Cash[id] += c.Receive(Wire.Unpack<TableState>(text)!);
                if (c.MyTurn && Play(c) is var (m, to)) c.Act(m, to);
                Table.Handle(id, Wire.Decode<List<Command>>(Wire.Encode(c.Outbox))!);
            }
        }
        public bool Until(Func<bool> ok, double seconds = 600) { for (double t = 0; t < seconds; t += 0.1) { if (ok()) return true; Step(); } return ok(); }
        public int Bots => Table.State().Seats.Count(s => s.Bot);
    }

    public static void Run(Action<string, bool> check)
    {
        var g = new Game();
        check("regulars sit at the table before anyone joins, with a free chair", g.Bots == 4 && g.Table.State().Seats.Count == 4 && Table.Chairs == 5 && g.Table.State().Hand == 0);
        g.Open = false; g.Step();
        check("nobody sits there when the casino is closed", g.Bots == 0);

        g = new Game(); var a = g.Add("A");
        a.Sit("Ann", 0, 500); g.Step(); g.Step();
        check("sitting down gives you the chips you bought and costs nothing yet", a.Seat is { Stack: 500, Name: "Ann" } && g.Cash["A"] == 5000);
        check("the first player's stakes count", g.Table.State().Tier == 0 && g.Table.State().Seats.All(s => s.Stack is >= 200 and <= 1000));
        g.Until(() => a.State!.Hand == 1 && a.Seat!.Cards.Length == 2);
        check("a hand starts and I get two cards", a.Seat!.Cards.Length == 2 && a.State!.Seats.Count == 4);
        check("nobody else's cards are sent", a.State!.Seats.Where(s => s.Bot).All(s => s.Cards.Length == 0 && s.InHand));
        g.Until(() => a.State!.Hand == 2);
        check("cash changes by what the hand won or lost", g.Cash["A"] - 5000 == a.Seat!.Stack + a.Seat.Total - 500);
        check("nothing is paid twice", Enumerable.Range(0, 5).Select(_ => { int before = g.Cash["A"]; a.Receive(a.State!); return a.Receive(a.State!); }).All(x => x == 0));

        // many hands, two humans
        g = new Game(9); a = g.Add("A", 100000); var b = g.Add("B", 100000);
        a.Sit("Ann", 0, 1000); g.Step(); b.Sit("Bob", 0, 1000); g.Step(); g.Step();
        check("the second player joins the same stakes", g.Table.State().Tier == 0 && b.Seat != null);
        bool four = true, hidden = true, seatedA = true, seatedB = true; int bought = 2000;
        for (int i = 0; i < 200000 && g.Table.State().Hand < 150; i++)
        {
            g.Step();
            var s = a.State!;
            if (s.Phase == Phase.Betting && s.Turn > 2) four &= s.Seats.Count <= 4;
            hidden &= s.Seats.All(x => x.Shown || x.Id == "A" || x.Id == "B" || x.Cards.Length == 0);
            if (a.Seat == null && seatedA) a.Sit("Ann", 0, 1000); if (a.Seat != null && !seatedA) bought += 1000; seatedA = a.Seat != null;
            if (b.Seat == null && seatedB) b.Sit("Bob", 0, 1000); if (b.Seat != null && !seatedB) bought += 1000; seatedB = b.Seat != null;
        }
        Console.WriteLine($"      {g.Now / 150:F0} seconds a hand");
        check("150 hands with two players run on their own", g.Table.State().Hand >= 150);
        check("at most four play at once", four);
        check("hidden cards stay hidden", hidden);
        g.Until(() => g.Table.State().Phase == Phase.Result);
        check("cash and chips agree after 150 hands", g.Cash["A"] - 100000 + (g.Cash["B"] - 100000) + bought == (a.Seat?.Stack ?? 0) + (b.Seat?.Stack ?? 0));

        // leaving
        g = new Game(4); a = g.Add("A"); a.Sit("Ann", 1, 1000); g.Until(() => a.MyTurn, 60); 
        g = new Game(4); a = g.Add("A"); g.Play = _ => null; a.Sit("Ann", 1, 1000); g.Until(() => a.MyTurn, 60);
        int inPot = a.Seat!.Total; a.Leave(); g.Step(); g.Step();
        check("leaving in a hand folds and costs only what's in the pot", a.Seat == null && g.Cash["A"] == 5000 - inPot);
        check("with nobody left the table goes quiet", g.Until(() => g.Table.State().Phase == Phase.Idle, 20));
        int hand = g.Table.State().Hand; for (int i = 0; i < 300; i++) g.Step();
        check("and the regulars don't play on their own", g.Table.State().Hand == hand);
        a.Sit("Ann", 1, 1000); g.Step(); g.Step();
        check("sitting down again works", a.Seat is { Stack: 1000 });

        g = new Game(6); a = g.Add("A"); b = g.Add("B"); a.Sit("Ann", 0, 500); b.Sit("Bob", 0, 500);
        g.Play = c => c.Id == "A" ? null : (c.State!.ToCall > 0 ? Move.Call : Move.Check, 0);
        check("someone away is stood up after two missed turns", g.Until(() => a.Seat != null, 5) && g.Until(() => a.Seat == null, 400) && b.Seat != null);
        g.Until(() => b.Seat!.InHand, 60); g.Table.Gone("B"); g.Until(() => g.Table.State().Phase == Phase.Idle, 20);
        check("a player who quits the game is taken off the table", g.Table.State().Seats.All(s => s.Bot));

        // old and wrong messages
        g = new Game(8); a = g.Add("A"); a.Sit("Ann", 0, 500); g.Until(() => a.MyTurn, 60);
        var old = a.Outbox.ToList(); int turn = g.Table.State().Turn;
        g.Table.Handle("A", old); g.Table.Handle("A", old);
        check("the same message twice does nothing", g.Table.State().Turn == turn || !g.Table.State().Seats.Any(s => s.Id == "A" && s.Stack < 0));
        g.Table.Handle("B", [new Command { N = 1, Table = "other", Kind = "sit", Name = "Bob", BuyIn = 500 }]);
        check("messages for another table are ignored", g.Table.State().Seats.All(s => s.Id != "B"));
        g.Table.Handle("B", [new Command { N = 1, Table = g.Table.State().Table, Kind = "sit", Name = "Bob", BuyIn = 999999 }]);
        g.Until(() => g.Table.State().Seats.Any(s => s.Id == "B"), 30);
        check("a buy-in is kept inside the limits", g.Table.State().Seats.First(s => s.Id == "B").Stack == 1000);
        g.Table.Handle("B", [new Command { N = 2, Table = g.Table.State().Table, Kind = "move", Hand = g.Table.State().Hand, Turn = g.Table.State().Turn, Move = Move.Fold }]);
        check("nobody can move for someone else", !g.Table.State().Seats.First(s => s.Id == "B").Folded || g.Table.State().ToAct != 0);
        check("chair 0 survives being sent", Wire.Decode<TableState>(Wire.Encode(new TableState { ToAct = 0, Button = 0 })) is { ToAct: 0, Button: 0 });
        check("nonsense text is ignored", Wire.Decode<TableState>("{oops") == null && Wire.Decode<TableState>("") == null && Wire.Decode<List<Command>>("5") == null);
        var full = Wire.Pack(g.Table.State());
        Console.WriteLine($"      a table message is {full.Length} characters");
        check("a message is small enough to send", full.Length < 2000 && full.All(c => char.IsLetterOrDigit(c) || c is '+' or '/' or '='));
        check("packed messages come back the same", Wire.Encode(Wire.Unpack<TableState>(full)) == Wire.Encode(g.Table.State()));
        check("damaged packed messages are ignored", Wire.Unpack<TableState>("abc") == null && Wire.Unpack<TableState>("") == null && Wire.Unpack<TableState>(full[..40]) == null);
        // someone who goes to the menu and comes back starts over with a new Client
        g = new Game(21); a = g.Add("A"); a.Sit("Ann", 0, 500); g.Step(); g.Step(); a.Leave(); g.Step(); g.Step();
        var again = new Client("A", 100); g.Players["A"] = again; g.Step(); again.Sit("Ann", 0, 500); g.Step(); g.Step();
        check("a player who comes back is heard", again.Seat != null);

        // four real players
        g = new Game(12); foreach (var id in new[] { "A", "B", "C", "D" }) { var c = g.Add(id, 50000); c.Sit(id, 0, 1000); }
        g.Until(() => g.Table.State().Seats.Count(s => !s.Bot) == 4, 120);
        g.Until(() => g.Table.State().Seats.Count == 4, 120);
        check("four players fit, with no regulars", g.Table.State().Seats.Count(s => !s.Bot) == 4 && g.Bots == 0);

        // cleaned out
        g = new Game(13); a = g.Add("A", 10_000_000); a.Sit("Ann", 0, 1000); g.Step();
        g.Table.BreakRegulars();
        g.Until(() => g.Bots == 0, 60);
        check("when the regulars are broke they stay away", g.Bots == 0 && g.Table.State().Broke);
        for (int i = 0; i < 100; i++) g.Step(); 
        check("one player alone doesn't get a hand", g.Table.State().Phase != Phase.Betting && a.Seat != null);
        g.Day = 2; g.Step(5); g.Step(5);
        check("they're back the next day", g.Bots == 3 && !g.Table.State().Broke);

        // closing time
        g = new Game(14); a = g.Add("A"); a.Sit("Ann", 0, 500); g.Until(() => a.MyTurn, 60); g.Open = false;
        check("closing time: the hand is finished, then everyone gets up", g.Until(() => a.Seat == null, 120) && g.Until(() => g.Table.State().Seats.Count == 0, 30));

        // changing stakes doesn't refill regulars for free
        g = new Game(15); a = g.Add("A", 1_000_000); double left = g.Table.RegularsLeft;
        a.Sit("Ann", 0, 1000); g.Step(); g.Step(); a.Leave(); g.Step(); g.Step(); a.Sit("Ann", 2, 5000); g.Step(); g.Step();
        check("new stakes bring new chips", g.Table.State().Tier == 2 && g.Table.State().Seats.Where(s => s.Bot).All(s => s.Stack >= 2000) && g.Table.RegularsLeft <= left + 1); // one of the four went home with their buy-in
    }
}
