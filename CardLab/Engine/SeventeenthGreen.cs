using static CardLab.GreenActions;

namespace CardLab;

internal static class SeventeenthGreen
{
    public static readonly string[] Ids=["OP17-012","OP17-015","OP17-023","OP17-025","OP17-030","OP17-034","OP17-038","OP17-040"];
    static Filter White=>new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    public static Card Define(Card c)=>c.Id switch{
        "OP17-012"=>With(c with {Keywords=Keyword.Blocker},At(Timing.KnockedOut,new([new(Operation.DeployPermanent,Where:White with {MinCost=1,MaxCost=1})]))),
        "OP17-015"=>With(c with {Modifiers=new(Protect:new(ProtectBy.KnockOutSelf))},
            At(Timing.KnockedOut,new([new(Operation.DiscardCost,Where:White),new(Operation.Revive)]))),
        "OP17-023"=>c with {Modifiers=new(Protect:new(ProtectBy.RestSelf,new(AnyTraits:["EastBlue","StrawHatCrew"]),OnlyKO:true,AnyCause:true))},
        "OP17-025"=>With(c,At(Timing.KnockedOut,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:6,Rested:true))])),
            Act(new Instruction(Operation.AttachRested,Where:new(Kind:CardKind.Leader,Names:["Shanks"])))),
        "OP17-030"=>With(c,Played(new(Operation.PayDon),new(Operation.GrantRush,Aim:Aim.Self)),Act(new Instruction(Operation.ReadyDon,MaxHand:5))),
        "OP17-034"=>With(c,At(Timing.Main,new([new(Operation.ReadyDon),new(Operation.SetBase,Aim:Aim.Leader,Value:6000,
            LeaderMatches:new(AnyTraits:["RedHairedPirates"]))],MinRivalLeaderPower:6000))),
        "OP17-038"=>With(c,Act(new(Operation.RestCost,4),new(Operation.Rest,Aim:Aim.EnemyUnit)),
            Counter(new(Operation.DiscardCost),new(Operation.CombatBoost,Aim:Aim.OwnField,Value:3000))),
        "OP17-040"=>With(c,Played(Draw),At(Timing.LeaderBattle,new([new(Operation.DiscardCost),new(Operation.LeaderCombatBoost,Value:3000)],
            Once:true,LeaderMatches:new(AnyTraits:["RocksPirates","OriginalRockPirates"])))),
        _=>throw new ArgumentException(c.Id)
    };
}
