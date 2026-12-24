namespace CardLab;

// The SIM feature export omits some name restrictions and name alternatives.
// Keep these plans separate from rules translated without loss.
internal static class LatePack
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    const string Shirahoshi="Shirahoshi";
    static readonly Instruction Weaken=new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000);
    static Instruction Rush(Filter filter,Aim aim=Aim.Ally)=>new(Operation.GrantRush,Aim:aim,Where:filter);
    static Ability At(Timing timing,EffectPlan plan,int attached=0)=>
        new(timing,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Instruction Deploy(Filter filter)=>new(Operation.Deploy,Where:filter with {Kind=CardKind.Character});

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP11-027"]=new(Modifiers:new(LeaderName:Shirahoshi,RushCharacter:true)),
        ["OP11-112"]=new(Keywords:Keyword.Blocker,Modifiers:new(LeaderName:Shirahoshi,EnemyTurnPower:4000)),
        ["OP12-007"]=new([
            At(Timing.Played,new([Rush(new(AnyTraits:["RogerPirates","FormerRogerPirates"],ExcludedName:"Shanks"))]))
        ]),
        ["OP12-029"]=new([
            At(Timing.Played,new([
                new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(Rested:false,MaxCost:2)),
                new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxOriginalCost:1))
            ]))
        ]),
        ["OP12-071"]=new([
            At(Timing.Played,new([new(Operation.Search,4,Where:new(Kind:CardKind.Event,OrName:"Sanji"))]))
        ]),
        ["OP13-021"]=new([
            At(Timing.Main,new([new(Operation.AttachRested,Where:new(Names:["Monkey.D.Luffy"])),Weaken])),
            At(Timing.Trigger,new([Weaken]))
        ]),
        ["OP14-025"]=new([
            At(Timing.Played,new([Deploy(new(MaxCost:6,AnyTraits:["EastBlue"]))],LeaderNames:["Kuro"]))
        ]),
        // Both the named card and the Vassals alternative must cost exactly 1.
        ["OP15-073"]=new([
            At(Timing.Played,new([Deploy(new(MinCost:1,MaxCost:1,
                Names:["Heavenly Warriors"],AnyTraits:["GodsPriests"]))]))
        ],Keyword.Blocker),
        ["OP15-111"]=new([
            At(Timing.Attack,new([Rush(new(Names:["Kalgara"]),Aim.OwnField)]),attached:1)
        ]),
        ["OP17-013"]=new([
            At(Timing.Played,new([Weaken with {Where=new(Rested:true),Value=6000}],LeaderNames:["Edward.Newgate"]))
        ],Modifiers:new(Discount:new(2,Enemy:new(MinPower:10000))))
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
