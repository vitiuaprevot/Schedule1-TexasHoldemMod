using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TexasHoldem.Core;

public enum Phase { Idle, Waiting, Betting, Result }

public sealed class SeatState
{
    public int Seat { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Bot { get; set; }
    public int Look { get; set; }
    public int Stack { get; set; }
    public int Bet { get; set; }
    public int Total { get; set; }
    public bool InHand { get; set; }
    public bool Folded { get; set; }
    public bool Shown { get; set; }
    public string Last { get; set; } = "";
    /// <summary>They're doing the thing they do when they've got nothing. Usually.</summary>
    public bool Tell { get; set; }
    public string Says { get; set; } = "";
    /// <summary>Goes up with everything that's said, so the same words twice count twice.</summary>
    public int SaidNo { get; set; }
    /// <summary>Chips they get when the hand is over.</summary>
    public int Adding { get; set; }
    /// <summary>Always there for real players, so their own game can show them. Regulars' cards only once they're turned over.</summary>
    public int[] Cards { get; set; } = Array.Empty<int>();
}

/// <summary>Cash for a player to take or hand over: what a hand won or lost, or a round of drinks.</summary>
/// <param name="Left">For a hand they walked out of.</param>
public sealed record Payment(int N, string Id, int Amount, bool Left = false);

/// <summary>What the players may know about a poker night.</summary>
public sealed class NightState
{
    public bool Started { get; set; }
    /// <summary>Waiting a moment for a friend who hasn't sat down.</summary>
    public bool Waiting { get; set; }
    public int Pot { get; set; }
    public int Small { get; set; }
    public int Big { get; set; }
    /// <summary>For how many hands the blinds stay like this, counting the one on the table.</summary>
    public int Up { get; set; }
    public string Winner { get; set; } = "";
    /// <summary>Who lost their last chips in this hand.</summary>
    public List<string> Out { get; set; } = new();
}

/// <summary>Everything the players may know about the table.</summary>
public sealed class TableState
{
    /// <summary>The poker night that's going on, or about to.</summary>
    public NightState? Night { get; set; }
    /// <summary>Today's has been played, or is being played.</summary>
    public bool NightDone { get; set; }
    public string Table { get; set; } = "";
    public int Tier { get; set; }
    public Phase Phase { get; set; }
    public int Hand { get; set; }
    public int Turn { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Button { get; set; } = -1;
    public int[] Board { get; set; } = Array.Empty<int>();
    public int Pot { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int ToAct { get; set; } = -1;
    public int CurrentBet { get; set; }
    public int ToCall { get; set; }
    public int MinRaiseTo { get; set; }
    public int MaxRaiseTo { get; set; }
    public bool CanRaise { get; set; }
    public bool Broke { get; set; }
    /// <summary>For how many more hands the regulars feel the last round.</summary>
    public int Drinks { get; set; }
    public List<SeatState> Seats { get; set; } = new();
    public List<Win> Winners { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
    /// <summary>The last thing the table heard from each player.</summary>
    public Dictionary<string, int> Heard { get; set; } = new();
}

public sealed class Command
{
    public int N { get; set; }
    public string Table { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public int Tier { get; set; }
    public int BuyIn { get; set; }
    public int Hand { get; set; }
    public int Turn { get; set; }
    public Move Move { get; set; }
    public int To { get; set; }
}

public static class Wire
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    public static string Encode<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Null when the text makes no sense.</summary>
    public static T? Decode<T>(string? text) where T : class
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return JsonSerializer.Deserialize<T>(text, Options); }
        catch (JsonException) { return null; }
    }

    /// <summary>The same, squeezed: Steam only passes on 8 KB at a time.</summary>
    public static string Pack<T>(T value)
    {
        using var packed = new MemoryStream();
        using (var squeeze = new DeflateStream(packed, CompressionLevel.Optimal, true)) squeeze.Write(Encoding.UTF8.GetBytes(Encode(value)));
        return Convert.ToBase64String(packed.ToArray());
    }

    public static T? Unpack<T>(string? text) where T : class
    {
        if (string.IsNullOrEmpty(text)) return null;
        try
        {
            using var unpacked = new StreamReader(new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress), Encoding.UTF8);
            return Decode<T>(unpacked.ReadToEnd());
        }
        catch (Exception e) when (e is FormatException or InvalidDataException) { return null; }
    }
}

/// <summary>One player's side of the table: what they last heard, what they asked for, and which payments they already took.</summary>
public sealed class Client
{
    private int _sent, _paid, _asked, _tier = -1;
    private (string Table, int Hand, int Turn) _acted;

    /// <param name="start">Must be higher than any number this player used before, so the table listens after they come back.</param>
    public Client(string id, int start = 0) { Id = id; _sent = start; }

    public string Id { get; }
    public TableState? State { get; private set; }
    /// <summary>The last few things this player asked for. The table skips the ones it has seen.</summary>
    public List<Command> Outbox { get; } = new();
    public SeatState? Seat => State?.Seats.FirstOrDefault(s => s.Id == Id);
    public bool MyTurn => State is { Phase: Phase.Betting } s && Seat is { InHand: true } me && s.ToAct == me.Seat;

    /// <summary>Already chose what to do this turn, and the table hasn't answered.</summary>
    public bool Acted => State is { } s && _acted == (s.Table, s.Hand, s.Turn);

    /// <summary>Asked for something that has to do with money, and the table hasn't answered. Until then the numbers on the screen are old.</summary>
    public bool Busy => State != null && _asked > State.Heard.GetValueOrDefault(Id);
    /// <summary>Someone else sat down at other stakes first, or a poker night started, so this player has to choose again.</summary>
    public bool TurnedAway => _tier >= 0 && Seat == null && State is { } s
        && (s.Tier != _tier && s.Seats.Any(x => !x.Bot) || s.Night is { Started: true } || _tier == Table.NightTier && s.NightDone);

    /// <summary>Takes in the latest table and returns how much cash to add or remove now.</summary>
    public int Receive(TableState state)
    {
        if (State?.Table != state.Table)
        {
            _paid = state.Payments.Select(p => p.N).DefaultIfEmpty(0).Max();
            Outbox.Clear();
            _asked = 0;
            _tier = -1;
            State = state;
            // anything already on it went to an earlier me, unless the table says otherwise
            Send(new Command { Kind = "here", To = _paid });
        }
        State = state;
        if (Seat != null) _tier = -1;
        int cash = 0, got = 0;
        foreach (var p in state.Payments.Where(p => p.N > _paid).OrderBy(p => p.N))
        {
            _paid = p.N;
            if (p.Id != Id) continue;
            cash += p.Amount;
            got = p.N;
        }
        if (got > 0) Send(new Command { Kind = "paid", To = got });
        return cash;
    }

    public void Sit(string name, int tier, int buyIn)
    {
        if (Busy) return;
        _tier = tier;
        Send(new Command { Kind = "sit", Name = name, Tier = tier, BuyIn = buyIn });
    }

    public void Leave()
    {
        _tier = -1;
        Ask(new Command { Kind = "leave" });
    }

    /// <param name="line">Which of <see cref="Talk.Quick"/>.</param>
    public void Say(int line) => Send(new Command { Kind = "say", To = line });
    public void Round() { if (!Busy) Ask(new Command { Kind = "round" }); }
    public void AddChips(int amount) { if (!Busy) Ask(new Command { Kind = "add", BuyIn = amount }); }
    public void Act(Move move, int to = 0)
    {
        if (State is not { } s) return;
        _acted = (s.Table, s.Hand, s.Turn);
        Send(new Command { Kind = "move", Move = move, To = to, Hand = s.Hand, Turn = s.Turn });
    }

    private void Ask(Command c)
    {
        Send(c);
        if (State != null) _asked = c.N;
    }

    private void Send(Command c)
    {
        if (State == null) return;
        c.N = ++_sent;
        c.Table = State.Table;
        Outbox.Add(c);
        if (Outbox.Count > 12) Outbox.RemoveAt(0);
    }
}
