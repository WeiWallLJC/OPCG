using static CardLab.BlueActions;
namespace CardLab;

internal static class SixteenthBlue
{
    public static readonly string[] Ids=[
        "OP16-043","OP16-047","OP16-057","OP16-059","OP16-060","OP16-063","OP16-066","OP16-067",
        "OP16-070","OP16-073","OP16-074","OP16-076","OP16-077","OP16-078"];

    static readonly Filter Navy=Tribe("Navy"),Admiral=Tribe("Admiral"),Impel=Tribe("ImpelDown");
    static readonly Instruction NavySearch=Search(5,Navy),Two=Draw with {Count=2},Pair=Rested with {Count=2};
    static readonly Instruction Call=Deploy(Admiral) with {DistinctNames=true,ContinueIfDeployed=true};
    public static Card Define(Card c)=>c.Id switch{
        "OP16-043"=>Block(c,KO(new Instruction(Operation.RestCost,Where:new(AnyTraits:["Dressrosa"],LeaderOrStage:true)),Bounce(5,Aim.EnemyUnit))),
        "OP16-047"=>With(c,Repeat(RestSelf,new(Operation.OpponentHandBottom,MinEnemyHand:8),new(Operation.OpponentHandBottom))),
        "OP16-057"=>With(c,Counter(Guard(4000) with {MinBoard=2,BoardFilter=Named("Prisoner of Impel Down")}),Trigger(Two,Discard)),
        "OP16-059"=>With(c,Use(Pay with {Count=7},new(Operation.DeployFromLook,5,Where:Impel with {Kind=CardKind.Character,MaxPower=6000},SearchLimit:2)),
            Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000))),
        "OP16-060"=>With(c,Repeat(Minus with {Count=8,ActiveDonOnly=true},Call,Call,Call with {ContinueIfDeployed=null})),
        "OP16-063"=>With(c,Play(Pair),Once(Minus,new(Operation.NoBlock,Aim:Aim.EnemyUnit))),
        "OP16-066"=>With(c,Play(Pair with {LeaderMatches=Navy},Two,Discard,Discard)),
        "OP16-067"=>With(c,Play(NavySearch,Discard)),
        "OP16-070"=>Block(c,Play(Pay with {Count=2},Rested with {LeaderMatches=Navy})),
        "OP16-073"=>With(c,Play(Add,Rested),End(MinusTwo,Stand,new(Operation.GrantBlocker,Aim:Aim.Self,ThroughOpponent:true))),
        "OP16-074"=>With(c,Play(new Instruction(Operation.OpponentReturnDon,LeaderMatches:Impel)),KO(new Instruction(Operation.OpponentReturnDon,4))),
        "OP16-076"=>With(c,Use(Pay with {Count=3},new(Operation.TurnBoost,3,Aim.Ally,Admiral,Value:2000)),Counter(Guard(4000) with {MinBoard=1,BoardFilter=Admiral})),
        "OP16-077"=>With(c,Use(NavySearch with {SearchLimit=2},Discard)),
        "OP16-078"=>With(c,Play(NavySearch),Repeat(Minus with {RestSource=true},Draw,Discard)),
        _=>throw new InvalidOperationException(c.Id)
    };
}
