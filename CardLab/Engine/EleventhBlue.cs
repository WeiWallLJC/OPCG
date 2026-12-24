using static CardLab.BlueActions;
namespace CardLab;

internal static class EleventhBlue
{
    public static readonly string[] Ids=[
        "OP11-041","OP11-043","OP11-044","OP11-046","OP11-047","OP11-049","OP11-050","OP11-051",
        "OP11-054","OP11-059","OP11-060","OP11-061","OP11-062","OP11-063","OP11-066","OP11-067",
        "OP11-070","OP11-071","OP11-072","OP11-073","OP11-074","OP11-075","OP11-079","OP11-118"];

    static readonly Filter Family=Tribe("VinsmokeFamily"),Germa=Tribe("Germa66","GermaKingdom"),Mom=Tribe("BigMomPirates");
    static readonly Instruction Tap=Minus with {RestSource=true},Declare=new(Operation.DeclareRivalCost),Peek=new(Operation.PeekRivalTop);
    static Ability Look(Timing when)=>Plan(when,new([Minus,Peek,new(Operation.LeaderCombatBoost,Value:1000)],Once:true));
    static readonly Instruction Wedding=Search(5,Crew with {ExcludedName="Let's Crash This Wedding!!!"}) with {MinLeaderColors=2};
    public static Card Define(Card c)=>c.Id switch{
        "OP11-041"=>With(c,Plan(Timing.LifeLeaves,new([Draw with {MaxHand=7,OptionalTarget=true}],OwnTurnOnly:true,Once:true)),
            Plan(Timing.OpponentAttack,new([Trash,new(Operation.LeaderTurnBoost,Value:2000)],Once:true),1)),
        "OP11-043"=>Block(c,Plan(Timing.OpponentAttack,new([Guard(1000) with {OnlyCharacters=Germa},new(Operation.Mill,2)],Once:true))),
        "OP11-044"=>With(c,Once(Trash,new(Operation.TurnBoost,Aim:Aim.Ally,Where:Germa,All:true,Value:1000))),
        "OP11-046"=>c with {Keywords=Keyword.Blocker,Modifiers=new(OnlyFriendlyCharacters:Germa,OpponentEffectKOImmune:true,RivalRestImmune:true)},
        "OP11-047"=>With(c,Play(new Instruction(Operation.SearchTrash,5,Where:Germa,LeaderMatches:Family))),
        "OP11-049"=>With(c,Play(new Instruction(Operation.ReorderTop,3)),At(Timing.OpponentAttack,TrashSelf,Guard(1000) with {Where=new(Kind:CardKind.Leader)})),
        "OP11-050"=>With(c,Attack(Trash with {Where=Tribe("FiretankPirates")},new(Operation.ChooseRemoval,Where:new(MaxCost:1),BounceOrBottom:true))),
        "OP11-051"=>With(c,Plan(Timing.EffectKO,new([new(Operation.DeployFromLook,5,Where:Crew with {Kind=CardKind.Character,MaxCost=5})],EnemyEffectOnly:true)),
            Play(new Instruction(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxOriginalPower:5000)))),
        "OP11-054"=>Block(c,Play(Draw with {Count=3,MinLeaderColors=2},TopOrBottom,new(Operation.HandTop,Mandatory:true))),
        "OP11-059"=>With(c,Counter(Guard(2000) with {DoubleAtHand=4}),Trigger(Bounce(2))),
        "OP11-060"=>With(c,Use(Wedding),Trigger(Wedding)),
        "OP11-061"=>With(c,Use(new Instruction(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:4))),Trigger(Bottom(1))),
        "OP11-062"=>With(c,Look(Timing.Attack),Look(Timing.OpponentAttack)),
        "OP11-063"=>With(c,Play(Minus,Rest(3) with {LeaderMatches=Tribe("ImpelDown")})),
        "OP11-066"=>With(c,Repeat(RestSelf,Declare,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:3)),Rested)),
        "OP11-067"=>Block(c,End(new(Operation.Ready,2,Aim.Ally,Mom with {MinCost=3}),Rested)),
        "OP11-070"=>With(c,Play(Search(5,Mom with {MinCost=2})),Repeat(Tap,Peek)),
        "OP11-071"=>With(c,Once(Trash,Declare,Draw,Add)),
        "OP11-072"=>With(c,Once(Tap,new(Operation.OpponentRecycle,2),new(Operation.OppTakeLife,Mandatory:true))),
        "OP11-073"=>c with {Modifiers=new(LeaderMatches:Mom,Rush:true),Abilities=[Plan(Timing.OpponentAttack,new(
            [Minus with {Count=5},Declare,new(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:2000)],Once:true))]},
        "OP11-074"=>With(c,Once(Tap,Declare,Rest(4))),
        "OP11-075"=>With(c,Play(Draw with {Count=2,LeaderMatches=Named("Nico Robin"),MinDon=7}),Plan(Timing.Trigger,new([Draw with {Count=2,LeaderMatches=Named("Nico Robin"),MinDon=7}],UsesOnPlay:true))),
        "OP11-079"=>With(c,Counter(Declare,Guard(5000)),Trigger(Draw)),
        "OP11-118"=>c with {Keywords=Keyword.Rush,Abilities=[Attack(Trash,Bounce(4),new(Operation.AttachRested))]},
        _=>throw new InvalidOperationException(c.Id)
    };
}
