using System;
using System.Collections.Generic;
using System.Linq;

namespace TexasHoldem.Core;

/// <param name="Enter">How good a starting hand must be to play, on the Chen scale (aces are 20, seven-two is -1).</param>
/// <param name="RaiseAt">The same, to raise.</param>
/// <param name="AllInAt">The worst starting hand worth any amount.</param>
/// <param name="Push">How often a good hand gets bet.</param>
/// <param name="Bluff">How often a bad one does.</param>
/// <param name="Stick">Extra willingness to call.</param>
public sealed record Style(double Enter, double RaiseAt, double AllInAt, double Push, double Bluff, double Stick)
{
    /// <summary>The same person after a round of drinks.</summary>
    public Style Tipsy() => this with { Enter = Enter - 2, Bluff = Bluff + 0.12, Stick = Stick + 0.08 };
}

public sealed record Regular(string Name, Style Style, bool Male = false);

public static class Regulars
{
    public static readonly Style Careful = new(9, 11, 12, 0.7, 0.03, 0);
    public static readonly Style Loose = new(4, 10, 10, 0.5, 0.08, 0.05);
    public static readonly Style Pushy = new(7, 9, 10, 0.85, 0.12, 0.02);
    public static readonly Style Bluffer = new(6, 9, 11, 0.6, 0.3, 0);
    public static readonly Style Caller = new(3, 14, 9, 0.15, 0.01, 0.1);

    public static readonly Regular[] All =
    {
        new("Marge", Careful), new("Slim", Loose, true), new("Big Vic", Pushy, true), new("Dolores", Bluffer),
        new("Old Pete", Caller, true), new("Nadia", Careful), new("Two-Tone", Bluffer, true), new("Lucky Lou", Loose, true),
    };
}

/// <summary>What a regular is allowed to know: their own cards and what's on the table.</summary>
/// <param name="Pot">As much of it as they could win.</param>
public sealed record BotView(int[] Cards, int[] Board, int Pot, int ToCall, int CurrentBet, int MinRaiseTo, int MaxRaiseTo, bool CanRaise, int BigBlind, int Others)
{
    public static BotView From(Hand h, int seat, int bigBlind) => new(h.Seat(seat).Cards, h.Board.ToArray(), h.CanWin(seat), h.ToCall(seat), h.CurrentBet,
        h.MinRaiseTo, h.MaxRaiseTo(seat), h.CanRaise(seat), bigBlind, h.Seats.Count(s => s.Seat != seat && !s.Folded));
}

public readonly record struct Decision(Move Move, int RaiseTo, bool Bluff = false);

public static class Bot
{
    public static Decision Decide(BotView v, Style style, Random random) => v.Board.Length == 0 ? Before(v, style, random) : After(v, style, random);

    private static Decision Before(BotView v, Style style, Random random)
    {
        double hand = Chen(v.Cards) + random.NextDouble() - 0.5;
        double raises = Math.Max(0, Math.Log2((double)v.CurrentBet / v.BigBlind));
        bool strong = hand >= style.RaiseAt + raises * 2 || hand >= 15;
        bool bluff = v.ToCall <= v.BigBlind * 3 && hand >= style.Enter - 2 && random.NextDouble() < style.Bluff / 2;
        if (v.CanRaise && (strong && random.NextDouble() < style.Push + 0.15 || bluff))
            return Raise(v, v.CurrentBet * (2.4 + random.NextDouble()) + (v.Pot - v.CurrentBet) * 0.3) with { Bluff = !strong };
        if (v.ToCall == 0) return new(Move.Check, 0);
        double price = Math.Max(0, Math.Log2((double)v.ToCall / v.BigBlind));
        double need = Math.Min(style.AllInAt, style.Enter + price * 1.7);
        if (v.ToCall <= v.BigBlind / 2) need -= 2;
        return hand >= need ? new(Move.Call, 0) : new(Move.Fold, 0);
    }

    private static Decision After(BotView v, Style style, Random random)
    {
        double chance = Chance(v.Cards, v.Board, v.Others, random);
        double good = 0.5 / (v.Others + 1) + 0.37;
        if (v.ToCall == 0)
        {
            bool bet = chance > good ? random.NextDouble() < style.Push + (chance > 0.8 ? 0.2 : 0) : v.Others <= 2 && random.NextDouble() < style.Bluff;
            return v.CanRaise && bet ? Raise(v, v.Pot * (0.4 + random.NextDouble() * 0.4)) with { Bluff = chance <= good } : new(Move.Check, 0);
        }

        // someone who bets usually has something
        double real = chance - 0.15 * Math.Min(1, (double)v.ToCall / Math.Max(1, v.Pot - v.ToCall));
        double price = (double)v.ToCall / (v.Pot + v.ToCall);
        double raise = chance > 0.88 ? style.Push : real > good + 0.12 ? style.Push * 0.5 : v.Others == 1 ? style.Bluff * 0.15 : 0;
        if (v.CanRaise && random.NextDouble() < raise) return Raise(v, v.CurrentBet + (v.Pot + v.ToCall) * (0.5 + random.NextDouble() * 0.4)) with { Bluff = chance <= 0.88 && real <= good + 0.12 };
        return chance > 0.88 || real + style.Stick >= price + 0.02 ? new(Move.Call, 0) : new(Move.Fold, 0);
    }

    private static Decision Raise(BotView v, double to)
    {
        int step = Math.Max(1, v.BigBlind / 2);
        int amount = Math.Max(v.MinRaiseTo, (int)Math.Round(to / step) * step);
        return new(Move.Raise, amount >= v.MaxRaiseTo * 0.7 ? v.MaxRaiseTo : amount);
    }

    /// <summary>Bill Chen's points for two starting cards.</summary>
    public static double Chen(int[] cards)
    {
        int a = Math.Max(Cards.Rank(cards[0]), Cards.Rank(cards[1])), b = Math.Min(Cards.Rank(cards[0]), Cards.Rank(cards[1]));
        double points = a switch { 12 => 10, 11 => 8, 10 => 7, 9 => 6, _ => (a + 2) / 2.0 };
        if (a == b) return Math.Max(5, points * 2);
        if (Cards.Suit(cards[0]) == Cards.Suit(cards[1])) points += 2;
        int gap = a - b - 1;
        points -= gap switch { 0 => 0, 1 => 1, 2 => 2, 3 => 4, _ => 5 };
        return gap <= 1 && a < 10 ? points + 1 : points;
    }

    /// <summary>How often these cards win against unknown ones, by dealing the rest many times.</summary>
    /// <param name="shown">Cards of the others that are face up, two for each.</param>
    public static double Chance(int[] mine, int[] board, int others, Random random, int times = 250, int[]? shown = null)
    {
        shown ??= Array.Empty<int>();
        int known = shown.Length / 2;
        Span<int> deck = stackalloc int[52];
        Span<int> seven = stackalloc int[7];
        int left = 0;
        for (int c = 0; c < 52; c++) if (Array.IndexOf(mine, c) < 0 && Array.IndexOf(board, c) < 0 && Array.IndexOf(shown, c) < 0) deck[left++] = c;
        int missing = 5 - board.Length, draw = missing + (others - known) * 2;
        double won = 0;
        for (int t = 0; t < times; t++)
        {
            for (int i = 0; i < draw; i++)
            {
                int j = random.Next(i, left);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
            for (int i = 0; i < 5; i++) seven[i + 2] = i < board.Length ? board[i] : deck[i - board.Length];
            seven[0] = mine[0]; seven[1] = mine[1];
            int me = HandRank.Score(seven), same = 1;
            for (int o = 0; o < others && same > 0; o++)
            {
                if (o < known) (seven[0], seven[1]) = (shown[o * 2], shown[o * 2 + 1]);
                else (seven[0], seven[1]) = (deck[missing + (o - known) * 2], deck[missing + (o - known) * 2 + 1]);
                int them = HandRank.Score(seven);
                if (them > me) same = 0; else if (them == me) same++;
            }
            if (same > 0) won += 1.0 / same;
        }
        return won / times;
    }
}
