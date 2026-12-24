namespace CardLab;

// Definitions for starter cards whose complete actions already exist in the
// referee. In particular, payment gates and later target checks are distinct.
internal static class StarterTen
{
    sealed record Entry(Ability[] Abilities,Keyword Keywords=Keyword.None);

    static readonly Instruction Draw=new(Operation.Draw),Discard=new(Operation.Discard),
        RestSelf=new(Operation.RestSelf),Rush=new(Operation.GrantRush,Aim:Aim.Self),
        SelfPower=new(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.Self,Value:2000),
        Guard=new(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000),
        AddDon=new(Operation.AddDon),ReturnDon=new(Operation.ReturnDonCost);
    static readonly Filter LargeAlly=new(Kind:CardKind.Character,MinCost:8);

    static Ability Plan(Timing timing,EffectPlan plan,int attached=0)=>
        new(timing,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Ability Run(Timing timing,params Instruction[] steps)=>Plan(timing,new(steps));
    static Ability[] PlayAndAttack(EffectPlan plan)=>[Plan(Timing.Played,plan),Plan(Timing.Attack,plan)];
    static Instruction Rest(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction KnockOut(int power)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:power));
    static Instruction LeaderPower(int amount)=>
        new(Operation.LeaderBonus,Aim:Aim.Leader,Value:amount,OptionalTarget:true);
    static EffectPlan WithLargeAlly(Instruction step)=>new([step],BoardFilter:LargeAlly,MinBoard:1);

    // As with ST13-014, declining the life play ends the effect before the bonus.
    static Entry Brother(string name)=>new([Run(Timing.Main,
        new(Operation.TrashSelf),
        new(Operation.PlayTopLife,Where:new(Kind:CardKind.Character,Names:[name],MinCost:5,MaxCost:5)),
        LeaderPower(2000))]);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST10-001"]=new([Run(Timing.Main,ReturnDon with {Count=3},
            new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000)),
            new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:4)))]),
        ["ST10-004"]=new([Plan(Timing.Played,new([Rush],EnemyPower:5000))]),
        ["ST10-009"]=new([Run(Timing.Played,new(Operation.PayDon),AddDon)]),
        ["ST10-011"]=new([Plan(Timing.ReturnedDon,new([SelfPower],Once:true,OwnTurnOnly:true))]),
        ["ST10-013"]=new(PlayAndAttack(new([ReturnDon,LeaderPower(1000) with {UntilOwnStart=true}]))),
        ["ST10-014"]=new([Plan(Timing.ReturnedDon,new([Draw,Discard],Once:true))],Keyword.Blocker),
        ["ST10-015"]=new([Run(Timing.Counter,Guard,KnockOut(2000))]),
        ["ST10-017"]=new([
            Run(Timing.Main,Rest(2),AddDon with {RestedEntry=true}),
            Run(Timing.Trigger,AddDon)
        ]),
        ["ST11-004"]=new([Plan(Timing.Main,new([
            new(Operation.Search,3,Where:new(AnyTraits:["FILM"],ExcludedName:"New Genesis")),
            new(Operation.ReadyDon)
        ],LeaderNames:["Uta"]))]),
        ["ST12-001"]=new([Plan(Timing.Attack,new([
            new(Operation.ReturnCost,Where:new(MinCost:2)),
            new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxPower:7000))
        ],Once:true),attached:1)]),
        ["ST12-002"]=new([
            Run(Timing.Main,RestSelf,Rest(4)),
            Run(Timing.Trigger,new Instruction(Operation.PlaySelf))
        ]),
        ["ST12-007"]=new([Run(Timing.Played,new(Operation.PayDon,2),
            new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxCost:4,Attribute:"Slash"),MinOppLife:3))]),
        ["ST12-011"]=new([Plan(Timing.Attack,new([SelfPower with {MaxHand=5}]),attached:1)]),
        ["ST12-014"]=new([Run(Timing.Played,new Instruction(Operation.ReorderTop,3))],Keyword.Blocker),
        ["ST13-007"]=Brother("Sabo"),
        ["ST13-010"]=Brother("Portgas.D.Ace"),
        ["ST13-011"]=new([Plan(Timing.Played,new([Rush],MaxLife:2))]),
        ["ST13-018"]=new([
            Run(Timing.Counter,Guard,Draw with {AtMostLife=0}),
            Run(Timing.Trigger,new(Operation.TakeLifeCost),new(Operation.HandToLife))
        ]),
        ["ST14-006"]=new([Plan(Timing.Played,WithLargeAlly(Draw with {MaxHand=6}))],Keyword.Blocker),
        ["ST14-007"]=new(PlayAndAttack(WithLargeAlly(new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:5)))),
        ["ST14-014"]=new([
            Plan(Timing.Counter,WithLargeAlly(Guard with {Value=3000})),
            Run(Timing.Trigger,new Instruction(Operation.Recover,Where:new(Kind:CardKind.Character,MaxCost:2)))
        ]),
        ["ST15-002"]=new([
            Run(Timing.Played,new Instruction(Operation.AttachRested)),
            Run(Timing.Main,RestSelf,KnockOut(5000))
        ]),
        ["ST17-002"]=new([Run(Timing.Played,new(Operation.ReturnCost),
            new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:4),
                LeaderMatches:new(AnyTraits:["SevenWarlords"])))]),
        ["ST18-002"]=new([Plan(Timing.Played,new([Discard,Draw with {Count=2}],MinDon:8))],Keyword.Blocker),
        ["ST18-005"]=new([Run(Timing.Played,ReturnDon,
            new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:5,Color:"Purple",
                AnyTraits:["StrawHatCrew"])))])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords}
        : c;
}
