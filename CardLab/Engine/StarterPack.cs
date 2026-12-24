namespace CardLab;

// Printed metadata comes from CardLibrary. The actions below use the same
// timing, payments and target enumeration as the other reviewed packs.
internal static class StarterPack
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    static readonly Filter StrawHat=new(AnyTraits:["StrawHatCrew"]);
    static readonly Filter Supernovas=new(AnyTraits:["Supernovas"]);
    static readonly Instruction Boost=new(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000);
    static readonly Instruction Pistol=new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:6000));
    static readonly Instruction ReadySelf=new(Operation.Ready,Aim:Aim.Self);

    static Ability Run(Timing timing,Instruction first,params Instruction[] rest)=>
        new(timing,Operation.Sequence,1,Plan:new([first,..rest]));
    static Ability Attached(Timing timing,int count,Instruction step)=>
        Run(timing,step) with {MinAttached=count};
    static readonly Ability PlaySelf=Run(Timing.Trigger,new(Operation.PlaySelf));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST01-001"]=new([Run(Timing.Main,new(Operation.AttachRested))]),
        ["ST01-002"]=new([
            Attached(Timing.Attack,2,new(Operation.RestrictBlock,Where:new(MinPower:5000))),
            PlaySelf
        ]),
        ["ST01-004"]=new(Modifiers:new(RushAttached:2)),
        ["ST01-005"]=new([Attached(Timing.Attack,1,Boost with {NotSelf=true})]),
        // Brook gives both DON to a single target, never one to each of two.
        ["ST01-011"]=new([Run(Timing.Played,new(Operation.AttachRested,2))]),
        ["ST01-012"]=new(Keywords:Keyword.Rush,Modifiers:new(UnblockableAttached:2)),
        ["ST01-013"]=new(Modifiers:new(BothTurnPower:1000,MinAttached:1)),
        ["ST01-014"]=new([
            Run(Timing.Counter,new(Operation.CombatBoost,Aim:Aim.OwnField,Value:3000)),
            Run(Timing.Trigger,Boost)
        ]),
        ["ST01-015"]=new([Run(Timing.Main,Pistol),Run(Timing.Trigger,Pistol)]),
        ["ST01-016"]=new([
            Run(Timing.Main,new(Operation.Unblockable,Aim:Aim.OwnField,Where:StrawHat)),
            Run(Timing.Trigger,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:3,Blocker:true)))
        ]),
        ["ST01-017"]=new([Run(Timing.Main,new(Operation.RestSelf),Boost with {Where=StrawHat})]),

        ["ST02-001"]=new([
            Run(Timing.Main,new(Operation.DiscardCost,Pay:3),ReadySelf)
        ]),
        ["ST02-003"]=new(Modifiers:new(BothTurnPower:2000,MinAttached:1,MinCharacters:3)),
        ["ST02-005"]=new([
            Run(Timing.Played,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:3))),
            PlaySelf
        ]),
        ["ST02-007"]=new([
            Run(Timing.Main,new(Operation.RestSelf,Pay:1),new Instruction(Operation.Search,5,Where:Supernovas))
        ]),
        ["ST02-008"]=new([Attached(Timing.Attack,1,new(Operation.RestDon))]),
        ["ST02-010"]=new([
            new(Timing.AfterCharacterBattle,Operation.Sequence,1,MinAttached:1,Plan:new([ReadySelf],Once:true))
        ]),
        ["ST02-013"]=new([Attached(Timing.End,1,ReadySelf)],Keyword.Blocker),
        ["ST02-014"]=new(Modifiers:new(FriendlyPower:1000,
            FriendlyFilter:new(AnyTraits:["Supernovas","Navy"]),MinAttached:1,WhileRested:true)),
        ["ST02-017"]=new([
            Run(Timing.Main,new(Operation.Rest,Aim:Aim.EnemyUnit)),
            Run(Timing.Trigger,new(Operation.DeployPermanent,Where:Supernovas with {MaxCost=2}))
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
