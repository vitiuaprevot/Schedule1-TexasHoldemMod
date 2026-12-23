using System.Collections.Generic;

namespace TexasHoldem.Core;

/// <summary>One poker night: everyone pays the same, nobody buys more chips, and the last one sitting takes it all.</summary>
internal sealed class Night
{
    public const int HandsPerLevel = 4;
    /// <summary>How long the table waits for a friend who hasn't sat down.</summary>
    public const double Wait = 45;
    private static readonly int[] SmallBlinds = { 50, 100, 200, 300, 500 };

    public Night(double since) => Since = since;

    public double Since { get; }
    public bool Started { get; set; }
    public bool Waiting { get; set; }
    public int Pot { get; set; }
    public string Winner { get; set; } = "";
    /// <summary>Who went out in the hand that's on the table.</summary>
    public List<string> Out { get; set; } = new();
    /// <summary>How many hands were started.</summary>
    public int Hands { get; set; }

    private int Level => Hands == 0 ? 0 : (Hands - 1) / HandsPerLevel;
    public int Small => Level < SmallBlinds.Length ? SmallBlinds[Level] : SmallBlinds[^1] << System.Math.Min(Level - SmallBlinds.Length + 1, 8);
    /// <summary>How many hands are played with these blinds, counting this one.</summary>
    public int Up => HandsPerLevel - (Hands == 0 ? 0 : (Hands - 1) % HandsPerLevel);

    public NightState State() => new() { Started = Started, Waiting = Waiting && !Started, Pot = Pot, Small = Small, Big = Small * 2, Up = Up, Winner = Winner, Out = new(Out) };
}
