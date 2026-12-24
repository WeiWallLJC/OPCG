namespace CardLab;

// Costs in conditions below are live field costs. A condition on the next
// instruction must be tested after the previous target selection resolves.
internal static partial class EarlyDark
{
    static Ability At(Timing when,params Instruction[] steps)=>new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability Plan(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Instruction Reduce(int value)=>new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:value);
    static Instruction KO(int maxCost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:maxCost));
    static Instruction Combat(int power)=>new(Operation.CombatBoost,Aim:Aim.Self,Value:power);
    static Instruction Draw(int count=1)=>new(Operation.Draw,count);
    static Instruction Discard(int count=1)=>new(Operation.DiscardCost,count);
    static readonly Instruction PlaySelf=new(Operation.PlaySelf);
    static readonly Ability TriggerPlay=At(Timing.Trigger,PlaySelf);
    public static readonly string[] Ids=[
        "OP02-093","OP02-094","OP02-095","OP02-096","OP02-100","OP02-101","OP02-102",
        "OP02-103","OP02-104","OP02-105","OP02-106","OP02-110","OP02-111","OP02-112",
        "OP02-113","OP02-115","OP02-117","OP02-118","OP02-121",
        "OP03-078","OP03-079","OP03-080","OP03-081","OP03-083","OP03-086","OP03-088","OP03-089",
        "OP03-090","OP03-091","OP03-092","OP03-094","OP03-095","OP03-096","OP03-097","OP03-098",
        "OP03-099","OP03-100","OP03-102","OP03-104","OP03-105","OP03-108","OP03-109","OP03-110","OP03-113",
        "OP03-114","OP03-115","OP03-116","OP03-117","OP03-118","OP03-119","OP03-120","OP03-121","OP03-123",
        "OP04-080","OP04-081","OP04-082","OP04-083","OP04-084","OP04-085","OP04-086","OP04-088",
        "OP04-090","OP04-091","OP04-092","OP04-093","OP04-094","OP04-095","OP04-096","OP04-097",
        "OP04-098","OP04-099","OP04-100","OP04-101","OP04-102","OP04-103","OP04-104","OP04-105",
        "OP04-106","OP04-108","OP04-109","OP04-110","OP04-111","OP04-112","OP04-113","OP04-115",
        "OP04-116","OP04-117"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP02-093"=>c with {Abilities=[Plan(Timing.Main,new([Reduce(1),
            new(Operation.TurnBoost,Aim:Aim.Self,Value:1000,AnyZeroCost:true)],Once:true),1)]},
        "OP02-094"=>c with {Abilities=[Plan(Timing.BattleKO,new([new(Operation.Ready,Aim:Aim.Self)],Once:true),1)]},
        "OP02-095"=>c with {Modifiers=new(BanishAtZeroCost:true)},
        "OP02-096"=>c with {Abilities=[At(Timing.Played,Draw()),At(Timing.Attack,Reduce(4))]},
        "OP02-100"=>c with {Modifiers=new(FieldMatches:new(Names:["Fullbody"]),BattleImmuneAtDon:0)},
        "OP02-101"=>c with {Abilities=[Plan(Timing.Attack,new([new(Operation.RestrictBlock,Where:new(MaxCost:5))],AnyZeroCost:true))]},
        "OP02-102"=>c with {Modifiers=new(EffectKOImmune:true),Abilities=[Plan(Timing.Attack,new([Combat(2000)],AnyZeroCost:true))]},
        "OP02-103"=>c with {Abilities=[Plan(Timing.Attack,new([Reduce(2)]),1)]},
        "OP02-104"=>c with {Abilities=[TriggerPlay]},
        "OP02-105"=>c with {Abilities=[Plan(Timing.Attack,new([Reduce(3)]),1)]},
        "OP02-106"=>c with {Abilities=[At(Timing.Played,Reduce(2))]},
        "OP02-110"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.Blocked,
            new Instruction(Operation.NoAttack,Aim:Aim.EnemyUnit,Where:new(MaxCost:6),ThisTurn:true))]},
        "OP02-111"=>c with {Abilities=[Plan(Timing.Attack,new([Combat(3000)],FieldNames:["Jango"]))]},
        "OP02-112"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.RestSelf),Reduce(1),
            new(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000)],Once:false))]},
        "OP02-113"=>c with {Abilities=[At(Timing.Attack,Reduce(2),Combat(2000) with {AnyZeroCost=true}),TriggerPlay]},
        "OP02-115"=>c with {Abilities=[Plan(Timing.Attack,new([KO(0)]),2)]},
        "OP02-117"=>c with {Abilities=[At(Timing.Main,Reduce(5)),At(Timing.Trigger,KO(3))]},
        "OP02-118"=>c with {Abilities=[At(Timing.Counter,Discard(),new(Operation.ProtectInBattle,Aim:Aim.Ally)),
            At(Timing.Trigger,new Instruction(Operation.StageKO,Where:new(MaxCost:3)))]},
        "OP02-121"=>c with {Modifiers=new(RivalCharacterCost:-5),Abilities=[At(Timing.Played,KO(0))]},
        var id when id.StartsWith("OP03-",StringComparison.Ordinal)=>Pillars(c),
        var id when id.StartsWith("OP04-",StringComparison.Ordinal)=>Kingdoms(c),
        _=>throw new ArgumentException(c.Id)
    };
}
