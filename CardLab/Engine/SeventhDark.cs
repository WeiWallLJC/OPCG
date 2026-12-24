namespace CardLab;

internal static class SeventhDark
{
    static Ability At(Timing when,params Instruction[] steps)=>new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability Plan(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Filter CP=>new(AnyTraits:["CP0","CP7","CP9","FormerCP9"]);
    static Filter Egg=>new(AnyTraits:["Egghead"]);
    static Filter Hand=>Egg with {MaxCost=5};
    static Instruction PayCP=>new(Operation.TrashToBottomCost,2,Where:CP);
    static Instruction Reduce=>new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:3);
    static Instruction KO(int n)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:n));
    static Instruction Rest=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:4));
    static Instruction Boost=>new(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000);
    static Instruction Guard(int n)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:n);
    static Instruction Draw=>new(Operation.Draw);
    static Instruction Take=>new(Operation.TakeLifeCost);
    static Instruction Return=>new(Operation.TriggerToHand);
    static Instruction Search(Card c)=>new(Operation.Search,5,Where:Egg with {ExcludedName=c.Name});
    static Ability Vegapunk=>Plan(Timing.Trigger,new([new(Operation.PlaySelf)],LeaderNames:["Vegapunk"]));
    public static readonly string[] Ids=[
        "OP07-080","OP07-083","OP07-090","OP07-091","OP07-092","OP07-093","OP07-094","OP07-095",
        "OP07-096","OP07-097","OP07-098","OP07-100","OP07-102","OP07-103","OP07-105","OP07-109",
        "OP07-110","OP07-111","OP07-112","OP07-113","OP07-114","OP07-115","OP07-116","OP07-117",
        "OP07-118"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP07-080"=>c with {Abilities=[At(Timing.Played,PayCP,Reduce)]},
        "OP07-083"=>c with {Abilities=[Plan(Timing.Main,new([
            new(Operation.TrashToBottomCost,4,Where:new(AnyTraits:["ThrillerBarkPirates"])),
            new(Operation.GrantBanish,Aim:Aim.Self),new(Operation.TurnBoost,Aim:Aim.Self,Value:1000)],Once:false))]},
        "OP07-090"=>c with {Abilities=[At(Timing.Played,new(Operation.OpponentDiscard),new(Operation.RevealRivalAndDraw))]},
        "OP07-091"=>c with {Abilities=[At(Timing.Attack,new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxCost:2)),
            new(Operation.RecycleForPower,3,Where:new(Kind:CardKind.Character,MinCost:4),Value:1000))]},
        "OP07-092"=>c with {Abilities=[At(Timing.Played,PayCP,KO(1))]},
        "OP07-093"=>c with {Abilities=[At(Timing.Played,new(Operation.TrashToBottomCost,3),
            new(Operation.OpponentDiscard),new(Operation.RecycleRival))]},
        "OP07-094"=>c with {Abilities=[At(Timing.Counter,Guard(2000),new(Operation.Bounce,Aim:Aim.BothCharacters,Where:CP,TrashAtLeast:10)),
            At(Timing.Trigger,new Instruction(Operation.Bounce,Aim:Aim.Ally))]},
        "OP07-095"=>c with {Abilities=[At(Timing.Counter,Guard(4000) with {TrashBonus=new(10,Power:2000)}),At(Timing.Trigger,Boost)]},
        "OP07-096"=>c with {Abilities=[At(Timing.Main,Draw,Reduce with {TrashAtLeast=10}),At(Timing.Trigger,KO(3))]},
        "OP07-097"=>c with {Modifiers=new(CantAttack:true),Abilities=[
            new(Timing.Main,Operation.Sequence,1,DonCost:1,Plan:new([new(Operation.DeployPermanent,Where:Hand)],
                Once:true,Alternative:[new(Operation.HandFaceLife,Where:Hand)]))]},
        "OP07-098"=>c with {Modifiers=new(FewerLifeThanRival:true,BattleImmuneAtDon:0),Abilities=[Vegapunk]},
        "OP07-100"=>c with {Abilities=[Plan(Timing.Played,new([new(Operation.Draw,2),new(Operation.Discard),new(Operation.Discard)],MaxLife:2)),Vegapunk]},
        "OP07-102"=>c with {Abilities=[At(Timing.Trigger,new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:4)),Return)]},
        "OP07-103"=>c with {Abilities=[At(Timing.Trigger,new(Operation.GrantBlocker,Aim:Aim.Ally,Where:Egg),Return)]},
        "OP07-105"=>c with {Abilities=[Plan(Timing.KnockedOut,new([new(Operation.FromTrash,
            Where:Egg with {Kind=CardKind.Character,MaxCost=4},RestedEntry:true)],MaxLife:2)),Vegapunk]},
        "OP07-109"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.TrashSelf),KO(4) with {AtMostLife=2},Draw],Once:false)),At(Timing.Trigger,KO(4))]},
        "OP07-110"=>c with {Abilities=[At(Timing.Played,Take,KO(2)),Vegapunk]},
        "OP07-111"=>c with {Abilities=[At(Timing.Played,Search(c)),Vegapunk]},
        "OP07-112"=>c with {Abilities=[Plan(Timing.Attack,new([Take,Rest,new(Operation.Heal,AtMostLife:1)],Once:true))]},
        "OP07-113"=>c with {Abilities=[Plan(Timing.Trigger,new([new(Operation.Rest,Aim:Aim.EnemyField)],LeaderMatches:Egg))]},
        "OP07-114"=>c with {Abilities=[At(Timing.Main,Search(c)),At(Timing.Trigger,Draw)]},
        "OP07-115"=>c with {Abilities=[At(Timing.Counter,Guard(3000) with {AtMostLife=2}),
            At(Timing.Trigger,new Instruction(Operation.FromTrash,Where:Hand with {Kind=CardKind.Character}))]},
        "OP07-116"=>c with {Abilities=[At(Timing.Main,Boost,Rest with {MaxOppLife=2}),
            At(Timing.Counter,Boost,Rest with {MaxOppLife=2}),At(Timing.Trigger,Rest)]},
        "OP07-117"=>c with {Abilities=[Plan(Timing.End,new([new(Operation.Ready,Aim:Aim.Ally,Where:Hand)],MaxLife:3)),
            At(Timing.Trigger,new Instruction(Operation.PlaySelf))]},
        "OP07-118"=>c with {Abilities=[At(Timing.Played,new(Operation.DiscardCost),KO(5) with {Count=2,SecondMaxCost=3})]},
        _=>throw new ArgumentException(c.Id)
    };
}
