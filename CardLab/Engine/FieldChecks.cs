namespace CardLab;

// Conditional power is evaluated from the live field, including after
// returning, attaching or paying DON, and after moving cards into the trash.
internal static class FieldChecks
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null,Keyword Keywords=Keyword.None);
    static Ability When(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability DrawThenDiscard(int rested,int cards,bool ready)=>
        When(Timing.Played,new(ready?[new(Operation.Draw,cards),new(Operation.Discard),new(Operation.ReadyDon)]:
            [new(Operation.Draw,cards),new(Operation.Discard)],MinRestedCards:rested));
    static Filter People(params string[] traits)=>new(Kind:CardKind.Character,AnyTraits:traits);
    static Continuous Defense(Filter where,int bonus=1000,int? don=null)=>
        new(FriendlyPower:bonus,FriendlyFilter:where,FriendlyWindow:AuraWindow.Opponent,MinAttached:don);
    static readonly EffectPlan Mole=new([
        new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:5000),
        new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:2000),MinAllyPower:6000)
    ]);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal){
        ["ST21-011"]=new(Modifiers:Defense(People("StrawHatCrew") with {MaxBasePower=4000},don:2)),
        ["ST21-017"]=new([When(Timing.Main,Mole),When(Timing.Trigger,Mole)]),
        ["ST24-001"]=new([DrawThenDiscard(6,1,false)],Keywords:Keyword.Blocker),
        ["ST27-004"]=new([When(Timing.Played,new([new(Operation.Discard)]))],
            new(Blocker:true,TrashPerCost:4,LeaderMatches:new(AnyTraits:["BlackbeardPirates"]))),
        ["ST27-005"]=new([
            When(Timing.Main,new([new(Operation.RestSelf),new(Operation.KnockOut,Aim:Aim.BothCharacters,Where:new(MaxCost:3))])),
            When(Timing.KnockedOut,new([new(Operation.Recover,Where:new(Color:"Black"))]))
        ]),
        ["ST30-001"]=new(Modifiers:Defense(new(Kind:CardKind.Character,Names:["Portgas.D.Ace","Monkey.D.Luffy"]),3000)
            with {AllyBaseThreshold=7000,ConditionalSelfPower=-2000}),
        ["ST31-003"]=new(Modifiers:new(MinTotalAttached:3,OpponentOnly:true,Blocker:true,EnemyTurnPower:3000)),
        ["EB01-024"]=new(Modifiers:new(FriendlyPower:1000,FriendlyFilter:People("Smile"),FriendlyWindow:AuraWindow.Both,MaxHand:4)),
        ["EB03-041"]=new([When(Timing.Played,new([
            new(Operation.DiscardCost,Where:new(AnyTraits:["Navy"])),new(Operation.Draw,2)
        ]))],Defense(People("Sword") with {MaxCost=6},2000)),
        ["OP02-024"]=new([When(Timing.Trigger,new([new(Operation.PlaySelf)]))],
            new(MaxLife:1,LeaderTurnPower:2000,BoostLeaderName:"Edward.Newgate",FriendlyPower:2000,
                FriendlyFilter:People("WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"))),
        ["OP08-020"]=new(Modifiers:Defense(People("DrumKingdom"))),
        ["OP10-001"]=new([When(Timing.Main,new([new(Operation.ReadyDon,2)],MinBoard:1,BoardFilter:new(MinPower:7000)))],
            Defense(People("Navy","PunkHazard"))),
        ["OP12-118"]=new([DrawThenDiscard(8,2,true)],Keywords:Keyword.Blocker)
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c){
        var entry=Book[c.Id];
        return c with {Modifiers=entry.Modifiers,Abilities=entry.Abilities,Keywords=entry.Keywords};
    }
}
