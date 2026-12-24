using static CardLab.BlueActions;
namespace CardLab;

internal static class NinthBlue
{
    public static readonly string[] Ids=[
        "OP09-041","OP09-042","OP09-044","OP09-053","OP09-058","OP09-059","OP09-060","OP09-061",
        "OP09-062","OP09-065","OP09-068","OP09-070","OP09-072","OP09-073","OP09-076","OP09-077",
        "OP09-078","OP09-079","OP09-119"];

    static readonly Filter Guild=Tribe("CrossGuild");
    static readonly Instruction Flexible=Minus with {ReturnAnyExtra=true};
    public static Card Define(Card c)=>c.Id switch{
        "OP09-041"=>With(c,Counter(Guard(2000),new(Operation.Ready,2,Aim.Ally,new(Rested:true),LeaderMatches:Tribe("ODYSSEY"),
            MinBoard:2,BoardFilter:new(Rested:true))),Trigger(Rest(4))),
        "OP09-042"=>With(c,Repeat(Trash with {Pay=5},Deploy(Guild))),
        "OP09-044"=>With(c,Attack(Search(5,White with {AnyTraits=[..White.AnyTraits!,"LandOfWano"]}),Discard)),
        "OP09-053"=>With(c,Play(Search(5,Named("Richie")),Deploy(Named("Richie")))),
        "OP09-058"=>With(c,Use(new Instruction(Operation.OpponentReturnCharacter,Where:new(MaxCost:6))),Trigger(Bounce(3))),
        "OP09-059"=>With(c,Counter(Guard(3000),new(Operation.DiscardAny,2,MillForDiscarded:true)),Trigger(Draw)),
        "OP09-060"=>With(c,Repeat(new(Operation.HandBottom,2,RestSource:true),Draw with {Count=2,LeaderMatches=Guild})),
        "OP09-061"=>c with {Modifiers=new(MinAttached:1,FriendlyCost:1),Abilities=[Plan(Timing.ReturnedDon,
            new([Add,Rested],Once:true,OwnTurnOnly:true,MinReturned:2))]},
        "OP09-062"=>c with {Keywords=Keyword.Banish,Abilities=[Attack(Trash with {Where=new(OrTrigger:true)},Rested)]},
        "OP09-065"=>With(c,Play(Flexible,Rush,Rest(6))),
        "OP09-068"=>With(c,End(Flexible,Stand,new(Operation.GrantBlocker,Aim:Aim.Self,ThroughOpponent:true))),
        "OP09-070"=>With(c,Play(Flexible,new(Operation.AttachRested,2))),
        "OP09-072"=>Block(c,Play(MinusTwo,Discard,Draw with {Count=2})),
        "OP09-073"=>With(c,Attack(Flexible,new(Operation.ReducePower,2,Aim.EnemyUnit,Value:2000))),
        "OP09-076"=>With(c,Play(Flexible,Add)),
        "OP09-077"=>With(c,Use(MinusTwo,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:6000))),Trigger(Add)),
        "OP09-078"=>With(c,Counter(MinusTwo,Discard,Guard(4000) with {LeaderMatches=Crew},Draw with {Count=2})),
        "OP09-079"=>With(c,Use(MinusTwo,Rest(5),Draw),Trigger(Add)),
        "OP09-119"=>With(c,Play(Flexible,Draw,Rush)),
        _=>throw new InvalidOperationException(c.Id)
    };
}
