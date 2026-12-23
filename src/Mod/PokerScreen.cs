using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppTMPro;
using TexasHoldem.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace TexasHoldem;

/// <summary>What you see and click while you're at the table, in the style of the game's own blackjack screen.</summary>
internal sealed class PokerScreen
{
    private static readonly Color Dark = new(0, 0, 0, 0.784f), Panel = new(0, 0, 0, 0.631f), Red = new(0.528f, 0.192f, 0.192f), Grey = new(0.151f, 0.151f, 0.151f),
        Money = new(0.329f, 0.906f, 0.09f), Soft = new(0.736f, 0.736f, 0.736f), Gold = new(1, 0.782f, 0.354f);
    private static TMP_FontAsset? _font;

    private readonly GameObject _root;
    private readonly RectTransform _canvas;
    private readonly TableScene _scene;
    private readonly TextMeshProUGUI _title, _about, _pot, _news, _hint;
    private readonly GameObject _newsBox;
    // sitting down
    private readonly GameObject _join;
    private readonly Button[] _tiers = new Button[Table.Tiers.Length];
    private readonly Slider _buyIn;
    private readonly TextMeshProUGUI _buyInText, _joinNote;
    private readonly Button _sit;
    // talking, drinks and chips
    private readonly GameObject _side;
    private readonly Button _round, _add;
    private readonly TextMeshProUGUI _roundText, _addText, _oddsText;
    private readonly Bubble[] _bubbles = new Bubble[Table.Chairs];
    // playing
    private readonly GameObject _hand, _actions;
    private readonly GameObject _middle;
    private readonly Image[] _board = new Image[5];
    private readonly Image[] _cards = new Image[2];
    private readonly TextMeshProUGUI _handName, _stack, _odds, _callText, _raiseText, _raiseAmount;
    private readonly Button _fold, _call, _raise;
    private readonly Slider _raiseSlider;
    private readonly Image _time;
    private readonly Plate[] _plates = new Plate[Table.Chairs];

    private sealed class Plate
    {
        public RectTransform Box = null!;
        public TextMeshProUGUI Name = null!, Stack = null!, Last = null!;
        public Image Time = null!, Back = null!;
        public readonly Image[] Cards = new Image[2];
    }

    private sealed class Bubble
    {
        public RectTransform Box = null!;
        public TextMeshProUGUI Words = null!;
        public int No = -1;
        public float Until;
    }

    private string _oddsFor = "";
    private int _tier, _turn = -1, _raiseTo;
    private float _turnStart, _cardsAt, _allSeenAt;
    private readonly Dictionary<TextMeshProUGUI, string> _later = new();
    private readonly float[] _boardAt = new float[5];
    private int _handShown = -1, _boardShown;
    private bool _setting;
    private TableState? _state;

    public Action<int, int>? SitDown;
    public Action<Move, int>? Act;
    public Action<int>? Say, AddChips;
    public Action? Round;
    public Record? Record;

    public static TMP_FontAsset Font
    {
        get
        {
            if (_font == null) _font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().First(f => f.name == "OpenSans-SemiBold SDF");
            return _font;
        }
    }

    public bool Alive => _root != null;

    public PokerScreen(TableScene scene)
    {
        _scene = scene;
        _root = new GameObject("Poker screen");
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1200);
        scaler.matchWidthOrHeight = 0.5f;
        _root.AddComponent<GraphicRaycaster>();
        _canvas = _root.GetComponent<RectTransform>();

        for (int i = 0; i < _plates.Length; i++) _plates[i] = MakePlate();

        var top = Box("Top", _canvas, new Vector2(0, 1), new Vector2(24, -24), new Vector2(250, 84), Panel);
        _title = Shrink(Text(top, "Texas Hold'em", 24, Color.white, new Vector2(0, 16), new Vector2(234, 34)), 16);
        _about = Shrink(Text(top, "", 17, Soft, new Vector2(0, -14), new Vector2(234, 26)), 12);

        var middle = Box("Middle", _canvas, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(628, 206), Panel);
        _middle = middle.gameObject;
        for (int i = 0; i < 5; i++) _board[i] = CardImage(middle, new Vector2((i - 2) * 121, 17), new Vector2(112, 158));
        _pot = Text(middle, "", 24, Money, new Vector2(0, -83), new Vector2(600, 32));

        _newsBox = Box("News", _canvas, new Vector2(0.5f, 0), new Vector2(0, 246), new Vector2(900, 50), new Color(0, 0, 0, 0.8f)).gameObject;
        _news = Shrink(Text(_newsBox.transform, "", 24, Money, Vector2.zero, new Vector2(880, 50)), 15);

        _hint = Text(_canvas, "", 18, Color.white, new Vector2(-24, 20), new Vector2(400, 28), new Vector2(1, 0));
        _hint.alignment = TextAlignmentOptions.Right;

        // sitting down
        var join = Box("Join", _canvas, new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(560, 330), Dark);
        _join = join.gameObject;
        Text(join, "Choose your stakes, or play for everything on a poker night", 18, Color.white, new Vector2(0, 135), new Vector2(540, 28)).fontStyle = FontStyles.Italic;
        for (int i = 0; i < _tiers.Length; i++)
        {
            int tier = i;
            _tiers[i] = Press(join, i == Table.NightTier ? "Poker night" : $"${Table.Tiers[i].Small} / ${Table.Tiers[i].Big}", new Vector2((i - 1.5f) * 134, 85), new Vector2(126, 44), Grey, () => { _tier = tier; ShowJoin(); }, out var stakes);
            stakes.fontSize = 18;
        }
        _buyIn = MakeSlider(join, new Vector2(0, 28), 460, _ => ShowJoin());
        _buyIn.value = 0.5f;
        _buyInText = Text(join, "", 24, Money, new Vector2(0, -8), new Vector2(500, 34));
        _joinNote = Text(join, "", 16, Soft, new Vector2(0, -48), new Vector2(530, 44));
        _sit = Press(join, "SIT DOWN", new Vector2(0, -115), new Vector2(210, 48), Red, () => SitDown?.Invoke(_tier, BuyIn), out _);

        // your cards and buttons
        var hand = Box("Hand", _canvas, new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(1040, 236), new Color(0, 0, 0, 0.88f), "Rectangle_RoundedEdges_Top");
        _hand = hand.gameObject;
        for (int i = 0; i < 2; i++) _cards[i] = CardImage(hand, new Vector2(-440 + i * 138, 16), new Vector2(130, 184));
        _handName = Shrink(Text(hand, "", 18, Gold, new Vector2(-371, -96), new Vector2(300, 28)), 12);
        _stack = Text(hand, "", 24, Money, new Vector2(-105, 70), new Vector2(210, 34));
        Text(hand, "Your chips", 15, Soft, new Vector2(-105, 44), new Vector2(210, 24));
        _odds = Text(hand, "", 17, Color.white, new Vector2(-105, 14), new Vector2(210, 26));
        var actions = new GameObject("Actions").AddComponent<RectTransform>();
        actions.SetParent(hand, false);
        actions.sizeDelta = Vector2.zero;
        actions.anchoredPosition = new Vector2(30, 0);
        _actions = actions.gameObject;
        _fold = Press(actions, "FOLD", new Vector2(-135, -30), new Vector2(200, 56), Grey, () => Do(Move.Fold), out _);
        _call = Press(actions, "", new Vector2(85, -30), new Vector2(220, 56), Grey, () => Do(_state!.ToCall > 0 ? Move.Call : Move.Check), out _callText);
        _raise = Press(actions, "", new Vector2(340, -30), new Vector2(270, 56), Red, () => Do(Move.Raise), out _raiseText);
        _raiseSlider = MakeSlider(actions, new Vector2(245, 62), 440, v => { if (!_setting) SetRaise((int)Mathf.Round(v)); });
        _raiseAmount = Text(actions, "", 15, Soft, new Vector2(0, 0), Vector2.zero);
        string[] names = { "Smallest", "Half pot", "Pot", "All in" };
        for (int i = 0; i < 4; i++)
        {
            int which = i;
            Press(actions, names[i], new Vector2(80 + i * 110, 26), new Vector2(102, 28), Grey, () => Preset(which), out var label);
            label.fontSize = 15;
        }
        var bar = Box("Time", hand, new Vector2(0.5f, 0), new Vector2(140, 16), new Vector2(690, 6), new Color(1, 1, 1, 0.12f));
        _time = Box("Left", bar, new Vector2(0, 0.5f), Vector2.zero, new Vector2(690, 6), Gold).GetComponent<Image>();
        _time.rectTransform.pivot = new Vector2(0, 0.5f);

        var side = Box("Side", _canvas, new Vector2(0, 0), new Vector2(24, 24), new Vector2(340, 256), Panel);
        _side = side.gameObject;
        for (int i = 0; i < Talk.Quick.Length; i++)
        {
            int line = i;
            Press(side, Talk.Quick[i], new Vector2(i % 2 * 160 - 80, 99 - i / 2 * 46), new Vector2(152, 38), Grey, () => Say?.Invoke(line), out var label);
            label.fontSize = 16;
        }
        _round = Press(side, "", new Vector2(0, 4), new Vector2(312, 38), Grey, () => Round?.Invoke(), out _roundText);
        _add = Press(side, "", new Vector2(0, -42), new Vector2(312, 38), Grey, () => AddChips?.Invoke(Adds), out _addText);
        Press(side, "", new Vector2(0, -88), new Vector2(312, 38), Grey, () => { Settings.Odds = !Settings.Odds; _oddsFor = ""; ShowSide(); }, out _oddsText);
        _roundText.fontSize = _addText.fontSize = _oddsText.fontSize = 16;

        for (int i = 0; i < _bubbles.Length; i++)
        {
            var box = Box("Says", _canvas, new Vector2(0.5f, 0), Vector2.zero, new Vector2(200, 42), new Color(0.95f, 0.95f, 0.92f, 0.95f));
            box.anchorMin = box.anchorMax = Vector2.zero;
            _bubbles[i] = new Bubble { Box = box, Words = Text(box, "", 18, new Color(0.08f, 0.08f, 0.08f), Vector2.zero, new Vector2(600, 42)) };
            box.gameObject.SetActive(false);
        }
        Close();
    }

    // ---- what it shows ----

    public void Open() => _root.SetActive(true);
    public void Close() => _root.SetActive(false);
    public bool IsOpen => _root != null && _root.activeSelf;

    private int Cash => (int)S1API.Money.Money.GetCashBalance();
    private Stakes Stakes => Table.Tiers[_tier];
    private int BuyIn
    {
        get
        {
            int most = Math.Min(Stakes.MaxBuyIn, Cash / 5 * 5);
            return most < Stakes.MinBuyIn ? Stakes.MinBuyIn : (int)Mathf.Round(Mathf.Lerp(Stakes.MinBuyIn, most, _buyIn.value) / 5) * 5;
        }
    }

    private SeatState? _mine;

    /// <summary>Waiting to hear back about chips, a round or leaving.</summary>
    public bool Busy { get; set; }

    /// <summary>How many chips one click adds: another smallest buy-in, as far as the limit and your cash allow.</summary>
    private int Adds => _mine is not { } me || _state is not { } s || s.Tier == Table.NightTier ? 0
        : Math.Max(0, Math.Min(Table.Tiers[s.Tier].MinBuyIn, Math.Min(Table.Tiers[s.Tier].MaxBuyIn, Cash - Spent(s, me)) - me.Stack - me.Adding));

    /// <summary>A poker night that's under way. Its chips are paid for, so they aren't cash.</summary>
    private static bool Night(TableState s) => s.Night is { Started: true };

    /// <summary>What's in the pot is still in your pocket until the hand is over.</summary>
    private static int Spent(TableState s, SeatState me) => !Night(s) && s.Phase == Phase.Betting && me.InHand ? me.Total : 0;

    private void ShowSide()
    {
        _side.SetActive(_mine != null);
        if (_mine is not { } me || _state is not { } s) return;
        int price = Table.Tiers[s.Tier].Big * Table.RoundCosts;
        bool company = s.Seats.Any(x => x.Bot), canBuy = company && s.Drinks == 0 && Cash - Spent(s, me) - (Night(s) ? 0 : me.Stack + me.Adding) >= price;
        _round.interactable = canBuy && !Busy;
        _roundText.text = !company ? "No regulars here to buy a drink" : s.Drinks > 0 ? $"Everyone's had a drink ({s.Drinks} hands)" : canBuy ? $"Buy a round of drinks  ${price}" : Night(s) ? $"A round costs ${price} in cash" : $"A round costs ${price} on top of your chips";
        _add.interactable = Adds > 0 && !Busy;
        _addText.text = s.Tier == Table.NightTier ? "No extra chips on a poker night" : me.Adding > 0 ? $"${me.Adding:N0} more after this hand" : Adds > 0 ? $"Add chips  ${Adds:N0}" : me.Stack >= Table.Tiers[s.Tier].MaxBuyIn ? "You have all the chips you can buy" : "No cash left for more chips";
        _oddsText.text = Settings.Odds ? "Hide my chances" : "Show my chances";
        ShowOdds(s, me);
    }

    /// <summary>Your chance against the cards you can see and any you can't. It knows no more than you do.</summary>
    private void ShowOdds(TableState s, SeatState me)
    {
        int others = s.Seats.Count(x => x.InHand && !x.Folded && x.Seat != me.Seat);
        bool show = Settings.Odds && s.Phase == Phase.Betting && me.InHand && !me.Folded && me.Cards.Length == 2 && others > 0;
        var shown = s.Seats.Where(x => x.Shown && !x.Folded && x.Seat != me.Seat && x.Cards.Length == 2).SelectMany(x => x.Cards).ToArray();
        string want = show ? $"{s.Hand} {s.Board.Length} {others} {shown.Length}" : "";
        if (want == _oddsFor && want != "") return;
        _oddsFor = want;
        WhenSeen(_odds, show ? $"Wins {Bot.Chance(me.Cards, s.Board, others, new System.Random(), 1200, shown) * 100:F0}%" : "");
    }

    public void Show(TableState state, SeatState? me, bool waiting, string? note)
    {
        _state = state;
        _mine = me;
        foreach (var bubble in _bubbles.Select((b, i) => (b, Seat: state.Seats.FirstOrDefault(x => x.Seat == i))))
        {
            if (bubble.Seat == null) { bubble.b.No = 0; bubble.b.Until = 0; continue; }
            if (bubble.Seat.SaidNo == bubble.b.No) continue;
            // nothing that was said before I got here
            bool old = bubble.b.No < 0;
            bubble.b.No = bubble.Seat.SaidNo;
            if (old || bubble.Seat.Says == "") continue;
            bubble.b.Words.text = bubble.Seat.Says;
            bubble.b.Box.sizeDelta = new Vector2(bubble.b.Words.preferredWidth + 36, 42);
            bubble.b.Until = Time.time + 2.2f + bubble.Seat.Says.Length * 0.05f;
        }
        bool others = state.Seats.Any(s => !s.Bot);
        if (others) _tier = state.Tier;
        var stakes = Table.Tiers[others ? state.Tier : _tier];
        var night = state.Night;
        _title.text = night is { Started: true } ? $"Poker night: ${night.Pot:N0}" : "Texas Hold'em";
        _about.text = night is not { Started: true } ? $"${stakes.Small} / ${stakes.Big} blinds"
            : $"${night.Small:N0} / ${night.Big:N0}, up {(night.Up <= 1 ? "next hand" : $"in {night.Up} hands")}";
        bool playing = state.Phase is Phase.Betting or Phase.Result;
        var best = TableScene.Best(state);
        _middle.SetActive(playing);
        _middle.GetComponent<Image>().enabled = state.Board.Length > 0;
        _pot.rectTransform.anchoredPosition = new Vector2(0, state.Board.Length > 0 ? -83 : 80);
        // the cards on the screen turn up when the ones on the table do
        if (state.Hand != _handShown) { _handShown = state.Hand; _boardShown = 0; _handName.text = _odds.text = ""; _cardsAt = Time.time + (state.Board.Length == 0 ? 0.9f : 0); }
        for (int i = _boardShown; i < state.Board.Length; i++) _boardAt[i] = Time.time + 0.4f + (i - _boardShown) * 0.16f;
        _boardShown = state.Board.Length;
        _allSeenAt = Mathf.Max(_cardsAt + 0.3f, _boardShown > 0 ? _boardAt[_boardShown - 1] + 0.18f : 0);
        ShowSide();
        _pot.text = state.Pot > 0 ? $"Pot ${state.Pot:N0}" : "";
        for (int i = 0; i < 5; i++) Put(_board[i], playing && i < state.Board.Length ? state.Board[i] : -1, best);
        _hint.text = me != null || waiting ? "Esc  Leave the table" : "Esc  Back";
        _join.SetActive(me == null && !waiting && night is not { Started: true });
        _hand.SetActive(me != null);
        if (me == null && !waiting) ShowJoin(note);
        if (state.Turn != _turn || state.Phase != Phase.Betting) { _turn = state.Turn; _turnStart = Time.time; if (me != null) SetRaise(state.MinRaiseTo); }

        string news = "";
        if (night is { Winner: not "" }) news = me is { Stack: > 0 } ? $"You win poker night and ${night.Pot:N0}!" : $"{night.Winner} wins poker night and ${night.Pot:N0}";
        else if (state.Phase == Phase.Result) news = Result(state, me) + (me is { Stack: 0 } && me.Adding == 0 && Adds > 0 ? ". Add chips now to stay in." : "") + Out(night, me);
        else if (night is { Started: false } && me != null) news = night.Waiting ? "Waiting for your friend to sit down" : "Poker night is about to start";
        else if (me == null && night is { Started: true }) news = note ?? "You're watching poker night";
        else if (waiting) news = "You'll sit down when this hand is over";
        else if (me != null && state.Phase == Phase.Waiting) news = state.Broke && state.Seats.Count < 2 ? "You've cleaned everyone out. They'll be back tomorrow." : "The next hand is about to start";
        else if (me is { InHand: false }) news = "You're in from the next hand";
        // the box for buying in goes in the same place
        if (_join.activeSelf) news = "";
        _news.text = news;
        _newsBox.SetActive(news != "");

        for (int i = 0; i < _plates.Length; i++)
        {
            var seat = state.Seats.FirstOrDefault(s => s.Seat == i);
            var plate = _plates[i];
            bool show = seat != null && seat != me;
            plate.Box.gameObject.SetActive(show);
            if (!show) continue;
            plate.Name.text = seat!.Name;
            plate.Stack.text = $"${seat.Stack:N0}";
            WhenSeen(plate.Last, Said(state, seat));
            for (int c = 0; c < 2; c++) Put(plate.Cards[c], playing && seat.Shown && seat.Cards.Length == 2 ? seat.Cards[c] : -1, best);
            plate.Name.color = plate.Stack.color = Color.white;
            plate.Stack.color = Money;
            float dim = seat.Folded ? 0.45f : 1;
            plate.Name.alpha = plate.Stack.alpha = plate.Last.alpha = dim;
            plate.Back.color = state.ToAct == i && state.Phase == Phase.Betting ? new Color(0.35f, 0.26f, 0.05f, 0.85f) : new Color(0, 0, 0, seat.Folded ? 0.35f : 0.7f);
            plate.Time.gameObject.SetActive(state.ToAct == i && !seat.Bot);
        }

        if (me == null) return;
        bool cards = me.InHand && me.Cards.Length == 2;
        for (int i = 0; i < 2; i++)
        {
            Put(_cards[i], cards ? me.Cards[i] : -1, me.Shown ? best : null);
            if (me.Folded) _cards[i].color = new Color(1, 1, 1, 0.35f);
        }
        WhenSeen(_handName, !cards ? "" : me.Folded ? "Folded" : Best(me.Cards, state.Board));
        _stack.text = $"${me.Stack:N0}";
        bool turn = state.Phase == Phase.Betting && state.ToAct == me.Seat;
        // gone once it's clicked, but back if the host never heard it
        _actions.SetActive(turn && !(Acted && Time.unscaledTime < _actedAt + 3));
        _time.transform.parent.gameObject.SetActive(turn);
        if (!turn) return;
        _callText.text = state.ToCall == 0 ? "CHECK" : state.ToCall >= me.Stack ? $"ALL IN  ${me.Stack:N0}" : $"CALL  ${state.ToCall:N0}";
        _raise.gameObject.SetActive(state.CanRaise);
        _raiseSlider.gameObject.SetActive(state.CanRaise);
        foreach (var b in _presets) b.SetActive(state.CanRaise);
    }

    /// <summary>Changes a text once the new cards are face up, so it doesn't give them away.</summary>
    private void WhenSeen(TextMeshProUGUI text, string value)
    {
        if (Time.time >= _allSeenAt) { _later.Remove(text); text.text = value; }
        else _later[text] = value;
    }

    /// <summary>Shows a card, or nothing for -1. Cards that didn't help win go dark.</summary>
    private void Put(Image image, int card, HashSet<int>? best)
    {
        image.enabled = card >= 0;
        if (card < 0) return;
        image.sprite = _scene.Face(card);
        image.color = best == null || best.Contains(card) ? Color.white : new Color(0.4f, 0.4f, 0.4f);
    }

    private static string Said(TableState state, SeatState seat)
    {
        if (state.Phase == Phase.Result && state.Winners.Any(w => w.Seat == seat.Seat)) return "Wins";
        if (seat.Shown && seat.Cards.Length == 2 && state.Board.Length >= 3) return Best(seat.Cards, state.Board);
        return !seat.InHand && state.Phase == Phase.Betting ? "Waiting" : seat.Last;
    }

    private static string Best(int[] cards, int[] board) => HandRank.Describe(HandRank.Score(cards.Concat(board).ToArray()));

    /// <summary>Who lost everything in this hand of a poker night.</summary>
    private static string Out(NightState? night, SeatState? me)
    {
        if (night == null || night.Out.Count == 0) return "";
        if (me is { Stack: 0 }) return ". You're out!";
        return $". {string.Join(" and ", night.Out)} {(night.Out.Count == 1 ? "is" : "are")} out";
    }

    private static string Result(TableState state, SeatState? me)
    {
        var wins = state.Winners.GroupBy(w => (w.Seat, w.Split)).Select(g => (g.Key.Split, Mine: g.Key.Seat == me?.Seat, g.First().Name, Amount: g.Sum(w => w.Amount), g.First().With)).ToList();
        // with side pots, one player can win alone what others can't, and share the rest
        var parts = wins.Where(w => !w.Split).Select(w => $"{(w.Mine ? "You win" : w.Name + " wins")} ${w.Amount:N0}{(string.IsNullOrEmpty(w.With) ? "" : $" with {w.With.ToLowerInvariant()}")}").ToList();
        if (wins.Any(w => w.Split)) parts.Add("Split: " + string.Join(", ", wins.Where(w => w.Split).Select(w => $"{(w.Mine ? "you" : w.Name)} ${w.Amount:N0}")));
        return string.Join(". ", parts);
    }

    private void ShowJoin(string? note = null)
    {
        if (_state == null || _join == null) return;
        bool others = _state.Seats.Any(s => !s.Bot);
        for (int i = 0; i < _tiers.Length; i++)
        {
            _tiers[i].image.color = i == _tier ? Red : Grey;
            _tiers[i].interactable = !others || i == _tier;
        }
        bool enough = Cash >= Stakes.MinBuyIn, night = _tier == Table.NightTier, done = night && _state.NightDone;
        _buyIn.gameObject.SetActive(enough && !night);
        _buyInText.text = night ? $"${Table.NightBuyIn:N0} each, winner takes it all" : $"${BuyIn:N0}";
        _buyInText.color = enough ? Money : new Color(0.953f, 0.211f, 0.211f);
        if (note != null) _joinNote.text = note;
        else if (done) _joinNote.text = "There's one poker night a day. Come back tomorrow.";
        else if (!enough && night) _joinNote.text = $"You need ${Table.NightBuyIn:N0} in cash for poker night.";
        else if (!enough) _joinNote.text = $"You need at least ${Stakes.MinBuyIn:N0} in cash for these stakes.";
        else if (night) _joinNote.text = "Four players, same chips. Lose them and you're out. The blinds go up every 4 hands.";
        else if (!others && Record is { Hands: > 0 } so) _joinNote.text = $"So far: {so.Hands:N0} hands, {so.Won:N0} won, ${Math.Abs(so.Net):N0} {(so.Net < 0 ? "down" : "up")}. Biggest pot ${so.BestPot:N0}.";
        else _joinNote.text = others ? $"{_state.Seats.First(s => !s.Bot).Name} picked these stakes." : "Your cash changes at the end of every hand, by what you won or lost.";
        _sit.interactable = enough && !done;
    }

    /// <summary>Things that move on their own: name plates and the clock.</summary>
    public void Update(Camera camera)
    {
        if (!IsOpen || _state == null) return;
        float left = Mathf.Clamp01(1 - (Time.time - _turnStart) / Table.TurnSeconds);
        _time.rectTransform.sizeDelta = new Vector2(690 * left, 6);
        if (_later.Count > 0 && Time.time >= _allSeenAt)
        {
            foreach (var (text, value) in _later) text.text = value;
            _later.Clear();
        }
        for (int i = 0; i < 2; i++) _cards[i].transform.localScale = Pop(_cardsAt + i * 0.12f);
        for (int i = 0; i < 5; i++) _board[i].transform.localScale = Pop(_boardAt[i]);
        for (int i = 0; i < _bubbles.Length; i++)
        {
            var bubble = _bubbles[i];
            bool show = Time.time < bubble.Until;
            if (bubble.Box.gameObject.activeSelf != show) bubble.Box.gameObject.SetActive(show);
            if (!show) continue;
            bool mine = _mine?.Seat == i;
            var at = camera.WorldToScreenPoint(TableScene.WordsPlace(i)) / _canvas.localScale.x;
            float half = bubble.Box.sizeDelta.x / 2 + 12;
            // whoever sits behind the big cards talks from under their name
            if (Mathf.Abs(at.x - _canvas.sizeDelta.x / 2) < 330 + half) at.y = Mathf.Min(at.y, _plates[i].Box.anchoredPosition.y - 84);
            // mine goes over my cards, nobody sees their own head
            bubble.Box.anchoredPosition = mine ? new Vector2(_canvas.sizeDelta.x / 2, 306) : new Vector2(Mathf.Clamp(at.x, half, _canvas.sizeDelta.x - half), Mathf.Clamp(at.y, 460, _canvas.sizeDelta.y - 60));
        }
        for (int i = 0; i < _plates.Length; i++)
        {
            var plate = _plates[i];
            if (!plate.Box.gameObject.activeSelf) continue;
            var at = camera.WorldToScreenPoint(TableScene.TagPlace(i));
            float scale = _canvas.localScale.x;
            var size = _canvas.sizeDelta;
            float x = at.x / scale, y = at.y / scale;
            if (at.z < 0) { x = size.x - x; y = 0; }
            plate.Box.anchoredPosition = new Vector2(Mathf.Clamp(x, 100, size.x - 100), Mathf.Clamp(y, 345, size.y - 60));
            plate.Time.rectTransform.sizeDelta = new Vector2(176 * left, 4);
        }
    }

    private static Vector3 Pop(float at)
    {
        float t = Mathf.Clamp01((Time.time - at) / 0.18f);
        return new Vector3(t * (2 - t), 1, 1);
    }

    // ---- raising ----

    private readonly List<GameObject> _presets = new();
    private float _actedAt;
    /// <summary>Whether this player already chose for this turn.</summary>
    public bool Acted { get; set; }

    private void Do(Move move)
    {
        if (_state == null) return;
        _actions.SetActive(false);
        _actedAt = Time.unscaledTime;
        Act?.Invoke(move, move == Move.Raise ? _raiseTo : 0);
    }

    private void Preset(int which)
    {
        if (_state is not { } s) return;
        SetRaise(which switch { 0 => s.MinRaiseTo, 1 => s.CurrentBet + (s.Pot + s.ToCall) / 2, 2 => s.CurrentBet + s.Pot + s.ToCall, _ => s.MaxRaiseTo });
    }

    private void SetRaise(int to)
    {
        if (_state is not { } s) return;
        int step = Table.Tiers[s.Tier].Small;
        if (to < s.MaxRaiseTo) to = (int)Math.Round((double)to / step) * step;
        _raiseTo = Math.Max(s.MinRaiseTo, Math.Min(s.MaxRaiseTo, to));
        _setting = true;
        _raiseSlider.minValue = s.MinRaiseTo;
        _raiseSlider.maxValue = Math.Max(s.MinRaiseTo, s.MaxRaiseTo);
        _raiseSlider.value = _raiseTo;
        _setting = false;
        _raiseText.text = _raiseTo >= s.MaxRaiseTo ? $"ALL IN  ${_raiseTo:N0}" : s.CurrentBet == 0 ? $"BET  ${_raiseTo:N0}" : $"RAISE TO  ${_raiseTo:N0}";
    }

    // ---- building blocks ----

    private static readonly Dictionary<string, Sprite> Sprites = new();

    private static Sprite? Rounded(string name)
    {
        if (Sprites.TryGetValue(name, out var s) && s != null) return s;
        s = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(x => x.name == name);
        if (s != null) Sprites[name] = s;
        return s;
    }

    private static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 at, Vector2 size, Color color, string sprite = "Rectangle_RoundedEdges")
    {
        var image = new GameObject(name).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = at;
        rect.sizeDelta = size;
        image.color = color;
        if (size.y > 20)
        {
            image.sprite = Rounded(sprite);
            image.type = Image.Type.Sliced;
            // keeps the corners round on small boxes: the game's sprite has very large ones
            if (image.sprite is { } shape && shape.border.x > 0) image.pixelsPerUnitMultiplier = shape.border.x * 100 / shape.pixelsPerUnit / Mathf.Min(12, size.y / 2);
        }
        image.raycastTarget = false;
        return rect;
    }

    private static Image CardImage(Transform parent, Vector2 at, Vector2 size)
    {
        var card = new GameObject("Card").AddComponent<Image>();
        card.transform.SetParent(parent, false);
        card.rectTransform.sizeDelta = size;
        card.rectTransform.anchoredPosition = at;
        card.preserveAspect = true;
        card.raycastTarget = false;
        card.enabled = false;
        return card;
    }

    private static TextMeshProUGUI Text(Transform parent, string words, float size, Color color, Vector2 at, Vector2 box, Vector2? anchor = null)
    {
        var text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.font = Font;
        text.text = words;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;
        var rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor ?? new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = at;
        rect.sizeDelta = box;
        return text;
    }

    /// <summary>Stays on one line, in smaller letters when it's long.</summary>
    private static TextMeshProUGUI Shrink(TextMeshProUGUI text, float smallest)
    {
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = smallest;
        return text;
    }

    private Button Press(Transform parent, string words, Vector2 at, Vector2 size, Color color, Action pressed, out TextMeshProUGUI label)
    {
        var box = Box(words, parent, new Vector2(0.5f, 0.5f), at, size, color);
        var image = box.GetComponent<Image>();
        image.raycastTarget = true;
        var button = box.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(0.82f, 0.82f, 0.82f);
        colors.pressedColor = new Color(0.6f, 0.6f, 0.6f);
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener((UnityAction)pressed);
        label = Text(box, words, 20, Color.white, Vector2.zero, size);
        if (size.y < 30) _presets.Add(box.gameObject);
        return button;
    }

    private static Slider MakeSlider(Transform parent, Vector2 at, float width, Action<float> moved)
    {
        var box = Box("Slider", parent, new Vector2(0.5f, 0.5f), at, new Vector2(width, 21), new Color(0.298f, 0.298f, 0.298f));
        box.GetComponent<Image>().raycastTarget = true;
        var area = new GameObject("Area").AddComponent<RectTransform>();
        area.SetParent(box, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(10, 0);
        area.offsetMax = new Vector2(-10, 0);
        var handle = Box("Handle", area, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20, 30), new Color(0.75f, 0.75f, 0.75f));
        handle.GetComponent<Image>().raycastTarget = true;
        var slider = box.gameObject.AddComponent<Slider>();
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        handle.sizeDelta = new Vector2(20, 9);
        slider.onValueChanged.AddListener((UnityAction<float>)moved);
        return slider;
    }

    private Plate MakePlate()
    {
        var box = Box("Player", _canvas, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(190, 84), new Color(0, 0, 0, 0.7f));
        box.anchorMin = box.anchorMax = Vector2.zero;
        var plate = new Plate { Box = box, Back = box.GetComponent<Image>() };
        plate.Name = Shrink(Text(box, "", 17, Color.white, new Vector2(0, 26), new Vector2(180, 24)), 11);
        plate.Stack = Text(box, "", 21, Money, new Vector2(0, 2), new Vector2(180, 28));
        plate.Last = Shrink(Text(box, "", 14, Soft, new Vector2(0, -23), new Vector2(184, 22)), 9);
        for (int i = 0; i < 2; i++) plate.Cards[i] = CardImage(box, new Vector2(136 + i * 78, 0), new Vector2(74, 104));
        plate.Time = Box("Left", box, new Vector2(0, 0), new Vector2(7, 3), new Vector2(176, 4), Gold).GetComponent<Image>();
        return plate;
    }

    public void Remove()
    {
        if (_root != null) UnityEngine.Object.Destroy(_root);
    }
}
