using static CardLab.GreenActions;

namespace CardLab;

internal static class FourteenthGreen
{
    public static readonly string[] Ids=["OP14-009","OP14-010","OP14-012","OP14-014","OP14-016","OP14-018","OP14-021","OP14-024","OP14-027","OP14-029","OP14-033","OP14-034","OP14-036","OP14-037","OP14-040","OP14-119"];
    static Filter Straw=>new(Kind:CardKind.Character,AnyTraits:["StrawHatCrew"]);
    static Filter Super=>new(AnyTraits:["Supernovas"]);
    static Instruction SmallRed=>Deploy(new(Color:"Red",MaxPower:2000));
    static Instruction Tap=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:7000));
    static Instruction Defend=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000);
    static Ability WhenRested(params Instruction[] steps)=>At(Timing.Rested,new(steps,OwnTurnOnly:true));
    public static Card Define(Card c)=>c.Id switch{
        "OP14-009"=>With(c with {Keywords=Keyword.Rush},At(Timing.OpponentAttack,new([new(Operation.DiscardCost,2),new(Operation.SwapLeaderCombat)],Once:true))),
        "OP14-010"=>With(c,At(Timing.KnockedOut,new([new(Operation.DeployFromLook,5,Where:Super with {Kind=CardKind.Character,
            MaxPower=2000,ExcludedName="Basil Hawkins"})]))),
        "OP14-012"=>With(c,At(Timing.Attack,new([new(Operation.AttachRested,2)],SourceMinPower:5000))),
        "OP14-014"=>With(c with {Keywords=Keyword.Blocker},Played(SmallRed with {LeaderMatches=Super})),
        "OP14-016"=>With(c with {Modifiers=new(OpponentOnly:true,SaveAllBySelfPower:Super,ChargeLeaderForSave:true)},
            Attack(1,new Instruction(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000))),
        "OP14-018"=>With(c,Counter(Defend with {EitherPower=8000}),Trigger(SmallRed)),
        "OP14-021"=>With(c,WhenRested(new(Operation.TakeLifeCost,TopOnly:true),new(Operation.FreezeUnitOrStage))),
        "OP14-024"=>With(c,Played(new(Operation.ReadyDon,3),new(Operation.LockHandDeploy)),
            At(Timing.KnockedOut,new([new(Operation.RestCardsOrDon,IncludeLeaderStage:true)]))),
        "OP14-027"=>With(c with {Modifiers=new(WhileRested:true,OpponentOnly:true,EnemyCharacterAura:-1000)},WhenRested(Tap)),
        "OP14-029"=>With(c with {Modifiers=new(OpponentOnly:true,Protect:new(ProtectBy.RestCard,SelfOnly:true))},
            At(Timing.Main,new([new(Operation.RestCost,2),new(Operation.ThroughBuff,Aim:Aim.Self,Value:2000)],Once:true))),
        "OP14-033"=>With(c,Played(new Instruction(Operation.NoRest,2,Aim.EnemyUnit,new(MaxCost:5))),
            At(Timing.KnockedOut,new([new(Operation.RestCost),Deploy(new(Color:"Green",MaxCost:5))]))),
        "OP14-034"=>c with {Modifiers=new(FriendlyPower:1000,FriendlyFilter:Straw with {MinOriginalCost=4},FriendlyWindow:AuraWindow.Own,
            Protect:new(ProtectBy.RestCharacterOnce,Straw,OnlyKO:true))},
        "OP14-036"=>With(c,Counter(new(Operation.RestCost),Defend),Trigger(new(Operation.RestCost),Tap)),
        "OP14-037"=>With(c,Act(new(Operation.RestCost,3),new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxBasePower:7000))),
            Counter(new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:3000))),
        "OP14-040"=>With(c,At(Timing.Main,new([new(Operation.DiscardCost),new(Operation.AttachRested,2,Where:new(AnyTraits:["FishMan","Merfolk"]))],Once:false))),
        "OP14-119"=>With(c,WhenRested(new Instruction(Operation.NoRest,Aim:Aim.EnemyUnit,Where:new(MaxCost:9))),
            At(Timing.OpponentAttack,new([new(Operation.DiscardCost),Defend with {Value=2000}],Once:true))),
        _=>throw new ArgumentException(c.Id)
    };
}
