using static CardLab.BlueActions;
namespace CardLab;

internal static class TenthBlue
{
    public static readonly string[] Ids=[
        "OP10-041","OP10-042","OP10-043","OP10-044","OP10-047","OP10-048","OP10-049","OP10-056",
        "OP10-057","OP10-058","OP10-060","OP10-061","OP10-062","OP10-065","OP10-066","OP10-067",
        "OP10-069","OP10-071","OP10-077","OP10-079"];

    static readonly Filter Dress=Tribe("Dressrosa"),Family=Tribe("DonquixotePirates");
    static readonly Instruction Tap=new(Operation.RestCost,Where:Dress with {LeaderOrStage=true});
    static readonly Instruction Ship=new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxPower:6000));
    static readonly Instruction Event=new(Operation.Recover,Where:new(Kind:CardKind.Event,Color:"Purple"));
    static Ability React(int n,Instruction step)=>Plan(Timing.OpponentAttack,new([Pay with {Count=n},step],Once:true,MinActiveDon:n));
    static readonly Filter InHand=Dress with {Kind=CardKind.Character,ExcludedName="Rebecca",MaxCost=7};
    public static Card Define(Card c)=>c.Id switch{
        "OP10-041"=>With(c,Use(Rest(6),Kill(5) with {Where=new(MaxCost:5,Rested:true)}),Trigger(Rest(4))),
        "OP10-042"=>c with {Modifiers=new(FriendlyCost:1,FriendlyCostFilter:Dress with {MinCost=2}),
            Abilities=[Plan(Timing.AllyLeaves,new([Draw with {MaxHand=5,OptionalTarget=true}],OnLeave:Dress,EnemyEffectOnly:true,OwnTurnOnly:false,Once:true))]},
        "OP10-043"=>With(c,Play(Tap,new(Operation.GrantBanish,Aim:Aim.OwnField,Where:new(Kind:CardKind.Character,Names:["Monkey.D.Luffy"])))),
        "OP10-044"=>With(c,Play(Tap,Bounce(1,Aim.EnemyUnit))),
        "OP10-047"=>With(c,Attack(new(Operation.ReturnCost,Where:new(MinCost:3,AnyTraits:["RevolutionaryArmy"])),Self(3000))),
        "OP10-048"=>With(c,Play(Tap,Bottom(1,Aim.EnemyUnit))),
        "OP10-049"=>c with {Modifiers=new(Protect:new(ProtectBy.ReturnSelf,new(ExcludedName:"Sabo",MaxOriginalCost:7)))},
        "OP10-056"=>With(c,Play(Tap with {ReturnWithRest=Dress with {MinCost=4}},Bounce(4,Aim.EnemyUnit))),
        "OP10-057"=>With(c,Play(Tap with {Where=new(LeaderOrStage:true)},Search(5,Dress with {ExcludedName="Leo"}) with {SearchLimit=2,LeaderMatches=Named("Usopp")},Discard)),
        "OP10-058"=>With(c,Play(Draw with {EitherCharacterCost=8},new(Operation.Reveal,2,Where:InHand,PrepareDeploy:true),
            Deploy(InHand) with {RevealedOnly=true},Deploy(InHand with {MaxCost=4}) with {RestedEntry=true,RevealedOnly=true})),
        "OP10-060"=>With(c,Use(Ship),Trigger(Ship)),
        "OP10-061"=>With(c,Use(Draw,Bounce(2,Aim.EnemyUnit)),Trigger(Bounce(2))),
        "OP10-062"=>Block(c,KO(Minus,Event with {LeaderMatches=Family})),
        "OP10-065"=>With(c,Repeat(RestSelf with {Pay=1},Search(5,Family))),
        "OP10-066"=>With(c,React(2,Rest(4))),
        "OP10-067"=>With(c,Play(Minus,Event with {Where=Event.Where! with {MaxCost=5}},ReadyDon)),
        "OP10-069"=>With(c,AttackDon(1,Minus,Kill(1))),
        "OP10-071"=>With(c,Play(Minus,Deploy(Family with {MaxCost=5})),React(1,Add)),
        "OP10-077"=>Block(c,At(Timing.Blocked,Pay with {Count=2},Add)),
        "OP10-079"=>With(c,Use(Kill(5),Add),Trigger(Add)),
        _=>throw new InvalidOperationException(c.Id)
    };
}
