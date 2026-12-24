namespace CardLab;

// Deterministic partial positions assembled from the demo decks. Every test
// plays only actions advertised by the referee, including intermediate choices.
public static class ScenarioTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Scenario: " + message);
    }

    private sealed class Table
    {
        public readonly State S = new() { Turn = 3, Phase = "main" };
        public readonly Dictionary<string, Card> Cards;
        public readonly Referee R;
        public Side Us => S.Sides[0];
        public Side Them => S.Sides[1];
        public Table()
        {
            var setup = Samples.Demo();
            Cards = setup.Cards.ToDictionary(c => c.Id);
            for (int i = 0; i < 2; ++i)
            {
                S.Sides[i].Leader = new(i + 1, setup.Decks[i].Leader, 0);
                S.Sides[i].Draw.AddRange(setup.Decks[i].Cards);
            }
            R = new(Cards, S);
        }
        public static string Pull(Side p, string id)
        {
            Check(p.Draw.Remove(id), "fixture missing " + id);
            return id;
        }
        public Piece Unit(Side p, string id, bool rested = false, int don = 0)
        {
            var u = new Piece(S.Next++, Pull(p, id), 1) { Rested = rested, Attached = don };
            p.Board.Add(u);
            return u;
        }
        public Choice Play(string kind, int source = -1, int target = -1, int amount = -1)
        {
            var options = R.Legal().Where(m => m.Kind == kind && (source < 0 || source == m.Source)
                && (target < 0 || target == m.Target) && (amount < 0 || amount == m.Amount)).ToArray();
            Check(options.Length == 1, $"expected one {kind} in {S.Phase}, found {options.Length}");
            R.Apply(options[0]);
            return options[0];
        }
        public void HitLeader(Piece attacker)
        {
            Play("attack", attacker.Uid, Them.Leader.Uid);
            Play("pass");
            Play("resolve");
        }
    }

    public static void Run()
    {
        Defense();
        TargetsAndBlock();
        Replace();
        Life();
        Deploy();
        AttackInterrupt();
        DeckOut();
    }

    private static void AttackInterrupt()
    {
        var t = new Table();
        var from = t.Us.Leader;
        var to = t.Unit(t.Them, "SENTRY", rested: true);
        t.Cards[from.Id] = t.Cards[from.Id] with { Abilities = [new(Timing.Attack, Operation.KnockOut, 1, Aim.EnemyUnit)] };
        t.Cards[to.Id] = t.Cards[to.Id] with { Abilities = [new(Timing.KnockedOut, Operation.Draw, 1)] };
        t.Play("attack",from.Uid,to.Uid);
        t.Play("effect",from.Uid,to.Uid);
        Check(t.S.Actor == 1 && t.S.Phase == "effect" && t.S.Fight == null, "target left while KO pending");
        _ = t.R.Project(1,3,false,t.R.Legal());
        t.Play("effect");
        Check(t.Them.Hand.Count==1 && t.S.Phase=="main" && t.S.Actor==0, "resume after attack cancelled");
    }

    private static void DeckOut()
    {
        var t = new Table();
        t.Them.Draw.RemoveRange(1,t.Them.Draw.Count-1);
        t.Play("end");
        Check(t.S.Winner==0 && t.S.Reason=="deckOut" && t.R.Legal().Length==0,"empty deck ends game");
    }

    private static void Defense()
    {
        foreach (string route in new[] { "equal", "both", "event", "noDon" })
        {
            var t = new Table();
            var p = t.Them;
            p.Active = route == "noDon" ? 0 : 1;
            p.Life.Add(Table.Pull(p, "SAILOR"));
            foreach (var id in new[] { "RANGER", "SCOUT", "FORT" }) p.Hand.Add(Table.Pull(p, id));
            t.Us.Leader.Attached = 2;
            var attack = t.Play("attack", 1, 2);
            Check(attack.Amount == 7000 && t.Us.Leader.Rested && t.S.Actor == 1, "7000 attack and rest");
            t.Play("pass");
            Check(t.R.Legal().Count(c => c.Kind == "counterEvent") == p.Active, "event requires available DON");
            if (route == "event")
            {
                var choice = t.Play("counterEvent", target: 2, amount: 4000);
                Check(choice.Cost == 1 && p.Active == 0 && p.Rested == 1 && t.S.Fight?.Boost == 4000, "event cost and value");
                Check(p.Hand.SequenceEqual(new[] { "RANGER", "SCOUT" }), "event alone keeps both characters");
            }
            else
            {
                t.Play("counter", target: 2, amount: 2000);
                if (route == "both") t.Play("counter", target: 2, amount: 1000);
            }
            t.Play("resolve");
            if (route is "equal" or "noDon") t.Play("take");
            Check(p.Life.Count == (route is "both" or "event" ? 1 : 0), "ties hit, strictly higher guards");
            Check(t.S.Actor == 0 && t.S.Phase == "main" && t.S.Fight is null, "combat boost expires");
        }
    }

    private static void TargetsAndBlock()
    {
        var t = new Table();
        var p = t.Them;
        var exhausted = t.Unit(p, "SAILOR", rested: true);
        var guard = t.Unit(p, "SENTRY", don: 2);
        p.Hand.Add(Table.Pull(p, "SCOUT"));
        t.Cards["SENTRY"] = t.Cards["SENTRY"] with { Abilities = [new(Timing.KnockedOut, Operation.Draw, 1)] };
        var targets = t.R.Legal().Where(c => c.Kind == "attack").Select(c => c.Target).ToHashSet();
        Check(targets.SetEquals([p.Leader.Uid, exhausted.Uid]), "only leader and rested unit are targets");
        t.Play("attack", 1, exhausted.Uid);
        t.Play("block", guard.Uid);
        Check(guard.Rested && t.S.Fight?.To == guard.Uid, "block redirects attack");
        t.Play("counter", target: guard.Uid, amount: 2000);
        t.Play("resolve");
        Check(p.Board.SequenceEqual(new[] { exhausted }) && p.Trash.Contains("SENTRY"), "defender DON does not raise power");
        Check(p.Active == 0 && p.Rested == 2 && p.Total == 2, "KO returns attached DON rested");
        var next = p.Draw[^1];
        t.Play("effect");
        Check(p.Hand.Single() == next && t.S.Actor == 0 && t.S.Phase == "main", "KO draw and resume");
    }

    private static void Replace()
    {
        var t = new Table();
        var p = t.Us;
        t.Cards["SENTRY"] = t.Cards["SENTRY"] with { Abilities = [new(Timing.KnockedOut, Operation.Draw, 1)] };
        var old = t.Unit(p, "SENTRY", don: 1);
        foreach (var id in new[] { "SCOUT", "RANGER", "SAILOR", "VANGUARD" }) t.Unit(p, id);
        p.Hand.Add(Table.Pull(p, "BEACON"));
        p.Active = 2;
        Check(t.R.Legal().Count(c => c.Kind == "replace") == 5 && t.R.Legal().All(c => c.Kind != "play"), "full board");
        t.Play("replace", target: old.Uid);
        Check(p.Board.Count == 5 && p.Board.Any(x => x.Id == "BEACON") && p.Trash.Contains("SENTRY"), "replacement");
        Check(p.Rested == 3 && p.Hand.Count == 0 && t.S.Phase == "main" && t.S.Queue.Count == 0, "replacement is not KO");
    }

    private static void Life()
    {
        foreach (int life in new[] { 0, 1, 2 })
        {
            var t = new Table();
            var p = t.Them;
            for (int i = 0; i < life; i++) p.Life.Add(Table.Pull(p, "SCOUT"));
            t.HitLeader(t.Unit(t.Us, "TWIN"));
            for (int i = 0; i < life; i++)
            {
                Check(t.S.Phase == "trigger" && t.R.Legal().Single().Kind == "take", "one window per life even without trigger");
                t.Play("take");
            }
            Check(p.Life.Count == 0 && p.Hand.Count == life, "double attack stops at empty life");
            Check(t.S.Winner == (life == 0 ? 0 : -1), "double attack lethal only from zero life");
            if (life == 0) Check(t.R.Legal().Length == 0, "terminal has no moves");
        }
        foreach (var way in new[] { "trigger", "take", "banish" })
        {
            var t = new Table();
            var p = t.Them;
            p.Life.Add(Table.Pull(p, "RANGER"));
            p.Life.Add(Table.Pull(p, "BEACON"));
            var top = p.Draw[^1];
            t.HitLeader(way == "banish" ? t.Unit(t.Us, "ECLIPSE") : t.Us.Leader);
            if (way != "banish") t.Play(way);
            Check(p.Life.Single() == "RANGER" && t.S.Phase == "main", "life order and trigger resume");
            Check(p.Trash.Contains("BEACON") == (way != "take"), "banish skips trigger");
            Check(way == "banish" ? p.Hand.Count == 0 : p.Hand.Single() == (way == "trigger" ? top : "BEACON"),
                "trigger draw vs take");
        }
    }

    private static void Deploy()
    {
        foreach (var id in new[] { "FALCON", "GUIDE" })
        {
            var t = new Table();
            t.Us.Hand.Add(Table.Pull(t.Us, id));
            t.Us.Active = t.Cards[id].Cost;
            var top = t.Us.Draw[^1];
            t.Play("play");
            if (id == "GUIDE")
            {
                t.Play("effect");
                Check(t.Us.Hand.Single() == top, "on play draw");
            }
            var unit = t.Us.Board.Single();
            Check(t.R.Legal().Any(x => x.Kind == "attack" && x.Source == unit.Uid) == (id == "FALCON"), "rush vs summoning turn");
        }
    }
}
