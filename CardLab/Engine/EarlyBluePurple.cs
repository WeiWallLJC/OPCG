namespace CardLab;

internal static class EarlyBluePurple
{
    static Ability Plan(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability At(Timing when,params Instruction[] steps)=>Plan(when,new(steps));
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,steps);
    static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,steps);
    static Ability Counter(params Instruction[] steps)=>At(Timing.Counter,steps);
    static Ability[] MainTrigger(params Instruction[] steps)=>[At(Timing.Main,steps),Trigger(steps)];
    static Instruction Return(int n=1)=>new(Operation.ReturnDonCost,n);
    static Ability Enter(int n=1)=>Trigger(Return(n),new(Operation.PlayTrigger));
    static Instruction Guard(int power)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:power);
    static Instruction Bounce(int cost,Aim aim=Aim.BothCharacters)=>new(Operation.Bounce,Aim:aim,Where:new(MaxCost:cost));
    static Instruction KO(int cost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction Rest(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction SelfBoost(int power)=>new(Operation.TurnBoost,Aim:Aim.Self,Value:power);
    static Instruction Draw(int count=1)=>new(Operation.Draw,count);
    static readonly Instruction Add=new(Operation.AddDon),AddRested=new(Operation.AddDon,RestedEntry:true);
    static readonly Instruction Ready=new(Operation.Ready,Aim:Aim.Self);
    static readonly Instruction Discard=new(Operation.Discard),Trash=new(Operation.DiscardCost);
    static readonly Filter Prison=new(AnyTraits:["ImpelDown"]);
    static readonly Filter Water=new(AnyTraits:["WaterSeven"]);
    static readonly Filter Baroque=new(AnyTraits:["BaroqueWorks","FormerBaroqueWorks"]);
    static Ability Respond(Instruction effect,bool once=false)=>Plan(Timing.OpponentAttack,
        new([Return(),effect],Once:once?true:null));
    static readonly Ability JailerKO=At(Timing.KnockedOut,AddRested with {LeaderMatches=Prison});
    static readonly Ability PenalizeDon=Trigger(new Instruction(Operation.OpponentReturnDon,MinOppDon:6));
    static Ability Luffy(Timing when)=>At(when,Trash with {Count=2},Bounce(4),new(Operation.SelfDoubleAttack));

    public static readonly string[] Ids=[
        "OP02-061","OP02-062","OP02-063","OP02-064","OP02-065","OP02-066","OP02-067","OP02-068",
        "OP02-069","OP02-070","OP02-072","OP02-073","OP02-075","OP02-076","OP02-078","OP02-079",
        "OP02-082","OP02-083","OP02-085","OP02-086","OP02-087","OP02-089","OP02-090","OP02-091","OP02-120",
        "OP03-063","OP03-066","OP03-068","OP03-070","OP03-071","OP03-072","OP03-073","OP03-074",
        "OP03-076","OP03-077","OP03-122",
        "OP04-063","OP04-064","OP04-065","OP04-066","OP04-067","OP04-068","OP04-069","OP04-070",
        "OP04-071","OP04-072","OP04-073","OP04-074","OP04-075","OP04-076","OP04-079","OP04-119"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP02-061"=>c with {Abilities=[At(Timing.Attack,new Instruction(Operation.RestrictBlock,Where:new(MaxCost:5),MaxHand:1))]},
        "OP02-062"=>c with {Abilities=[Luffy(Timing.Played),Luffy(Timing.Attack)]},
        "OP02-063"=>c with {Abilities=[Play(new Instruction(Operation.Recover,
            Where:new(Kind:CardKind.Event,Color:"Blue",MinCost:1,MaxCost:1)))]},
        "OP02-064"=>c with {Abilities=[Plan(Timing.Attack,new([Trash,new(Operation.SendBottom,
            Aim:Aim.BothCharacters,Where:new(MaxCost:2)),new(Operation.BottomAfterBattle)]),1)]},
        "OP02-065"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.End,Trash,Ready)]},
        "OP02-066"=>c with {Abilities=[At(Timing.Main,Trash with {Count=2},
            new(Operation.Draw,2,OptionalTarget:true,LeaderMatches:Prison)),Trigger(Draw(2))]},
        "OP02-067"=>c with {Abilities=MainTrigger(Bounce(4))},
        "OP02-068"=>c with {Abilities=[Counter(Trash,Guard(3000)),Trigger(Bounce(2))]},
        "OP02-069"=>c with {Abilities=[Counter(Guard(6000),new(Operation.DrawTo,2)),
            Trigger(Bounce(7))]},
        "OP02-070"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.RestSelf),
            new(Operation.Draw,LeaderMatches:new(Names:["Emporio.Ivankov"])),Discard,new(Operation.DiscardAny,3))]},
        "OP02-072"=>c with {Abilities=[At(Timing.Attack,Return(4),KO(3),SelfBoost(1000))]},
        "OP02-073"=>c with {Abilities=[Play(new Instruction(Operation.Deploy,
            Where:new(Kind:CardKind.Character,AnyTraits:["JailerBeast"])))]},
        "OP02-075"=>c with {Abilities=[Enter()]},
        "OP02-076"=>c with {Abilities=[Play(Return(),KO(1))]},
        "OP02-078"=>c with {Abilities=[Play(Return(2),new(Operation.Deploy,
            Where:new(Kind:CardKind.Character,AnyTraits:["Smile"],ExcludedName:"Daifugo",MaxCost:3)))]},
        "OP02-079"=>c with {Abilities=[Play(Return(),Rest(4))]},
        "OP02-082"=>c with {Abilities=[At(Timing.Main,Return(8),SelfBoost(792000))]},
        "OP02-083"=>c with {Abilities=[Play(new Instruction(Operation.Search,5,
            Where:Prison with {Color="Purple",ExcludedName="Hannyabal"}))]},
        "OP02-085"=>c with {Abilities=[Play(Return(),new(Operation.OpponentReturnDon)),
            Plan(Timing.KnockedOut,new([new(Operation.OpponentReturnDon,2)],OwnTurnOnly:false))]},
        "OP02-086"=>c with {Keywords=Keyword.Blocker,Abilities=[JailerKO]},
        "OP02-087"=>c with {Keywords=Keyword.DoubleAttack,Abilities=[JailerKO]},
        "OP02-089"=>c with {Abilities=[Counter(Return(),new(Operation.ReducePower,2,Aim.EnemyField,Value:3000)),PenalizeDon]},
        "OP02-090"=>c with {Abilities=[At(Timing.Main,Return(),new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000)),PenalizeDon]},
        "OP02-091"=>c with {Abilities=[At(Timing.Main,Add),PenalizeDon]},
        "OP02-120"=>c with {Abilities=[Play(Return(2),new(Operation.ThroughBuff,Aim:Aim.OwnField,All:true,Value:1000,UntilOwnStart:true))]},

        "OP03-063"=>c with {Keywords=Keyword.Blocker,Abilities=[Play(Return(),Draw() with {LeaderMatches=Water})]},
        "OP03-066"=>c with {Abilities=[Play(new Instruction(Operation.PayDon,2),Add,KO(4) with {MinDon=8})]},
        "OP03-068"=>c with {Keywords=Keyword.Banish,Abilities=[JailerKO]},
        "OP03-070"=>c with {Abilities=[Play(Return(),Discard with {Where=new(Kind:CardKind.Character,MinCost:5,MaxCost:5)},
            new(Operation.GrantRush,Aim:Aim.Self))]},
        "OP03-071"=>c with {Abilities=[At(Timing.Attack,Return(),Rest(5))]},
        "OP03-072"=>c with {Abilities=[Counter(Trash,Guard(3000)),Trigger(Add)]},
        "OP03-073"=>c with {Abilities=MainTrigger(Return(),KO(2) with {LeaderMatches=Water})},
        "OP03-074"=>c with {Abilities=MainTrigger(Return(2),new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxCost:4)))},
        "OP03-076"=>c with {Abilities=[Plan(Timing.EnemyKO,new([Trash with {Count=2},Ready],Once:true,OwnTurnOnly:true))]},
        "OP03-077"=>c with {Abilities=[Plan(Timing.Attack,new([Trash with {Pay=2},new(Operation.Heal,AtMostLife:1)]),2)]},
        "OP03-122"=>c with {Aliases=["Usopp"],Abilities=[Play(Bounce(6),Draw(2),Discard,Discard)]},

        "OP04-063"=>c with {Abilities=[Respond(Guard(1000) with {LeaderMatches=Water},once:true)]},
        "OP04-064"=>c with {Abilities=[Play(AddRested,Draw() with {MinDon=6}),Enter(2)]},
        "OP04-065"=>c with {Abilities=[Play(new Instruction(Operation.NoAttack,Aim:Aim.EnemyUnit,UntilOwnStart:true,
            Where:new(MaxCost:5),LeaderMatches:Baroque)),Enter()]},
        "OP04-066"=>c with {Abilities=[Play(new Instruction(Operation.Search,5,Where:Baroque)),Enter()]},
        "OP04-067"=>c with {Keywords=Keyword.Blocker,Abilities=[Enter()]},
        "OP04-068"=>c with {Keywords=Keyword.Blocker,Abilities=[Respond(Bounce(2,Aim.EnemyUnit))]},
        "OP04-069"=>c with {Abilities=[Respond(new(Operation.CopyAttackerPower)),Enter()]},
        "OP04-070"=>c with {Abilities=[Respond(new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000),once:true)]},
        "OP04-071"=>c with {Abilities=[At(Timing.OpponentAttack,Return(),new(Operation.BattleBlocker),
            new(Operation.CombatBoost,Aim:Aim.Self,Value:1000))]},
        "OP04-072"=>c with {Abilities=[Plan(Timing.OpponentAttack,new([Return(2) with {RestSource=true},KO(4)],Once:true))]},
        "OP04-073"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.TrashSelf,Where:Baroque),Add),
            Trigger(new Instruction(Operation.PlaySelf))]},
        "OP04-074"=>c with {Abilities=[Counter(Return(),Guard(1000),Rest(4)),Trigger(Add)]},
        "OP04-075"=>c with {Abilities=[Counter(Guard(6000),AddRested with {AtMostLife=2}),Trigger(Add)]},
        "OP04-076"=>c with {Abilities=[Counter(Return(),new(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000)),Trigger(Add)]},
        "OP04-079"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:4),
            new(Operation.Mill,2),new(Operation.KnockOut,Aim:Aim.Ally,Where:new(AnyTraits:["Dressrosa"]),Mandatory:true)],Once:true))]},
        "OP04-119"=>c with {Modifiers=new(OpponentOnly:true,WhileRested:true,
            ProtectEffectAllies:new(Rested:false,MinOriginalCost:5,MaxOriginalCost:5)),
            Abilities=[Play(new Instruction(Operation.RestSelf),new(Operation.Deploy,
                Where:new(Kind:CardKind.Character,Color:"Green",MinCost:5,MaxCost:5)))]},
        _=>throw new ArgumentException(c.Id)
    };
}
