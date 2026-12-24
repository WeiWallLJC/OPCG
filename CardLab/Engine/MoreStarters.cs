namespace CardLab;

// ST06–ST09. Costs use the same field-cost calculation for both individual
// and simultaneous K.O.s, including characters whose printed cost is higher.
internal static class MoreStarters
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    static Ability Plan(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Run(Timing when,Instruction first,params Instruction[] rest)=>Plan(when,new([first,..rest]));
    static Ability Attack1(Instruction first,params Instruction[] rest)=>Run(Timing.Attack,first,rest) with {MinAttached=1};
    static Ability Play(Instruction first,params Instruction[] rest)=>Run(Timing.Played,first,rest);
    static Instruction KO(int max)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:max));
    static Instruction Lower(int amount)=>new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:amount);
    static Instruction Counter(int amount)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:amount);

    static readonly Instruction RestSelf=new(Operation.RestSelf);
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Instruction Discard=new(Operation.DiscardCost);
    static readonly Instruction TakeLife=new(Operation.TakeLifeCost);
    static readonly Ability PlaySelf=Run(Timing.Trigger,new(Operation.PlaySelf));
    static readonly Entry TriggerBlocker=new([PlaySelf],Keyword.Blocker);
    static Entry Homie(Operation keyword)=>new([
        Run(Timing.Main,RestSelf,new Instruction(keyword,Aim:Aim.OwnField,Where:new(Names:["Charlotte Linlin"]))),
        PlaySelf
    ]);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST06-001"]=new([Plan(Timing.Main,new([Discard with {Pay=3},KO(0)],Once:true))]),
        ["ST06-002"]=new([Play(Discard,KO(0))]),
        ["ST06-004"]=new(Modifiers:new(EffectKOImmune:true,DoubleAtZeroCost:true,MinAttached:1)),
        ["ST06-005"]=new([Run(Timing.Attack,Lower(4))]),
        ["ST06-006"]=new([Run(Timing.Main,RestSelf,Lower(2))]),
        ["ST06-008"]=new([Play(Lower(4))]),
        ["ST06-010"]=new([Play(Lower(3))]),
        ["ST06-012"]=new([Run(Timing.Main,Discard with {RestSource=true},KO(4))]),
        ["ST06-016"]=new([
            Run(Timing.Counter,Counter(2000)),
            Run(Timing.Trigger,Draw,new Instruction(Operation.ProtectBoardKO))
        ]),
        ["ST06-017"]=new([
            Play(Lower(1)),
            Plan(Timing.Main,new([RestSelf,Lower(1)],RequiresLeaderTrait:"Navy"))
        ]),

        ["ST07-007"]=TriggerBlocker,
        ["ST07-011"]=Homie(Operation.GrantBanish),
        ["ST07-013"]=Homie(Operation.GrantDoubleAttack),

        ["ST08-002"]=new([Run(Timing.Main,RestSelf,Lower(2))],Modifiers:new(ImmuneVsLeader:true)),
        ["ST08-004"]=new([Run(Timing.Main,RestSelf,KO(2))]),
        ["ST08-005"]=new([Play(Discard,KO(1) with {Aim=Aim.BothCharacters,All=true})]),
        ["ST08-006"]=new([Play(Lower(4))],Keyword.Blocker),
        ["ST08-007"]=TriggerBlocker,
        ["ST08-008"]=new([Play(Lower(2))]),
        ["ST08-009"]=new([Plan(Timing.Played,new([Draw],AnyZeroCost:true))]),
        ["ST08-014"]=new([
            Run(Timing.Main,TakeLife with {TopOnly=true},Lower(7)),
            Run(Timing.Trigger,new(Operation.Recover,Where:new(Kind:CardKind.Character,Color:"Black",MaxCost:2)))
        ]),

        ["ST09-001"]=new(Modifiers:new(EnemyTurnPower:1000,MinAttached:1,MaxLife:2)),
        ["ST09-004"]=new(Modifiers:new(BattleImmuneAtDon:0,MinAttached:1,MaxLife:2)),
        ["ST09-007"]=new([
            Run(Timing.Blocked,TakeLife,new Instruction(Operation.CombatBoost,Aim:Aim.Self,Value:4000))
        ],Keyword.Blocker),
        ["ST09-008"]=new([
            Attack1(TakeLife,new Instruction(Operation.Deploy,
                Where:new(Kind:CardKind.Character,Color:"Yellow",AnyTraits:["LandOfWano"],MaxCost:4)))
        ]),
        ["ST09-012"]=new([
            Run(Timing.Attack,TakeLife,new Instruction(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.Self,Value:2000))
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
