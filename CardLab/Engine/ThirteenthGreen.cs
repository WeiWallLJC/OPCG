using static CardLab.GreenActions;

namespace CardLab;

internal static class ThirteenthGreen
{
    public static readonly string[] Ids=["OP13-003","OP13-004","OP13-006","OP13-007","OP13-017","OP13-019","OP13-023","OP13-024","OP13-025","OP13-028","OP13-033","OP13-037","OP13-038","OP13-118"];
    static Instruction Down=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000);
    static Instruction LockHigh=>new(Operation.LimitHighCostPlays,5);
    static Instruction Tap=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:5));
    public static Card Define(Card c)=>c.Id switch{
        "OP13-003"=>c with {Modifiers=new(AttachOnDonPhase:true,MaxDon:9,BothTurnPower:-2000)},
        "OP13-004"=>c with {Modifiers=new(LosePowerAtLife:4,MinAttached:1,FriendlyPower:1000,FriendlyWindow:AuraWindow.Both,PowerAuraAllyCost:8)},
        "OP13-006"=>With(c,Played(new Instruction(Operation.AttachRested,2,Where:new(Names:["Monkey.D.Luffy"])))),
        "OP13-007"=>With(c,Act(new(Operation.AttachActiveCost,Where:new(),NotSelf:true,TrashSource:true),Down)),
        "OP13-017"=>c with {Modifiers=new(SaveAllBySelfPower:new(AnyTraits:["RevolutionaryArmy"]))},
        "OP13-019"=>With(c,Act(new(Operation.PayDon,4),Down,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000))),
            Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000))),
        "OP13-023"=>With(c,Played(new(Operation.ReadyDon,2),LockHigh),
            At(Timing.KnockedOut,new([Deploy(new(MaxCost:5)) with {RestedEntry=true}]))),
        "OP13-024"=>With(c,Played(new(Operation.Reveal,Where:new(AnyTraits:["Song","FILM"])),new(Operation.EndReadyDon,2))),
        "OP13-025"=>With(c with {Keywords=Keyword.Blocker},Played(new Instruction(Operation.ReadyDon,LeaderMatches:new(AnyTraits:["FILM"],OrAttribute:"Strike")))),
        "OP13-028"=>With(c,Played(new(Operation.ReadyDon,10,Mandatory:true),new(Operation.LockPaidPlay))),
        "OP13-033"=>With(c,At(Timing.KnockedOut,new([new(Operation.RestCardsOrDon,2,IncludeLeaderStage:true)]))),
        "OP13-037"=>With(c,Played(new Instruction(Operation.ReadyDon,2,LeaderMatches:new(AnyTraits:["FILM","StrawHatCrew"]))),
            At(Timing.End,new([new(Operation.Ready,Aim:Aim.Self)]))),
        "OP13-038"=>With(c,Act(Tap,new(Operation.EndReadyDon,2)),Trigger(Tap)),
        "OP13-118"=>With(c with {Keywords=Keyword.DoubleAttack},Played(new(Operation.ReadyDon,4,MinLeaderColors:2),LockHigh)),
        _=>throw new ArgumentException(c.Id)
    };
}
