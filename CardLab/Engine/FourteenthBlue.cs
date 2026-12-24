using static CardLab.BlueActions;
namespace CardLab;

internal static class FourteenthBlue
{
    public static readonly string[] Ids=[
        "OP14-041","OP14-049","OP14-052","OP14-054","OP14-057","OP14-058","OP14-059","OP14-060",
        "OP14-061","OP14-062","OP14-063","OP14-067","OP14-069","OP14-070","OP14-072","OP14-074",
        "OP14-076","OP14-077","OP14-078","OP14-079"];

    static readonly Filter Fish=Tribe("FishMan"),Family=Tribe("DonquixotePirates"),Small=new(MaxBasePower:6000);
    static readonly Instruction LeaderGuard=Guard(3000) with {Where=new(Kind:CardKind.Leader)};
    static readonly Instruction MinusThree=Minus with {Count=3};
    public static Card Define(Card c)=>c.Id switch{
        "OP14-041"=>With(c,Plan(Timing.OwnEntry,new([Draw],OwnTurnOnly:false,OnEntry:new(Kind:CardKind.Character))),
            Plan(Timing.MatchingAllyKO,new([new(Operation.OppTakeLife,Mandatory:true)],Once:true,OnLeave:new(AnyTraits:["AmazonLily","KujaPirates"],MinBasePower:5000)),1)),
        "OP14-049"=>With(c,At(Timing.OwnDiscard,Rush),Play(Pay with {Count=2},Draw with {Count=2},Bounce(7))),
        "OP14-052"=>Block(c,Play(Trash with {Count=3},Deploy(new(AnyTraits:["ImpelDown"],MaxCost:6)))),
        "OP14-054"=>With(c,Play(Draw with {Count=3,LeaderMatches=Fish}),End(new Instruction(Operation.DiscardTo,5))),
        "OP14-057"=>With(c,Use(Boost(1000,Tribe("FishMan","Merfolk")) with {All=true}),Trigger(Draw with {Count=2})),
        "OP14-058"=>With(c,Use(Pay with {Count=3},Deploy(Fish with {MaxCost=3}),new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MinBasePower:6000,MaxBasePower:6000))),Counter(Draw,LeaderGuard)),
        "OP14-059"=>With(c,Use(Draw with {Count=2,MaxHand=2,LeaderMatches=Named("Jinbe")}),Trigger(Bounce(4))),
        "OP14-060"=>With(c,Plan(Timing.OpponentAttack,new([Minus,new(Operation.ChangeTarget,Aim:Aim.OwnField,Where:Family)],Once:true))),
        "OP14-061"=>With(c,Attack(Minus,new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000))) with {Modifiers=new(SaveByDonReturn:1,SaveGroupByDon:Family)},
        "OP14-062"=>With(c,Plan(Timing.KnockedOut,new([Minus,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:Small)],Alternative:[Minus,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:Small)]))),
        "OP14-063"=>With(c,Play(Add),KO(Deploy(Family with {MaxCost=5}) with {MinOppDon=6})),
        "OP14-067"=>With(c,KO(Rested,Search(5,Family))),
        "OP14-069"=>With(c,Plan(Timing.Played,new([MinusThree,Kill(8) with {LeaderMatches=Family}],Alternative:[MinusThree,new(Operation.NoRest,3,Aim.EnemyUnit,new(MaxCost:7))]))),
        "OP14-070"=>Block(c,Plan(Timing.Rested,new([Minus,Stand],ByRivalCharacter:true))),
        "OP14-072"=>With(c,Play(Add),KO(Minus,new(Operation.Heal))),
        "OP14-074"=>With(c,Play(Add with {LeaderMatches=Family}),KO(Draw with {Count=2},Discard,Rested with {Count=2})),
        "OP14-076"=>With(c,Use(Pay with {Count=2},Rested with {LeaderMatches=Family}),Counter(LeaderGuard)),
        "OP14-077"=>With(c,Counter(Guard(4000),Rested with {MinEnemyBoard=1,EnemyBoardFilter=new(MinPower:6000)})),
        "OP14-078"=>With(c,Counter(Minus,Guard(2000) with {LeaderMatches=Family,AlsoTurnPower=2000})),
        "OP14-079"=>With(c,Once(new Instruction(Operation.KnockOutCost,Where:Tribe("BaroqueWorks","FormerBaroqueWorks")),
            new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:10),new(Operation.Mill,2))) with {Modifiers=new(CannotRemoveRivals:true)},
        _=>throw new InvalidOperationException(c.Id)
    };
}
