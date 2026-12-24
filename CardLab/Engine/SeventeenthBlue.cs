using static CardLab.BlueActions;
namespace CardLab;

internal static class SeventeenthBlue
{
    public static readonly string[] Ids=[
        "OP17-041","OP17-042","OP17-043","OP17-044","OP17-045","OP17-048","OP17-049","OP17-050",
        "OP17-052","OP17-053","OP17-054","OP17-055","OP17-056","OP17-057","OP17-058","OP17-059",
        "OP17-061","OP17-062","OP17-063","OP17-065","OP17-068","OP17-069","OP17-071","OP17-076",
        "OP17-077","OP17-078","OP17-118"];

    static readonly Filter Rocks=Tribe("RocksPirates"),Animal=Tribe("AnimalKingdomPirates");
    static readonly Instruction Pair=Draw with {Count=2},BottomCard=new(Operation.OpponentHandBottom);
    static readonly Instruction Call=new(Operation.DeployPermanent,Where:Rocks with {MaxCost=9},DistinctNames:true,MaxTotalCost:9);
    static readonly Ability CrewGuard=Counter(Guard(2000) with {Where=Rocks});
    static Instruction Weaken(int value)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:value);
    static Instruction Stop(int cost,int count=1)=>new(Operation.NoAttack,count,Aim.EnemyUnit,new(MaxCost:cost));
    static Ability Debuff(Timing when,Instruction payment,int value)=>Plan(when,new([payment,Weaken(value)],Once:true));
    static Ability BoostDon(int fee)=>Use(Trash with {Count=2,Pay=fee},Rested with {Count=3,LeaderMatches=Animal});
    public static Card Define(Card c)=>c.Id switch{
        "OP17-041"=>Block(c,Play(Trash,new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MinOriginalCost:1,MaxOriginalCost:1),All:true))),
        "OP17-042"=>Block(c,Play(new Instruction(Operation.Reveal,3,Where:Rocks),Weaken(3000))),
        "OP17-043"=>With(c,Play(new Instruction(Operation.SetBase,Aim:Aim.Leader,Value:6000))) with {Modifiers=new(SaveByDiscard:new(2,AllCauses:true))},
        "OP17-044"=>With(c,Repeat(RestSelf,Draw,Discard)) with {Modifiers=new(OnlyAttackCharacterNamed:"Captain John",WhileRested:true,LeaderMatches:Rocks)},
        "OP17-045"=>With(c,Play(Draw)) with {Modifiers=new(SaveByDiscard:new(2,Allies:new()))},
        "OP17-048"=>With(c,Debuff(Timing.Attack,Trash with {Where=Rocks},3000),Debuff(Timing.OpponentAttack,Trash with {Where=Rocks},3000)) with {Keywords=Keyword.RushCharacter},
        "OP17-049"=>With(c,Play(new Instruction(Operation.OpponentDiscard,2,OptionalTarget:true),Pair),Plan(Timing.OpponentAttack,new([Trash,Guard(1000)],Once:true))),
        "OP17-050"=>With(c,Play(new Instruction(Operation.ReorderTop,2),Draw)),
        "OP17-052"=>With(c,Play(new Instruction(Operation.Recover,Where:new(Kind:CardKind.Event,Color:"Blue",MaxCost:0)))),
        "OP17-053"=>With(c,KO(BottomCard,BottomCard),Once(Trash,Self(3000))),
        "OP17-054"=>With(c,Play(new Instruction(Operation.NoAttack,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:6))),Repeat(RestSelf with {Pay=3},new(Operation.NoAttack,Aim:Aim.EnemyUnit))),
        "OP17-055"=>With(c,Use(Pay,new(Operation.Unblockable,Aim:Aim.OwnField,Where:Named("Rocks.D.Xebec"))),CrewGuard),
        "OP17-056"=>With(c,Use(Pay with {Count=5},Bounce(6)),CrewGuard),
        "OP17-057"=>With(c,At(Timing.OpponentAttack,Trash with {RestSource=true},Guard(1000) with {Where=Rocks})),
        "OP17-058"=>With(c,Debuff(Timing.Attack,Minus,2000),Debuff(Timing.OpponentAttack,Minus,2000)),
        "OP17-059"=>Block(c,Play(Minus,Draw,Kill(2,2))),
        "OP17-061"=>With(c,Play(Minus,new(Operation.Heal,LeaderMatches:Animal)),Use(TrashSelf,Deploy(Named("King","Queen","Jack")))),
        "OP17-062"=>Block(c,Plan(Timing.ReturnedDon,new([Add,ReadyDon],OwnTurnOnly:true,Once:true))),
        "OP17-063"=>With(c,Once(Minus,new(Operation.Silence,Aim:Aim.EnemyUnit,Where:new(MaxCost:6),OnlyOnEntry:true,KOAfterSilence:true))) with {Modifiers=new(CounterForZero:new())},
        "OP17-065"=>With(c,Play(Minus,Draw,Stop(5,2))) with {Keywords=Keyword.Banish},
        "OP17-068"=>With(c,Attack(Trash with {Count=2},Rested with {Count=2,LeaderMatches=Animal})),
        "OP17-069"=>With(c,Play(Minus,Weaken(2000) with {LeaderMatches=Animal})) with {Keywords=Keyword.RushCharacter},
        "OP17-071"=>With(c,Play(Minus,Kill(2,2)),Enter),
        "OP17-076"=>With(c,Counter(Trash,Guard(3000)),Trigger(Minus,Pair)),
        "OP17-077"=>With(c,BoostDon(3),Counter(Minus,new(Operation.LeaderCombatBoost,Value:4000))),
        "OP17-078"=>With(c,BoostDon(2),Counter(Guard(4000))),
        "OP17-118"=>With(c,Play(Draw,Call with {ContinueIfDeployed=true},Call)) with {Modifiers=new(CounterIfAllZero:2000)},
        _=>throw new InvalidOperationException(c.Id)
    };
}
