namespace CardLab;

internal static class EighthGreen
{
    public static readonly string[] Ids=[
        "OP08-002","OP08-007","OP08-008","OP08-017","OP08-018","OP08-019",
        "OP08-030","OP08-037","OP08-038","OP08-039","OP08-040","OP10-074","OP12-021","OP13-089"
    ];
    static Ability At(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Run(Timing when,params Instruction[] steps)=>At(when,new(steps));
    static Instruction Debuff(int n,Aim who=Aim.EnemyUnit)=>new(Operation.ReducePower,Aim:who,Value:n);
    static Instruction Boost(int n,int count=1)=>new(Operation.TurnBoost,count,Aim.Ally,Value:n);
    static Filter Mink=>new(AnyTraits:["MinkTribe"]);
    static Filter White=>new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    static Instruction Animal=>new(Operation.DeployFromLook,5,Where:new(Kind:CardKind.Character,AnyTraits:["Animal"],MaxPower:4000),RestedEntry:true);
    static Ability Mutation(Timing t)=>Run(t,Debuff(3000),Boost(3000));
    public static Card Define(Card c)=>c.Id switch{
        "OP08-002"=>c with {Abilities=[At(Timing.Main,new([new(Operation.Draw),
            new(Operation.HandTop,Mandatory:true,EitherDeckEnd:true),Debuff(2000)],Once:true),1)]},
        "OP08-007"=>c with {Abilities=[At(Timing.Played,new([Animal],OwnTurnOnly:true)),At(Timing.Attack,new([Animal],OwnTurnOnly:true))]},
        "OP08-008"=>c with {Abilities=[Run(Timing.Played,Debuff(1000)),At(Timing.Main,new([
            new(Operation.TakeLifeCost,TopOnly:true),new(Operation.GrantRush,Aim:Aim.Self)],Once:true),1)]},
        "OP08-017"=>c with {Abilities=[
            Run(Timing.Counter,new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000),Debuff(1000,Aim.EnemyField)),
            Run(Timing.Trigger,new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000))]},
        "OP08-018"=>c with {Abilities=[Run(Timing.Main,Boost(1000,3),Debuff(2000)),Run(Timing.Trigger,Debuff(3000,Aim.EnemyField))]},
        "OP08-019"=>c with {Abilities=[Mutation(Timing.Main),Mutation(Timing.Counter),
            Run(Timing.Trigger,new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:5000)))]},
        "OP08-030"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.KnockedOut,new([
            new(Operation.RestDon)],Alternative:[new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:6))]))]},
        "OP08-037"=>c with {Abilities=[Run(Timing.Main,new(Operation.RestCost,Where:Mink with {Kind=CardKind.Character}),
            new(Operation.Rest,Aim:Aim.EnemyUnit)),Run(Timing.Trigger,new Instruction(Operation.Draw))]},
        "OP08-038"=>c with {Abilities=[Run(Timing.Main,new(Operation.RestCost,2,Where:new(Kind:CardKind.Character)),
            new(Operation.ProtectBoardFromEffects,ThroughOpponent:true,RivalEffectsOnly:true)),
            Run(Timing.Trigger,new Instruction(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:3)))]},
        "OP08-039"=>c with {Abilities=[At(Timing.Main,new([new(Operation.RestSelf),new(Operation.ReadyDon,LeaderMatches:Mink)],Once:false)),
            Run(Timing.End,new Instruction(Operation.Ready,Aim:Aim.Ally,Where:Mink))]},
        "OP08-040"=>c with {Abilities=[Run(Timing.Played,new(Operation.Reveal,2,Where:White),
            new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:4),LeaderMatches:White))]},
        "OP10-074"=>c with {Modifiers=new(SaveEffectKOByRestDon:2)},
        "OP12-021"=>c with {Keywords=Keyword.Blocker,Modifiers=new(MinRestedDon:6,LeaderMatches:new(Attribute:"Slash"),RivalRestImmune:true)},
        "OP13-089"=>c with {Modifiers=new(MinTrash:7,Blocker:true,RivalRemovalImmune:true),
            Abilities=[Run(Timing.KnockedOut,new Instruction(Operation.Draw))]},
        _=>throw new ArgumentException(c.Id)
    };
}
