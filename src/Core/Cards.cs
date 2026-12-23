using System;
using System.Collections.Generic;
using System.Linq;

namespace TexasHoldem.Core;

/// <summary>A card is a number from 0 to 51: rank (0 = two, 12 = ace) times four, plus suit.</summary>
public static class Cards
{
    private const string Ranks = "23456789TJQKA", Suits = "cdhs";

    public static int Rank(int card) => card / 4;
    public static int Suit(int card) => card % 4;
    public static int Parse(string text) => Ranks.IndexOf(text[0]) * 4 + Suits.IndexOf(text[1]);

    public static int[] Shuffle(Random random)
    {
        var deck = Enumerable.Range(0, 52).ToArray();
        for (int i = 51; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        return deck;
    }
}

/// <summary>Turns two to seven cards into a number: the better the best five, the higher.</summary>
public static class HandRank
{
    private static readonly string[] One = { "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "jack", "queen", "king", "ace" };
    private static readonly string[] Many = { "twos", "threes", "fours", "fives", "sixes", "sevens", "eights", "nines", "tens", "jacks", "queens", "kings", "aces" };

    public static int Score(IReadOnlyList<int> cards)
    {
        Span<int> copy = stackalloc int[7];
        for (int i = 0; i < cards.Count; i++) copy[i] = cards[i];
        return Score(copy[..cards.Count]);
    }

    public static int Score(ReadOnlySpan<int> cards)
    {
        Span<int> count = stackalloc int[13];
        Span<int> suits = stackalloc int[4];
        count.Clear(); suits.Clear();
        int all = 0;
        foreach (int c in cards)
        {
            count[c / 4]++;
            suits[c % 4] |= 1 << (c / 4);
            all |= 1 << (c / 4);
        }

        int flush = 0;
        foreach (int s in suits) if (Bits(s) >= 5) flush = s;
        if (flush != 0 && Straight(flush) is var top && top >= 0) return Pack(8, top);

        int four = -1, three = -1, pair = -1, pair2 = -1;
        for (int r = 12; r >= 0; r--)
        {
            if (count[r] == 4 && four < 0) four = r;
            else if (count[r] == 3 && three < 0) three = r;
            else if (count[r] >= 2) { if (pair < 0) pair = r; else if (pair2 < 0) pair2 = r; }
        }
        if (four >= 0) return Pack(7, four, Best(all & ~(1 << four), 1));
        if (three >= 0 && pair >= 0) return Pack(6, three, pair);
        if (flush != 0) return 5 << 20 | Best(flush, 5);
        if (Straight(all) is var high && high >= 0) return Pack(4, high);
        if (three >= 0) return 3 << 20 | three << 16 | Best(all & ~(1 << three), 2) << 8;
        if (pair2 >= 0) return 2 << 20 | pair << 16 | pair2 << 12 | Best(all & ~(1 << pair) & ~(1 << pair2), 1) << 8;
        if (pair >= 0) return 1 << 20 | pair << 16 | Best(all & ~(1 << pair), 3) << 4;
        return Best(all, 5);
    }

    /// <summary>The cards that make the hand what it is: both kings of a pair, all five of a flush.</summary>
    public static int[] Used(IReadOnlyList<int> cards)
    {
        int score = Score(cards), kind = score >> 20, a = score >> 16 & 15, b = score >> 12 & 15;
        IEnumerable<int> Of(int rank, int most) => cards.Where(c => Cards.Rank(c) == rank).Take(most);
        IEnumerable<int> Run(IEnumerable<int> from) => Enumerable.Range(0, 5).Select(i => from.First(c => Cards.Rank(c) == (a - i + 13) % 13));
        switch (kind)
        {
            case 8: return Run(cards.GroupBy(Cards.Suit).First(s => s.Count() >= 5)).ToArray();
            case 7: return Of(a, 4).ToArray();
            case 6: return Of(a, 3).Concat(Of(b, 2)).ToArray();
            case 5: return cards.GroupBy(Cards.Suit).First(s => s.Count() >= 5).OrderByDescending(c => c).Take(5).ToArray();
            case 4: return Run(cards).ToArray();
            case 3: return Of(a, 3).ToArray();
            case 2: return Of(a, 2).Concat(Of(b, 2)).ToArray();
            default: return Of(a, kind + 1).ToArray();
        }
    }

    public static string Describe(int score)
    {
        int a = score >> 16 & 15, b = score >> 12 & 15;
        return (score >> 20) switch
        {
            8 when a == 12 => "Royal flush",
            8 => $"Straight flush, {One[a]} high",
            7 => $"Four {Many[a]}",
            6 => $"Full house, {Many[a]} over {Many[b]}",
            5 => $"Flush, {One[a]} high",
            4 => $"Straight, {One[a]} high",
            3 => $"Three {Many[a]}",
            2 => $"Two pair, {Many[a]} and {Many[b]}",
            1 => $"Pair of {Many[a]}",
            _ => $"{char.ToUpperInvariant(One[a][0])}{One[a][1..]} high",
        };
    }

    private static int Pack(int kind, int a, int b = 0) => kind << 20 | a << 16 | b << 12;

    /// <summary>The highest ranks packed four bits each. Five ranks fill all 20 bits, fewer start lower.</summary>
    private static int Best(int ranks, int howMany)
    {
        int packed = 0, found = 0;
        for (int r = 12; r >= 0 && found < howMany; r--)
            if ((ranks & 1 << r) != 0) { packed = packed << 4 | r; found++; }
        return packed << 4 * (howMany - found);
    }

    private static int Straight(int ranks)
    {
        for (int top = 12; top >= 4; top--) if ((ranks >> top - 4 & 31) == 31) return top;
        return (ranks & 0b1_0000_0000_1111) == 0b1_0000_0000_1111 ? 3 : -1;
    }

    private static int Bits(int n) { int b = 0; while (n != 0) { n &= n - 1; b++; } return b; }
}
