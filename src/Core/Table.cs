using System;
using System.Collections.Generic;
using System.Linq;

namespace TexasHoldem.Core;

public sealed record Stakes(int Small, int Big, int MinBuyIn, int MaxBuyIn);

/// <summary>The poker table on the host: who sits where, whose turn it is, and what everyone won. Time comes from outside.</summary>
public sealed class Table
{
    public static readonly Stakes[] Tiers = { new(5, 10, 200, 1000), new(25, 50, 1000, 5000), new(50, 100, 2000, 10000), new(50, 100, NightBuyIn, NightBuyIn) };
    /// <summary>Not really stakes: a poker night, see <see cref="Night"/>.</summary>
    public const int NightTier = 3, NightBuyIn = 5000;
    public const int Chairs = 5, Players = 4, TurnSeconds = 30, RoundCosts = 3, RoundLasts = 8;
    private const double RegularsPerDay = 6, BuyInsPerDay = 2;

    private sealed class Person
    {
        public string Id = "", Name = "", Last = "", Says = "";
        public int Seat, Stack, Look, Missed, Adding, SaidNo, Charged, Settled;
        public bool Tell;
        public double SaidAt = -10;
        public Style? Style;
        public bool Leaving;
        public bool Bot => Style != null;
    }

    private readonly Random _random;
    private readonly List<Person> _people = new();
    private readonly List<(string Id, Command Command)> _waiting = new();
    private readonly Dictionary<string, int> _heard = new();
    private readonly List<Payment> _payments = new();
    /// <summary>Payments nobody has said they got. Whoever quit in the middle of a hand gets theirs when they come back.</summary>
    private readonly List<Payment> _unpaid = new();
    private readonly double[] _left = new double[Regulars.All.Length];
    private int[] _today = Array.Empty<int>();
    private Hand? _hand;
    private Dictionary<int, string> _names = new();
    private int _day = int.MinValue, _tier, _handNo, _turn, _button = -1, _paid, _said, _drinks;
    private double _now, _next;
    private bool _open, _settled, _freshRound;
    private Night? _night;
    private int _nightDay = int.MinValue, _told;

    public Table(string id, Random random) { Id = id; _random = random; }

    public string Id { get; }
    /// <summary>Goes up whenever there is something new to tell the players.</summary>
    public int Version { get; private set; }
    /// <summary>How many buy-ins the regulars can still lose today.</summary>
    public double RegularsLeft => _today.Sum(i => _left[i]);

    private bool Playing => _hand is { Over: false };
    private Stakes Stake => _night is { Started: true } n ? Tiers[NightTier] with { Small = n.Small, Big = n.Small * 2 } : Tiers[_tier];
    private bool AnyHumans => _people.Any(p => !p.Bot);
    private bool AnyoneLeft => _people.Any(p => !p.Bot && !p.Leaving);

    /// <summary>How many players are in the game, so a poker night can wait for them.</summary>
    public int Company { get; set; } = 1;

    // ---- what players ask for ----

    public void Handle(string playerId, IEnumerable<Command> commands)
    {
        foreach (var c in commands.OrderBy(c => c.N))
        {
            if (c.Table != Id || c.N <= _heard.GetValueOrDefault(playerId)) continue;
            _heard[playerId] = c.N;
            Version++; // so they know it was heard
            switch (c.Kind)
            {
                case "sit": Sit(playerId, c); break;
                case "leave": Leave(playerId); break;
                case "move": Act(playerId, c); break;
                case "say": Chat(playerId, c.To); break;
                case "round": BuyRound(playerId); break;
                case "add": AddChips(playerId, c.BuyIn); break;
                case "here": PayAgain(playerId, c.To); break;
                case "paid": _unpaid.RemoveAll(p => p.Id == playerId && p.N <= c.To); break;
            }
        }
    }

    /// <summary>For a player who left the game. What they asked for before that stays heard.</summary>
    public void Gone(string playerId) => Leave(playerId);

    private void Sit(string id, Command c)
    {
        if (!_open || _people.Any(p => p.Id == id && !p.Leaving) || _waiting.Any(w => w.Id == id)) return;
        if (_night is { Started: true } || TierOf(c) == NightTier && _nightDay == _day) return;
        _waiting.Add((id, c));
        Version++;
        if (_people.All(p => p.Bot || p.Leaving))
        {
            // they pick the stakes, but not for a hand that's still on the table
            if (_hand != null) { if (_hand.Over) _next = Math.Min(_next, _now + 2); return; }
            SetTier(TierOf(c));
        }
        if (_hand == null) MakeRoom();
        SeatWaiting();
        if (_hand == null) _next = Math.Max(_next, _now + 2);
    }

    private static int TierOf(Command c) => Math.Clamp(c.Tier, 0, Tiers.Length - 1);

    private void Leave(string id)
    {
        _waiting.RemoveAll(w => w.Id == id);
        if (_people.FirstOrDefault(p => p.Id == id) is not { } person) return;
        Version++;
        if (!Playing || _hand!.Seats.All(s => s.Seat != person.Seat)) 
        {
            bool waited = OutOfChips;
            _people.Remove(person);
            // the hand ended and they left before anyone was told, so it's a hand they walked out of
            if (person.Settled > _told) foreach (var list in new[] { _payments, _unpaid })
                for (int i = 0; i < list.Count; i++) if (list[i].N == person.Settled) list[i] = list[i] with { Left = true };
            if (_night != null) { if (AnyoneLeft) FindWinner(); else EndNight(); }
            if (waited) GoOn();
            return;
        }
        if (person.Leaving) return;
        person.Leaving = true;
        person.Last = "Left";
        // they pay for what they put in now, and get back what nobody called when the hand is over
        person.Charged = _night != null ? 0 : _hand.Seat(person.Seat).Total;
        if (person.Charged > 0) Owe(id, -person.Charged, true);
        int turn = _hand.ToAct;
        _hand.Leave(person.Seat);
        // the regulars play the rest out at once when nobody is there to see it
        while (!_hand.Over && _people.Where(p => !p.Bot).All(p => p.Leaving))
        {
            if (_hand.ToAct < 0) _hand.Deal();
            else if (_hand.ToCall(_hand.ToAct) == 0) _hand.Act(_hand.ToAct, Move.Check);
            else _hand.Act(_hand.ToAct, Move.Fold);
        }
        if (_hand.Over || turn != _hand.ToAct) NextStep();
        if (_night != null && !AnyoneLeft) EndNight();
    }

    private void Act(string id, Command c)
    {
        if (!Playing || c.Hand != _handNo || c.Turn != _turn) return;
        if (_people.FirstOrDefault(p => p.Id == id && !p.Leaving) is not { } person || person.Seat != _hand!.ToAct) return;
        if (Do(person, c.Move, c.To)) person.Missed = 0;
    }

    private Person? Sitting(string id) => _people.FirstOrDefault(p => p.Id == id && !p.Leaving);

    private void Chat(string id, int line)
    {
        if (Sitting(id) is { } person && line >= 0 && line < Talk.Quick.Length && _now >= person.SaidAt + 1) Say(person, Talk.Quick[line]);
    }

    /// <summary>Everyone gets a drink. The regulars play looser for a while.</summary>
    private void BuyRound(string id)
    {
        if (Sitting(id) is not { } person || _drinks > 0 || _people.All(p => !p.Bot)) return;
        _drinks = RoundLasts;
        _freshRound = true;
        Owe(id, -Tiers[_tier].Big * RoundCosts);
        Say(person, "This round's on me.");
        foreach (var bot in _people.Where(p => p.Bot)) Say(bot, Talk.Pick(Moment.Drinks, Used, _random));
    }

    private void AddChips(string id, int amount)
    {
        if (Sitting(id) is not { } person || amount <= 0 || _night != null) return;
        bool waited = OutOfChips;
        person.Adding = Math.Min(person.Adding + amount, Stake.MaxBuyIn);
        if (_hand == null) TakeAdded();
        if (waited) GoOn();
        Version++;
    }

    /// <summary>No need to wait any longer for someone who's out of chips.</summary>
    private void GoOn()
    {
        if (_hand is { Over: true } && !OutOfChips) _next = Math.Min(_next, _now + 2);
    }

    private void TakeAdded()
    {
        foreach (var p in _people.Where(p => p.Adding > 0))
        {
            p.Stack = Math.Max(p.Stack, Math.Min(p.Stack + p.Adding, Stake.MaxBuyIn));
            p.Adding = 0;
        }
    }

    /// <summary>The last thing everyone said.</summary>
    private List<string> Used => _people.Select(p => p.Says).ToList();

    private void Say(Person person, string? line)
    {
        if (line == null) return;
        person.Says = line;
        person.SaidNo = ++_said;
        person.SaidAt = _now;
        Version++;
    }

    private void Say(Person person, Moment? moment)
    {
        // one at a time, or it's a lot of noise
        if (moment is { } now && person.Bot && _people.All(p => _now >= p.SaidAt + 3)) Say(person, Talk.Pick(now, Used, _random));
    }

    private void Owe(string id, int amount, bool left = false)
    {
        var payment = new Payment(++_paid, id, amount, left);
        _payments.Add(payment);
        _unpaid.Add(payment);
        while (_payments.Count > 12) _payments.RemoveAt(0);
    }

    /// <summary>For someone who just joined: whatever they missed.</summary>
    /// <param name="seen">The newest payment they know of. Anything after it reaches them on its own.</param>
    private void PayAgain(string id, int seen)
    {
        foreach (var p in _unpaid.Where(p => p.Id == id && p.N <= seen).ToList())
        {
            _unpaid.Remove(p);
            Owe(id, p.Amount, p.Left);
        }
    }

    // ---- time ----

    public void Tick(double now, bool open, int day)
    {
        _now = now;
        if (open != _open) { _open = open; Version++; }
        if (day != _day) NewDay(day);

        if (_hand != null)
        {
            if (_now < _next) return;
            if (_hand.Over) { ClearHand(); return; }
            if (_hand.ToAct < 0) { Deal(); return; }
            var person = _people.First(p => p.Seat == _hand.ToAct);
            if (person.Bot)
            {
                var d = Bot.Decide(BotView.From(_hand, person.Seat, Stake.Big), _drinks > 0 ? person.Style!.Tipsy() : person.Style!, _random);
                bool raised = d.Move == Move.Raise;
                // most bluffs show, more after a drink, and now and then someone fidgets over a real hand
                person.Tell = raised && _random.NextDouble() < (!d.Bluff ? 0.08 : _drinks > 0 ? 0.85 : 0.65);
                if (Do(person, d.Move, d.RaiseTo))
                    Say(person, person.Last == "All in" ? Moment.AllIn : raised ? Moment.Raise : d.Move == Move.Fold ? Moment.Fold : null);
                else Do(person, _hand.ToCall(person.Seat) == 0 ? Move.Check : Move.Fold, 0);
                return;
            }
            bool away = ++person.Missed >= (_night != null ? 4 : 2); // it costs a lot more there
            Do(person, _hand.ToCall(person.Seat) == 0 ? Move.Check : Move.Fold, 0);
            if (away) Leave(person.Id);
            return;
        }

        if (_night is { Winner: not "" }) { if (_now >= _next) FinishNight(); return; }
        if (!_open && _night is not { Started: true })
        {
            if (_night != null) EndNight();
            if (_people.Count + _waiting.Count > 0) { _people.Clear(); _waiting.Clear(); Version++; }
            return;
        }
        FillSeats();
        if (!AnyHumans || _now < _next || _people.Count(p => p.Stack > 0) < 2) return;
        if (_night is { Started: false } night)
        {
            bool wait = _people.Count(p => !p.Bot) < Math.Min(Company, Players) && _now < night.Since + Night.Wait;
            if (wait != night.Waiting) { night.Waiting = wait; Version++; }
            if (wait) return;
            StartNight(night);
        }
        Start();
    }

    // ---- poker night ----

    private void StartNight(Night night)
    {
        night.Started = true;
        night.Pot = _people.Count * NightBuyIn;
        _nightDay = _day;
        _waiting.Clear();
        foreach (var p in _people.Where(p => !p.Bot)) Owe(p.Id, -NightBuyIn, true);
    }

    /// <summary>Whether only one is left. They get the pot at once, so it can't be lost by leaving.</summary>
    private void FindWinner()
    {
        if (_night is not { Started: true, Winner: "" } night) return;
        var alive = _people.Where(p => !p.Leaving && p.Stack > 0).ToList();
        if (alive.Count != 1) return;
        night.Winner = alive[0].Name;
        if (!alive[0].Bot) Owe(alive[0].Id, night.Pot, true);
        _next = _now + 12;
        Version++;
    }

    /// <summary>After everyone saw who won.</summary>
    private void FinishNight()
    {
        _hand = null;
        _people.Clear();
        EndNight();
        if (_open) FillSeats();
        _next = _now + 1;
    }

    private void EndNight()
    {
        _night = null;
        if (_hand == null) SetTier(0); // otherwise once the hand is off the table
        Version++;
    }

    /// <summary>For the test key: today's night can be played again.</summary>
    public void AllowNight()
    {
        _nightDay = int.MinValue;
        Version++;
    }

    private void NewDay(int day)
    {
        _day = day;
        _today = Enumerable.Range(0, Regulars.All.Length).OrderBy(_ => _random.Next()).Take((int)RegularsPerDay).ToArray();
        Array.Fill(_left, BuyInsPerDay);
        if (_hand == null && !AnyHumans) _people.RemoveAll(p => p.Bot);
        if (!AnyHumans) SoberUp();
        Version++;
    }

    private void SoberUp()
    {
        _drinks = 0;
        _freshRound = false;
    }

    // ---- between hands ----

    private void ClearHand()
    {
        if (_night is { Winner: not "" }) { FinishNight(); return; }
        _hand = null;
        _night?.Out.Clear();
        foreach (var p in _people) { p.Last = ""; p.Tell = false; }
        TakeAdded();
        _people.RemoveAll(p => p.Leaving || p.Stack <= 0 && (!p.Bot || _night != null));
        if (_night != null && !AnyHumans) EndNight();
        else if (_night == null && _tier == NightTier) SetTier(0);
        if (!AnyHumans && _waiting.Count > 0) SetTier(TierOf(_waiting[0].Command));
        Rebuy();
        if (!_open && _night is not { Started: true }) _people.Clear();
        MakeRoom();
        SeatWaiting();
        FillSeats();
        _next = _now + 1;
        Version++;
    }

    private void Rebuy()
    {
        if (_tier == NightTier) return;
        foreach (var bot in _people.Where(p => p.Bot && p.Stack < Stake.Big).ToList())
            if (!BuyIn(bot)) _people.Remove(bot);
    }

    /// <summary>Regulars give up their chairs until there is a chair for everyone, counting whoever is waiting.</summary>
    private void MakeRoom()
    {
        while (_people.Count + _waiting.Count > Players && _people.LastOrDefault(p => p.Bot) is { } bot)
        {
            GoHome(bot);
        }
    }

    /// <summary>What they still have goes home with them, for when they come back.</summary>
    private void GoHome(Person bot)
    {
        if (_tier != NightTier) _left[bot.Look] = Math.Min(BuyInsPerDay, _left[bot.Look] + Math.Clamp(bot.Stack / (100.0 * Stake.Big), 0, 1));
        _people.Remove(bot);
    }

    private void SeatWaiting()
    {
        foreach (var (id, c) in _waiting.ToList())
        {
            // someone else picked other stakes at the same moment, so they have to choose again
            if (TierOf(c) != _tier) { _waiting.RemoveAll(w => w.Id == id); continue; }
            if (_people.Any(p => p.Id == id)) continue; // still getting up from the last hand
            var free = FreeChairs();
            if (free.Count == 0) return;
            _waiting.RemoveAll(w => w.Id == id);
            _people.Add(new Person { Id = id, Name = c.Name.Length > 16 ? c.Name[..16] : c.Name, Seat = free[0], Stack = Math.Clamp(c.BuyIn, Stake.MinBuyIn, Stake.MaxBuyIn) });
        }
    }

    private void FillSeats()
    {
        if (_night is { Started: true }) return;
        bool came = false;
        while (_people.Count + _waiting.Count < Players)
        {
            int who = Array.FindIndex(_today, i => (_left[i] >= 1 || _tier == NightTier) && _people.All(p => p.Id != "regular" + i));
            if (who < 0) break;
            var free = FreeChairs();
            // spread out instead of filling the chairs in order
            var bot = new Person { Id = "regular" + _today[who], Name = Regulars.All[_today[who]].Name, Style = Regulars.All[_today[who]].Style, Look = _today[who], Seat = free[^1] };
            if (!BuyIn(bot)) break;
            _people.Add(bot);
            if (AnyHumans) Say(bot, Moment.Arrive);
            came = true;
        }
        if (came) Version++;
    }

    /// <summary>A chair with cards from the last hand in front of it isn't free yet.</summary>
    private List<int> FreeChairs() => Enumerable.Range(0, Chairs).Where(i => _people.All(p => p.Seat != i) && _hand?.Seats.Any(s => s.Seat == i) != true).ToList();

    private bool BuyIn(Person bot)
    {
        // a night's money is put aside for it
        if (_tier == NightTier) { bot.Stack = NightBuyIn; return true; }
        if (_left[bot.Look] < 1) return false;
        int amount = Stake.Big * _random.Next(60, 101);
        _left[bot.Look] -= 1 - (double)Math.Clamp(bot.Stack, 0, amount) / amount;
        bot.Stack = amount;
        return true;
    }

    private void SetTier(int tier)
    {
        if (tier == _tier) return;
        SoberUp();
        if (tier == NightTier || _tier == NightTier)
        {
            // other chips, so the regulars sit down again
            foreach (var bot in _people.Where(p => p.Bot).ToList()) GoHome(bot);
            _tier = tier;
            _night = tier == NightTier ? new Night(_now) : null;
            Version++;
            return;
        }
        double before = Stake.Big;
        _tier = tier;
        // what they lost at the old stakes stays lost: the same share of a buy-in at the new ones
        foreach (var bot in _people.Where(p => p.Bot).ToList())
            bot.Stack = (int)(bot.Stack / before * Stake.Big) / 5 * 5;
        Rebuy();
        Version++;
    }

    // ---- a hand ----

    private void Start()
    {
        if (_night != null) _night.Hands++;
        var players = _people.Where(p => p.Stack > 0).OrderBy(p => p.Seat).ToList();
        _button = players.FirstOrDefault(p => p.Seat > _button)?.Seat ?? players[0].Seat;
        _hand = new Hand(players.Select(p => (p.Seat, p.Stack)).ToList(), _button, Stake.Small, Stake.Big, Cards.Shuffle(_random));
        _names = players.ToDictionary(p => p.Seat, p => p.Name);
        _handNo++;
        _settled = false;
        foreach (var p in _people) { p.Last = ""; p.Tell = false; }
        if (_drinks > 0 && !_freshRound) _drinks--;
        _freshRound = false;
        players.First(p => p.Seat == _hand.SmallBlind).Last = "Small blind";
        players.First(p => p.Seat == _hand.BigBlind).Last = "Big blind";
        NextStep(1.5);
    }

    private bool Do(Person person, Move move, int to)
    {
        int seat = person.Seat, call = _hand!.ToCall(seat);
        bool first = _hand.CurrentBet == 0;
        if (!_hand.Act(seat, move, to)) return false;
        person.Last = move switch
        {
            Move.Fold => "Fold",
            _ when _hand.Seat(seat).Stack == 0 => "All in",
            Move.Check => "Check",
            Move.Call => $"Call ${call:N0}",
            _ => first ? $"Bet ${to:N0}" : $"Raise to ${to:N0}",
        };
        NextStep();
        return true;
    }

    private void Deal()
    {
        _hand!.Deal();
        foreach (var p in _people) p.Tell = false;
        if (!_hand.Over) foreach (var p in _people) if (_hand.Seats.Any(s => s.Seat == p.Seat && !s.Folded) && p.Last != "All in") p.Last = "";
        NextStep(0.6);
    }

    /// <summary>Someone has no chips left and hasn't bought more.</summary>
    private bool OutOfChips => _night == null && _people.Any(p => !p.Bot && !p.Leaving && p.Stack == 0 && p.Adding == 0);

    /// <summary>After anything happens: works out what comes next and when.</summary>
    private void NextStep(double extra = 0)
    {
        _turn++;
        Version++;
        if (_hand!.Over)
        {
            if (!_settled) Settle();
            _next = _now + (OutOfChips || _night is { Winner: not "" } ? 12 : _hand.Shown.Count > 0 ? 6 : 2.5);
        }
        else if (_hand.ToAct < 0) _next = _now + (RunOut ? 1.8 : 1);
        else if (_people.First(p => p.Seat == _hand.ToAct).Bot) _next = _now + extra + 0.5 + _random.NextDouble() * 0.9;
        else _next = _now + extra + TurnSeconds;
    }

    /// <summary>Everybody still in is all in, so the cards go face up while the rest is dealt.</summary>
    private bool RunOut => _hand is { Over: false, ToAct: < 0 } h && h.Seats.Count(s => !s.Folded && s.Stack > 0) <= 1 && h.Seats.Count(s => !s.Folded) > 1;

    private void Settle()
    {
        _settled = true;
        foreach (var s in _hand!.Seats)
        {
            var person = _people.First(p => p.Seat == s.Seat);
            int net = _hand.Net(s.Seat) + person.Charged;
            person.Stack = s.Stack;
            if (person.Bot || net == 0 || _night != null) continue;
            Owe(person.Id, net, person.Leaving);
            person.Settled = _paid;
        }
        bool big = _hand.Pot >= Stake.Big * 40;
        var winner = _people.First(p => p.Seat == _hand.Winners[0].Seat);
        var loser = _people.Where(p => p.Bot && p != winner && _hand.Shown.Contains(p.Seat)).OrderBy(p => _hand.Net(p.Seat)).FirstOrDefault();
        if (winner.Bot) Say(winner, big ? Moment.WinBig : Moment.Win);
        else if (loser != null) Say(loser, _night != null && loser.Stack == 0 ? Moment.Out : Moment.Lose);
        if (_night == null) return;
        foreach (var p in _people.Where(p => !p.Leaving && p.Stack == 0 && _hand.Seats.Any(s => s.Seat == p.Seat)))
        {
            p.Last = "Out";
            _night.Out.Add(p.Name);
        }
        FindWinner();
    }

    // ---- what players see ----

    public TableState State()
    {
        _told = _paid;
        var state = new TableState
        {
            Table = Id, Tier = _tier, Hand = _handNo, Turn = _turn, Button = _button,
            Phase = _hand == null ? AnyHumans ? Phase.Waiting : Phase.Idle : _hand.Over ? Phase.Result : Phase.Betting,
            Night = _night?.State(), NightDone = _nightDay == _day,
            Broke = _open && _night == null && _hand == null && RegularsLeft >= 0 && !_people.Any(p => p.Bot) && _today.All(i => _left[i] < 1),
            Payments = _payments.Union(_unpaid).OrderBy(p => p.N).ToList(), Drinks = _drinks, Heard = new(_heard),
        };
        if (_hand != null)
        {
            state.Board = _hand.Board.ToArray();
            state.Pot = _hand.Pot;
            state.ToAct = _hand.ToAct;
            state.CurrentBet = _hand.CurrentBet;
            state.Winners = _hand.Winners.Select(w => w with { Name = _names[w.Seat] }).ToList();
            if (_hand.ToAct >= 0)
            {
                state.ToCall = _hand.ToCall(_hand.ToAct);
                state.MinRaiseTo = Math.Min(_hand.MinRaiseTo, _hand.MaxRaiseTo(_hand.ToAct));
                state.MaxRaiseTo = _hand.MaxRaiseTo(_hand.ToAct);
                state.CanRaise = _hand.CanRaise(_hand.ToAct);
            }
        }
        foreach (var p in _people.OrderBy(p => p.Seat))
        {
            if (p.Leaving && !p.Bot) continue;
            var h = _hand?.Seats.FirstOrDefault(s => s.Seat == p.Seat);
            bool shown = h is { Folded: false } && (_hand!.Shown.Contains(p.Seat) || RunOut);
            state.Seats.Add(new SeatState
            {
                Seat = p.Seat, Id = p.Id, Name = p.Name, Bot = p.Bot, Look = p.Look, Last = p.Last, Tell = p.Tell, Says = p.Says, SaidNo = p.SaidNo, Adding = p.Adding,
                Stack = h?.Stack ?? p.Stack, Bet = h?.Bet ?? 0, Total = h?.Total ?? 0, InHand = h != null, Folded = h?.Folded ?? false, Shown = shown,
                Cards = h != null && (shown || !p.Bot) ? h.Cards : Array.Empty<int>(),
            });
        }
        return state;
    }

    /// <summary>For testing an empty table.</summary>
    public void BreakRegulars()
    {
        Array.Clear(_left, 0, _left.Length);
        foreach (var p in _people.Where(p => p.Bot)) p.Stack = 0;
        if (_hand == null) _people.RemoveAll(p => p.Bot);
        Version++;
    }
}
