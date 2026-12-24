using static CardLab.GreenActions;

namespace CardLab;

internal static class EleventhGreen
{
    public static readonly string[] Ids=["OP11-001","OP11-004","OP11-008","OP11-010","OP11-014","OP11-018","OP11-019","OP11-020","OP11-021","OP11-022","OP11-023","OP11-024","OP11-025","OP11-030","OP11-031","OP11-034","OP11-035","OP11-038","OP11-040"];
    static Filter Navy=>new(AnyTraits:["Navy"]);
    static Filter Fish=>new(AnyTraits:["FishMan","Merfolk"]);
    static Instruction KO(int power)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:power));
    static Instruction Tap(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction Debuff(int amount)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:amount);
    public static Card Define(Card c)=>c.Id switch{
        "OP11-001"=>c with {Modifiers=new(GrantRushVsCharacter:new(AnyTraits:["Sword"]),SaveByRecycling:Navy with {MaxBasePower=7000})},
        "OP11-004"=>With(c,Played(new Instruction(Operation.Search,5,Where:Navy with {ExcludedName="Kujyaku"})),
            Act(new(Operation.TrashSelf),Boost(1000,Aim.Ally))),
        "OP11-008"=>With(c with {Keywords=Keyword.Blocker},Played(new(Operation.DiscardCost),Debuff(6000) with {LeaderMatches=Navy})),
        "OP11-010"=>With(c,Played(Debuff(2000)),Attack(0,Boost(1000),new(Operation.AttackActive,Aim:Aim.OwnField,Where:Navy with {Kind=CardKind.Leader}))),
        "OP11-014"=>With(c with {Keywords=Keyword.Blocker},Act(new(Operation.RestSelf),new(Operation.AttackActive,Aim:Aim.OwnField,Where:Navy))),
        "OP11-018"=>With(c,Act(Debuff(4000),KO(6000)),Trigger(KO(6000))),
        "OP11-019"=>With(c,Counter(new(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000),
            Boost(1000,Aim.OwnField) with {MinEnemyBoard=1,EnemyBoardFilter=new(MinPower:6000)}),Trigger(Boost(1000,Aim.OwnField))),
        "OP11-020"=>With(c,Act(Debuff(2000) with {Count=2},Boost(1000,Aim.Ally) with {Where=Navy}),Trigger(KO(4000))),
        "OP11-021"=>With(c,At(Timing.End,new([new(Operation.Ready,Aim:Aim.Ally,Where:Fish,MaxHand:6),new(Operation.ReadyDon)]))),
        "OP11-022"=>With(c with {Modifiers=new(CantAttack:true)},Act(new(Operation.FlipLifeCost,Pay:1),
            Deploy(new(AnyTraits:["Neptunian"],Names:["Megalo"])) with {MaxCostByOwnDon=true})),
        "OP11-023"=>With(c with {Modifiers=new(Discount:new(3,MaxLife:3,MinEnemyRested:5,LeaderMatches:new(AnyTraits:["FishMan"])))},Trigger(Tap(4))),
        "OP11-024"=>With(c,At(Timing.EffectKO,new([new(Operation.DiscardCost,Pay:1),Deploy(Fish with {MaxCost=6})],EnemyEffectOnly:true))),
        "OP11-025"=>With(c,At(Timing.OpponentAttack,new([new(Operation.RestSelf,Pay:1),new(Operation.CombatBoost,Aim:Aim.OwnField,Value:1000)],Once:true))),
        "OP11-030"=>With(c,Act(new(Operation.RestSelf,Pay:1),new(Operation.Search,5,Where:new(AnyTraits:["Neptunian","FishmanIsland"])))),
        "OP11-031"=>With(c,Played(Tap(5) with {LeaderMatches=Fish}),Act(new Instruction(Operation.GrantCharacterRush,Aim:Aim.Ally,Where:Fish))),
        "OP11-034"=>With(c,Act(new(Operation.RestSelf),new(Operation.NoRest,Aim:Aim.EnemyUnit,Where:new(MaxCost:3),LeaderMatches:Fish))),
        "OP11-035"=>With(c,At(Timing.EffectKO,new([new(Operation.PayDon),Deploy(Fish with {MaxCost=4})],EnemyEffectOnly:true)),
            Played(new Instruction(Operation.Rest,Aim:Aim.EnemyUnit))),
        "OP11-038"=>With(c,Act(new(Operation.PayDon),Tap(5)),Counter(new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:3000))),
        "OP11-040"=>With(c,At(Timing.Start,new([new(Operation.Search,5,Where:new(AnyTraits:["StrawHatCrew"]),OrderRemainder:true)],MinDon:8))),
        _=>throw new ArgumentException(c.Id)
    };
}
