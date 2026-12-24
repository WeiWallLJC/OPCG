namespace CardLab;

public static class AutoCatalogTests
{
    public static void Run()
    {
        static void Check(bool ok, string text)
        {
            if (!ok) throw new InvalidOperationException("AutoCatalog: " + text);
        }

        var lines = File.ReadLines(Program.Table).ToDictionary(line => line.Split('\t', 2)[0], StringComparer.Ordinal);
        var translated = new Dictionary<string, Card>(StringComparer.Ordinal);
        foreach (var (id, line) in lines)
        {
            var card = AutoCatalog.Parse(line);
            if (card == null) continue;
            Check(id == card.Id && line.Contains("\t@action\t", StringComparison.Ordinal), id);
            Check(card.Keywords != Keyword.None || card.Modifiers != null || card.Abilities is { Length: > 0 },
                id + " lost all effects");
            Check(AutoCatalog.Parse(line + "\ttarget.Unrecognized") == null, id + " lost predicate");
            Check(AutoCatalog.Parse(line + "\t@step\tdo.Unrecognized") == null, id + " lost final step");
            Check(AutoCatalog.Parse(line + "\t@action\twhen.Unrecognized\t@step\tdo.DrawCards=1") == null,
                id + " lost another action");
            translated.Add(id, card);
        }

        // Validate every translation, including cards not used by the fixture decks.
        var pool = translated.Values.ToList();
        var leader = new Card("TEST-AUTO", CardKind.Leader, ["Red","Green","Blue","Purple","Yellow","Black"],
            Power: 5000, Life: 5);
        pool.Add(leader);
        var ids = translated.Values.Take(13).SelectMany(c => Enumerable.Repeat(c.Id, 4)).Take(50).ToArray();
        Deck deck = new(leader.Id, ids);
        Rulebook.Validate(new([..pool], [deck, deck]));

        Instruction[] Steps(string id, Timing t) => translated[id].Abilities!.Single(a => a.When == t).Plan!.Steps;
        Check(translated["OP01-075"].Keywords == Keyword.Blocker, "legacy passive");
        Check(translated["OP01-034"].Abilities is [{ When: Timing.Attack, MinAttached: 2 }] &&
            Steps("OP01-034", Timing.Attack) is [{ Op: Operation.ReadyDon, Count: 1 }], "legacy DON gate");
        Check(Steps("OP02-052", Timing.Played) is [{ Op: Operation.Draw, Count: 2 }, { Op: Operation.Discard }],
            "legacy draw then discard");
        Check(Steps("OP01-056", Timing.Main) is [{ Op: Operation.KnockOut, Count: 2,
            Where: { Rested: true, MaxCost: 5 } }], "legacy KO predicates");
        Check(Steps("OP02-119", Timing.Trigger) is [{ Op: Operation.Draw, Count: 2 }, { Op: Operation.Discard }],
            "legacy event trigger");
        Check(Steps("OP07-046", Timing.Played) is [{ Op: Operation.Search, Count: 5,
            Where.AnyTraits: ["SevenWarlords"] }], "ordered top deck search");
        Check(Steps("ST30-017", Timing.Trigger) is [{ Op: Operation.Search, Count: 5,
            Where: { Kind: CardKind.Character, MinPower: 6000, MaxBasePower: 6000 } }], "trigger search");
        Check(Steps("OP17-022", Timing.Played) is [{ Op: Operation.ReadyDon, Count: 2 },
            { Op: Operation.Rest, All: true }] && translated["OP17-022"].Keywords == Keyword.Rush,
            "keyword and multi-step play");
        Check(Steps("EB03-029", Timing.Main) is [{ Op: Operation.PayDon, Count: 4 },
            { Op: Operation.Deploy, Where: { MaxCost: 6, AnyTraits.Length: 2 } }], "base and additional costs");
        Check(Steps("ST02-015", Timing.Counter) is [{ Op: Operation.CombatBoost, Value: 2000 },
            { Op: Operation.ReadyDon }], "counter plus ready");
        Check(translated["OP17-005"].Modifiers?.Discount is { Amount: 4, Enemy.MinPower: 10000 } &&
            translated["OP17-005"].Abilities is [{ Plan.MaxLeaderColors: 1 }], "conditional discount");
        Check(translated["OP17-009"].Modifiers?.EnemyTurnPower == 3000, "opponent turn continuous");
        Check(translated["OP17-072"].Abilities is [{ Plan.Once: true }] &&
            Steps("OP17-072", Timing.OpponentAttack) is [{ Op: Operation.DiscardCost }, { Op: Operation.CombatBoost }],
            "reaction with discard");
        Check(Steps("OP16-056", Timing.Main) is [{ Op: Operation.TrashSelf }, { Op: Operation.Draw, Count: 2 },
            { Op: Operation.NoAttack, Where.MaxCost: 9 }], "ordered self-cost");

        foreach (var lost in new[] { "EB01-005", "OP02-031", "OP01-016", "OP06-050", "OP01-090",
            "OP17-008", "OP11-115", "OP17-036", "OP16-017", "OP16-042" })
            Check(!translated.ContainsKey(lost), lost + " needs manual review");
        void Reject(string line) => Check(AutoCatalog.Parse(line) == null, "should reject: " + line);
        Reject("");
        Reject(lines["OP01-075"].Replace("basePower=", "basePower=-", StringComparison.Ordinal));
        Reject(lines["OP01-075"].Replace("when.Passive", "when.Passive\twhen.DonX=1", StringComparison.Ordinal));
        Reject(lines["OP17-022"].Replace("when.Passive", "when.Passive\t@step", StringComparison.Ordinal));
        Reject(lines["OP17-022"].Replace("target.TargetCount=2", "target.TargetCount=11", StringComparison.Ordinal));
        Reject(lines["OP17-022"].Replace("when.OnPlay", "when.OnPlay\twhen.OnAttack", StringComparison.Ordinal));
        Reject(lines["OP07-046"].Replace("do.TopDeckToDeckBottom", "do.TopDeckToDeckTop", StringComparison.Ordinal));
        Reject(lines["OP07-046"].Replace("do.StartTopDeck=5", "do.StartTopDeck=99999999999", StringComparison.Ordinal));
        Reject(lines["ST02-015"].Replace("do.DonTap=1", "do.DonTap=2", StringComparison.Ordinal));
        Reject(lines["OP01-034"] + "\tdo.ActivateDon=1");
        Reject(lines["OP01-034"] + "\t@action\twhen.OnAttack\t@step\tdo.DrawCards=1");
    }
}
