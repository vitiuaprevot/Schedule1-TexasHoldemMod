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
using Random = UnityEngine.Random;
using GamePlayer = Il2CppScheduleOne.PlayerScripts.Player;

namespace TexasHoldem;

/// <summary>Everything you can see at the poker table. It only shows what the last <see cref="TableState"/> says.</summary>
internal sealed class TableScene
{
    /// <summary>The middle of the table, in the room upstairs in the casino.</summary>
    public static readonly Vector3 Place = new(11.4f, 4.212f, 87.9f);
    private const float CardHeight = 0.12f, Top = Shapes.Height + 0.002f;
    private static readonly Color[] ChipColors = { new(0.62f, 0.09f, 0.08f), new(0.08f, 0.4f, 0.18f), new(0.05f, 0.05f, 0.06f), new(0.32f, 0.12f, 0.45f), new(0.85f, 0.6f, 0.1f) };
    private static readonly int[] ChipValues = { 5, 25, 100, 500, 1000 };

    private const string Sitting = "Sitting";
    private static readonly string[] MaleClothes = { "Harold", "Dean", "CartelMaleClothing2", "George", "Herbert", "Frank", "Billy", "Bruce" };
    private static readonly string[] FemaleClothes = { "Doris", "Kathy", "Jane", "Donna", "Irene", "CartelFemaleClothing1", "Karen" };

    private sealed class Chair
    {
        public Transform Root = null!;
        public GameObject Reach = null!;
        public AvatarSeat? Seat;
        public string Id = "";
        public GameObject? Person;
        public GamePlayer? Player;
        public Body? Body;
        public float LookAgain;
    }

    /// <summary>Something sliding across the table.</summary>
    private sealed class Moving
    {
        public Transform What = null!;
        public Vector3 From, To;
        public Quaternion Turn = Quaternion.identity, TurnFrom = Quaternion.identity;
        public float Start, Length, Lift, Spin;
        /// <summary>The face a card gets when it turns over on the way.</summary>
        public Sprite? Flip;
        public Vector3 Size;
        public bool Vanish;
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
    private TableState? _last;
    private string _me = "";
    private Vector3 _viewer = Vector3.back;

    public static Material? CardPaint { get; private set; }
    private static Material? _dull;

    public TableScene()
    {
        _root = new GameObject("Poker table");
        _root.transform.position = Place;
        Shapes.Table(_root.transform);
        _pieces = new GameObject("Pieces").transform;
        _pieces.SetParent(_root.transform, false);
        foreach (int end in new[] { 1, -1 }) Words("TEXAS HOLD'EM", new Vector3(0, Top + 0.001f, end * 0.47f), 0.5f, new Color(0.6f, 0.5f, 0.24f)).transform.localRotation = Flat(new Vector3(0, 0, -end));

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
        Room.Build(_root.transform, _faces!);
        _sound = LoadSounds();
        try { _dealer = Person("Dealer", false, 6, On(180, 0.42f, 0), Facing(180), null); }
        catch (Exception e) { MelonLogger.Warning($"The table has no dealer: {e.Message}"); }
    }

    public GameObject Solid { get; }
    /// <summary>What you can point at to play: the table, and every chair with whoever is in it.</summary>
    public IEnumerable<GameObject> Targets => _chairs.Select(c => c.Reach).Prepend(Solid);
    public bool Alive => _root != null;

    // ---- places ----

    private static float Angle(int seat) => 180 - 360f / (Table.Chairs + 1) * (seat + 1);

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
        float angle = seat is { } s ? Angle(s) : 90;
        var from = On(angle, seat == null ? 0.95f : 0.5f, seat == null ? 1.8f : 1.5f);
        return (Place + from, Quaternion.LookRotation(new Vector3(0, Shapes.Height + (seat == null ? 0.1f : 0.22f), 0) - from, Vector3.up));
    }

    private static Vector3 Head(int seat) => Place + On(Angle(seat), 0.4f, 1.22f);
    /// <summary>Where someone's words go: over their head.</summary>
    public static Vector3 WordsPlace(int seat) => Place + On(Angle(seat), 0.4f, 1.62f);
    private static Vector3 HoleCards(int seat) => Place + On(Angle(seat), -0.13f, Top);

    // ---- furniture and people ----

    private Chair MakeChair(int i)
    {
        var chair = new Chair { Root = new GameObject($"Chair {i}").transform };
        chair.Root.SetParent(_root.transform, false);
        chair.Root.localPosition = On(Angle(i), 0.42f, 0);
        chair.Root.localRotation = Facing(Angle(i));
        chair.Reach = new GameObject("Reach");
        chair.Reach.transform.SetParent(chair.Root, false);
        var reach = chair.Reach.AddComponent<BoxCollider>();
        reach.isTrigger = true;
        reach.center = new Vector3(0, 0.7f, 0);
        reach.size = new Vector3(0.6f, 1.4f, 0.6f);
        var original = Resources.FindObjectsOfTypeAll<AvatarSeat>()
            .Where(s => s.name.StartsWith("Outdoor chair") && s.GetComponentsInChildren<MeshFilter>(true).All(m => m.sharedMesh != null && !m.sharedMesh.name.StartsWith("Combined")))
            .FirstOrDefault();
        if (original == null) { if (i == 0) MelonLogger.Warning("There's no chair to copy for the poker table."); return chair; }
        var copy = UnityEngine.Object.Instantiate(original.gameObject, chair.Root);
        copy.name = "Chair";
        copy.SetActive(true);
        Shapes.BringIndoors(copy);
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
            if (chair.Player != null) StandUp(chair);
            chair.Person = null;
            chair.Player = null;
            chair.Body = null;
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
                var avatar = chair.Player != null ? chair.Player.Avatar : chair.Person != null ? chair.Person.GetComponent<GameAvatar>() : null;
                if (avatar != null) chair.Body = new Body(avatar, _root.transform, Place + Vector3.up * Top);
            }
            catch (Exception e) { MelonLogger.Warning($"{who.Name} can't be shown in their chair: {e.Message}"); }
        }
    }

    private static void StandUp(Chair chair)
    {
        try
        {
            chair.Body?.Free();
            chair.Player!.Avatar.Animation.SetSeat(null, Sitting, 0.2f);
        }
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
        Material? game = null;
        foreach (var r in card.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (r.name == "Back") _back = r.sprite;
            game = r.sharedMaterial;
        }
        if (game == null) return;
        // since 0.4.9 the game's card material ignores the colour of the sprite, so each shade is its own material
        CardPaint = Shade(game, 0.5f);
        _dull = Shade(game, 0.16f);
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
        r.sharedMaterial = CardPaint;
        r.renderingLayerMask = Shapes.Indoors;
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

    private static readonly Vector3 Deck = On(180, -0.12f, Top + 0.05f), Muck = On(180, -0.3f, Top);

    /// <summary>A card comes from the dealer, spinning, and turns over at the end if it has a face to show.</summary>
    private void Deal(GameObject card, float wait, Sprite? face = null)
    {
        var t = card.transform;
        if (face != null) card.GetComponent<SpriteRenderer>().sprite = _back;
        Slide(t, Deck, t.localPosition, wait, face == null ? 0.34f : 0.55f, 0.05f, spin: 360, flip: face);
    }

    private Moving Slide(Transform what, Vector3 from, Vector3 to, float wait, float length, float lift, float spin = 0, Sprite? flip = null, bool vanish = false)
    {
        _moving.RemoveAll(m => m.What == what);
        var move = new Moving
        {
            What = what, From = from, To = to, Turn = what.localRotation, TurnFrom = what.localRotation, Size = what.localScale,
            Start = Time.time + wait, Length = length, Lift = lift, Spin = spin, Flip = flip, Vanish = vanish,
        };
        what.localPosition = from;
        if (wait > 0 && !vanish) what.gameObject.SetActive(false);
        _moving.Add(move);
        return move;
    }

    private static Vector3 StackPlace(int seat) => On(Angle(seat), -0.07f, Top) + Side(seat) * 0.22f;
    private static Vector3 BetPlace(int seat) => On(Angle(seat), -0.36f, Top);
    private static Vector3 Side(int seat) => Vector3.Cross(Vector3.up, -On(Angle(seat), 0, 0).normalized);
    private Vector3 PotPlace => _viewer * 0.21f + Vector3.up * Top;

    /// <param name="me">This player's id.</param>
    /// <param name="viewer">Which way the cards in the middle should be read.</param>
    public void Show(TableState state, string me, Vector3 viewer)
    {
        _kept.Clear();
        _me = me;
        _viewer = viewer.normalized;
        Seat(state, me);
        // the dealer goes home when the casino closes
        if (_dealer != null && _dealer.activeSelf != (state.Seats.Count > 0)) _dealer.SetActive(state.Seats.Count > 0);
        var right = Vector3.Cross(Vector3.up, viewer).normalized;
        bool playing = state.Phase is Phase.Betting or Phase.Result;
        var before = _last != null && _last.Table == state.Table ? _last : null;
        bool sameHand = before != null && before.Hand == state.Hand;
        var best = Best(state);
        int dealt = 0;
        string look = $"{viewer.x:F1}{viewer.z:F1}";
        for (int i = 0; i < state.Board.Length; i++)
        {
            int c = state.Board[i], n = i;
            string key = $"{state.Hand} board {i} {look}";
            if (Keep(key, () => Card(key, c, right * ((n - 2) * 0.152f) + Vector3.up * Top, Flat(viewer), 1.7f)) && !(sameHand && before!.Board.Length > i)) Deal(_shown[key], dealt++ * 0.16f, _faces![c]);
            _shown[key].GetComponent<SpriteRenderer>().sharedMaterial = best == null || best.Contains(c) ? CardPaint : _dull;
        }
        if (dealt > 0)
        {
            Play(dealt > 1 ? "deal" : "flip");
            Gesture(_dealer, "GrabItem");
            foreach (var chair in _chairs) chair.Body?.Look(Place + Vector3.up * Top, 1.2f + Random.value);
        }

        dealt = 0;
        int players = state.Seats.Count(s => s.InHand);
        foreach (var seat in state.Seats)
        {
            float angle = Angle(seat.Seat);
            var inward = -On(angle, 0, 0).normalized;
            var side = Side(seat.Seat);
            if (playing && seat.InHand && !seat.Folded)
            {
                for (int i = 0; i < 2; i++)
                {
                    int n = i, card = seat.Shown && seat.Cards.Length > i ? seat.Cards[i] : -1;
                    string key = $"{state.Hand} seat {seat.Seat} card {i} {card}", hidden = $"{state.Hand} seat {seat.Seat} card {i} -1";
                    bool isNew = Keep(key, () => Card(key, card, On(angle, -0.13f, Top + n * 0.001f) + side * ((n - 0.5f) * (card >= 0 ? 0.125f : 0.05f)), Flat(card >= 0 ? viewer : inward) * Quaternion.Euler(0, 0, card >= 0 ? 0 : (n - 0.5f) * -8), card >= 0 ? 1.35f : 1));
                    if (isNew && card >= 0 && _shown.TryGetValue(hidden, out var back) && back != null)
                    {
                        // turned over where it lies
                        _shown[key].GetComponent<SpriteRenderer>().sprite = _back;
                        var turn = Slide(_shown[key].transform, back.transform.localPosition, _shown[key].transform.localPosition, 0, 0.45f, 0.06f, flip: _faces![card]);
                        turn.TurnFrom = back.transform.localRotation;
                        UnityEngine.Object.Destroy(back);
                        _shown.Remove(hidden);
                    }
                    // one card each, then the second, starting left of the button
                    else if (isNew && !(sameHand && before!.Seats.Any(s => s.Id == seat.Id && s.InHand))) Deal(_shown[key], ((seat.Seat - state.Button - 1 + Table.Chairs) % Table.Chairs + i * players) * 0.1f);
                    if (isNew && card < 0) dealt++;
                    _shown[key].GetComponent<SpriteRenderer>().sharedMaterial = card < 0 || best == null || best.Contains(card) ? CardPaint : _dull;
                }
            }
            Chips($"stack {seat.Seat}", seat.Stack, StackPlace(seat.Seat), side);
            if (state.Phase != Phase.Result && seat.Bet > 0)
            {
                string key = $"bet {seat.Seat}";
                int had = sameHand ? before!.Seats.FirstOrDefault(s => s.Id == seat.Id)?.Bet ?? 0 : 0;
                bool isNew = !_shown.ContainsKey($"{key}={seat.Bet}");
                Chips(key, seat.Bet, BetPlace(seat.Seat), side);
                if (isNew) Slide(_shown[$"{key}={seat.Bet}"].transform, had > 0 ? BetPlace(seat.Seat) + Vector3.up * 0.03f : StackPlace(seat.Seat), BetPlace(seat.Seat), 0.12f, had > 0 ? 0.15f : 0.32f, had > 0 ? 0 : 0.06f);
            }
            if (state.Drinks > 0) Keep($"glass {seat.Seat}", () => Glass(On(angle, 0.0f, Top) - side * 0.3f));
            if (state.Button == seat.Seat && state.Hand > 0) Keep($"button {seat.Seat}", () => DealerButton(On(angle, -0.23f, Top) - side * 0.17f, viewer));
        }
        if (dealt > 0) Play("deal");
        Room.Dim(state.Night is { Started: true });
        if (state.Night is { Started: true } night)
        {
            // everyone's buy-ins, in cash, next to the dealer until someone's won them
            var winner = night.Winner != "" ? state.Seats.FirstOrDefault(s => s.Stack > 0) : null;
            var to = winner != null ? On(Angle(winner.Seat), -0.3f, Top) : PrizePlace;
            string key = winner != null ? "prize won" : "prize";
            if (Keep(key, () => Prize(to, night.Pot)) && winner != null) Slide(_shown[key].transform, PrizePlace, to, 1.4f, 0.8f, 0.05f);
        }
        int bets = state.Seats.Sum(s => s.Bet), pot = state.Pot - bets;
        if (state.Phase == Phase.Betting && pot > 0)
        {
            bool isNew = !_shown.ContainsKey($"pot={pot}");
            Chips("pot", pot, PotPlace, right);
            if (isNew) Slide(_shown[$"pot={pot}"].transform, PotPlace, PotPlace, 0.32f, 0.01f, 0);
        }
        else if (state.Phase == Phase.Result)
            foreach (var w in state.Winners.GroupBy(w => w.Seat))
            {
                int amount = w.Sum(x => x.Amount);
                string key = $"won {w.Key}={amount}";
                bool isNew = !_shown.ContainsKey(key);
                Chips($"won {w.Key}", amount, On(Angle(w.Key), -0.33f, Top), Side(w.Key));
                if (isNew && _shown.ContainsKey(key)) Slide(_shown[key].transform, PotPlace, On(Angle(w.Key), -0.33f, Top), 0.7f, 0.5f, 0.05f);
            }

        foreach (var gone in _shown.Keys.Where(k => !_kept.Contains(k)).ToList())
        {
            var piece = _shown[gone];
            _shown.Remove(gone);
            if (piece != null) ClearAway(gone, piece.transform, state);
        }
        if (before != null) React(before, state);
        _last = state;
    }

    private static Material Shade(Material from, float light)
    {
        var paint = new Material(from);
        paint.SetColor("_BaseColor", new Color(light, light, light));
        return paint;
    }

    /// <summary>The cards that won, once they've been turned over.</summary>
    public static HashSet<int>? Best(TableState state)
    {
        if (state.Phase != Phase.Result || state.Board.Length < 5) return null;
        var best = new HashSet<int>();
        foreach (var w in state.Winners)
            if (state.Seats.FirstOrDefault(s => s.Seat == w.Seat) is { Shown: true, Cards.Length: 2 } seat) best.UnionWith(HandRank.Used(seat.Cards.Concat(state.Board).ToArray()));
        return best.Count > 0 ? best : null;
    }

    /// <summary>Nothing just disappears: cards go back to the dealer, bets to the pot and winnings to their owner.</summary>
    private void ClearAway(string key, Transform piece, TableState state)
    {
        var from = piece.localPosition;
        string what = key.Split('=')[0];
        int seat = what.StartsWith("bet ") || what.StartsWith("won ") ? int.Parse(what[4..]) : -1;
        if (!piece.gameObject.activeSelf) UnityEngine.Object.Destroy(piece.gameObject);
        else if (what.StartsWith("bet "))
        {
            if (_kept.Any(k => k.StartsWith(what + "="))) UnityEngine.Object.Destroy(piece.gameObject, 0.13f);
            else Slide(piece, from, PotPlace, 0, 0.34f, 0.02f, vanish: true);
        }
        else if (what.StartsWith("won ")) Slide(piece, from, StackPlace(seat), 0, 0.35f, 0.03f, vanish: true);
        else if (what == "pot") UnityEngine.Object.Destroy(piece.gameObject, state.Phase == Phase.Result ? 0.7f : 0.32f);
        else if (what.Contains(" seat ") || what.Contains(" board "))
        {
            var spot = Muck + new Vector3(Random.Range(-0.03f, 0.03f), 0, Random.Range(-0.05f, 0.05f));
            // another viewer's copy of the board isn't really leaving the table
            if (what.Contains(" board ") && state.Board.Length > 0 && what.StartsWith(state.Hand + " ")) UnityEngine.Object.Destroy(piece.gameObject);
            else Slide(piece, from, spot, 0, 0.4f, 0.02f, spin: Random.Range(-160, 160), vanish: true);
        }
        else UnityEngine.Object.Destroy(piece.gameObject);
    }

    /// <summary>What each regular does when they've got nothing. The same thing every time, so you can learn it.</summary>
    private void Habit(Body body, int look, int seat)
    {
        const float Long = 3.2f;
        switch (look % 8)
        {
            case 0: body.Look(Head(seat) + Vector3.up * 1.5f - On(Angle(seat), 0, 0) * 0.5f, Long); break; // the ceiling
            case 1: body.Do("Eat", 0.9f); break; // bites their nails
            case 2: body.Do("Nod", 0.9f); break;
            case 3: body.Look(Room.BarPlace, Long); break;
            case 4: body.Look(HoleCards(seat), Long); break;
            case 5: body.Look(Room.DoorPlace, Long); break;
            case 6: body.Do("DisagreeWave", 0.9f); break;
            default: body.Look(StackPlace(seat) + Place, Long); break;
        }
    }

    private static readonly Vector3 PrizePlace = On(150, -0.2f, Top);

    /// <summary>Bundles of cash, $2,500 each.</summary>
    private GameObject Prize(Vector3 at, int amount)
    {
        var pile = new GameObject("Prize");
        pile.transform.SetParent(_pieces, false);
        pile.transform.localPosition = at;
        pile.transform.localRotation = Quaternion.Euler(0, 25, 0);
        Material paper = Shapes.Paint(new Color(0.2f, 0.36f, 0.2f), 0.05f), band = Shapes.Paint(new Color(0.75f, 0.68f, 0.45f), 0.1f);
        for (int i = 0; i < Math.Min(amount / 2500, 16); i++)
        {
            var low = new Vector3(i % 2 * 0.075f - 0.072f, i / 2 * 0.021f, -0.075f);
            Shapes.Box(pile.transform, "Cash", low, low + new Vector3(0.069f, 0.02f, 0.15f), paper);
            Shapes.Box(pile.transform, "Band", low + new Vector3(-0.001f, 0, 0.06f), low + new Vector3(0.07f, 0.0207f, 0.09f), band);
        }
        return pile;
    }

    private GameObject Glass(Vector3 at)
    {
        var glass = new GameObject("Glass");
        glass.transform.SetParent(_pieces, false);
        glass.transform.localPosition = at;
        Shapes.Round(glass.transform, "Whiskey", Shapes.Paint(new Color(0.55f, 0.27f, 0.05f), 0.9f), (0, 0.001f), (0.03f, 0.001f), (0.032f, 0.045f), (0, 0.045f));
        Shapes.Round(glass.transform, "Rim", Shapes.Paint(new Color(0.75f, 0.8f, 0.82f), 0.9f), (0.033f, 0.045f), (0.034f, 0.078f), (0.031f, 0.078f), (0.031f, 0.046f));
        return glass;
    }

    private static void Gesture(GameObject? person, string what)
    {
        if (person != null && person.activeSelf) person.GetComponent<GameAvatar>().Animation.SetTrigger(what);
    }

    /// <summary>Hands, heads and sounds, by what changed since the last time.</summary>
    private void React(TableState before, TableState state)
    {
        bool result = state.Phase == Phase.Result && before.Phase == Phase.Betting;
        if (state.Drinks > before.Drinks) Gesture(_dealer, "ThumbsUp");
        if (state.Phase != Phase.Idle && state.Seats.Any(s => s.Bet > (before.Hand == state.Hand ? before.Seats.FirstOrDefault(x => x.Id == s.Id)?.Bet ?? 0 : 0)) || result) Play("chips");
        foreach (var seat in state.Seats)
        {
            var chair = _chairs[seat.Seat];
            if (chair.Body == null) continue;
            string was = before.Hand == state.Hand ? before.Seats.FirstOrDefault(s => s.Id == seat.Id)?.Last ?? "" : "";
            if (seat.Last != was && seat.Last != "")
            {
                string? gesture = seat.Last switch { "Fold" => "DisagreeWave", "Check" => "Nod", "All in" => "ConversationGesture1", "Small blind" or "Big blind" => null, _ => "GrabItem" };
                if (gesture != null) chair.Body.Do(gesture);
                foreach (var other in _chairs) if (other != chair) other.Body?.Look(Head(seat.Seat), 0.7f + Random.value);
            }
            if (seat.Tell && seat.Last != was) Habit(chair.Body, seat.Look, seat.Seat);
            if (seat.SaidNo > (before.Seats.FirstOrDefault(s => s.Id == seat.Id)?.SaidNo ?? 0))
            {
                if (!seat.Bot) chair.Body.Do(Array.IndexOf(Talk.Quick, seat.Says) switch { 0 or 3 => "ThumbsUp", 1 => "DisagreeWave", _ => "ConversationGesture1" });
                foreach (var other in _chairs) if (other != chair) other.Body?.Look(Head(seat.Seat), 1 + Random.value);
            }
            if (state.Drinks > before.Drinks) chair.Body.Drink(3 + Random.value * 2);
            if (!result) continue;
            var won = state.Winners.FirstOrDefault(w => w.Seat == seat.Seat);
            if (won != null) chair.Body.Do(state.Pot >= Table.Tiers[state.Tier].Big * 40 ? "ConversationGesture1" : "ThumbsUp", 1.1f);
            else if (state.Winners.Count > 0) chair.Body.Look(Head(state.Winners[0].Seat), 2 + Random.value);
        }
    }

    /// <summary>Between the big moments people look at whoever is thinking, the cards, or each other.</summary>
    private void LookAround()
    {
        if (_last == null) return;
        for (int i = 0; i < _chairs.Length; i++)
        {
            var chair = _chairs[i];
            if (chair.Body is not { Alive: true } body) continue;
            if (Time.time >= chair.LookAgain)
            {
                chair.LookAgain = Time.time + Random.Range(1.2f, 3.8f);
                var seat = _last.Seats.FirstOrDefault(s => s.Seat == i);
                bool acting = _last.Phase == Phase.Betting && _last.ToAct == i;
                float dice = Random.value;
                var others = _last.Seats.Where(s => s.Seat != i).ToList();
                if (seat is { InHand: true, Folded: false } && dice < (acting ? 0.6f : 0.2f)) body.Look(HoleCards(i));
                else if (!acting && _last.ToAct >= 0 && dice < 0.65f) body.Look(Head(_last.ToAct));
                else if (others.Count == 0 || dice < 0.8f) body.Look(Place + Vector3.up * Top);
                else body.Look(Head(others[Random.Range(0, others.Count)].Seat));
            }
            body.Update();
        }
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
        go.transform.localRotation = Flat(Vector3.back);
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
        int n = Random.Range(1, 5);
        string name = what switch { "deal" => $"Playing card deal {n}", "flip" => "Playing card flip", "win" => "cash-register-kaching-sound-effect-125042", _ => $"coin_drop_0{Math.Min(n, 3)}" };
        if (_clips.TryGetValue(name, out var clip) && clip != null) _sound.PlayOneShot(clip, what == "chips" ? 0.35f : 0.6f);
    }

    public void Update()
    {
        LookAround();
        for (int i = _moving.Count - 1; i >= 0; i--)
        {
            var m = _moving[i];
            if (m.What == null) { _moving.RemoveAt(i); continue; }
            float t = (Time.time - m.Start) / m.Length;
            if (t < 0) continue;
            if (!m.What.gameObject.activeSelf) m.What.gameObject.SetActive(true);
            t = Mathf.Clamp01(t);
            // cards that turn over slide first
            float slide = m.Flip != null && m.Spin != 0 ? Mathf.Clamp01(t / 0.6f) : t;
            float ease = 1 - Mathf.Pow(1 - slide, 3), left = 1 - ease;
            m.What.localPosition = Vector3.Lerp(m.From, m.To, ease) + Vector3.up * (Mathf.Sin(ease * Mathf.PI) * m.Lift);
            m.What.localRotation = Quaternion.AngleAxis(m.Spin * (m.Vanish ? ease : left), Vector3.up) * Quaternion.Slerp(m.TurnFrom, m.Turn, ease);
            if (m.Flip != null)
            {
                float turn = m.Spin != 0 ? Mathf.Clamp01((t - 0.6f) / 0.4f) : t;
                if (turn >= 0.5f) m.What.GetComponent<SpriteRenderer>().sprite = m.Flip;
                m.What.localScale = new Vector3(m.Size.x * Mathf.Max(0.02f, Mathf.Abs(Mathf.Cos(turn * Mathf.PI))), m.Size.y, m.Size.z);
                m.What.localPosition += Vector3.up * (Mathf.Sin(turn * Mathf.PI) * 0.04f);
            }
            if (t < 1) continue;
            _moving.RemoveAt(i);
            if (m.Vanish) UnityEngine.Object.Destroy(m.What.gameObject);
            else m.What.localScale = m.Size;
        }
    }

    public void Remove()
    {
        foreach (var chair in _chairs) if (chair.Player != null) StandUp(chair);
        if (_root != null) UnityEngine.Object.Destroy(_root);
    }
}
