using static CardLab.GreenActions;

namespace CardLab;

internal static class EighteenthGreen
{
    public static readonly string[] Ids=["OP18-001","OP18-004","OP18-008","OP18-009","OP18-010","OP18-011","OP18-013","OP18-016","OP18-017","OP18-018","OP18-019","OP18-020","OP18-021","OP18-022","OP18-024","OP18-025","OP18-026","OP18-027","OP18-028","OP18-029","OP18-031","OP18-032","OP18-033","OP18-034","OP18-036","OP18-037","OP18-038","OP18-039","OP18-118"];
    static Filter Alabasta=>new(AnyTraits:["AlabastaKingdom"]);
    static Filter Ducks=>new(Kind:CardKind.Character,AllTraits:["Animal","AlabastaKingdom"]);
    static Instruction PaySmall=>new(Operation.DiscardCost,Where:new(Kind:CardKind.Character,MaxPower:5000));
    static Instruction StandLeader=>new(Operation.Ready,Aim:Aim.Leader,Mandatory:true);
    static Instruction StandSelf=>new(Operation.Ready,Aim:Aim.Self,SkipRefresh:true);
    static Instruction StandWater=>new(Operation.ReadyPermanent,Where:new(AnyTraits:["WaterSeven"]));
    static Instruction Freeze=>new(Operation.Freeze,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxPower:8000));
    static Ability KO(params Instruction[] steps)=>At(Timing.KnockedOut,new(steps));
    static Ability End(params Instruction[] steps)=>At(Timing.End,new(steps));
    public static Card Define(Card c)=>c.Id switch{
        "OP18-001"=>With(c with {Modifiers=new(GrantRushOthers:Ducks,FriendlyPower:1000,FriendlyWindow:AuraWindow.Both,FriendlyFilter:Ducks)},
            At(Timing.MatchingAllyKO,new([Draw],Once:true,OnLeave:Alabasta))),
        "OP18-004"=>c with {Modifiers=new(RushAtPower:5000,BanishAtPower:6000,UnblockableAtPower:7000)},
        "OP18-008"=>With(c with {Modifiers=new(LeaderMatches:Alabasta,Rush:true)},Played(PaySmall,new(Operation.Draw,2),new(Operation.GrantBanish,Aim:Aim.Self))),
        "OP18-009"=>With(c with {Keywords=Keyword.Rush},Act(new(Operation.TrashSelf),Deploy(new(Names:["Karoo"])) with {MinDon=9})),
        "OP18-010"=>With(c,KO(new Instruction(Operation.Recover,Where:new(Kind:CardKind.Character,MaxPower:4000)))),
        "OP18-011"=>c with {Modifiers=new(FriendlyPower:1000,FriendlyFilter:Ducks,FriendlyWindow:AuraWindow.Both,EnemyTurnPower:6000,OpponentBlocker:true)},
        "OP18-013"=>With(c with {Modifiers=new(LeaderMatches:Alabasta,Rush:true)},Played(PaySmall,new(Operation.Draw,2),
            new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:3000)))),
        "OP18-016"=>With(c with {Keywords=Keyword.Banish},KO(Deploy(Alabasta with {MaxPower=6000}))),
        "OP18-017"=>With(c with {Modifiers=new(SaveAllBySelfPower:Alabasta,ChargeLeaderForSave:true)},
            Attack(0,new Instruction(Operation.GrantRush,Aim:Aim.Ally,Where:Alabasta))),
        "OP18-018"=>With(c,Act(Boost(1000,Aim.Ally) with {Where=Alabasta,All=true}),Trigger(Boost(2000,Aim.OwnField))),
        "OP18-019"=>With(c,Act(new Instruction(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000,MaxMatchingBoard:0,
            BoardFilter:new(MinBasePower:7000))),Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000))),
        "OP18-020"=>With(c,Counter(new(Operation.TakeAllLifeCost),new(Operation.ReducePower,Aim:Aim.EnemyField,All:true,
            LeaderMatches:new(Names:["Nefeltari Vivi"]),Value:5000))),
        "OP18-021"=>With(c with {Modifiers=new(StageCounter:3000)},Act(new(Operation.ReturnDonCost),
            new(Operation.DeployPermanent,Where:new(Kind:CardKind.Stage,MaxCost:5)))),
        "OP18-022"=>With(c,At(Timing.Attack,new([StandSelf with {OptionalTarget=true}],Once:true),3)),
        "OP18-024"=>With(c with {Keywords=Keyword.Blocker},End(new(Operation.TrashSelf),StandLeader)),
        "OP18-025"=>With(c,End(StandLeader with {WhileSourceRested=true})),
        "OP18-026"=>c with {Modifiers=new(Protect:new(ProtectBy.TrashSelf,new(AnyTraits:["StrawHatCrew"])))},
        "OP18-027"=>With(c with {Modifiers=new(LeaderBaseAura:7000,LeaderMatches:new(Names:["Monkey.D.Luffy"],Rested:false,MinAttached:3))},
            Played(new(Operation.ReadyDon,2),new(Operation.NoRest,Aim:Aim.EnemyUnit,Where:new(MaxCost:6)))),
        "OP18-028"=>With(c,Act(new(Operation.RestCost,2,Where:new(Names:["Gonbe"]),SourceOnly:true),
            StandLeader with {Where=new(Names:["Monkey.D.Luffy"])})),
        "OP18-029"=>With(c with {Keywords=Keyword.Rush},At(Timing.Attack,
            new([new(Operation.AttachRested,3,Where:new(Kind:CardKind.Leader)),StandSelf],Once:true))),
        "OP18-031"=>With(c with {Modifiers=new(OpponentOnly:true,Protect:new(ProtectBy.RestSelf))},End(StandWater,new(Operation.ReadyDon))),
        "OP18-032"=>With(c,Played(Freeze),KO(Freeze)),
        "OP18-033"=>With(c with {Keywords=Keyword.Blocker},End(new(Operation.TrashSelf),new(Operation.Ready,Aim:Aim.Ally))),
        "OP18-034"=>With(c,Played(new(Operation.DeployPermanent,Where:new(MaxCost:5,AnyTraits:["FrankyFamily","StrawHatCrew"])),
            new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:6),MinStageCost:5))),
        "OP18-036"=>With(c,End(new(Operation.TrashSelf),Draw,StandLeader)),
        "OP18-037"=>With(c with {Keywords=Keyword.Blocker},KO(new Instruction(Operation.RestCardsOrDon,IncludeLeaderStage:true))),
        "OP18-038"=>With(c,Act(new Instruction(Operation.Search,5,Where:new(Names:["Sogeking"],AnyTraits:["StrawHatCrew"]))),Trigger(Draw)),
        "OP18-039"=>With(c,Counter(new(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Names:["Monkey.D.Luffy"]),Value:2000),
            new(Operation.Draw,LeaderMatches:new(Rested:false)))),
        "OP18-118"=>With(c,Played(new(Operation.ReadyDon,3),new(Operation.NoRest,Aim:Aim.EnemyUnit)),End(StandWater)),
        _=>throw new ArgumentException(c.Id)
    };
}
