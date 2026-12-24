using System.Text.Json;

namespace CardLab;

// Use the same reviewed cards as the Sabo vs Shanks table, with short fixed
// positions. A temporary reveal and a permanent face-up Life card are different.
internal static class LifeTests
{
    const string Leader = "ST13-001", Nami = "OP01-016", Shakuyaku = "OP12-006",
        RedLuffy = "OP12-015", Sanji = "ST31-001", Child = "ST13-014", YellowNami = "EB03-053",
        RushLuffy = "OP15-119", Ace = "PRB02-018", Haki = "OP12-018", Bond = "ST13-019",
        Shanks = "OP17-020", Blocker = "OP17-028", Counter = "OP17-036";

    static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Sabo: " + name);
    }

    sealed class Position
    {
        public readonly State State = new() { Turn = 11, Phase = "main" };
        readonly Referee referee;
        public Side Us => State.Sides[0];
        public Side Them => State.Sides[1];
        public Choice[] Moves => referee.Legal();
        public Position(Setup setup, int owner = 0)
        {
            referee = new(setup.Cards.ToDictionary(c => c.Id), State);
            State.Actor = State.Owner = owner;
            Us.Leader = new(1, Leader, 0);
            Them.Leader = new(2, Shanks, 0);
            Us.Draw = [Sanji, Child, Nami, YellowNami, RedLuffy, Bond];
            Them.Draw = [Blocker, "OP17-031", "OP17-022"];
            Us.Life = [Shakuyaku, RedLuffy];
            Them.Life = [Blocker, "OP17-031", "OP17-022"];
            Us.Bind(new(0));
            Them.Bind(new(1));
        }
        public Piece Add(string id, bool enemy = false)
        {
            var p = enemy ? Them : Us;
            var u = new Piece(State.Next++, id, 1) { Pool = p.Don };
            p.Board.Add(u);
            return u;
        }
        public void Fund(int count, int seat = 0)
        {
            var pool = State.Sides[seat].Don!;
            pool.Move(State, seat, "deck", "active", pool.Ids("deck").Take(count).ToArray());
        }
        public void Do(string kind, Func<Choice, bool>? filter = null)
        {
            var moves = Moves;
            Check(moves.Select(m => m.Key).Distinct().Count() == moves.Length, "duplicate key");
            var chosen = moves.Where(m => m.Kind == kind && (filter == null || filter(m))).ToArray();
            Check(chosen.Length == 1, $"expected {kind} in {State.Phase}, seat {State.Actor}, saw {string.Join(", ", moves.Select(m => m.Key))}");
            var a = chosen.Single();
            State.Events.Clear();
            referee.Apply(Referee.Specify(a, a.Don is { } d ? d.Eligible.TakeLast(d.Count).ToArray() : null));
            Us.Don!.Audit(0, Us);
            Them.Don!.Audit(1, Them);
            foreach (var p in State.Sides)
            {
                Check(p.FaceUp == null || p.FaceUp.All(i => i >= 0 && i < p.Life.Count), "stale face-up index");
                Check(p.KnownLife == null || p.KnownLife.All(i => i >= 0 && i < p.Life.Count), "stale known Life index");
            }
        }
        public JsonElement View(int seat) => JsonSerializer.SerializeToElement(referee.Project(seat, 0, false, Moves), Wire.Json);
        public int Power(Piece unit) => View(0).GetProperty("me").GetProperty("board").EnumerateArray()
            .Single(u => u.GetProperty("uid").GetInt32() == unit.Uid).GetProperty("power").GetInt32();
        public void Play(string card) => Do("play", a => a.Hand == Us.Hand.IndexOf(card));
        public void Attach(Piece target) => Do("attach", a => a.Target == target.Uid);
        public void Attack(Piece from, Piece to) => Do("attack", a => a.Source == from.Uid && a.Target == to.Uid);
        public void Activate(Piece u) => Do("activate", a => a.Source == u.Uid);
        public void Main(int seat) => Check(State.Owner == seat && State.Actor == seat && State.Phase == "main" &&
            State.Queue.Count == 0 && State.Flow == null && State.Fight == null, "failed to return to main");
    }

    public static void Run(Setup setup)
    {
        Check(LifePack.Ids.All(id => setup.Cards.Any(c => c.Id == id)), "missing definitions");
        PutFaceUp(setup);
        ConditionalCost(setup);
        PlayFromLife(setup);
        NamiOnPlay(setup);
        NamiOnKO(setup);
        AceFromEither(setup);
        Reaction(setup);
        CounterPayment(setup);
        Damage(setup);
    }

    static void PutFaceUp(Setup setup)
    {
        var t = new Position(setup);
        var luffy = t.Add(RushLuffy);
        var ally = t.Add(YellowNami);
        var cheap = t.Add(Nami);
        cheap.TurnPower = 5000;
        t.Fund(2);
        Check(t.Moves.All(m => m.Kind != "activate" || m.Source != 1), "Sabo needs an attached DON");
        t.Attach(t.Us.Leader);
        t.Attach(luffy);
        t.Activate(t.Us.Leader);
        Check(t.Moves.Single(a => a.Kind == "lifeTopCost").Target == luffy.Uid, "both cost and current power gates");
        t.Do("lifeTopCost");
        Check(t.Us.Life.SequenceEqual([Shakuyaku, RedLuffy, RushLuffy]) && t.Us.FaceUp is [2] &&
            !t.Us.Board.Contains(luffy) && t.Us.Trash.Count == 0 && t.Us.Rested == 1, "move to top without KO");
        t.Do("select", a => a.Target == ally.Uid);
        var visible = t.View(1).GetProperty("cards");
        Check(visible.TryGetProperty(RushLuffy, out _) && !visible.TryGetProperty(Shakuyaku, out _),
            "observer sees the face-up Life card only");
        Check(t.Power(ally) == 8000 && !t.Moves.Any(a => a.Kind == "activate" && a.Source == 1),
            "once per turn and +2000");
        t.Do("end");
        Check(t.Power(ally) == 8000, "buff persists into opponent turn");
        t.Do("end");
        Check(t.Power(ally) == 6000, "buff expires before own next main phase");
    }

    static void ConditionalCost(Setup setup)
    {
        var t = new Position(setup);
        var luffy = t.Add(RedLuffy);
        t.Us.Life.Clear();
        t.Fund(2);
        t.Attach(t.Us.Leader);
        Check(t.Power(luffy) == 4000, "one attached DON does not enable the aura");
        t.Attach(luffy);
        Check(t.Power(luffy) == 7000, "two attached DON split between leader and character");
        t.Activate(t.Us.Leader);
        t.Do("decline");
        Check(!t.Us.Leader.Used && t.Us.Board.Contains(luffy), "declining a cost preserves the activation");
        t.Activate(t.Us.Leader);
        t.Do("lifeTopCost");
        t.Do("select", a => a.Target < 0);
        Check(t.Us.Life.SequenceEqual([RedLuffy]) && t.Us.FaceUp is [0] &&
            t.Us.Board.Count == 0 && t.Us.Leader.Used, "zero Life and no remaining ally are legal");
        t.Main(0);
    }

    static void PlayFromLife(Setup setup)
    {
        foreach (var (id, play) in new[] { (RushLuffy, true), (RushLuffy, false), (RedLuffy, false), (YellowNami, false) })
        {
            var t = new Position(setup);
            var child = t.Add(Child);
            t.Us.Life[^1] = id;
            if (play) t.Us.FaceUp = [0, 1];
            t.Activate(child);
            t.Do("trashSelf");
            Check(t.Us.Trash.SequenceEqual([Child]) && t.State.Events.Any(e => e.Type == "showLife" && e.Card == id),
                "pay first, then reveal");
            Check(t.Moves.Any(a => a.Kind == "playLife") == (id == RushLuffy), "cost-five Luffy only");
            if (play)
            {
                t.Do("playLife");
                Check(t.Us.Life.SequenceEqual([Shakuyaku]) && t.Us.FaceUp is [0] &&
                    t.Us.Board.Single().Id == RushLuffy && t.Moves.Any(a => a.Kind == "decline"),
                    "remove exactly the top card, leader boost remains optional");
                t.Do("effect");
                Check(t.Us.Leader.ThroughPower == 2000, "leader bonus after successful play");
            }
            else
            {
                t.Do("decline");
                Check(t.Us.Leader.ThroughPower == 0 && t.Us.Life[^1] == id && t.Us.FaceUp == null,
                    "revealing is not flipping and no deployment means no leader bonus");
            }
            t.Main(0);
        }
    }

    static void NamiOnPlay(Setup setup)
    {
        foreach (int life in new[] { 2, 3 })
        {
            var t = new Position(setup);
            t.Them.Life = t.Them.Life.Take(life).ToList();
            var top = t.Them.Life[^1];
            t.Fund(5);
            t.Us.Hand = [YellowNami];
            t.Play(YellowNami);
            Check(t.Moves.Single(a => a.Kind == "attachRested" && a.Target >= 0).Target == t.Us.Leader.Uid,
                "Nami attaches rested DON only to the leader");
            t.Do("attachRested", a => a.Target == t.Us.Leader.Uid);
            Check(t.Moves.Any(a => a.Kind == "oppTake" && a.Target < 0) == (life >= 3)
                && t.Moves.Any(a => a.Kind == "oppTake" && a.Target == 0), "optional Life loss threshold");
            t.Do("oppTake", a => life >= 3 ? a.Target < 0 : a.Target == 0);
            Check(t.Them.Life.Count == 2 && (life < 3 ? t.Them.Hand.Count == 0 : t.Them.Hand.SequenceEqual([top])),
                "Life is put into its owner's hand, not taken as damage");
            Check(!t.View(0).GetProperty("cards").TryGetProperty(top, out _), "unseen enemy Life remains private");
            t.Main(0);
        }
    }

    static void NamiOnKO(Setup setup)
    {
        foreach (bool alreadyUp in new[] { false, true })
        {
            var t = new Position(setup, 1);
            var nami = t.Add(YellowNami);
            nami.Rested = true;
            if (alreadyUp) t.Us.FaceUp = [1];
            t.Us.Hand = [Child, RushLuffy, Bond, YellowNami];
            t.Fund(1, 1);
            t.Attach(t.Them.Leader);
            t.Attack(t.Them.Leader, nami);
            t.Do("pass");
            t.Do("resolve");
            Check(t.Moves.Any(m => m.Kind == "showLife") == !alreadyUp, "top Life may be flipped only once");
            if (alreadyUp) t.Do("decline");
            else
            {
                t.Do("showLife");
                Check(t.Us.FaceUp is [1] && t.Moves.Where(a => a.Kind == "deploy" && a.Hand >= 0)
                    .Select(a => a.Hand).Order().SequenceEqual([0, 3]), "KO reward filters type and power");
                t.Do("deploy", a => a.Hand == 0);
                Check(t.Us.Board.Single().Id == Child && t.Us.Trash.Contains(YellowNami), "KO free play");
            }
            t.Main(1);
        }
    }

    static void AceFromEither(Setup setup)
    {
        foreach (var zone in new[] { "deploy", "fromTrash", "opponentOnly" })
        {
            var t = new Position(setup);
            if (zone == "opponentOnly") t.Them.FaceUp = [0];
            else t.Us.FaceUp = [0];
            t.Us.Hand = [Ace, Child, RedLuffy];
            t.Us.Trash = [RushLuffy, Child];
            t.Fund(5);
            t.Play(Ace);
            if (zone == "opponentOnly")
            {
                Check(!t.Moves.Any(a => a.Kind is "deploy" or "fromTrash"), "only friendly face-up Life enables Ace");
                if (t.Moves.Any(a => a.Kind == "unmet")) t.Do("unmet");
            }
            else
            {
                Check(t.Moves.Single(a => a.Kind == "deploy").Hand == 0 &&
                    t.Moves.Single(a => a.Kind == "fromTrash" && a.Amount != 0).Amount == 2, "exact-cost choices by zone");
                t.Do(zone, a => zone == "deploy" ? a.Hand == 0 : a.Amount == 2);
                Check(t.Us.Board.Last().Id == Child && t.Us.Hand.Contains(Child) == (zone == "fromTrash") &&
                    t.Us.Trash.Contains(Child) == (zone == "deploy"), "played from selected zone only");
            }
            t.Main(0);
        }
    }

    static void Reaction(Setup setup)
    {
        var t = new Position(setup);
        var blocker = t.Add(Blocker, true);
        t.Fund(5);
        t.Fund(1, 1);
        t.Us.Hand = [RushLuffy];
        t.Them.Hand = [Counter];
        t.Play(RushLuffy);
        var attacker = t.Us.Board.Single();
        Check(!t.Moves.Any(a => a.Kind == "attack" && a.Source == attacker.Uid), "five DON is not enough for Rush");
        t.Fund(1);
        t.Attack(attacker, t.Them.Leader);
        t.Do("block", a => a.Source == blocker.Uid);
        t.Do("showLife");
        Check(t.Power(attacker) == 11000 && t.Us.FaceUp == null && t.Us.Life.Count == 2,
            "block reaction reveals a four-cost card without flipping or removing it");
        t.Do("counterEvent", a => a.Target == t.Them.Leader.Uid);
        t.Do("showLife");
        Check(t.Power(attacker) == 15000 && t.Us.KnownLife is [1], "event reaction stacks during the same turn");
        t.Do("resolve");
        t.Do("end");
        Check(t.Power(attacker) == 7000, "temporary power resets");
    }

    static void CounterPayment(Setup setup)
    {
        var t = new Position(setup, 1);
        var unit = t.Add(Sanji);
        var enemy = t.Add(Blocker, true);
        t.Us.Hand = [Haki];
        t.Fund(1);
        t.Attack(t.Them.Leader, t.Us.Leader);
        t.Do("pass");
        t.Do("counterEvent");
        Check(t.Moves.All(a => a.Target != t.Us.Leader.Uid), "Sabo is not Silvers Rayleigh");
        t.Do("select", a => a.Target == unit.Uid);
        t.Do("pay");
        t.Do("select");
        Check(t.Them.Leader.TurnPower == -1000 && enemy.TurnPower == -1000 && t.Us.Rested == 1,
            "counter payment reduces entire enemy field");
        t.Do("resolve");
        t.Main(1);
    }

    static void Damage(Setup setup)
    {
        foreach (var mode in new[] { "faceUp", "revealed", "hidden", "trigger" })
        {
            var t = new Position(setup, 1);
            bool known = mode != "hidden";
            if (mode is "faceUp" or "trigger") t.Us.FaceUp = [1];
            if (mode is "revealed" or "trigger") t.Us.KnownLife = [1];
            string id = mode == "trigger" ? Bond : RedLuffy;
            t.Us.Life[^1] = id;
            var before = t.View(1).GetProperty("other").GetProperty("knownLife");
            Check(before.GetArrayLength() == (known ? 1 : 0) && (!known ||
                before[0].GetProperty("id").GetString() == id && before[0].GetProperty("position").GetInt32() == 1 &&
                before[0].GetProperty("faceUp").GetBoolean() == (mode != "revealed")), "public Life positions");
            t.Attack(t.Them.Leader, t.Us.Leader);
            t.Do("pass");
            t.Do("resolve");
            var waiting = t.View(1).GetProperty("other");
            Check(waiting.GetProperty("knownLife").GetArrayLength() == 0 &&
                (waiting.TryGetProperty("viewed", out var card) && card.GetString() == id) == known,
                "only a previously public card is visible during trigger choice");
            if (mode == "trigger")
            {
                t.Do("trigger");
                Check(t.Us.ShownHand == null && t.Us.Hand.Count == 0 && t.Us.Trash.SequenceEqual([id]),
                    "triggered Life card is not a shown hand card");
                continue;
            }
            t.Do("take");
            Check(t.Us.Life.Count == 1 && t.Us.FaceUp == null && t.Us.KnownLife == null &&
                t.Us.Hand.SequenceEqual([id]), "damage removes face-up and knowledge indices");
            Check(known ? t.Us.ShownHand is [RedLuffy] : t.Us.ShownHand == null,
                "only publicly known Life remains known in hand");
            var after = t.View(1);
            var other = after.GetProperty("other");
            Check((other.TryGetProperty("shownHand", out var shown) && shown[0].GetString() == id) == known &&
                after.GetProperty("cards").TryGetProperty(id, out _) == known,
                "known hand survives the move without leaking hidden Life");
            t.Main(1);
        }
    }
}
