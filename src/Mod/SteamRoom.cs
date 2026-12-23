using System.Collections.Generic;
using Il2CppScheduleOne.Networking;
using GameLobby = Il2CppScheduleOne.Networking.Lobby;
using Il2CppSteamworks;
using MelonLoader;

namespace TexasHoldem;

/// <summary>
/// Small texts everyone in the game's own Steam lobby can read. The host has some for the whole lobby, and each player has their own.
/// It asks the game which lobby it is in every time, because players join before a save is loaded.
/// </summary>
internal sealed class SteamRoom
{
    private readonly string _prefix;
    private readonly Dictionary<string, string> _sent = new();
    private ulong _lobby;
    private bool _tooBig;

    public SteamRoom(string prefix) => _prefix = prefix;

    /// <summary>The game's own LobbyID stays 0, so this asks the part of it that talks to Steam.</summary>
    private static ulong Now => GameLobby.InstanceExists && GameLobby.Instance is { IsInLobby: true } lobby
        ? lobby._lobbyService?.TryCast<SteamLobbyService>()?._lobbyID ?? 0 : 0;
    private CSteamID Room => new(_lobby);

    /// <summary>Which lobby this is, or 0.</summary>
    public ulong Id => Active ? _lobby : 0;

    public bool Active
    {
        get
        {
            ulong now = Now;
            if (now != _lobby) { _lobby = now; _sent.Clear(); }
            return now != 0;
        }
    }

    public ulong Me => SteamUser.GetSteamID().m_SteamID;
    public ulong Host => SteamMatchmaking.GetLobbyOwner(Room).m_SteamID;
    public bool IsHost => Me == Host;

    public List<ulong> Others
    {
        get
        {
            var others = new List<ulong>();
            if (!Active) return others;
            ulong me = Me;
            for (int i = 0; i < SteamMatchmaking.GetNumLobbyMembers(Room); i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(Room, i).m_SteamID is var id && id != me) others.Add(id);
            return others;
        }
    }

    /// <summary>What the host wrote for everyone.</summary>
    public string Shared(string key) => !Active ? "" : IsHost ? _sent.GetValueOrDefault("all " + key, "") : SteamMatchmaking.GetLobbyData(Room, _prefix + key) ?? "";

    /// <summary>What one player wrote.</summary>
    public string From(ulong player, string key) => Active ? SteamMatchmaking.GetLobbyMemberData(Room, new CSteamID(player), _prefix + key) ?? "" : "";

    public void Share(string key, string text)
    {
        if (!Active || !IsHost || _sent.GetValueOrDefault("all " + key) == text) return;
        if (SteamMatchmaking.SetLobbyData(Room, _prefix + key, text)) _sent["all " + key] = text;
        else if (!_tooBig) { _tooBig = true; MelonLogger.Warning($"Steam didn't pass on {key} ({text.Length} characters)."); }
    }

    public void Write(string key, string text)
    {
        if (!Active || _sent.GetValueOrDefault(key) == text) return;
        SteamMatchmaking.SetLobbyMemberData(Room, _prefix + key, text);
        _sent[key] = text;
    }
}
