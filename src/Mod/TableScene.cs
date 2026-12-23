using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.AvatarFramework.Animation;
using Il2CppScheduleOne.Casino;
using Il2CppScheduleOne.Employees;
using Il2CppScheduleOne.Core.Avatar;
using Il2CppTMPro;
using MelonLoader;
using TexasHoldem.Core;
using UnityEngine;
using UnityEngine.AI;
using GameAvatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace TexasHoldem;

/// <summary>Everything you can see at the poker table. It only shows what the last <see cref="TableState"/> says.</summary>
internal sealed class TableScene
{
    /// <summary>The middle of the table, on the casino floor.</summary>
    public static readonly Vector3 Place = new(15.9f, 0.9f, 92.1f);
    private const float CardHeight = 0.12f, Top = Shapes.Height + 0.002f;
    private static readonly Color[] ChipColors = { new(0.62f, 0.09f, 0.08f), new(0.08f, 0.4f, 0.18f), new(0.05f, 0.05f, 0.06f), new(0.32f, 0.12f, 0.45f), new(0.85f, 0.6f, 0.1f) };
    private static readonly int[] ChipValues = { 5, 25, 100, 500, 1000 };

    private const string Sitting = "Sitting";
    private static readonly string[] MaleClothes = { "Harold", "Dean", "CartelMaleClothing2", "George", "Herbert", "Frank", "Billy", "Bruce" };
    private static readonly string[] FemaleClothes = { "Doris", "Kathy", "Jane", "Donna", "Irene", "CartelFemaleClothing1", "Karen" };

    private sealed class Chair
    {
        public Transform Root = null!;
        public AvatarSeat? Seat;
        public string Id = "";
        public GameObject? Person;
        public GamePlayer? Player;
    }

    private sealed class Moving
    {
        public Transform What = null!;
        public Vector3 From, To;
        public float Start, Length;
    }

    private readonly GameObject _root;
    private readonly Chair[] _chairs = new Chair[Table.Chairs];
    private readonly GameObject? _dealer;
    private readonly Transform _pieces;
    private readonly Dictionary<string, GameObject> _shown = new();
    private readonly List<Moving> _moving = new();
    private readonly AudioSource? _sound;
    private readonly Dictionary<string, AudioClip> _clips = new();
    private Sprite[]? _faces;
    private Sprite? _back;
    private Material? _cardPaint;
    private TableState? _last;

    public TableScene()
    {
        _root = new GameObject("Poker table");
        _root.transform.position = Place;
        Shapes.Table(_root.transform);
        _pieces = new GameObject("Pieces").transform;
        _pieces.SetParent(_root.transform, false);
        Words("TEXAS HOLD'EM", new Vector3(0, Top + 0.001f, -0.2f), 0.55f, new Color(0.75f, 0.62f, 0.3f));

        Solid = new GameObject("Solid");
        Solid.transform.SetParent(_root.transform, false);
        var box = Solid.AddComponent<BoxCollider>();
        box.center = new Vector3(0, Shapes.Height / 2, 0);
        box.size = new Vector3(Shapes.FeltX * 2, Shapes.Height, Shapes.FeltZ * 2);
        var hole = Solid.AddComponent<NavMeshObstacle>();
        hole.center = new Vector3(0, 0.5f, 0);
        hole.size = new Vector3(3.2f, 1.2f, 2.5f);
        hole.carving = true;

        for (int i = 0; i < _chairs.Length; i++) _chairs[i] = MakeChair(i);
        LoadCards();
        _sound = LoadSounds();
        try { _dealer = Person("Dealer", false, 6, On(180, 0.42f, 0), Facing(180), null); }
        catch (Exception e) { MelonLogger.Warning($"The table has no dealer: {e.Message}"); }
    }

    public GameObject Solid { get; }
    public bool Alive => _root != null;

    // ---- places ----

    private static float Angle(int seat) => 180 - 360f / 7 * (seat + 1);

    /// <summary>A spot around the table, so far out from the edge of the felt.</summary>
    private static Vector3 On(float angle, float outward, float y)
    {
        float a = angle * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(a) * (Shapes.FeltX + outward), y, Mathf.Sin(a) * (Shapes.FeltZ + outward));
    }

    private static Quaternion Facing(float angle)
    {
        var to = -On(angle, 0, 0);
        return Quaternion.LookRotation(to.normalized, Vector3.up);
    }

    public static Vector3 SeatPlace(int seat) => Place + On(Angle(seat), 0.45f, 0);
    /// <summary>Where a name tag goes: on the chest, so it hides neither face nor cards.</summary>
    public static Vector3 TagPlace(int seat) => Place + On(Angle(seat), 0.3f, 1.08f);
    public static Quaternion SeatFacing(int seat) => Facing(Angle(seat));

    /// <summary>Where the camera goes for someone in this chair, or for someone about to sit down.</summary>
    public static (Vector3 Position, Quaternion Rotation) View(int? seat)
    {
        float angle = seat is { } s ? Angle(s) : -90;
        var from = On(angle, seat == null ? 1.1f : 0.62f, seat == null ? 1.95f : 1.62f);
        return (Place + from, Quaternion.LookRotation(new Vector3(0, Shapes.Height - 0.08f, 0) - from, Vector3.up));
    }

    // ---- furniture and people ----

    private Chair MakeChair(int i)
    {
        var chair = new Chair { Root = new GameObject($"Chair {i}").transform };
        chair.Root.SetParent(_root.transform, false);
        chair.Root.localPosition = On(Angle(i), 0.42f, 0);
        chair.Root.localRotation = Facing(Angle(i));
        var original = Resources.FindObjectsOfTypeAll<AvatarSeat>()
            .Where(s => s.name.StartsWith("Outdoor chair") && s.GetComponentsInChildren<MeshFilter>(true).All(m => m.sharedMesh != null && !m.sharedMesh.name.StartsWith("Combined")))
            .FirstOrDefault();
        if (original == null) { if (i == 0) MelonLogger.Warning("There's no chair to copy for the poker table."); return chair; }
        var copy = UnityEngine.Object.Instantiate(original.gameObject, chair.Root);
        copy.name = "Chair";
        copy.SetActive(true);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        chair.Seat = copy.GetComponent<AvatarSeat>();
        if (chair.Seat != null && chair.Seat.SittingPoint != null)
            copy.transform.rotation = chair.Root.rotation * Quaternion.Inverse(chair.Seat.SittingPoint.rotation) * copy.transform.rotation;
        return chair;
    }

    private GameObject Person(string name, bool male, int look, Vector3 at, Quaternion facing, AvatarSeat? seat)
    {
        var staff = EmployeeManager.Instance;
        var person = UnityEngine.Object.Instantiate(staff.BotanistPrefab.GetComponentInChildren<GameAvatar>(true).gameObject, _root.transform);
        person.name = name;
        person.transform.localPosition = at;
        person.transform.localRotation = facing;
        person.SetActive(true);
        var avatar = person.GetComponent<GameAvatar>();
        var looks = male ? staff.MaleAppearances : staff.FemaleAppearances;
        if (looks[look % looks.Count].AppearanceObject is { } appearance) avatar.Appearance.ApplyNakedAppearance(appearance.Appearance);
        if (Outfit(male ? MaleClothes[look % MaleClothes.Length] : FemaleClothes[look % FemaleClothes.Length]) is { } clothes) avatar.Appearance.ApplyOutfit(clothes);
        if (seat != null) SitIn(avatar, seat, 0);
        return person;
    }

    private static void SitIn(GameAvatar avatar, AvatarSeat seat, float time)
    {
        // the game complains after seating a character who isn't one of its townspeople; by then they're sitting
        try { avatar.Animation.SetSeat(seat, Sitting, time); }
        catch (Exception) when (avatar.Animation.IsSeated) { }
    }

    private static Outfit? Outfit(string name) => Resources.FindObjectsOfTypeAll<Outfit>().FirstOrDefault(o => o.name == name + " Outfit");

    private void Seat(TableState state, string me)
    {
        for (int i = 0; i < _chairs.Length; i++)
        {
            var chair = _chairs[i];
            var who = state.Seats.FirstOrDefault(s => s.Seat == i);
            if ((who?.Id ?? "") == chair.Id) continue;
            if (chair.Person != null) UnityEngine.Object.Destroy(chair.Person);
            if (chair.Player != null) StandUp(chair.Player);
            chair.Person = null;
            chair.Player = null;
            chair.Id = who?.Id ?? "";
            if (who == null) continue;
            try
            {
                if (who.Bot) chair.Person = Person(who.Name, Regulars.All[who.Look].Male, who.Look, On(Angle(i), 0.42f, 0), Facing(Angle(i)), chair.Seat);
                else if (who.Id != me && FindPlayer(who) is { } player && chair.Seat != null)
                {
                    SitIn(player.Avatar, chair.Seat, 0.2f);
                    chair.Player = player;
                }
            }
            catch (Exception e) { MelonLogger.Warning($"{who.Name} can't be shown in their chair: {e.Message}"); }
        }
    }

    private static void StandUp(GamePlayer player)
    {
        try { player.Avatar.Animation.SetSeat(null, Sitting, 0.2f); }
        catch (Exception e) { MelonLogger.Warning($"A player's character can't be stood up: {e.Message}"); }
    }

    private static GamePlayer? FindPlayer(SeatState who)
    {
        foreach (var p in GamePlayer.PlayerList) if (p != null && p.PlayerCode == who.Id) return p;
        foreach (var p in GamePlayer.PlayerList) if (p != null && p != GamePlayer.Local && p.PlayerName == who.Name) return p;
        return null;
    }

    // ---- cards and chips ----

    private void LoadCards()
    {
        var card = Resources.FindObjectsOfTypeAll<PlayingCard>().First(c => c.CardSprites.Length >= 52);
        _faces = new Sprite[52];
        foreach (var sprite in card.CardSprites)
        {
            int rank = sprite.Value == PlayingCard.ECardValue.Ace ? 12 : (int)sprite.Value - (int)PlayingCard.ECardValue.Two;
            int suit = sprite.Suit switch { PlayingCard.ECardSuit.Clubs => 0, PlayingCard.ECardSuit.Diamonds => 1, PlayingCard.ECardSuit.Hearts => 2, _ => 3 };
            if (rank is >= 0 and < 13) _faces[rank * 4 + suit] = sprite.Sprite;
        }
        foreach (var r in card.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (r.name == "Back") _back = r.sprite;
            _cardPaint = r.sharedMaterial;
        }
    }

    public Sprite? Face(int card) => _faces?[card];
    public Sprite? Back => _back;

    private GameObject Card(string key, int card, Vector3 at, Quaternion turn, float size = 1)
    {
        var go = new GameObject(key);
        go.transform.SetParent(_pieces, false);
        var sprite = card >= 0 ? _faces![card] : _back!;
        go.transform.localScale = Vector3.one * (CardHeight * size / sprite.bounds.size.y);
        go.transform.localPosition = at;
        go.transform.localRotation = turn;
        var r = go.AddComponent<SpriteRenderer>();
        r.sprite = sprite;
        r.sharedMaterial = _cardPaint;
        return go;
    }

    /// <summary>Flat on the table, readable for someone looking this way.</summary>
    private static Quaternion Flat(Vector3 look) => Quaternion.LookRotation(Vector3.down, new Vector3(look.x, 0, look.z).normalized);

    private void Chips(string key, int amount, Vector3 at, Vector3 side)
    {
        if (amount <= 0) return;
        Keep(key + "=" + amount, () =>
        {
            var pile = new GameObject(key);
            pile.transform.SetParent(_pieces, false);
            pile.transform.localPosition = at;
            var stacks = new List<(int Count, Color Color)>();
            int left = amount;
            for (int i = ChipValues.Length - 1; i >= 0; i--)
            {
                // break big chips up a little, so the piles look like piles
                int n = left / ChipValues[i];
                if (i > 0 && n > 0 && left == n * ChipValues[i] && n < 4) n--;
                left -= n * ChipValues[i];
                for (; n > 0; n -= 20) stacks.Add((Math.Min(n, 20), ChipColors[i]));
            }
            if (stacks.Count == 0) stacks.Add((1, ChipColors[0]));
            for (int i = 0; i < stacks.Count && i < 9; i++)
            {
                var stack = Shapes.Chips(pile.transform, stacks[i].Count, stacks[i].Color);
                stack.transform.localPosition = side * ((i % 3 - (Math.Min(stacks.Count, 3) - 1) / 2f) * 0.072f) + Vector3.Cross(side, Vector3.up) * (i / 3 * 0.072f);
            }
            return pile;
        });
    }

    private readonly HashSet<string> _kept = new();

    /// <summary>Leaves something that's already on the table alone, and makes it if it isn't. True when it's new.</summary>
    private bool Keep(string key, Func<GameObject> make)
    {
        _kept.Add(key);
        if (_shown.TryGetValue(key, out var there) && there != null) return false;
        _shown[key] = make();
        return true;
    }

    private void Deal(GameObject? card, float wait)
    {
        if (card == null) return;
        var t = card.transform;
        _moving.Add(new Moving { What = t, From = On(180, -0.1f, Top + 0.05f), To = t.localPosition, Start = Time.time + wait, Length = 0.28f });
        t.localPosition = On(180, -0.1f, -0.2f);
    }

    /// <param name="me">This player's id.</param>
    /// <param name="viewer">Which way the cards in the middle should be read.</param>
    public void Show(TableState state, string me, Vector3 viewer)
    {
        _kept.Clear();
        Seat(state, me);
        // the dealer goes home when the casino closes
        if (_dealer != null && _dealer.activeSelf != (state.Seats.Count > 0)) _dealer.SetActive(state.Seats.Count > 0);
        var right = Vector3.Cross(Vector3.up, viewer).normalized;
        bool playing = state.Phase is Phase.Betting or Phase.Result;
        int dealt = 0;
        string look = $"{viewer.x:F1}{viewer.z:F1}";
        for (int i = 0; i < state.Board.Length; i++)
        {
            int c = state.Board[i], n = i;
            string key = $"{state.Hand} board {i} {look}";
            if (Keep(key, () => Card(key, c, right * ((n - 2) * 0.152f) + Vector3.up * Top, Flat(viewer), 1.7f))) Deal(_shown[key], dealt++ * 0.12f);
        }
        if (dealt > 0) Play(dealt > 1 ? "deal" : "flip");

        dealt = 0;
        foreach (var seat in state.Seats)
        {
            float angle = Angle(seat.Seat);
            var inward = -On(angle, 0, 0).normalized;
            var side = Vector3.Cross(Vector3.up, inward);
            if (playing && seat.InHand && !seat.Folded)
                for (int i = 0; i < 2; i++)
                {
                    int n = i, card = seat.Shown && seat.Cards.Length > i ? seat.Cards[i] : -1;
                    string key = $"{state.Hand} seat {seat.Seat} card {i} {card}";
                    bool turned = card >= 0 && _shown.ContainsKey($"{state.Hand} seat {seat.Seat} card {i} -1");
                    bool isNew = Keep(key, () => Card(key, card, On(angle, -0.13f, Top + n * 0.001f) + side * ((n - 0.5f) * (card >= 0 ? 0.092f : 0.05f)), Flat(card >= 0 ? viewer : inward) * Quaternion.Euler(0, 0, card >= 0 ? 0 : (n - 0.5f) * -8)));
                    if (isNew && !turned) Deal(_shown[key], dealt++ * 0.1f);
                }
            Chips($"stack {seat.Seat}", seat.Stack, On(angle, -0.07f, Top) + side * 0.22f, side);
            if (state.Phase != Phase.Result) Chips($"bet {seat.Seat}", seat.Bet, On(angle, -0.36f, Top), side);
            if (state.Button == seat.Seat && state.Hand > 0) Keep($"button {seat.Seat}", () => DealerButton(On(angle, -0.23f, Top) - side * 0.17f, viewer));
        }
        if (dealt > 0) Play("deal");
        int bets = state.Seats.Sum(s => s.Bet);
        if (state.Phase == Phase.Betting) Chips("pot", state.Pot - bets, viewer.normalized * 0.21f + Vector3.up * Top, right);
        else if (state.Phase == Phase.Result)
            foreach (var w in state.Winners.GroupBy(w => w.Seat))
                Chips($"won {w.Key}", w.Sum(x => x.Amount), On(Angle(w.Key), -0.33f, Top), Vector3.Cross(Vector3.up, -On(Angle(w.Key), 0, 0).normalized));

        foreach (var gone in _shown.Keys.Where(k => !_kept.Contains(k)).ToList())
        {
            if (_shown[gone] != null) UnityEngine.Object.Destroy(_shown[gone]);
            _shown.Remove(gone);
        }
        if (_last != null && _last.Table == state.Table && state.Phase != Phase.Idle)
        {
            if (state.Seats.Any(s => s.Bet > (_last.Seats.FirstOrDefault(x => x.Id == s.Id)?.Bet ?? 0))) Play("chips");
            if (state.Phase == Phase.Result && _last.Phase == Phase.Betting) Play("chips");
        }
        _last = state;
    }

    private GameObject DealerButton(Vector3 at, Vector3 viewer)
    {
        var button = Shapes.Button(_pieces);
        button.transform.localPosition = at;
        var letter = Words("D", new Vector3(0, 0.0095f, 0), 0.3f, Color.black, button.transform);
        letter.transform.localRotation = Flat(viewer);
        return button;
    }

    private GameObject Words(string text, Vector3 at, float size, Color color, Transform? parent = null)
    {
        var go = new GameObject(text);
        go.transform.SetParent(parent ?? _root.transform, false);
        var words = go.AddComponent<TextMeshPro>();
        words.font = PokerScreen.Font;
        words.text = text;
        words.fontSize = size;
        words.color = color;
        words.alignment = TextAlignmentOptions.Center;
        words.rectTransform.sizeDelta = new Vector2(2, 0.3f);
        go.transform.localPosition = at;
        go.transform.localRotation = Flat(Vector3.forward);
        return go;
    }

    // ---- sounds ----

    private AudioSource? LoadSounds()
    {
        foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            if (clip.name.StartsWith("Playing card") || clip.name.StartsWith("coin_drop") || clip.name == "cash-register-kaching-sound-effect-125042") _clips[clip.name] = clip;
        var source = _root.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1;
        source.minDistance = 1.5f;
        source.maxDistance = 12;
        foreach (var other in Resources.FindObjectsOfTypeAll<AudioSource>())
            if (other.clip != null && other.clip.name.StartsWith("Playing card") && other.outputAudioMixerGroup != null) { source.outputAudioMixerGroup = other.outputAudioMixerGroup; break; }
        return source;
    }

    public void Play(string what)
    {
        if (!Settings.Sounds || _sound == null) return;
        int n = UnityEngine.Random.Range(1, 5);
        string name = what switch { "deal" => $"Playing card deal {n}", "flip" => "Playing card flip", "win" => "cash-register-kaching-sound-effect-125042", _ => $"coin_drop_0{Math.Min(n, 3)}" };
        if (_clips.TryGetValue(name, out var clip) && clip != null) _sound.PlayOneShot(clip, what == "chips" ? 0.35f : 0.6f);
    }

    public void Update()
    {
        for (int i = _moving.Count - 1; i >= 0; i--)
        {
            var m = _moving[i];
            if (m.What == null) { _moving.RemoveAt(i); continue; }
            float t = (Time.time - m.Start) / m.Length;
            if (t < 0) continue;
            float ease = 1 - (1 - Mathf.Clamp01(t)) * (1 - Mathf.Clamp01(t));
            m.What.localPosition = Vector3.Lerp(m.From, m.To, ease);
            if (t >= 1) _moving.RemoveAt(i);
        }
    }

    public void Remove()
    {
        foreach (var chair in _chairs) if (chair.Player != null) StandUp(chair.Player);
        if (_root != null) UnityEngine.Object.Destroy(_root);
    }
}
