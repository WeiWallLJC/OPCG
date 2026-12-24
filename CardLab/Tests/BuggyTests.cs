using System.Text.Json;

namespace CardLab;

// Positions for the actual Buggy versus Ace pack. No synthetic card effects.
internal static class BuggyTests
{
    const string Captain = "OP16-041", Prisoner = "OP16-042", Ivan = "OP16-044",
        Crocodile = "OP16-045", Buggy = "OP16-048", Olive = "OP16-050", Daz = "OP16-054",
        Galdino = "OP16-056", Riot = "OP16-058", Ace = "OP16-001";

    static void Check(bool valid, string why)
    {
        if (!valid) throw new InvalidOperationException("Buggy: " + why);
    }

    sealed class Table
    {
        public readonly State S = new() { Turn = 11, Phase = "main" };
        readonly Referee referee;
        public Side Us => S.Sides[0];
        public Side Them => S.Sides[1];
        public Choice[] Moves => referee.Legal();

        public Table(Setup setup, int owner = 0)
        {
            S.Owner = S.Actor = owner;
            referee = new(setup.Cards.ToDictionary(c => c.Id), S);
            Us.Leader = new(1, Captain, 0);
            Them.Leader = new(2, Ace, 0);
            Us.Draw = [Ivan, Daz, Prisoner, Ivan, Daz, Prisoner];
            Them.Draw = ["OP16-004", "OP17-005", "OP16-017"];
            Us.Life = [Prisoner, Prisoner];
            Them.Life = ["OP16-004", "OP16-004"];
            Us.Bind(new(0));
            Them.Bind(new(1));
        }

        public Piece Add(string id, bool enemy = false)
        {
            var p = enemy ? Them : Us;
            var u = new Piece(S.Next++, id, 1) { Pool = p.Don };
            p.Board.Add(u);
            return u;
        }

        public void Fund(int count)
        {
            var don = Us.Don!;
            don.Move(S, 0, "deck", "active", don.Ids("deck").Take(count).ToArray());
        }

        public JsonElement View(int seat = 0) =>
            JsonSerializer.SerializeToElement(referee.Project(seat, 0, false, Moves), Wire.Json);
        public int Power(Piece unit) => View().GetProperty("me").GetProperty("board").EnumerateArray()
            .Single(u => u.GetProperty("uid").GetInt32() == unit.Uid).GetProperty("power").GetInt32();

        public void Do(string kind, Func<Choice, bool>? match = null)
        {
            var choices = Moves;
            var selected = choices.Where(a => a.Kind == kind && (match == null || match(a))).ToArray();
            Check(choices.Select(x => x.Key).Distinct().Count() == choices.Length, "duplicate legal action key");
            Check(selected.Length == 1, $"expected {kind} (seat {S.Actor}, {S.Phase}), got {string.Join(", ", choices.Select(a => a.Key))}");
            S.Events.Clear();
            var choice = selected.Single();
            referee.Apply(Referee.Specify(choice, choice.Don is { } d ? d.Eligible.TakeLast(d.Count).ToArray() : null));
            Us.Don!.Audit(0, Us);
            Them.Don!.Audit(1, Them);
        }
        public void Attach(Piece u) => Do("attach", a => a.Target == u.Uid);
        public void Play(string id) => Do("play", a => a.Hand == Us.Hand.IndexOf(id));
        public void Attack(Piece u) => Do("attack", a => a.Source == u.Uid && a.Target == Us.Leader.Uid);
        public void OnlyHand(string kind, params int[] expected) =>
            Check(Moves.Where(a => a.Kind == kind && a.Hand >= 0).Select(a => a.Hand).Distinct().Order()
                .SequenceEqual(expected.Order()), kind + " offered wrong cards");
        public void Main(int seat) => Check(S is { Phase: "main", Fight: null, Flow: null, Queue.Count: 0 }
            && S.Owner == seat && S.Actor == seat, "did not resume the correct main phase");
    }

    public static void Run(Setup setup)
    {
        Copies(setup);
        ReturnAndDeploy(setup);
        OliveDraw(setup);
        Sacrifice(setup);
        Replace(setup);
        GrantBlocker(setup);
        RiotMain(setup);
        RiotCounter(setup);
        HandThreshold(setup);
    }

    static void Copies(Setup setup)
    {
        Rulebook.Validate(setup);
        var first = setup.Decks[0];
        Check(first.Leader == Captain && setup.Decks[1].Leader == Ace, "deck order");
        Check(first.Cards.Count(id => id == Prisoner) == 22, "9 + 9 + 4 deck lines");
        Check(setup.Cards.Single(c => c.Id == Prisoner).CopyLimit == 50, "Prisoner exception");
        Setup With(string[] ids) => setup with { Decks = [first with { Cards = ids }, setup.Decks[1]] };
        Rulebook.Validate(With(Enumerable.Repeat(Prisoner, 50).ToArray()));
        var illegal = first.Cards.ToArray();
        illegal[Array.IndexOf(illegal, Prisoner)] = Ivan;
        try { Rulebook.Validate(With(illegal)); }
        catch (RuleException e) when (e.Code == "copies") { return; }
        throw new InvalidOperationException("Buggy: fifth non-Prisoner copy allowed");
    }

    static void ReturnAndDeploy(Setup setup)
    {
        var t = new Table(setup);
        var ivan = t.Add(Ivan);
        t.Fund(6);
        t.Attach(t.Us.Leader);
        t.Attach(ivan);
        t.Us.Hand = [Crocodile, Prisoner, Buggy];
        t.Play(Crocodile);
        Check(t.Moves.Count(a => a.Kind == "returnCost") == 2, "Crocodile can return itself or Ivankov");
        t.Do("returnCost", a => a.Target == ivan.Uid);
        Check(t.Us.Hand.SequenceEqual([Prisoner, Buggy, Ivan]) && !t.Us.Trash.Contains(Ivan)
            && t.Us.Rested == 5 && t.Us.Leader.Attached == 1, "returned card, attached DON and paid fees");
        var visible = t.View(1).GetProperty("other");
        Check(!visible.TryGetProperty("hand", out _) &&
            visible.GetProperty("shownHand").EnumerateArray().Single().GetString() == Ivan,
            "only returned card is public");
        t.OnlyHand("deploy", 2);
        t.Do("deploy", a => a.Hand == 2);
        Check(t.Us.Board.Any(u => u.Id == Ivan && u.Uid != ivan.Uid && u.Born == t.S.Turn)
            && t.Us.ShownHand is not { Count: > 0 }, "fresh Ivankov, known hand removed");
        t.OnlyHand("deploy", 0);
        t.Do("deploy", a => a.Hand == 0);
        Check(t.Us.Leader.Reacted && t.Us.Board.Count == 3 && t.Us.Hand.SequenceEqual([Buggy]),
            "return to hand also counts as leaving for Buggy");
        t.Main(0);
    }

    static void OliveDraw(Setup setup)
    {
        var t = new Table(setup);
        t.Fund(5);
        t.Us.Hand = [Olive];
        t.Play(Olive);
        t.Do("returnCost");
        t.Do("effect");
        Check(t.Us.Hand.SequenceEqual([Olive, Prisoner, Daz]), "Olive must draw twice before discarding");
        t.OnlyHand("discard", 0, 1, 2);
        t.Do("discard", a => a.Hand == 0);
        Check(t.Us.Trash.SequenceEqual([Olive]) && t.Us.ShownHand is not { Count: > 0 }, "self-return then discard");
        t.Main(0); // No DON on the leader, even though a Prisoner is now in hand.
    }

    static void Sacrifice(Setup setup)
    {
        var t = new Table(setup);
        t.Fund(1);
        t.Attach(t.Us.Leader);
        var first = t.Add(Galdino);
        var second = t.Add(Galdino);
        var small = t.Add("OP16-004", true);
        var big = t.Add("OP17-005", true);
        t.Do("activate", a => a.Source == first.Uid);
        t.Do("trashSelf");
        Check(t.S.Events.Any(e => e.Type == "trashed") && !t.S.Events.Any(e => e.Type == "ko"),
            "self-trash is not a KO");
        t.Do("effect");
        Check(!t.Moves.Any(a => a.Target == big.Uid), "10-cost unit should be ineligible");
        t.Do("select", a => a.Target == small.Uid);
        Check(t.Us.Hand.Count == 2 && t.Us.Trash.SequenceEqual([Galdino]), "Galdino resolution");
        t.Do("decline");
        Check(!t.Us.Leader.Reacted, "declining activation should preserve the once-per-turn use");
        t.Do("activate", a => a.Source == second.Uid);
        t.Do("trashSelf");
        t.Do("effect");
        t.Do("select", a => a.Targets is { Length: 0 });
        t.Do("deploy", a => a.Hand == 0);
        t.Main(0);
        t.Do("end");
        Check(!t.Moves.Any(a => a.Kind == "attack" && a.Source == small.Uid) &&
            t.Moves.Any(a => a.Kind == "attack" && a.Source == big.Uid), "attack restriction on selected unit only");
        t.Do("end");
        Check(small.NoAttackThrough == 0, "attack restriction did not expire");
    }

    static void Replace(Setup setup)
    {
        var t = new Table(setup);
        t.Fund(3);
        t.Attach(t.Us.Leader);
        for (int i = 0; i < 5; i++) t.Add(Prisoner);
        t.Us.Hand = [Ivan, Prisoner];
        t.Do("replace", a => a.Target == t.Us.Board[0].Uid && a.Hand == 0);
        Check(t.S.Events.Any(e => e.Type == "replaceOut") && t.Moves.Count(a => a.Kind == "deploy" && a.Hand == 0) == 5,
            "full-field replacement must allow a fresh selection");
        t.Do("deploy", a => a.Hand == 0 && a.Target == t.Us.Board[0].Uid);
        t.Main(0);
        Check(t.Us.Board.Count == 5 && t.Us.Trash.Count == 2 && t.Us.Leader.Reacted,
            "a second replacement cannot trigger the same once-per-turn ability again");
    }

    static void GrantBlocker(Setup setup)
    {
        var t = new Table(setup);
        t.Fund(5);
        t.Us.Hand = [Buggy, Ivan];
        t.Play(Buggy);
        t.Do("effect");
        t.OnlyHand("deploy", 1);
        t.Do("deploy", a => a.Hand == 1);
        var bug = t.Us.Board.Single(u => u.Id == Buggy);
        var prisoner = t.Us.Board.Single(u => u.Id == Prisoner);
        var enemy = t.Add("OP16-017", true);
        t.Do("end");
        t.Attack(t.Them.Leader);
        Check(t.Moves.All(a => a.Target < 0 || a.Target == prisoner.Uid), "only a Prisoner may gain Blocker");
        t.Do("select", a => a.Target == prisoner.Uid);
        Check(bug.Reacted && prisoner.Blocker && t.S.Phase == "block", "blocker before the block window");
        t.Do("block", a => a.Source == prisoner.Uid);
        t.Do("resolve");
        t.Attack(enemy);
        Check(t.S.Phase == "block", "same Buggy should not grant a second time");
        t.Do("pass");
        t.Do("resolve");
        t.Do("end");
        Check(!bug.Reacted && !prisoner.Blocker, "temporary Blocker and per-turn use expire");
        t.Main(0);
    }

    static void RiotMain(Setup setup)
    {
        var t = new Table(setup);
        var a = t.Add(Prisoner);
        var b = t.Add(Prisoner);
        var other = t.Add(Ivan);
        t.Us.Hand = [Riot];
        t.Fund(9);
        t.Attach(a);
        Check(!t.Moves.Any(m => m.Kind == "play"), "nine total DON cannot use Riot");
        t.Fund(1);
        t.Play(Riot);
        t.Do("effect");
        Check(t.Power(a) == 8000 && t.Power(b) == 7000 && t.Power(other) == 2000,
            "set base power for Prisoners only, keeping attached DON");
        t.Do("end");
        Check(t.Power(a) == 6000 && t.Power(b) == 6000, "base adjustment expires");
    }

    static void RiotCounter(Setup setup)
    {
        var t = new Table(setup, 1);
        var buggy = t.Add(Buggy);
        t.Add(Prisoner);
        t.Fund(1);
        t.Us.Hand = [Riot];
        t.Attack(t.Them.Leader);
        t.Do("decline");
        t.Do("pass");
        string kind = "counterEvent";
        if (t.Moves.Count(a => a.Kind == kind) == 1)
        {
            t.Do(kind);
            kind = "select";
        }
        Check(t.Moves.Where(a => a.Kind == kind && a.Target >= 0).Select(a => a.Target).Order()
            .SequenceEqual([t.Us.Leader.Uid, buggy.Uid]), "Riot targets the Buggy leader and character by name");
        t.Do(kind, a => a.Target == t.Us.Leader.Uid);
        Check(t.View().GetProperty("battle").GetProperty("defensePower").GetInt32() == 9000 &&
            t.Us.Rested == 1, "Riot counter must add exactly 4000 for one DON");
        t.Do("resolve");
        t.Main(1);
        Check(t.Us.Life.Count == 2 && t.Us.Leader.CombatPower == 0, "counter should expire after this battle");
    }

    static void HandThreshold(Setup setup)
    {
        var t = new Table(setup);
        t.Fund(5);
        t.Us.Hand = [Daz, Ivan, Olive, Crocodile, Riot];
        t.Play(Daz);
        t.Do("effect");
        var u = t.Us.Board.Single();
        Check(t.Power(u) == 2000, "five cards alone do not grant the power bonus");
        t.Attach(u);
        Check(t.Power(u) == 6000, "one DON and five cards grant Daz +3000 in addition to DON");
        t.Play(Ivan);
        Check(t.Power(u) == 3000, "Daz bonus expires immediately below five cards");
    }
}
