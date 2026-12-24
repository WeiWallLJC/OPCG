using System.Security.Cryptography;
using System.Text;

namespace CardLab;

public static class Samples
{
    // Thirteen different main-deck cards. Twelve playsets plus two copies of
    // one card let tests exercise both the 50-card limit and set-size checks.
    private static Deck Pack(string leader, Card[] pool, string pair) =>
        new(leader, pool.SelectMany(card => Enumerable.Repeat(card.Id, card.Id == pair ? 2 : 4)).ToArray());

    public static Setup Blue(string tsvPath)
    {
        static Card Unit(string id, int cost, int power) =>
            new(id, CardKind.Character, ["Blue"], cost, power, 1000);
        static Card DrawOne(string id, int cost, int power) =>
            new(id, CardKind.Character, ["Blue"], cost, power,
                Abilities: [new(Timing.Played, Operation.Draw, 1)]);

        var first = new Card("OP02-049", CardKind.Leader, ["Blue"], Power: 5000, Life: 5,
            Abilities: [new(Timing.End, Operation.Draw, 2, MaxHand: 0)]);
        var second = new Card("P-047", CardKind.Leader, ["Blue"], Power: 5000, Life: 5,
            Abilities: [new(Timing.Attack, Operation.Draw, 1, MinAttached: 1, MaxHand: 3)]);
        Card[] pool =
        [
            Unit("OP01-065", 5, 7000), Unit("OP01-066", 4, 6000),
            Unit("OP01-076", 2, 4000), Unit("OP01-081", 3, 5000),
            Unit("OP02-053", 5, 7000), Unit("OP02-054", 4, 6000),
            Unit("OP02-055", 6, 8000), Unit("OP02-060", 1, 3000),
            Unit("OP03-046", 2, 4000), Unit("OP03-052", 1, 3000),
            Unit("OP05-044", 8, 10000), DrawOne("EB01-023", 4, 6000),
            DrawOne("OP07-044", 8, 10000)
        ];
        Card[] verified = [first, second, .. pool];

        // Bind the review to these rows only. A changed trigger, extra action
        // or even an unexpected new trait merits review before generating data.
        const string fingerprint = "E300CC696675E6C4127FF64641491180F13C12A3EAE936ABF98AB0E1290CB703";
        var ids = verified.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var lines = File.ReadLines(tsvPath).Where(s => ids.Contains(s.Split('\t', 2)[0])).Order(StringComparer.Ordinal);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        if (digest != fingerprint)
            throw new RuleException("review_changed", "蓝色示例牌组的 15 条原始定义有变化，需重新核对");
        return LocalCatalog.Build(tsvPath, Pack(first.Id, pool, "OP05-044"), Pack(second.Id, pool, "OP05-044"), verified);
    }

    // Entirely synthetic fixtures for mechanics tests. These IDs never map to
    // real cards, and the setup does not require a catalog file.
    public static Setup Demo()
    {
        static Card Unit(string id, int cost, int power, int counter, Keyword keywords = Keyword.None) =>
            new(id, CardKind.Character, ["Red"], cost, power, counter, Keywords: keywords);
        var first = new Card("NORTH", CardKind.Leader, ["Red"], Power: 5000, Life: 5);
        var second = new Card("SOUTH", CardKind.Leader, ["Red"], Power: 5000, Life: 5);
        Card[] pool =
        [
            Unit("SCOUT", 1, 2000, 2000),
            Unit("RANGER", 2, 4000, 1000),
            Unit("SAILOR", 3, 5000, 1000),
            Unit("VANGUARD", 6, 8000, 1000),
            Unit("SENTRY", 2, 2000, 1000, Keyword.Blocker),
            Unit("FALCON", 4, 5000, 0, Keyword.Rush),
            Unit("TWIN", 5, 6000, 0, Keyword.DoubleAttack),
            Unit("ECLIPSE", 5, 6000, 0, Keyword.Banish),
            new("GUIDE", CardKind.Character, ["Red"], 3, 4000,
                Abilities: [new(Timing.Played, Operation.Draw, 1)]),
            new("BEACON", CardKind.Character, ["Red"], 2, 3000, 1000,
                Abilities: [new(Timing.Trigger, Operation.Draw, 1)]),
            new("FORT", CardKind.Event, ["Red"], 1,
                Abilities: [new(Timing.Counter, Operation.CombatBoost, 4000, Aim.Defender)]),
            new("COVER", CardKind.Event, ["Red"], 1,
                Abilities: [new(Timing.Counter, Operation.CombatBoost, 3000, Aim.Defender)]),
            new("RALLY", CardKind.Event, ["Red"], 1,
                Abilities: [new(Timing.Main, Operation.TurnBoost, 2000, Aim.Ally)])
        ];
        var setup = new Setup([first, second, .. pool], [Pack(first.Id, pool, "FALCON"), Pack(second.Id, pool, "SENTRY")]);
        Rulebook.Validate(setup);
        return setup;
    }
}
