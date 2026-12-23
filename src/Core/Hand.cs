using System;
using System.Collections.Generic;
using System.Linq;

namespace TexasHoldem.Core;

public enum Move { Fold, Check, Call, Raise }

public sealed class HandSeat
{
    public int Seat, Stack, Bet, Total;
    public bool Folded, Acted;
    /// <summary>What everyone had to match when they last chose something.</summary>
    public int Seen;
    public int[] Cards = Array.Empty<int>();
    public bool AllIn => !Folded && Stack == 0;
}

/// <param name="Split">Whether they shared a pot with someone who had the same.</param>
/// <param name="Name">Filled in by the table, because a winner can leave.</param>
public sealed record Win(int Seat, int Amount, string With, bool Split = false, string Name = "");

/// <summary>One hand of no-limit hold'em, from the blinds to who gets the pot.</summary>
public sealed class Hand
{
    private readonly List<HandSeat> _seats;
    private readonly Dictionary<int, int> _start;
    private readonly int[] _deck;
    private readonly int _button, _big;
    private int _next, _lastRaise;

    public Hand(IReadOnlyList<(int Seat, int Stack)> players, int button, int small, int big, int[] deck)
    {
        _deck = deck;
        _button = button;
        _big = _lastRaise = CurrentBet = big;
        _start = players.ToDictionary(p => p.Seat, p => p.Stack);
        _seats = players.OrderBy(p => p.Seat).Select(p => new HandSeat { Seat = p.Seat, Stack = p.Stack }).ToList();
        foreach (var s in _seats) { s.Cards = new[] { deck[_next], deck[_next + 1] }; _next += 2; }

        int first = _seats.Count == 2 ? button : After(button).Seat;
        SmallBlind = first;
        BigBlind = After(first).Seat;
        Put(Seat(SmallBlind), small);
        Put(Seat(BigBlind), big);
        ToAct = NextFrom(BigBlind);
    }

    public int SmallBlind { get; }
    public int BigBlind { get; }
    public IReadOnlyList<HandSeat> Seats => _seats;
    public List<int> Board { get; } = new();
    public int CurrentBet { get; private set; }
    /// <summary>Whose turn it is. -1 when the next cards can be dealt, or the hand is over.</summary>
    public int ToAct { get; private set; }
    public bool Over { get; private set; }
    public List<Win> Winners { get; } = new();
    /// <summary>Seats that turn their cards over at the end.</summary>
    public List<int> Shown { get; } = new();
    public int Pot => _seats.Sum(s => s.Total);
    /// <summary>What someone could win if they call now. With few chips, that isn't the whole pot.</summary>
    public int CanWin(int seat) { int mine = Seat(seat).Total + ToCall(seat); return _seats.Sum(s => Math.Min(s.Total, mine)); }

    public HandSeat Seat(int seat) => _seats.First(s => s.Seat == seat);
    public int Net(int seat) => Seat(seat).Stack - _start[seat];
    public int ToCall(int seat) => Math.Min(Seat(seat).Stack, Math.Max(0, CurrentBet - Seat(seat).Bet));
    public int MinRaiseTo => CurrentBet + _lastRaise;
    public int MaxRaiseTo(int seat) => Seat(seat).Bet + Seat(seat).Stack;
    public bool CanRaise(int seat) => (!Seat(seat).Acted || CurrentBet - Seat(seat).Seen >= _lastRaise) && MaxRaiseTo(seat) > CurrentBet && _seats.Any(s => s.Seat != seat && !s.Folded && s.Stack > 0);

    /// <summary>False, and nothing happens, when the move isn't allowed.</summary>
    public bool Act(int seat, Move move, int raiseTo = 0)
    {
        if (Over || seat != ToAct) return false;
        var s = Seat(seat);
        switch (move)
        {
            case Move.Fold: s.Folded = true; break;
            case Move.Check when ToCall(seat) == 0: break;
            case Move.Call when ToCall(seat) > 0: Put(s, ToCall(seat)); break;
            case Move.Raise when CanRaise(seat) && raiseTo > CurrentBet && raiseTo <= MaxRaiseTo(seat) && (raiseTo >= MinRaiseTo || raiseTo == MaxRaiseTo(seat)):
                if (raiseTo >= MinRaiseTo)
                {
                    _lastRaise = raiseTo - CurrentBet;
                    foreach (var other in _seats) other.Acted = false;
                }
                Put(s, raiseTo - s.Bet);
                CurrentBet = raiseTo;
                break;
            default: return false;
        }
        s.Acted = true;
        s.Seen = CurrentBet;
        Continue(seat);
        return true;
    }

    /// <summary>Folds a player whose turn it may not be.</summary>
    public void Leave(int seat)
    {
        var s = _seats.FirstOrDefault(x => x.Seat == seat);
        if (Over || s == null || s.Folded) return;
        s.Folded = true;
        if (_seats.Count(x => !x.Folded) == 1) Finish();
        else if (ToAct >= 0) Next(ToAct == seat ? seat : Before(ToAct));
    }

    /// <summary>Deals the flop, turn or river, or shows the cards after the river.</summary>
    public void Deal()
    {
        if (Over || ToAct >= 0) return;
        if (Board.Count == 5) { Finish(); return; }
        int cards = Board.Count == 0 ? 3 : 1;
        for (int i = 0; i < cards; i++) Board.Add(_deck[_next++]);
        foreach (var s in _seats) { s.Bet = 0; s.Acted = false; }
        CurrentBet = 0;
        _lastRaise = _big;
        ToAct = NextFrom(_button);
    }

    private void Continue(int from)
    {
        if (_seats.Count(s => !s.Folded) == 1) Finish();
        else Next(from);
    }

    private void Next(int from)
    {
        ToAct = NextFrom(from);
        if (ToAct < 0) GiveBack();
    }

    /// <summary>Whatever nobody else matched was never really bet.</summary>
    private void GiveBack()
    {
        var top = _seats.OrderByDescending(s => s.Total).Take(2).ToList();
        int back = top[0].Total - top[1].Total;
        top[0].Stack += back;
        top[0].Total -= back;
        top[0].Bet = Math.Max(0, top[0].Bet - back);
    }

    private int NextFrom(int seat)
    {
        int able = _seats.Count(s => !s.Folded && s.Stack > 0);
        foreach (var s in InOrderAfter(seat))
            if (!s.Folded && s.Stack > 0 && (s.Bet < CurrentBet && Owes(s) || !s.Acted && able > 1)) return s.Seat;
        return -1;
    }

    /// <summary>Nobody has to call a blind that no other player could fill.</summary>
    private bool Owes(HandSeat s) => _seats.Any(o => o != s && !o.Folded && o.Bet > s.Bet) || _seats.Any(o => o != s && !o.Folded && o.Stack > 0);

    private IEnumerable<HandSeat> InOrderAfter(int seat) => _seats.Where(s => s.Seat > seat).Concat(_seats.Where(s => s.Seat <= seat));
    private HandSeat After(int seat) => InOrderAfter(seat).First();
    private int Before(int seat) => InOrderAfter(seat).Reverse().Skip(1).First().Seat;

    private static void Put(HandSeat s, int amount)
    {
        amount = Math.Min(amount, s.Stack);
        s.Stack -= amount;
        s.Bet += amount;
        s.Total += amount;
    }

    private void Finish()
    {
        ToAct = -1;
        Over = true;
        var live = _seats.Where(s => !s.Folded).ToList();
        GiveBack();

        if (live.Count == 1) { Pay(live[0], Pot, ""); return; }

        var scores = live.ToDictionary(s => s, s => HandRank.Score(s.Cards.Concat(Board).ToList()));
        Shown.AddRange(live.Select(s => s.Seat));
        int below = 0;
        var levels = live.Select(s => s.Total).Distinct().OrderBy(t => t).ToList();
        var won = new Dictionary<HandSeat, int>();
        var shared = new HashSet<HandSeat>();
        foreach (int level in levels)
        {
            int upTo = level == levels[^1] ? int.MaxValue : level;
            int pot = _seats.Sum(s => Math.Min(s.Total, upTo) - Math.Min(s.Total, below));
            var able = live.Where(s => s.Total >= level).ToList();
            int best = able.Max(s => scores[s]);
            var winners = InOrderAfter(_button).Where(s => able.Contains(s) && scores[s] == best).ToList();
            if (winners.Count > 1) shared.UnionWith(winners);
            for (int i = 0; i < winners.Count; i++)
                won[winners[i]] = won.GetValueOrDefault(winners[i]) + pot / winners.Count + (i < pot % winners.Count ? 1 : 0);
            below = level;
        }
        foreach (var (seat, amount) in won.OrderByDescending(w => scores[w.Key])) Pay(seat, amount, HandRank.Describe(scores[seat]), shared.Contains(seat));
    }

    private void Pay(HandSeat s, int amount, string with, bool split = false)
    {
        s.Stack += amount;
        if (amount > 0) Winners.Add(new Win(s.Seat, amount, with, split));
    }
}
