using static CardLab.BlueActions;
namespace CardLab;

internal static class ThirteenthBlue
{
    public static readonly string[] Ids=[
        "OP13-044","OP13-046","OP13-047","OP13-053","OP13-057","OP13-058","OP13-059","OP13-060",
        "OP13-064","OP13-066","OP13-067","OP13-069","OP13-075","OP13-076","OP13-077","OP13-079",
        "OP13-119"];

    static readonly Filter Roger=Tribe("RogerPirates","FormerRogerPirates");
    static readonly Ability GuardLeader=Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000));
    static Card Shield(Card c,Filter who)=>c with {Modifiers=new(Protect:new(ProtectBy.TrashSelf,who,OnlyKO:true))};
    public static Card Define(Card c)=>c.Id switch{
        "OP13-044"=>With(c,Attack(new Instruction(Operation.AttachRested,Where:White)),KO(Draw)),
        "OP13-046"=>c with {Keywords=Keyword.DoubleAttack,Modifiers=new(SaveByDiscard:new(Once:true,Payment:White,AnyKO:true))},
        "OP13-047"=>Shield(c,White),
        "OP13-053"=>With(c,Attack(new Instruction(Operation.TrashAllyCost,Where:White,NotSelf:false),Draw,new(Operation.GrantBanish,Aim:Aim.Self))),
        "OP13-057"=>With(c,Use(Pay,new(Operation.Unblockable,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),All:true,AtMostLife:1)),GuardLeader),
        "OP13-058"=>With(c,Use(Pay,new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000))),GuardLeader),
        "OP13-059"=>With(c,Use(new Instruction(Operation.ReturnCost),Bounce(6)),Trigger(Draw)),
        "OP13-060"=>Shield(c,Roger),
        "OP13-064"=>With(c,Play(Minus with {Count=3},new(Operation.LeaderBonus,Aim:Aim.Leader,Value:2000),new(Operation.ThroughDebuff,Aim:Aim.EnemyUnit,All:true,Value:2000))) with {
            Modifiers=new(SilenceAlliesExcept:Roger)},
        "OP13-066"=>With(c,Play(Rest(5) with {MinTotalAttached=1},new(Operation.EndAddDon))) with {Keywords=Keyword.Rush},
        "OP13-067"=>With(c,Play(Draw with {LeaderMatches=Roger,Count=2},Discard,Rested)),
        "OP13-069"=>With(c,Play(Minus,new(Operation.Recover,Where:new(Kind:CardKind.Stage,MaxCost:3)))),
        "OP13-075"=>With(c,Use(Pay,Rested with {LeaderMatches=Named("Gol.D.Roger"),MinTotalAttached=1}),GuardLeader),
        "OP13-076"=>With(c,Use(Pay with {Count=5},new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:8000,MinTotalAttached:1)),Counter(Trash,Guard(3000))),
        "OP13-077"=>With(c,Use(Pay with {Count=3},new(Operation.KnockOut,2,Aim.EnemyUnit,new(MaxOriginalPower:4000),SecondMaxPower:3000,MinTotalAttached:1)),GuardLeader),
        "OP13-079"=>With(c,At(Timing.Opening,new Instruction(Operation.DeployFromDeck,Where:new(AnyTraits:["TheHolyLandMaryGeoise"],Kind:CardKind.Stage))),
            Once(new Instruction(Operation.TrashAllyCost,Where:Tribe("CelestialDragon"),OrDiscard:true),Draw)) with {MaxDeckEventCost=1},
        "OP13-119"=>With(c,Play(new Instruction(Operation.AttachRested,3,Where:new(Kind:CardKind.Leader)),Bounce(5,Aim.EnemyUnit) with {RivalDeployOnBounce=4})) with {Modifiers=new(MaxLife:3,Rush:true)},
        _=>throw new InvalidOperationException(c.Id)
    };
}
