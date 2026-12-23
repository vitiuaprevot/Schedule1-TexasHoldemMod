using System;
using System.Linq;

namespace TexasHoldem.Core;

/// <summary>How this player has done at the table so far.</summary>
public sealed class Record
{
    private string _last = "", _playing = "", _table = "";
    private int _paid = -1;

    public int Hands { get; private set; }
    public int Won { get; private set; }
    public int Net { get; private set; }
    public int BestPot { get; private set; }

    /// <summary>Counts a finished hand once. True when something changed.</summary>
    public bool Add(TableState state, string me)
    {
        // what walking out of a hand cost is only known when the table asks for it
        int newest = state.Payments.Select(p => p.N).DefaultIfEmpty(0).Max();
        if (state.Table != _table) (_table, _paid) = (state.Table, newest);
        int left = state.Payments.Where(p => p.N > _paid && p.Id == me && p.Left).Sum(p => p.Amount);
        _paid = Math.Max(_paid, newest);
        Net += left;
        bool changed = left != 0;
        // a night isn't about single hands: what it cost and what it won are both paid like this
        if (left == Table.NightBuyIn * Table.Players || state.Night != null && left > 0) BestPot = Math.Max(BestPot, left);
        if (state.Night != null) { _playing = ""; return changed; }

        string hand = $"{state.Table} {state.Hand}";
        var seat = state.Seats.FirstOrDefault(s => s.Id == me);
        if (seat == null && _playing != "")
        {
            // left the table in the middle of it
            _last = _playing;
            _playing = "";
            Hands++;
            return true;
        }
        if (seat is not { InHand: true } || hand == _last) return changed;
        if (state.Phase == Phase.Betting) _playing = hand;
        if (state.Phase != Phase.Result) return changed;
        _last = hand;
        _playing = "";
        int won = state.Winners.Where(w => w.Seat == seat.Seat).Sum(w => w.Amount);
        Hands++;
        if (won > 0) Won++;
        Net += won - seat.Total;
        BestPot = Math.Max(BestPot, won);
        return true;
    }

    public override string ToString() => $"{Hands},{Won},{Net},{BestPot}";

    /// <summary>An empty record when the text makes no sense.</summary>
    public static Record From(string? text)
    {
        var parts = (text ?? "").Split(',').Select(p => int.TryParse(p, out int n) ? n : (int?)null).ToArray();
        return parts.Length == 4 && parts.All(p => p != null) ? new Record { Hands = parts[0]!.Value, Won = parts[1]!.Value, Net = parts[2]!.Value, BestPot = parts[3]!.Value } : new Record();
    }
}
