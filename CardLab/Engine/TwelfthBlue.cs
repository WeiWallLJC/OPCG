using static CardLab.BlueActions;
namespace CardLab;

internal static class TwelfthBlue
{
    public static readonly string[] Ids=[
        "OP12-041","OP12-043","OP12-046","OP12-047","OP12-048","OP12-051","OP12-053","OP12-056",
        "OP12-057","OP12-058","OP12-059","OP12-060","OP12-061","OP12-065","OP12-069","OP12-070",
        "OP12-073","OP12-075","OP12-077","OP12-079"];

    static readonly Filter Navy=Tribe("Navy"),Law=Named("Trafalgar Law"),Event=new(Kind:CardKind.Event);
    public static Card Define(Card c)=>c.Id switch{
        "OP12-041"=>With(c,Once(Minus,new(Operation.InvokeHandEvent,Where:Crew with {Kind=CardKind.Event,MaxOriginalCost=3})),Attack(Rested with {NoMoreDon=true})),
        "OP12-043"=>With(c,Play(Trash,new(Operation.NoAttack,Aim:Aim.EnemyUnit))) with {Modifiers=new(MinHand:5,FieldCost:1)},
        "OP12-046"=>With(c,Play(Discard,Discard),Use(TrashSelf,Bounce(5))),
        "OP12-047"=>With(c,Play(Trash,Search(5,Navy with {ExcludedName="Sengoku"}) with {SearchLimit=2})),
        "OP12-048"=>c with {Modifiers=new(OpponentOnly:true,SaveByDiscard:new(Allies:Navy with {Color="Blue"},RestSource:true))},
        "OP12-051"=>With(c,Repeat(Trash with {RestSource=true},new(Operation.NoBlock,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:4)))),
        "OP12-053"=>c with {Modifiers=new(SaveByDiscard:new(Once:true,Unconditional:true),OpponentOnly:true,LeaderMatches:Navy,Blocker:true,EnemyTurnPower:1000)},
        "OP12-056"=>With(c,Play(Trash,Deploy(Navy with {Color="Blue",MaxOriginalPower=8000,ExcludedName="Monkey.D.Garp"}))),
        "OP12-057"=>With(c,Counter(Guard(4000),Discard),Trigger(Trash,Draw)),
        "OP12-058"=>With(c,Use(new Instruction(Operation.DeployTop,Where:White with {MaxCost=9,Kind=CardKind.Character},TopOnly:true,LeaderMatches:White,GrantRushOnEntry:true)),Trigger(Draw)),
        "OP12-059"=>With(c,Use(Draw with {LeaderMatches=Named("Sanji")}),Counter(Guard(4000) with {Where=new(Kind:CardKind.Leader),MinEventTrash=4})),
        "OP12-060"=>With(c,Plan(Timing.Main,new([Bounce(4,Aim.EnemyUnit)],MinLeaderColors:2,Alternative:[Draw with {Count=2,MaxHand=6}]))),
        "OP12-061"=>With(c,Once(Minus,new(Operation.NextPlayDiscount,2,Where:Law with {Kind=CardKind.Character,MinCost=4}))) with {Modifiers=new(SaveAllyByLife:Law)},
        "OP12-065"=>With(c,KO(new Instruction(Operation.Recover,Where:Event))) with {Modifiers=new(MinTrashEvents:4,Blocker:true)},
        "OP12-069"=>With(c,Plan(Timing.OpponentAttack,new([Minus,Guard(2000) with {LeaderMatches=Tribe("BaroqueWorks","FormerBaroqueWorks")}],Once:true))),
        "OP12-070"=>c with {Modifiers=new(PowerPerTrashGroup:new(5,1000,Event),SaveByDonReturn:1)},
        "OP12-073"=>With(c,Play(Add with {NoMoreDon=true},new(Operation.ThroughBuff,Aim:Aim.OwnField,Where:new(AnyTraits:["HeartPirates"],Names:["Donquixote Rosinante"]),All:true,Value:1000))),
        "OP12-075"=>With(c,Play(Kill(3),new(Operation.OpponentAddDon)),Trigger(Minus,new(Operation.PlayTrigger))),
        "OP12-077"=>With(c,Use(Boost(2000,Law) with {AlsoUnblockable=true}),Trigger(Draw)),
        "OP12-079"=>With(c,Use(new Instruction(Operation.SearchHidden,3,LeaderMatches:Named("Sanji")))),
        _=>throw new InvalidOperationException(c.Id)
    };
}
