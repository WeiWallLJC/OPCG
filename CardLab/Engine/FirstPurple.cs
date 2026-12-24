namespace CardLab;

internal static class FirstPurple
{
    static Ability At(Timing when,params Instruction[] steps)=>new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability[] MainTrigger(params Instruction[] steps)=>[At(Timing.Main,steps),At(Timing.Trigger,steps)];
    static Instruction Return(int n)=>new(Operation.ReturnDonCost,n);
    static Instruction KO(int cost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction Guard(int power)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:power);
    static readonly Instruction Add=new(Operation.AddDon);
    static readonly Ability TriggerPlay=At(Timing.Trigger,new Instruction(Operation.PlaySelf));
    public static readonly string[] Ids=[
        "OP01-091","OP01-094","OP01-096","OP01-097","OP01-098","OP01-099","OP01-104","OP01-105",
        "OP01-106","OP01-108","OP01-111","OP01-112","OP01-115","OP01-116","OP01-117","OP01-118","OP01-119"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP01-091"=>c with {Modifiers=new(MinDon:10,RivalCharacterPower:-1000)},
        "OP01-094"=>c with {Abilities=[At(Timing.Played,Return(6),new(Operation.KnockOut,Aim:Aim.BothCharacters,
            All:true,NotSelf:true,LeaderMatches:new(AnyTraits:["AnimalKingdomPirates"])))]},
        "OP01-096"=>c with {Abilities=[At(Timing.Played,Return(2),KO(3) with {Count=2,SecondMaxCost=2})]},
        "OP01-097"=>c with {Abilities=[At(Timing.Played,Return(1),new(Operation.GrantRush,Aim:Aim.Self),
            new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000))]},
        "OP01-098"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.SearchDeck,
            Where:new(Names:["Artificial Devil Fruit SMILE"])))]},
        "OP01-099"=>c with {Modifiers=new(ProtectBattleAllies:new(Kind:CardKind.Character,
            AnyTraits:["KurozumiFamily"],ExcludedName:"Kurozumi Semimaru"))},
        "OP01-104"=>c with {Abilities=[TriggerPlay]},
        "OP01-105"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.RevealEnemyHand,2))]},
        "OP01-106"=>c with {Abilities=[At(Timing.Played,Add with {RestedEntry=true}),TriggerPlay]},
        "OP01-108"=>c with {Abilities=[At(Timing.KnockedOut,Return(1),KO(5))]},
        "OP01-111"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.Blocked,Return(1),
            new(Operation.TurnBoost,Aim:Aim.Self,Value:1000))]},
        "OP01-112"=>c with {Abilities=[new(Timing.Main,Operation.Sequence,1,
            Plan:new([Return(1),new(Operation.AttackActive)],Once:true))]},
        "OP01-115"=>c with {Abilities=MainTrigger(KO(2),Add)},
        "OP01-116"=>c with {Abilities=MainTrigger(new Instruction(Operation.DeployFromLook,5,
            Where:new(Kind:CardKind.Character,MaxCost:3,AnyTraits:["Smile"])))},
        "OP01-117"=>c with {Abilities=[At(Timing.Main,Return(1),new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:6)))]},
        "OP01-118"=>c with {Abilities=[At(Timing.Counter,Return(2),Guard(2000),new(Operation.Draw)),At(Timing.Trigger,Add)]},
        "OP01-119"=>c with {Abilities=[At(Timing.Counter,Guard(4000),Add with {RestedEntry=true,AtMostLife=2}),At(Timing.Trigger,Add)]},
        _=>throw new ArgumentException(c.Id)
    };
}
