using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppFishNet;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Employees;
using Il2CppScheduleOne.Interaction;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using S1API.GameTime;
using S1API.Interaction;
using S1API.Money;
using TexasHoldem.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

[assembly: MelonInfo(typeof(TexasHoldem.PokerMod), "Texas Hold'em", TexasHoldem.PokerMod.Version, "vitiuaprevot")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace TexasHoldem;

/// <summary>The host's game runs the table. Every game, the host's too, shows it and sends what its player wants to do.</summary>
public sealed class PokerMod : MelonMod
{
    public const string Version = "0.4.3";
    private const string ScreenName = "TexasHoldem";

    private readonly Lobby _lobby = new(Version);
    private Table? _table;
    private Client? _me;
    private TableScene? _scene;
    private PokerScreen? _screen;
    private List<InteractionPrompt> _prompts = new();
    private GameInput.ExitDelegate? _exit;
    private string _heard = "", _sent = "", _promptText = "", _lastError = "";
    private string? _note;
    private Record? _record;
    private int _told = -1;
    private HashSet<string> _here = new();
    private float _nextTick, _nextSlow, _stopWaiting;
    private bool _nightWon;
    private string _nightWinner = "";
    private bool _inGame, _open, _waiting, _wasSeated, _leaving;

    private static bool IsHost => InstanceFinder.IsServer;
    private static bool CasinoOpen => TimeManager.CurrentTime is >= 1600 or < 500;
    private SeatState? Seat => _me?.Seat;
    /// <summary>A poker night goes on until someone's won it, whatever time it is.</summary>
    private bool NightOn => _me?.State?.Night is { Started: true };
    private bool Playable => CasinoOpen || NightOn;

    public override void OnInitializeMelon() => Settings.Load();

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (sceneName is not ("Main" or "Menu")) return;
        if (_inGame) Safely("leave", LeaveGame);
        _inGame = sceneName == "Main";
        _nextSlow = Time.unscaledTime + 3;
    }

    private void LeaveGame()
    {
        if (_me?.Seat != null) { _me.Leave(); _lobby.MyRequests = Wire.Encode(_me.Outbox); }
        if (_table != null) _lobby.Table = "";
        MelonPreferences.Save();
        if (_exit != null) GameInput.DeregisterExitListener(_exit);
        _exit = null;
        _table = null;
        _me = null;
        _scene = null;
        _screen = null;
        _prompts.Clear();
        _heard = _sent = _promptText = "";
        _here = new();
        _note = null;
        _told = -1;
        _open = _waiting = _wasSeated = _leaving = false;
        Shapes.Forget();
        _lobby.Dispose();
    }

    public override void OnUpdate()
    {
        if (!_inGame || GamePlayer.Local == null) return;
        if (Settings.TestKeys && !_open && Keyboard.current is { } keys && keys.f3Key.wasPressedThisFrame) Safely("go to the table", () =>
        {
            if (keys.shiftKey.isPressed) _table?.AllowNight();
            // in the room already: on to the sign downstairs
            bool there = !keys.shiftKey.isPressed && Vector3.Distance(PlayerMovement.Instance.transform.position, TableScene.Place) < 9 && PlayerMovement.Instance.transform.position.y > 3.5f;
            var turn = Quaternion.LookRotation(there ? Vector3.left : Vector3.back);
            PlayerMovement.Instance.Teleport(there ? new Vector3(20, 1.6f, 94) : new Vector3(13.5f, 4.4f, 92.6f), turn, true);
            PlayerMovement.Instance.transform.rotation = turn; // since 0.4.9 the game no longer turns you
        });
        if (Time.unscaledTime >= _nextSlow)
        {
            _nextSlow = Time.unscaledTime + 1;
            Safely("set up", SetUp);
        }
        if (_scene == null) return;
        if (Time.unscaledTime >= _nextTick)
        {
            _nextTick = Time.unscaledTime + 0.1f;
            Safely("run", Tick);
        }
        Safely("draw", () =>
        {
            _scene?.Update();
            if (_open) _screen?.Update(PlayerCamera.Instance.Camera);
        });
    }

    private void SetUp()
    {
        if (_scene is { Alive: true } || EmployeeManager.Instance == null || Il2CppScheduleOne.Casino.CasinoGameController.FindObjectOfType<Il2CppScheduleOne.Casino.CasinoGameController>() == null) return;
        _scene = new TableScene();
        _screen = new PokerScreen(_scene) { SitDown = Sit, Act = (move, to) => _me?.Act(move, to), Say = line => _me?.Say(line), Round = () => _me?.Round(), AddChips = amount => _me?.AddChips(amount) };
        _record = Record.From(Settings.Record);
        _screen.Record = _record;
        _prompts = _scene.Targets.Select(t => InteractionPrompt.CreateBuilder(t).WithMessage("Play Texas Hold'em").WithRange(3).OnInteractionStarted(() => Safely("open", Open)).Build()).ToList();
        // since game version 0.4.9 one that was made just now has no message of its own yet, which makes the game switch it off
        foreach (var target in _scene.Targets) if (target.GetComponent<InteractableObject>() is { } reach) reach.enabled = true;
        _promptText = "";
        _exit = (GameInput.ExitDelegate)(Action<ExitAction>)Exit;
        GameInput.RegisterExitListener(_exit, 4);
        LoggerInstance.Msg("The poker room is upstairs in the casino.");
    }

    // ---- the table ----

    private void Tick()
    {
        _lobby.Tick();
        _me ??= new Client(_lobby.MyId ?? "me", (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000));
        if (_lobby.MyId is { } id && id != _me.Id && Seat == null) { _me = null; return; } // a lobby was opened after the game started
        if (IsHost) RunTable();
        else if (_lobby.HostProblem() == null && _lobby.Table is { Length: > 0 } text && text != _heard)
        {
            _heard = text;
            if (Wire.Unpack<TableState>(text) is { } state) Receive(state);
        }
        if (!IsHost)
        {
            var asks = Wire.Encode(_me.Outbox);
            if (asks != _sent) _lobby.MyRequests = _sent = asks;
        }
        Prompt();
        if (_open) Refresh();
    }

    private void RunTable()
    {
        _table ??= new Table(Guid.NewGuid().ToString("N")[..8], new System.Random());
        _table.Handle(_me!.Id, _me.Outbox);
        if (_lobby.Active)
        {
            var here = new HashSet<string>();
            foreach (var (id, text) in _lobby.Requests)
            {
                here.Add(id);
                if (Wire.Decode<List<Command>>(text) is { } asks) _table.Handle(id, asks);
            }
            foreach (var gone in _here.Where(id => !here.Contains(id))) _table.Gone(gone);
            _here = here;
        }
        int day = TimeManager.ElapsedDays - (TimeManager.CurrentTime < 500 ? 1 : 0);
        _table.Company = _lobby.Company;
        _table.Tick(Time.timeAsDouble, CasinoOpen, day);
        if (_table.Version == _told && !(_lobby.Active && _lobby.Table == "")) return;
        _told = _table.Version;
        var state = _table.State();
        if (_lobby.Active) _lobby.Table = Wire.Pack(state);
        Receive(state);
    }

    private void Receive(TableState state)
    {
        // remembered from the last moment in the chair
        bool atNight = _wasSeated && _me!.State?.Night is { Started: true };
        if (Seat is { } mine && NightOn) (_nightWinner, _nightWon) = (_me!.State!.Night!.Winner, _me.State.Night.Winner != "" && mine.Stack > 0);
        int cash = _me!.Receive(state);
        if (cash != 0) Money.ChangeCashBalance(Math.Max(cash, -Money.GetCashBalance()), true, cash > 0);
        if (_record!.Add(state, _me.Id)) Settings.Record = _record.ToString();
        var viewer = Seat is { } seat ? TableScene.Place - TableScene.SeatPlace(seat.Seat) : Vector3.back;
        viewer.y = 0;
        _scene!.Show(state, _me.Id, viewer.normalized);
        if (Seat != null && !_wasSeated) SatDown(Seat.Seat);
        if (Seat == null && _wasSeated) GotUp(atNight);
    }

    // ---- this player ----

    private const string Play = "Play Texas Hold'em", Watch = "Watch poker night";

    private void Prompt()
    {
        string text = !Playable ? "The poker table opens at 4 PM"
            : !IsHost && _lobby.HostProblem() is { } problem ? problem
            : _me!.State == null ? "The table isn't ready yet"
            : NightOn && Seat == null ? Watch
            : _me.State.Seats.Count(s => !s.Bot) >= Table.Players ? "The poker table is full" : Play;
        if (text == _promptText) return;
        _promptText = text;
        foreach (var prompt in _prompts)
        {
            prompt.SetMessage(text);
            prompt.SetState(text is Play or Watch ? InteractionPromptState.Default : InteractionPromptState.Invalid);
        }
    }

    private void Open()
    {
        if (_open || _promptText is not (Play or Watch)) return;
        _open = true;
        _leaving = false;
        _note = null;
        var (position, rotation) = TableScene.View(null);
        var camera = PlayerCamera.Instance;
        camera.AddActiveUIElement(ScreenName);
        camera.SetCanLook(false);
        camera.OverrideTransform(position, rotation, 0.4f, false);
        camera.OverrideFOV(62, 0.4f);
        camera.FreeMouse(true);
        PlayerMovement.Instance.CanMove = false;
        PlayerInventory.Instance.SetInventoryEnabled(false);
        ShowCompass(false);
        _screen!.Open();
        Refresh();
    }

    /// <summary>It would run through the pot and the cards at the top of the screen.</summary>
    private static void ShowCompass(bool show)
    {
        if (Il2CppScheduleOne.DevUtilities.Singleton<Il2CppScheduleOne.UI.Compass.CompassManager>.InstanceExists) Il2CppScheduleOne.DevUtilities.Singleton<Il2CppScheduleOne.UI.Compass.CompassManager>.Instance.SetVisible(show);
    }

    private void Close()
    {
        if (!_open) return;
        _open = _waiting = false;
        MelonPreferences.Save();
        _screen?.Close();
        ShowCompass(true);
        var camera = PlayerCamera.Instance;
        camera.RemoveActiveUIElement(ScreenName);
        camera.StopTransformOverride(0.3f, true, true);
        camera.StopFOVOverride(0.3f);
        camera.LockMouse(true);
        PlayerMovement.Instance.CanMove = true;
        PlayerInventory.Instance.SetInventoryEnabled(true);
    }

    private void Refresh() 
    {
        if (_me?.State == null) return;
        if (_waiting && Time.unscaledTime > _stopWaiting) { _waiting = false; _me.Leave(); _note = "The table didn't answer. Try again."; }
        if (_waiting && _me.TurnedAway) { _waiting = false; _me.Leave(); _note = NightOn ? "Poker night just started without you. You can watch."
                : _me.State.Tier == Table.NightTier ? "Someone just picked a poker night. Sit down to join it."
                : _me.State.Seats.All(s => s.Bot) ? null
                : $"Someone just picked ${Table.Tiers[_me.State.Tier].Small} / ${Table.Tiers[_me.State.Tier].Big}. Choose how many chips to buy."; }
        if (!Playable && Seat == null) { Close(); return; }
        // arrested or knocked out: the game moves them, so they can't stay in the chair
        if (GamePlayer.Local.IsArrested || GamePlayer.Local.IsUnconscious || !GamePlayer.Local.Health.IsAlive) { GetUp(); return; }
        _screen!.Busy = _me.Busy;
        _screen.Acted = _me.Acted;
        _screen.Show(_me.State, Seat, _waiting && Seat == null, _note);
    }

    private void Sit(int tier, int buyIn)
    {
        if (_me?.State == null || Seat != null || _waiting || _me.Busy || Money.GetCashBalance() < buyIn) return;
        _me.Sit(GamePlayer.Local.PlayerName, tier, buyIn);
        _waiting = true;
        _note = null;
        _stopWaiting = Time.unscaledTime + 240;
        Refresh();
    }

    private void SatDown(int chair)
    {
        _wasSeated = true;
        _waiting = false;
        if (!_open) { _me!.Leave(); return; }
        var (position, rotation) = TableScene.View(chair);
        PlayerCamera.Instance.OverrideTransform(position, rotation, 0.6f, false);
        PlayerCamera.Instance.OverrideFOV(64, 0.6f);
        PlayerMovement.Instance.Teleport(TableScene.SeatPlace(chair) + new Vector3(0, 0.05f, 0));
    }

    private void GotUp(bool night)
    {
        _wasSeated = false;
        if (_leaving || !Playable) { Close(); return; }
        // out of chips, or away for too long
        _note = !night ? "You're out of your chair. Buy in again if you want to keep playing."
            : _nightWon ? $"You won poker night! ${Table.NightBuyIn * Table.Players:N0} is in your pocket."
            : _nightWinner != "" ? $"{_nightWinner} won poker night. There's another one tomorrow."
            : "You're out of poker night. There's another one tomorrow.";
        if (!_open) return;
        var (position, rotation) = TableScene.View(null);
        PlayerCamera.Instance.OverrideTransform(position, rotation, 0.4f, false);
    }

    private void Exit(ExitAction action)
    {
        if (!_open || action.Used) return;
        action.Use();
        // the right mouse button does this too, and it's too easy to lose a hand that way
        if (action.Type == ExitType.Secondary && (Seat != null || _waiting)) return;
        Safely("leave the table", GetUp);
    }

    private void GetUp()
    {
        if (Seat != null || _waiting) _me!.Leave();
        _leaving = true;
        Close();
    }

    private void Safely(string what, Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            if (e.Message == _lastError) return;
            _lastError = e.Message;
            LoggerInstance.Error($"Couldn't {what}: {e}");
        }
    }
}
