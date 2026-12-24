using static CardLab.GreenActions;

namespace CardLab;

internal static class TwelfthGreen
{
    public static readonly string[] Ids=["OP12-001","OP12-003","OP12-004","OP12-008","OP12-009","OP12-013","OP12-014","OP12-016","OP12-017","OP12-019","OP12-020","OP12-024","OP12-026","OP12-027","OP12-028","OP12-030","OP12-031","OP12-036","OP12-037","OP12-038"];
    static Instruction Show=>new(Operation.Reveal,2,Where:new(Kind:CardKind.Event));
    static Filter Rayleigh=>new(Names:["Silvers Rayleigh"]);
    static Ability Guard=>Counter(new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Character,OrName:"Silvers Rayleigh"),Value:2000));
    static Ability LeaderGuard=>Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000));
    static Instruction GiveZoro=>new(Operation.AttachRested,3,Where:new(Kind:CardKind.Leader,Names:["Roronoa Zoro"]));
    static Instruction Tap(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:cost));
    public static Card Define(Card c)=>c.Id switch{
        "OP12-001"=>With(c with {MaxDeckCost=4},Act(Show,Boost(2000,Aim.Ally) with {Where=new(MaxOriginalPower:4000)})),
        "OP12-003"=>With(c,At(Timing.KnockedOut,new([Show,Deploy(new(Color:"Red",MaxPower:3000))]))),
        "OP12-004"=>With(c,Act(Show,Boost(2000))),
        "OP12-008"=>With(c with {Keywords=Keyword.Blocker},At(Timing.OpponentAttack,
            new([new(Operation.DiscardCost),new(Operation.ReducePower,Aim:Aim.EnemyField,Value:2000)],Once:true))),
        "OP12-009"=>With(c,Played(Show,new(Operation.GrantRush,Aim:Aim.Self),new(Operation.ThroughBuff,Aim:Aim.Self,Value:1000))),
        "OP12-013"=>With(c,Act(Show with {RestSource=true},new(Operation.AttachRested,2))),
        "OP12-014"=>With(c,Played(new Instruction(Operation.Search,5,Where:new(Names:["Monkey.D.Luffy"],OrEventColor:"Red"))),
            Act(new(Operation.TrashSelf),new(Operation.AttachRested,2))),
        "OP12-016"=>With(c,Act(new Instruction(Operation.AttachActiveCost,2,Where:Rayleigh,AlsoUnblockable:true)),Guard),
        "OP12-017"=>With(c,Act(new(Operation.AttachActiveCost,Where:Rayleigh),new(Operation.Search,4,
            Where:new(Kind:CardKind.Character,MinCost:3,OrEventColor:"Red")))),
        "OP12-019"=>With(c,Act(new(Operation.AttachActiveCost,Where:Rayleigh),Boost(1000,Aim.OwnField)),Guard),
        "OP12-020"=>With(c,At(Timing.Main,new([new(Operation.ReadyAfterDuel,7)]),3)),
        "OP12-024"=>With(c with {Modifiers=new(WhileActive:true,OpponentEffectKOImmune:true)},Attack(0,Tap(6) with {MinTotalAttached=3})),
        "OP12-026"=>With(c,Act(new(Operation.RestSelf),Tap(4),GiveZoro)),
        "OP12-027"=>c with {Keywords=Keyword.Blocker,Modifiers=new(Protect:new(ProtectBy.RestSelf,new(MaxCost:5,Attribute:"Slash"),OnlyKO:true,OthersOnly:true))},
        "OP12-028"=>With(c,Act(new(Operation.RestSelf,Pay:1),new(Operation.Search,5,Where:new(Attribute:"Slash",OrEventColor:"Green"),
            LeaderMatches:new(Names:["Roronoa Zoro"])))),
        "OP12-030"=>With(c with {Keywords=Keyword.Blocker},Played(new(Operation.ReadyDon,4),new(Operation.LimitHighCostPlays,7))),
        "OP12-031"=>With(c,Played(Tap(6),GiveZoro)),
        "OP12-036"=>c with {Modifiers=new(PaidHandPlayOnly:true,LeaderMatches:new(Attribute:"Slash"),BattleAttributeImmunity:"Slash",BothTurnPower:1000)},
        "OP12-037"=>With(c,Act(new(Operation.PayDon,3),new(Operation.RestCardsOrDon,2)),LeaderGuard),
        "OP12-038"=>With(c,Act(new(Operation.PayDon,2),new(Operation.KnockOut,2,Aim.EnemyUnit,new(Rested:true,MaxOriginalCost:4))),LeaderGuard),
        _=>throw new ArgumentException(c.Id)
    };
}
