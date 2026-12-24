using static CardLab.GreenActions;

namespace CardLab;

internal static class TenthGreen
{
    public static readonly string[] Ids=["OP10-002","OP10-003","OP10-006","OP10-016","OP10-018","OP10-019","OP10-020","OP10-022","OP10-024","OP10-026","OP10-027","OP10-030","OP10-032","OP10-037","OP10-039"];
    static Filter Odyssey=>new(AnyTraits:["ODYSSEY"]);
    static Filter Smiley=>new(Names:["Smiley"]);
    static Instruction KO(int power)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:power));
    static Instruction Tap(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Card Pair(Card c,int power)=>With(c,Act(new(Operation.ReturnPairCost,Where:new(Kind:CardKind.Character,
        Names:["Kin'emon"],MinPower:power,MaxPower:power)),Deploy(new(Names:["Kin'emon"],MinCost:6,MaxCost:6))));
    public static Card Define(Card c)=>c.Id switch{
        "OP10-002"=>With(c,Attack(2,new(Operation.ReturnCost,Where:new(MinCost:2,AnyTraits:["PunkHazard"])),KO(4000))),
        "OP10-003"=>With(c,At(Timing.End,new([new(Operation.ReadyDon)],MinBoard:1,BoardFilter:new(MinPower:6000,AnyTraits:["DonquixotePirates"]))),
            At(Timing.OwnEvent,new([new(Operation.AddDon)],OwnTurnOnly:false,Once:true))),
        "OP10-006"=>With(c,Played(new(Operation.Search,5,Where:Smiley),Deploy(Smiley))),
        "OP10-016"=>With(c,Act(new(Operation.RestSelf),new(Operation.AttachRested,2),new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000))),
        "OP10-018"=>With(c,Counter(new(Operation.CombatBoost,Aim:Aim.OwnField,Value:3000),
            new(Operation.ReducePower,Aim:Aim.EnemyField,Value:2000)),Trigger(Boost(1000,Aim.OwnField))),
        "OP10-019"=>With(c,Act(new(Operation.PayDon,5),KO(8000)),Counter(new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:3000))),
        "OP10-020"=>With(c,Act(new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:4000),Boost(1000,Aim.OwnField) with {AtMostLife=2}),Trigger(KO(3000))),
        "OP10-022"=>With(c,At(Timing.Main,new([new(Operation.ReturnCost),new(Operation.PlayTopLife,
            Where:new(MaxCost:5,Kind:CardKind.Character,AnyTraits:["Supernovas"]))],MinOwnTotalCost:5),1)),
        "OP10-024"=>With(c,At(Timing.Played,new([Tap(5),new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:3))],
            MinBoard:2,BoardFilter:new(Rested:true)))),
        "OP10-026"=>Pair(c,0),
        "OP10-027"=>Pair(c,1000),
        "OP10-030"=>With(c with {Keywords=Keyword.Banish},At(Timing.Main,new([new(Operation.ReadyDon),new(Operation.LockCharacterReadyDon)],Once:false))),
        "OP10-032"=>c with {Modifiers=new(Protect:new(ProtectBy.RestSelf,new(Color:"Green",ExcludedName:"Tashigi")))},
        "OP10-037"=>With(c with {Modifiers=new(RestToPreventRivalRemoval:Odyssey)},At(Timing.End,new([new(Operation.Ready,Aim:Aim.Ally,Where:Odyssey)]))),
        "OP10-039"=>With(c,Act(new Instruction(Operation.Search,5,Where:Odyssey with {Kind=CardKind.Character},LeaderMatches:Odyssey,SearchLimit:2)),Trigger(Tap(5))),
        _=>throw new ArgumentException(c.Id)
    };
}
