using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using SteamNetworkLib;
using SteamNetworkLib.Sync;

namespace TexasHoldem;

/// <summary>What passes between players: the host's table, and what each player asks for.</summary>
internal sealed class Lobby : IDisposable
{
    private readonly string _version;
    private SteamNetworkClient? _client;
    private HostSyncVar<string>? _table;
    private ClientSyncVar<string>? _requests, _versions;
    private bool _announced;

    public Lobby(string version) => _version = version;

    public bool Active => _client is { IsInitialized: true, IsInLobby: true };

    public void Tick()
    {
        if (_client == null)
        {
            var client = new SteamNetworkClient();
            if (!client.TryInitialize()) { client.Dispose(); return; }
            var options = new NetworkSyncOptions { KeyPrefix = "TexasHoldem_" };
            _table = client.CreateHostSyncVar("Table", "", options);
            _requests = client.CreateClientSyncVar("Requests", "", options);
            _versions = client.CreateClientSyncVar("Version", "", options);
            _client = client;
        }
        if (!Active) { _announced = false; return; }
        if (!_announced)
        {
            _versions!.Value = _version;
            _announced = true;
            MelonLogger.Msg($"In a co-op lobby with {_client.GetRemoteMembers().Count} other player(s). Lobby host: {_client.IsHost}.");
        }
        _table!.Refresh();
        _requests!.Refresh();
        _versions!.Refresh();
    }

    /// <summary>This player's Steam id, the same one the others see.</summary>
    public string? MyId => Active ? _client!.LocalPlayerId64.ToString() : null;

    /// <summary>The host's packed table.</summary>
    public string Table { get => Active ? _table!.Value ?? "" : ""; set { if (Active && _table!.Value != value) _table.Value = value; } }
    public string MyRequests { set { if (Active && _requests!.Value != value) _requests.Value = value; } }

    /// <summary>What the other players asked for, by Steam id.</summary>
    public IEnumerable<(string Id, string Text)> Requests => Active
        ? _client!.GetRemoteMembers().Select(m => (m.SteamId.m_SteamID.ToString(), _requests!.GetValue(m.SteamId) ?? "")).ToList()
        : Enumerable.Empty<(string, string)>();

    /// <summary>For a player who isn't the host: null when the host has this version too, otherwise what's wrong.</summary>
    public string? HostProblem()
    {
        if (!Active || !_client!.TryGetHostMember(out var host) || host == null) return null;
        var theirs = _versions!.GetValue(host.SteamId);
        return theirs == _version ? null : string.IsNullOrEmpty(theirs) ? "The host doesn't have the poker mod" : $"The host has poker {theirs}, you have {_version}";
    }

    public void Dispose()
    {
        _client?.Dispose();
        _client = null;
        _announced = false;
    }
}
