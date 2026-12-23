using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;

namespace TexasHoldem;

/// <summary>What passes between players: the host's table, and what each player asks for.</summary>
internal sealed class Lobby : IDisposable
{
    private readonly string _version;
    private readonly SteamRoom _room = new("TexasHoldem_");
    private bool _announced;
    private ulong _lobby;
    private string _told = "";

    public Lobby(string version) => _version = version;

    public bool Active => _room.Active;

    public void Tick()
    {
        if (!Active) { _announced = false; _told = ""; return; }
        Announce();
        if (_announced && _lobby == _room.Id) return;
        _announced = true; // also for another lobby, joined without leaving the last one first
        _lobby = _room.Id;
        Table = MyRequests = ""; // the lobby stays when a game ends, so what was said in the last one has to go
        _room.Write("Version", _version);
    }

    /// <summary>Says in the log who's there, and again whenever that changes.</summary>
    private void Announce()
    {
        var others = _room.Others.Select(id => _room.From(id, "Version")).Select(v => v == "" ? "without the poker mod" : v == _version ? "with the same version" : $"with poker {v}").ToList();
        var text = $"In a co-op lobby{(_room.IsHost ? " as the host" : "")}. Other players: {(others.Count == 0 ? "none yet" : string.Join(", ", others))}. You have poker {_version}.";
        if (text == _told) return;
        _told = text;
        MelonLogger.Msg(text);
    }

    /// <summary>This player's Steam id, the same one the others see.</summary>
    public string? MyId => Active ? _room.Me.ToString() : null;

    /// <summary>The host's packed table.</summary>
    public string Table { get => _room.Shared("Table"); set => _room.Share("Table", value); }
    public string MyRequests { set => _room.Write("Requests", value); }

    /// <summary>What the other players asked for, by Steam id.</summary>
    public IEnumerable<(string Id, string Text)> Requests => _room.Others.Select(id => (id.ToString(), _room.From(id, "Requests"))).ToList();

    /// <summary>How many players can sit at the table, counting this one.</summary>
    public int Company => Active ? 1 + _room.Others.Count(id => _room.From(id, "Version") == _version) : 1;

    /// <summary>For a player who isn't the host: null when the host has this version too, otherwise what's wrong.</summary>
    public string? HostProblem()
    {
        if (!Active) return null;
        var theirs = _room.From(_room.Host, "Version");
        return theirs == _version ? null : theirs == "" ? "The host doesn't have the poker mod" : $"The host has poker {theirs}, you have {_version}";
    }

    /// <summary>What this player asked for last stays, so the host still hears that they left the table.</summary>
    public void Dispose()
    {
        if (_announced) Table = "";
        _announced = false;
    }
}
