using TexasHoldem.Core;

static class BotTests
{
    static int[] Cs(string s) => s == "" ? [] : s.Split(' ').Select(Cards.Parse).ToArray();

    static double Rate(Style style, string hole, string board, int pot, int toCall, Func<Decision, bool> yes, int others = 1, int stack = 1000)
    {
        var r = new Random(5); int hits = 0;
        for (int i = 0; i < 200; i++)
            if (yes(Bot.Decide(new BotView(Cs(hole), Cs(board), pot, toCall, toCall, Math.Max(20, toCall * 2), stack, true, 10, others), style, r))) hits++;
        return hits / 200.0;
    }

    public static void Run(Action<string, bool> check)
    {
        bool Folds(Decision d) => d.Move == Move.Fold; bool Raises(Decision d) => d.Move == Move.Raise;
        var styles = Regulars.All.Select(r => r.Style).ToList();
        check("nobody folds when checking is free", styles.All(s => Rate(s, "7c 2d", "Ah Ks Qd", 60, 0, Folds) == 0));
        check("everyone folds seven-two to a huge all-in", styles.All(s => Rate(s, "7c 2d", "", 15, 1000, Folds) > 0.95));
        check("nobody folds aces before the flop", styles.All(s => Rate(s, "Ac Ad", "", 15, 1000, Folds) == 0));
        check("nobody folds the best possible hand", styles.All(s => Rate(s, "Ac Kc", "Qc Jc Tc", 100, 900, Folds) == 0));
        check("strong hands get bet most of the time, but not by the one who only calls", Regulars.All.All(r => r.Style.Push < 0.3 || Rate(r.Style, "9c 9d", "9h 4s 2d", 60, 0, Raises) > 0.5));
        check("careful players fold more weak hands than loose ones", Rate(Regulars.Careful, "Jc 8d", "", 25, 10, Folds, 4) > Rate(Regulars.Loose, "Jc 8d", "", 25, 10, Folds, 4) + 0.3);
        check("bluffers bet nothing more often than careful players", Rate(Regulars.Bluffer, "7c 2d", "Ah Ks 9d", 60, 0, Raises) > Rate(Regulars.Careful, "7c 2d", "Ah Ks 9d", 60, 0, Raises) + 0.1);

        // whole games against simple tricks
        double Won(Func<Hand, int, Decision> trick)
        {
            var r = new Random(11); double won = 0; const int hands = 3000;
            for (int n = 0; n < hands; n++)
            {
                var h = new Hand(Enumerable.Range(0, 5).Select(i => (i, 1000)).ToList(), n % 5, 5, 10, Cards.Shuffle(r));
                while (!h.Over)
                {
                    if (h.ToAct < 0) { h.Deal(); continue; }
                    int s = h.ToAct;
                    var d = s == 0 ? trick(h, s) : Bot.Decide(BotView.From(h, s, 10), Regulars.All[s].Style, r);
                    if (!h.Act(s, d.Move, d.RaiseTo)) throw new Exception($"illegal {d} by {s}");
                }
                won += h.Net(0) / 10.0;
            }
            return won / hands * 100;
        }
        double allIn = Won((h, s) => h.CanRaise(s) ? new(Move.Raise, h.MaxRaiseTo(s)) : new(h.ToCall(s) > 0 ? Move.Call : Move.Check, 0));
        double call = Won((h, s) => new(h.ToCall(s) > 0 ? Move.Call : Move.Check, 0));
        double minRaise = Won((h, s) => h.CanRaise(s) && h.CurrentBet < 40 ? new(Move.Raise, Math.Min(h.MinRaiseTo, h.MaxRaiseTo(s))) : new(h.ToCall(s) > 0 ? Move.Call : Move.Check, 0));
        Console.WriteLine($"      big blinds won per 100 hands: always all in {allIn:F0}, always call {call:F0}, always small raise {minRaise:F0}");
        check("going all in every hand loses money", allIn < 0);
        check("calling everything loses money", call < 0);
        check("raising small every time loses money", minRaise < 0);
    }
}
