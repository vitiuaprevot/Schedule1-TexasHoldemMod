using TexasHoldem.Core;

static class HandTests
{
    static int C(string s) => Cards.Parse(s);
    static int[] Cs(string s) => s.Split(' ').Select(C).ToArray();
    static int Score(string s) => HandRank.Score(Cs(s));

    /// <summary>A deck that deals the given hole cards (in dealing order of seats) and board.</summary>
    internal static int[] Deck(string board, params string[] holes)
    {
        var top = new List<int>();
        foreach (var h in holes) top.AddRange(Cs(h));
        top.AddRange(Cs(board));
        return top.Concat(Enumerable.Range(0, 52).Except(top)).ToArray();
    }

    static Hand New(int[] stacks, int button, string board = "2c 7d 9h Js Kd", params string[] holes) =>
        new(stacks.Select((s, i) => (i, s)).ToList(), button, 5, 10, Deck(board, holes));

    static void Finish(Hand h) { while (!h.Over) if (h.ToAct < 0) h.Deal(); else h.Act(h.ToAct, h.ToCall(h.ToAct) == 0 ? Move.Check : Move.Call); }

    public static void Run(Action<string, bool> check)
    {
        // what beats what
        string[] order = ["2c 4d 6h 8s Tc Qd Ah", "2c 2d 6h 8s Tc Qd Ah", "2c 2d 6h 6s Tc Qd Ah", "2c 2d 2h 8s Tc Qd Ah", "Ac 2d 3h 4s 5c Qd Kh", "2c 3d 4h 5s 6c Qd Kh", "2c 4c 6c 8c Tc Qd Ah", "2c 2d 2h 8s 8c Qd Ah", "2c 2d 2h 2s Tc Qd Ah", "Ac 2c 3c 4c 5c Qd Kh", "Tc Jc Qc Kc Ac 2d 3h"];
        check("every kind of hand beats the ones below it", order.Select(Score).SequenceEqual(order.Select(Score).OrderBy(x => x)) && order.Select(Score).Distinct().Count() == order.Length);
        check("the kicker decides between equal pairs", Score("Ac Ad 3h 5s 7c 9d Kh") > Score("Ah As 3h 5s 7c 9d Qh"));
        check("the sixth card doesn't count", Score("Ac Kd Qh Js 9c 3d 2h") == Score("Ac Kd Qh Js 9c 4d 2h"));
        check("two pair uses the best kicker even from a third pair", Score("Kc Kd 9h 9s 8c 8d 2h") == Score("Kc Kd 9h 9s 8c 3d 2h"));
        check("two sets of three make a full house", HandRank.Describe(Score("Kc Kd Kh 9s 9c 9d 2h")) == "Full house, kings over nines");
        check("a flush uses its five highest cards", Score("Ac Tc 8c 6c 4c 2c Kd") == Score("Ac Tc 8c 6c 4c Kd Qh"));
        check("ace to five is a five-high straight", HandRank.Describe(Score("Ac 2d 3h 4s 5c Qd Kh")) == "Straight, five high");
        check("hands have readable names", HandRank.Describe(Score("Kc Kd 4h 4s 8c 2d 3h")) == "Two pair, kings and fours" && HandRank.Describe(Score("6c 6d 2h 4s 8c Td Qh")) == "Pair of sixes" && HandRank.Describe(Score("Tc Jc Qc Kc Ac 2d 3h")) == "Royal flush" && HandRank.Describe(HandRank.Score(Cs("Ac Kd"))) == "Ace high");

        // blinds and order
        var h = New([1000, 1000, 1000], 0);
        check("blinds are left of the button and the next one starts", h.Seat(1).Bet == 5 && h.Seat(2).Bet == 10 && h.ToAct == 0);
        check("nobody can act out of turn", !h.Act(1, Move.Call) && h.ToAct == 0);
        h.Act(0, Move.Call); h.Act(1, Move.Call);
        check("the big blind may still raise", h.ToAct == 2 && h.CanRaise(2) && h.ToCall(2) == 0);
        h.Act(2, Move.Check);
        check("then the flop is ready to deal", h.ToAct == -1 && !h.Over && h.Board.Count == 0);
        h.Deal();
        check("after the flop the small blind starts", h.Board.Count == 3 && h.ToAct == 1);
        var hu = New([1000, 1000], 1);
        check("with two players the button is the small blind and starts", hu.Seat(1).Bet == 5 && hu.Seat(0).Bet == 10 && hu.ToAct == 1);
        hu.Act(1, Move.Call); hu.Act(0, Move.Check); hu.Deal();
        check("and goes last after the flop", hu.ToAct == 0);

        // raises
        h = New([1000, 1000, 1000], 0);
        check("the smallest raise is one big blind more", h.MinRaiseTo == 20 && !h.Act(0, Move.Raise, 19) && h.ToAct == 0);
        check("a raise can't be more than you have", !h.Act(0, Move.Raise, 1001));
        h.Act(0, Move.Raise, 50);
        check("the next raise must be at least as big", h.MinRaiseTo == 90);
        check("checking against a bet isn't allowed", !h.Act(1, Move.Check));
        h.Act(1, Move.Fold); h.Act(2, Move.Raise, 90);
        check("a raise gives the first raiser another turn", h.ToAct == 0 && h.CanRaise(0) && h.ToCall(0) == 40);

        h = New([1000, 1000, 70], 0);
        h.Act(0, Move.Raise, 50); h.Act(1, Move.Call); h.Act(2, Move.Raise, 70);
        check("a short all-in is allowed", h.Seat(2).AllIn && h.CurrentBet == 70);
        check("but doesn't let others raise again", h.ToAct == 0 && !h.CanRaise(0) && h.ToCall(0) == 20 && !h.Act(0, Move.Raise, 200));
        h.Act(0, Move.Call); h.Act(1, Move.Call);
        check("and the hand goes on with the others", h.ToAct == -1 && h.Pot == 210);

        // ending
        h = New([1000, 1000, 1000], 0);
        h.Act(0, Move.Raise, 300); h.Act(1, Move.Fold); h.Act(2, Move.Fold);
        check("everyone folds: the raiser wins the blinds without showing", h.Over && h.Net(0) == 15 && h.Net(1) == -5 && h.Net(2) == -10 && h.Shown.Count == 0);
        check("the bet nobody called comes back", h.Winners.Single() is { Seat: 0, Amount: 25 });

        h = New([1000, 1000], 0, "2c 7d 9h Js Kd", "Ac Ad", "Qc Qd");
        h.Act(0, Move.Raise, 1000); h.Act(1, Move.Call);
        check("both all in: no more betting", h.ToAct == -1 && !h.Over);
        h.Deal(); h.Deal(); h.Deal(); h.Deal();
        check("the best hand wins everything", h.Over && h.Net(0) == 1000 && h.Seat(1).Stack == 0 && h.Shown.Count == 2 && h.Winners[0].With == "Pair of aces");

        h = New([100, 500, 1000], 0, "2c 7d 9h Js Kd", "Ac Ad", "Qc Qd", "3c 4d");
        h.Act(0, Move.Raise, 100); h.Act(1, Move.Raise, 500); h.Act(2, Move.Call); Finish(h);
        check("side pots: the short stack only wins its share", h.Net(0) == 200 && h.Net(1) == 300 && h.Net(2) == -500);

        h = New([1000, 1000, 1000], 0, "Tc Jd Qh Ks Ad", "2c 3d", "2h 3s", "4c 5d");
        h.Act(0, Move.Call); h.Act(1, Move.Call); h.Act(2, Move.Check); Finish(h);
        check("the same best hand splits the pot", h.Net(0) == 0 && h.Net(1) == 0 && h.Net(2) == 0);

        h = New([1000, 1000, 1000], 0, "Tc Jd Qh Ks Ad", "2c 3d", "2h 3s", "4c 5d");
        h.Act(0, Move.Call); h.Act(1, Move.Fold); h.Act(2, Move.Check); Finish(h);
        check("an odd chip goes to the first player after the button", h.Net(2) == 3 && h.Net(0) == 2);

        // leaving
        h = New([1000, 1000, 1000], 0);
        h.Act(0, Move.Raise, 100); h.Leave(2);
        check("leaving out of turn folds", h.Seat(2).Folded && h.ToAct == 1);
        h.Leave(1);
        check("and ends the hand when one is left", h.Over && h.Net(0) == 15);

        // a blind bigger than the stack
        h = New([1000, 1000, 4], 0);
        check("a stack smaller than the blind is all in", h.Seat(2).AllIn && h.CurrentBet == 10);
        h = New([3, 4], 0, "2c 7d 9h Js Kd", "Ac Ad", "Qc Qd");
        Finish(h);
        check("two tiny stacks still finish", h.Over && h.Net(0) == 3 && h.Net(1) == -3);

        // which cards made the hand
        string Used(string cards) => string.Join(" ", HandRank.Used(cards.Split(' ').Select(Cards.Parse).ToArray()).OrderByDescending(c => c).Select(c => "23456789TJQKA"[Cards.Rank(c)].ToString() + "cdhs"[Cards.Suit(c)]));
        check("the pair is what counts, not the kickers", Used("Ah 7c Ad 9s 4d 2c Kh") == "Ah Ad");
        check("two pair uses four cards", Used("Ah 7c Ad 7s 4d 2c Kh") == "Ah Ad 7s 7c");
        check("three pairs use the best two", Used("Ah 7c Ad 7s 4d 4c Kh") == "Ah Ad 7s 7c");
        check("a straight uses five cards, one of each", Used("5h 6c 7d 8s 9d 9c Kh").Split(' ').Select(c => c[0]).Distinct().Count() == 5 && Used("5h 6c 7d 8s 9d 9c Kh").Split(' ').Length == 5);
        check("a low straight uses the ace", Used("Ah 2c 3d 4s 5d Kc Kh") == "Ah 5d 4s 3d 2c");
        check("a flush uses its best five", Used("Ah 2h 3h 9h Kh Qh Qs") == "Ah Kh Qh 9h 3h");
        check("a full house uses five", Used("Ah Ac Ad 9h 9c Qh Qs") == "Ah Ad Ac Qs Qh");
        check("four of a kind uses four", Used("9s 9d Ad 9h 9c Qh Qs") == "9s 9h 9d 9c");
        check("a straight flush beats the better straight around it", Used("5h 6h 7h 8h 9h Tc Ah") == "9h 8h 7h 6h 5h");
        check("high card uses one", Used("Ah 3c 9d Js 7d 5c 2h") == "Ah");

        // thousands of random hands
        var r = new Random(7); bool chips = true, legal = true, ends = true;
        for (int n = 0; n < 20000; n++)
        {
            int count = r.Next(2, 7);
            var stacks = Enumerable.Range(0, count).Select(i => (i, r.Next(1, 400))).ToList();
            var g = new Hand(stacks, r.Next(count), 5, 10, Cards.Shuffle(r));
            int steps = 0;
            while (!g.Over && steps++ < 500)
            {
                if (r.Next(60) == 0) { g.Leave(r.Next(count)); continue; }
                if (g.ToAct < 0) { g.Deal(); continue; }
                int s = g.ToAct; bool ok = r.Next(6) switch
                {
                    0 => g.Act(s, Move.Fold),
                    1 or 2 when g.CanRaise(s) => g.Act(s, Move.Raise, r.Next(3) == 0 ? g.MaxRaiseTo(s) : Math.Min(g.MaxRaiseTo(s), g.MinRaiseTo + r.Next(50))),
                    _ => g.Act(s, g.ToCall(s) == 0 ? Move.Check : Move.Call),
                };
                legal &= ok;
            }
            ends &= g.Over;
            chips &= stacks.Sum(s => s.Item2) == stacks.Sum(s => g.Seat(s.Item1).Stack) && stacks.Sum(s => g.Net(s.Item1)) == 0 && stacks.All(s => g.Seat(s.Item1).Stack >= 0);
        }
        check("20,000 random hands: no chips appear or vanish", chips);
        check("20,000 random hands: every allowed move works", legal);
        check("20,000 random hands: every hand ends", ends);
    }
}
