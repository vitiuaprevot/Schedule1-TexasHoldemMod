using System;
using System.Collections.Generic;
using System.Linq;

namespace TexasHoldem.Core;

public enum Moment { Fold, Raise, AllIn, Win, WinBig, Lose, Drinks, Arrive, Out }

/// <summary>What people say at the table.</summary>
public static class Talk
{
    /// <summary>What a player can say with one click.</summary>
    public static readonly string[] Quick = { "Nice hand!", "You're bluffing.", "Any day now...", "Cheers!" };

    private static readonly Dictionary<Moment, (double Often, string[] Lines)> Lines = new()
    {
        [Moment.Fold] = (0.12, new[] { "Not this one.", "I'm out.", "Garbage. Every time.", "You can have it.", "I fold. My back hurts.", "Who shuffled these?", "Nope." }),
        // for a bluff too: what they say doesn't give it away, what they do does
        [Moment.Raise] = (0.22, new[] { "You really want to see this?", "Trust me, fold.", "I've got it this time.", "Let's make it interesting.", "Costs a bit more now.", "Put your money where your mouth is.", "I like these.", "Who's coming with me?", "Rent's due." }),
        [Moment.AllIn] = (0.8, new[] { "All of it.", "Let's go home early.", "My wife can't find out about this.", "In for a penny...", "Everything. Go on, call.", "I feel lucky." }),
        [Moment.Win] = (0.25, new[] { "Thank you, thank you.", "Come to me.", "That's how it's done.", "Didn't even need the last card.", "Pleasure doing business." }),
        [Moment.WinBig] = (0.9, new[] { "Drinks are on me! Not really.", "That's my truck paid off.", "Read 'em and weep.", "Best night of my life!", "Somebody frame that hand." }),
        [Moment.Lose] = (0.4, new[] { "Unbelievable.", "You had THAT?", "I need a smoke.", "The river. Always the river.", "One more. I'll win it back.", "I'm not mad. I'm not." }),
        [Moment.Drinks] = (0.9, new[] { "Now we're talking!", "To the big spender!", "Cheers, boss.", "I shouldn't... pour it.", "You're all right, kid." }),
        [Moment.Out] = (1, new[] { "That was everything I had.", "Out already? Unbelievable.", "I'll be at the bar.", "Good luck, all. I'm done.", "Somebody owes me a taxi." }),
        [Moment.Arrive] = (0.5, new[] { "Room for one more?", "Deal me in.", "Who's losing tonight?", "Evening, all.", "Same chair as always." }),
    };

    /// <summary>A line for the moment, or null: people don't talk all the time. Never one that was just used.</summary>
    public static string? Pick(Moment moment, ICollection<string> used, Random random)
    {
        var (often, lines) = Lines[moment];
        if (random.NextDouble() >= often) return null;
        var fresh = lines.Where(l => !used.Contains(l)).ToList();
        return fresh.Count == 0 ? null : fresh[random.Next(fresh.Count)];
    }
}
