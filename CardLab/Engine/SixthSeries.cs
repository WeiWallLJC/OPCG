namespace CardLab;

internal static partial class SixthSeries
{
    static Filter Film=>new(AnyTraits:["FILM"]);
    static Filter Fishmen=>new(AnyTraits:["NewFishmanPirates"]);
    static Filter Bark=>new(AnyTraits:["ThrillerBarkPirates"]);
    static Filter Germa=>new(AnyTraits:["Germa66","GermaKingdom"]);
    static Filter Character=>new(Kind:CardKind.Character);
    static Ability At(Timing when,params Instruction[] steps)=>new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability Plan(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,steps);
    static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,steps);
    static Ability Fight(params Instruction[] steps)=>At(Timing.Attack,steps);
    static Ability Use(params Instruction[] steps)=>Plan(Timing.Main,new(steps,Once:true));
    static Instruction Rest(int cost,int count=1)=>new(Operation.Rest,count,Aim.EnemyUnit,new(MaxCost:cost));
    static Instruction KO(int cost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction KOPower(int n)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:n));
    static Instruction Down(int n)=>new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:n);
    static Instruction Self(int n)=>new(Operation.TurnBoost,Aim:Aim.Self,Value:n);
    static Instruction Power(int n)=>new(Operation.TurnBoost,Aim:Aim.OwnField,Value:n);
    static Instruction Bottom(int n)=>new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxCost:n));
    static Instruction Draw(int n=1)=>new(Operation.Draw,n);
    static Instruction Drop=>new(Operation.Discard);
    static Instruction Pay(int n=1)=>new(Operation.DiscardCost,n);
    static Instruction Return=>new(Operation.ReturnDonCost);
    static Instruction Lead=>new(Operation.LeaderTurnBoost,Value:1000);
    static Instruction Reselect=>new(Operation.Ready,Aim:Aim.Self);
    static Instruction Take=>new(Operation.TakeLifeCost,TopOnly:true,Mandatory:true);
    static Instruction Search(int n,Filter f)=>new(Operation.Search,n,Where:f);
    static Instruction Revive(Filter f)=>new(Operation.FromTrash,Where:f with {Kind=CardKind.Character});
    static Instruction Recover(Filter f)=>new(Operation.Recover,Where:f);
    static Instruction Retrieve(int n=2)=>new(Operation.TrashToBottomCost,n);
    static Ability LowLife=>Trigger(new Instruction(Operation.PlaySelf,MaxOppLife:3));
    static Instruction Inspect=>new(Operation.InspectLife);
    static Instruction Judge=>Revive(new(AnyTraits:["Germa66"],MaxBasePower:4000)) with {DistinctNames=true};
    static Instruction Shadows=>new(Operation.KnockOut,5,Aim.Ally,Bark with {MaxCost=2},LeaderPerKO:1000);
    static Instruction GuardBoard=>new(Operation.BattleGuard,ThisTurn:true,Where:new(MaxCost:7));
    static Instruction StageCost=>new(Operation.BottomCost,Where:new(Kind:CardKind.Stage,MinCost:1,MaxCost:1),BothStages:true);
    static Ability OwnLowLife=>Plan(Timing.Trigger,new([new(Operation.PlaySelf)],MaxLife:2));
    static Ability Suit(string name,int cost)=>Plan(Timing.Main,new([Return with {ReturnThenTrashSelf=true},
        new(Operation.FromEither,Where:new(Names:[name],MinCost:cost,MaxCost:cost),LeaderMatches:new(AnyTraits:["Germa66"]))],Once:false));
    static Card Has(Card c,params Ability[] abilities)=>c with {Abilities=abilities};
    static Ability Fish(bool ready)=>Plan(Timing.Attack,new([ready?Reselect:new(Operation.ReadyDon),
        Self(1000),Take],LeaderMatches:Fishmen,Once:ready?true:null),1);
    static Ability FilterBark(Timing at)=>Plan(at,new([Draw(2),Drop,Drop],LeaderMatches:Bark));
    static Ability GreenMode(Timing at)=>Plan(at,new([Rest(6)],Alternative:[KO(6) with {Where=new(MaxCost:6,Rested:true)}]));
    public static readonly string[] Ids=[
        "OP06-001","OP06-003","OP06-006","OP06-009","OP06-011","OP06-013","OP06-014","OP06-015",
        "OP06-017","OP06-018","OP06-019","OP06-020","OP06-021","OP06-022","OP06-023","OP06-024",
        "OP06-026","OP06-028","OP06-029","OP06-030","OP06-034","OP06-035","OP06-039","OP06-041",
        "OP06-043","OP06-044","OP06-047","OP06-051","OP06-056","OP06-057","OP06-058","OP06-059",
        "OP06-060","OP06-062","OP06-063","OP06-064","OP06-065","OP06-066","OP06-068","OP06-071",
        "OP06-074","OP06-075","OP06-077","OP06-078","OP06-079","OP06-080","OP06-081","OP06-082",
        "OP06-083","OP06-086","OP06-090","OP06-092","OP06-093","OP06-095","OP06-096","OP06-098",
        "OP06-099","OP06-100","OP06-101","OP06-102","OP06-103","OP06-104","OP06-106","OP06-107",
        "OP06-109","OP06-110","OP06-111","OP06-112","OP06-114","OP06-115","OP06-116","OP06-117",
        "OP06-118","OP06-119"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP06-001"=>Has(c,Fight(Pay() with {Where=Film},new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000),
            new(Operation.AddDon,RestedEntry:true))),
        "OP06-003"=>Has(c,Play(new Instruction(Operation.DeployFromLook,3,Where:new(Kind:CardKind.Character,
            MaxBasePower:5000,AnyTraits:["RevolutionaryArmy"])))),
        "OP06-006"=>Has(c,Plan(Timing.Attack,new([new(Operation.ThroughBuff,Aim:Aim.Self,Value:1000,UntilOwnStart:true),
            new(Operation.EndTrashAlly,Where:Film)]),1)),
        "OP06-009"=>Has(c,Plan(Timing.Attack,new([new(Operation.MirrorLeader)],Once:true)),
            Plan(Timing.Blocked,new([new(Operation.MirrorLeader)],Once:true))) with {Keywords=Keyword.Blocker},
        "OP06-011"=>Has(c,Use(new Instruction(Operation.RestCost,Where:new(Names:["Uta"])),Self(5000))),
        "OP06-013"=>Has(c,Play(Search(3,Film)),Trigger(Search(3,Film))),
        "OP06-014"=>Has(c,At(Timing.OpponentAttack,new Instruction(Operation.DiscardAny,Where:Film),
            new(Operation.CombatPerCard,Aim:Aim.OwnField,Value:1000))),
        "OP06-015"=>Has(c,Use(new Instruction(Operation.TrashAllyCost,Where:new(MinPower:6000),NotSelf:false),
            Revive(Film with {MinBasePower=2000,MaxBasePower=5000}) with {RestedEntry=true})),
        "OP06-017"=>Has(c,At(Timing.Main,Take with {Mandatory=null},Power(3000)),
            At(Timing.Counter,Take with {Mandatory=null},Power(3000))),
        "OP06-018"=>Has(c,At(Timing.Main,Power(3000),Power(1000) with {MinEnemyBoard=1,EnemyBoardFilter=new(MinPower:7000)}),
            Trigger(KOPower(5000))),
        "OP06-019"=>Has(c,At(Timing.Main,KOPower(5000)),Trigger(KOPower(4000))),
        "OP06-020"=>Has(c,Plan(Timing.Main,new([new(Operation.RestSelf),Rest(3) with {OrRestDon=true},
            new(Operation.NoOwnLifeToHand)],Once:false))),
        "OP06-021"=>Has(c,Plan(Timing.Main,new([Rest(4)],Alternative:[Down(1)],Once:true))),
        "OP06-022"=>Has(c,Use(new Instruction(Operation.AttachRested,2,Where:Character,MaxOppLife:3))) with {Keywords=Keyword.DoubleAttack},
        "OP06-023"=>Has(c,Play(Pay(),new(Operation.NoAttack,Aim:Aim.EnemyField,Where:new(Rested:true,Kind:CardKind.Leader))),Trigger(Rest(4))),
        "OP06-024"=>Has(c,Plan(Timing.Played,new([new(Operation.Deploy,Where:new(Kind:CardKind.Character,
            AnyTraits:["FishMan"],MaxCost:4)),Take],LeaderMatches:Fishmen))),
        "OP06-026"=>Has(c,Play(new Instruction(Operation.Ready,Aim:Aim.Ally,Where:new(Attribute:"Slash",MaxCost:4)),
            new(Operation.LockLeaderTarget))),
        "OP06-028"=>Has(c,Fish(false)),
        "OP06-029"=>Has(c,Fish(true)),
        "OP06-030"=>Has(c,Plan(Timing.Attack,new([new(Operation.BattleGuard),
            new(Operation.ThroughBuff,Aim:Aim.Self,Value:2000,UntilOwnStart:true),Take],LeaderMatches:Fishmen))),
        "OP06-034"=>Has(c,Use(Rest(4),Self(1000),Take)),
        "OP06-035"=>Has(c,Play(new Instruction(Operation.RestCardsOrDon,2),Take)) with {Keywords=Keyword.Rush},
        "OP06-039"=>Has(c,GreenMode(Timing.Main),GreenMode(Timing.Trigger)),
        "OP06-041"=>Has(c,Play(new Instruction(Operation.Rest,Aim:Aim.EnemyUnit,All:true)),Trigger(new Instruction(Operation.PlaySelf))),
        "OP06-043"=>Has(c,Use(new Instruction(Operation.DiscardBottomCost,2),Self(3000))) with {Keywords=Keyword.Blocker},
        "OP06-044"=>Has(c,Plan(Timing.EnemyEvent,new([new(Operation.OpponentHandBottom)],OwnTurnOnly:true,Once:true))),
        "OP06-047"=>Has(c,Play(new Instruction(Operation.ResetOpponentHand,5))),
        "OP06-051"=>Has(c,Play(Pay(2),new(Operation.OpponentReturnCharacter))),
        "OP06-056"=>Has(c,At(Timing.Main,Bottom(2) with {Count=2,SecondMaxCost=1}),Trigger(Bottom(2) with {Count=2,SecondMaxCost=1})),
        "OP06-057"=>Has(c,At(Timing.Main,Power(1000),new(Operation.DeployTop,Where:new(Kind:CardKind.Character,MinCost:2,MaxCost:2))),
            Trigger(new Instruction(Operation.Deploy,Where:new(Kind:CardKind.Character,MinCost:2,MaxCost:2)))),
        "OP06-058"=>Has(c,At(Timing.Main,Bottom(6) with {Count=2,Aim=Aim.BothCharacters}),Trigger(Bottom(5) with {Aim=Aim.BothCharacters})),
        "OP06-059"=>Has(c,At(Timing.Counter,Power(1000),Draw()),Trigger(new Instruction(Operation.ReorderTop,5))),
        "OP06-060"=>Has(c,Suit("Vinsmoke Ichiji",7)),
        "OP06-062"=>Has(c,Play(Return,Pay(2),Judge,Judge,Judge,Judge),Use(Return,new(Operation.RestDon))),
        "OP06-063"=>Has(c,Play(Pay(),Recover(new(Kind:CardKind.Character,AnyTraits:["VinsmokeFamily"],MaxBasePower:4000)) with {NoMoreDon=true})),
        "OP06-064"=>Has(c,Suit("Vinsmoke Niji",5)),
        "OP06-065"=>Has(c,Plan(Timing.Played,new([KO(2) with {NoMoreDon=true}],
            Alternative:[new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:4),NoMoreDon:true)]))),
        "OP06-066"=>Has(c,Suit("Vinsmoke Yonji",4)),
        "OP06-068"=>Has(c,Suit("Vinsmoke Reiju",4)),
        "OP06-071"=>Has(c,Play(Return,Recover(Film with {MaxCost=4,Kind=CardKind.Character}) with {LeaderMatches=Film},
            Recover(Film with {MaxCost=4,Kind=CardKind.Character}))),
        "OP06-074"=>Has(c,Play(Return,new(Operation.Silence,Aim:Aim.EnemyUnit,KOAtPower:5000))),
        "OP06-075"=>Has(c,Play(Return,Rest(2,2))),
        "OP06-077"=>Has(c,At(Timing.Main,Bottom(5) with {NoMoreDon=true}),Trigger(Bottom(4))),
        "OP06-078"=>Has(c,At(Timing.Main,Search(5,Germa with {ExcludedName="GERMA 66"})),Trigger(Draw())),
        "OP06-079"=>Has(c,Plan(Timing.Main,new([Pay() with {RestSource=true},Search(3,Germa)],Once:false))),
        "OP06-080"=>Has(c,Plan(Timing.Attack,new([Pay() with {Pay=2},new(Operation.Mill,2),Revive(Bark with {MaxCost=4})]),1)),
        "OP06-081"=>Has(c,Play(Retrieve(),KO(2))),
        "OP06-082"=>Has(c,FilterBark(Timing.Played),FilterBark(Timing.KnockedOut)),
        "OP06-083"=>Has(c,Plan(Timing.Main,new([new(Operation.KnockOutCost,Where:Bark),
            new(Operation.SilenceSelf)],Once:false))) with {Modifiers=new(CantAttack:true)},
        "OP06-086"=>Has(c,Play(Revive(new(MaxCost:4)),Revive(new(MaxCost:4)) with {RestedEntry=true,PairMaxCost=2})),
        "OP06-090"=>Has(c,Play(Retrieve(),Recover(Bark with {ExcludedName="Dr. Hogback"}))),
        "OP06-092"=>Has(c,Plan(Timing.Played,new([new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxCost:4))],
            Alternative:[new(Operation.OpponentRecycle,3)]))),
        "OP06-093"=>Has(c,Plan(Timing.Played,new([new(Operation.OpponentDiscard)],MinEnemyHand:5,Alternative:[Down(3)]))),
        "OP06-095"=>Has(c,At(Timing.Main,Lead,Shadows),At(Timing.Counter,Lead,Shadows),Trigger(Draw(2),Drop)),
        "OP06-096"=>Has(c,At(Timing.Counter,Take with {Mandatory=null},GuardBoard),Trigger(Take with {Mandatory=null},GuardBoard)),
        "OP06-098"=>Has(c,Plan(Timing.Main,new([new(Operation.RestSelf,Pay:1),
            Revive(Bark with {MaxCost=2}) with {LeaderMatches=Bark,RestedEntry=true}],Once:false))),
        "OP06-099"=>Has(c,Play(Inspect)),
        "OP06-100"=>Has(c,Plan(Timing.Attack,new([Pay(),new(Operation.KnockOut,Aim:Aim.EnemyUnit,MaxCostByLife:LifeCount.Opponent)]),2),LowLife),
        "OP06-101"=>Has(c,Play(new Instruction(Operation.GrantBanish,Aim:Aim.OwnField)),Trigger(KO(5))),
        "OP06-102"=>Has(c,Use(StageCost,KO(2)),OwnLowLife),
        "OP06-103"=>Has(c,Fight(Pay(2),new(Operation.CharacterToLife,Where:new(MinPower:0,MaxPower:0),OwnLifeEdges:true)),LowLife),
        "OP06-104"=>Has(c,At(Timing.KnockedOut,new Instruction(Operation.Heal,MaxOppLife:3)),LowLife),
        "OP06-106"=>Has(c,Play(new Instruction(Operation.TakeLifeCost),new(Operation.HandToLife))),
        "OP06-107"=>Has(c,Play(new Instruction(Operation.CharacterToLife,Where:new(AnyTraits:["LandOfWano"],
            ExcludedName:"Kouzuki Momonosuke"),OwnLifeEdges:true))) with {Keywords=Keyword.Blocker},
        "OP06-109"=>Has(c,LowLife) with {Modifiers=new(EnemyLifeLimit:3,EffectImmuneAttached:2)},
        "OP06-110"=>Has(c,LowLife) with {Modifiers=new(AttackActive:true,MinAttached:2)},
        "OP06-111"=>Has(c,Use(StageCost,Rest(4)),OwnLowLife),
        "OP06-112"=>Has(c,Fight(Pay(),new(Operation.RestDon)),LowLife),
        "OP06-114"=>Has(c,Play(StageCost,Search(5,new(Names:["Upper Yard"],AnyTraits:["ShandoraWarrior"])))),
        "OP06-115"=>Has(c,At(Timing.Counter,Pay(),new(Operation.CombatBoost,Aim:Aim.OwnField,Value:3000)),
            Trigger(new Instruction(Operation.Heal,AtMostLife:0),Drop)),
        "OP06-116"=>Has(c,Plan(Timing.Main,new([KO(5)],Alternative:[new(Operation.DirectDamage,MinOppLife:1,MaxOppLife:1),Take])),Trigger(Draw())),
        "OP06-117"=>Has(c,Use(new Instruction(Operation.RestCost,2,Where:new(Names:["Enel","The Ark Maxim"]),SourceOnly:true),
            KO(2) with {All=true})),
        "OP06-118"=>Has(c,Plan(Timing.Attack,new([new(Operation.PayDon),Reselect],Once:true)),
            new(Timing.Main,Operation.Sequence,1,DonCost:2,Plan:new([Reselect],Once:true))),
        "OP06-119"=>Has(c,Play(new Instruction(Operation.DeployTop,Where:new(Kind:CardKind.Character,MaxCost:9,ExcludedName:"Sanji")))),
        _=>throw new ArgumentException(c.Id)
    };
}
