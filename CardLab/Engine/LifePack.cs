namespace CardLab;

// The reference list has 48 main-deck cards. These definitions describe its
// 14 printings only; deck composition and all printed data belong to the caller.
internal static class LifePack
{
    sealed record Entry(Ability[] Abilities, Continuous? Modifiers = null);

    const string StrawHat = "StrawHatCrew", Luffy = "Monkey.D.Luffy", Ace = "Portgas.D.Ace";
    static readonly Filter Brothers = new(Names: ["Sabo", Ace, Luffy]);
    static readonly Instruction Bond = Search(Brothers with { MaxCost = 5 });
    static readonly Instruction Draw = new(Operation.Draw);

    static Ability Run(Timing timing, params Instruction[] steps) =>
        new(timing, Operation.Sequence, 1, Plan: new(steps));
    static Ability Play(params Instruction[] steps) => Run(Timing.Played, steps);
    static Instruction Search(Filter filter) => new(Operation.Search, 5, Where: filter);
    static Instruction Counter(int amount, Filter? filter = null) =>
        new(Operation.CombatBoost, Aim: Aim.OwnField, Value: amount, Where: filter);

    static readonly Dictionary<string, Entry> Book = new(StringComparer.Ordinal)
    {
        ["ST13-001"] = new([
            Run(Timing.Main,
                new(Operation.LifeTopCost, Where: new(Kind: CardKind.Character, MinCost: 3, MinPower: 7000)),
                new(Operation.ThroughBuff, UntilOwnStart: true, Aim: Aim.Ally, Value: 2000)) with { MinAttached = 1 }
        ]),
        ["OP01-016"] = new([
            Play(Search(new(AnyTraits: [StrawHat], ExcludedName: "Nami")))
        ]),
        ["OP12-006"] = new([
            Play(Search(new(Names: [Luffy], OrEventColor: "Red")))
        ]),
        ["OP12-015"] = new([
            Play(new(Operation.Reveal, 2, Where: new(Kind: CardKind.Event)),
                new(Operation.Deploy, Where: new(Kind: CardKind.Character, Color: "Red", MaxBasePower: 3000)),
                new(Operation.AttachRested))
        ], new(BothTurnPower: 2000, MinTotalAttached: 2)),
        ["ST31-001"] = new([
            Play(Draw, new(Operation.Deploy, Where: new(Kind: CardKind.Character,
                MaxCost: 5, AnyTraits: [StrawHat], ExcludedName: "Sanji")))
        ], new(RushAttached: 2)),
        ["ST13-014"] = new([
            Run(Timing.Main, new(Operation.TrashSelf),
                new(Operation.PlayTopLife, Where: new(Kind: CardKind.Character, Names: [Luffy], MinCost: 5, MaxCost: 5)),
                new(Operation.LeaderBonus, Aim: Aim.Leader, Value: 2000, OptionalTarget: true))
        ]),
        // The current English official entry (series 569203) says "up to 1".
        // The older bundled image omits that option.
        ["EB03-053"] = new([
            Play(new(Operation.AttachRested, Where: new(Kind: CardKind.Leader)),
                new(Operation.OppTakeLife, MinOppLife: 3)),
            Run(Timing.KnockedOut, new(Operation.FlipLifeCost),
                new(Operation.Deploy, Where: new(Kind: CardKind.Character, MaxBasePower: 6000)))
        ]),
        ["OP15-119"] = new([
            Run(Timing.EnemyEventOrBlock, new Instruction(Operation.LifePower, Value: 1000))
        ], new(RushAtDon: 6)),
        ["PRB02-018"] = new([
            new(Timing.Played, Operation.Sequence, 1, Plan: new([
                new(Operation.FromEither, Where: Brothers with { Kind = CardKind.Character, MinCost = 2, MaxCost = 2 })
            ], AnyFaceUp: true))
        ]),
        ["OP04-016"] = new([
            Run(Timing.Counter, new(Operation.DiscardCost), Counter(3000)),
            Run(Timing.Trigger, new Instruction(Operation.ReducePower, Aim: Aim.EnemyField, Value: 3000))
        ]),
        ["OP12-018"] = new([
            Run(Timing.Counter, Counter(2000, new(Kind: CardKind.Character, OrName: "Silvers Rayleigh")),
                new(Operation.PayDon), new(Operation.ReducePower, Aim: Aim.EnemyField, All: true, Value: 1000))
        ]),
        ["ST30-016"] = new([
            Run(Timing.Counter, Counter(3000),
                new(Operation.Draw, RequireBothNames: [Ace, Luffy], BothBasePower: 6000))
        ]),
        ["ST13-019"] = new([Run(Timing.Main, Bond), Run(Timing.Trigger, Bond)]),
        ["ST31-005"] = new([
            Play(Search(new(AnyTraits: [StrawHat]))),
            Run(Timing.Main, new(Operation.RestSelf), new(Operation.AttachRested, Where: new(Names: [Luffy])))
        ])
    };

    public static string[] Ids => [..Book.Keys];

    public static Card Define(Card c) => Book.TryGetValue(c.Id, out var entry)
        ? c with { Abilities = entry.Abilities, Modifiers = entry.Modifiers }
        : c;
}
