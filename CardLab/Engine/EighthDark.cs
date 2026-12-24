namespace CardLab;

internal static class EighthDark
{
    static Ability Plan(Timing when,EffectPlan plan,int attached=0)=>
        new(when,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Ability At(Timing when,params Instruction[] steps)=>Plan(when,new(steps));
    static Ability[] OnPlayAndTrigger(params Instruction[] steps)=>
        [At(Timing.Played,steps),Plan(Timing.Trigger,new(steps,UsesOnPlay:true))];
    static Instruction KO(int cost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction Guard(int value)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:value);
    static Instruction Revive(Filter filter)=>new(Operation.FromTrash,Where:filter with {Kind=CardKind.Character});
    static Instruction DrawTwo=>new(Operation.Draw,2);
    static Instruction Drop=>new(Operation.Discard);
    static Instruction PayThree=>new(Operation.TrashToBottomCost,3);
    static Filter Shandora=>new(AnyTraits:["ShandoraWarrior"]);
    static Filter UpperYard=>new(Kind:CardKind.Stage,Names:["Upper Yard"]);
    static Instruction DeployStage=>new(Operation.DeployPermanent,Where:UpperYard);
    static Ability ImperialFlame(Timing when)=>At(when,PayThree,KO(2));
    static Ability Seraphim(params Instruction[] afterEntry)=>At(Timing.Trigger,
        [new(Operation.DiscardCost),new(Operation.PlayTrigger,AtMostLife:2),..afterEntry]);

    public static readonly string[] Ids=[
        "OP08-081","OP08-084","OP08-090","OP08-092","OP08-094","OP08-095","OP08-096",
        "OP08-097","OP08-098","OP08-105","OP08-106","OP08-110","OP08-111","OP08-112",
        "OP08-113","OP08-114","OP08-115","OP08-116","OP08-117","OP08-119"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP08-081"=>c with {Abilities=[At(Timing.Attack,
            PayThree with {Where=new(AnyTraits:["CP0","CP7","CP9","FormerCP9"])},KO(0))]},
        "OP08-084"=>c with {Modifiers=new(FieldCost:4),Abilities=[Plan(Timing.Main,new([
            new(Operation.RestSelf),new(Operation.Draw),Drop,KO(3)],Once:false))]},
        "OP08-090"=>c with {Abilities=[At(Timing.Played,Revive(new(AnyTraits:["Smile"],MaxCost:2)))]},
        "OP08-092"=>c with {Abilities=[At(Timing.Played,Revive(new(Names:["Ulti"],MaxCost:4)))]},
        "OP08-094"=>c with {Abilities=[ImperialFlame(Timing.Main),ImperialFlame(Timing.Counter),ImperialFlame(Timing.Trigger)]},
        "OP08-095"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.ThroughBuff,Aim:Aim.Ally,Value:2000,TrashAtLeast:10)),
            At(Timing.Trigger,new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Value:2000))]},
        "OP08-096"=>c with {Abilities=[At(Timing.Counter,new(Operation.Mill,Where:new(MinCost:6)),Guard(5000)),
            At(Timing.Trigger,Revive(new(Color:"Black",MaxCost:3)))]},
        "OP08-097"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:2),KO(0)],
            RequiresLeaderTrait:"AnimalKingdomPirates")),At(Timing.Trigger,KO(3))]},
        "OP08-098"=>c with {Abilities=[Plan(Timing.Attack,new([
            new(Operation.Deploy,Where:Shandora with {Kind=CardKind.Character},MaxCostByOwnDon:true,ContinueIfDeployed:true),
            new(Operation.TakeLifeCost,TopOnly:true,Mandatory:true)]),1)]},
        "OP08-105"=>c with {Abilities=[Plan(Timing.RivalLostLife,new([DrawTwo,Drop],OwnTurnOnly:true,Once:true),1),
            At(Timing.Trigger,DrawTwo,Drop)]},
        "OP08-106"=>c with {Abilities=OnPlayAndTrigger(new(Operation.DiscardCost,Where:new(OrTrigger:true)),
            KO(5),new(Operation.Draw,MaxHand:3))},
        "OP08-110"=>c with {Abilities=[At(Timing.Played,new(Operation.Search,5,Where:UpperYard),DeployStage)]},
        "OP08-111"=>c with {Abilities=[Plan(Timing.Attack,new([new(Operation.RestrictBlock,Where:new())]),1),Seraphim()]},
        "OP08-112"=>c with {Abilities=OnPlayAndTrigger(new Instruction(Operation.NoAttack,Aim:Aim.EnemyUnit,
            Where:new(MaxCost:6,ExcludedName:"Monkey.D.Luffy")))},
        "OP08-113"=>c with {Abilities=[Seraphim(KO(3))]},
        "OP08-114"=>c with {Modifiers=new(MinAttached:1,FewerLifeThanRival:true,BothTurnPower:2000,BattleAttributeImmunity:"Slash"),
            Abilities=[Seraphim()]},
        "OP08-115"=>c with {Abilities=[Plan(Timing.Counter,new([Guard(3000),DeployStage],LeaderMatches:Shandora)),
            At(Timing.Trigger,DrawTwo,Drop)]},
        "OP08-116"=>c with {Abilities=[At(Timing.Counter,Guard(4000),new(Operation.TakeLifeCost),new(Operation.HandFaceLife,Where:Shandora))]},
        "OP08-117"=>c with {Abilities=[At(Timing.Main,new(Operation.TrashLifeCost,TopOnly:true),KO(7)),
            At(Timing.Trigger,new(Operation.TakeLifeCost,TopOnly:true),new(Operation.HandToLife))]},
        "OP08-119"=>c with {Abilities=[At(Timing.Attack,new(Operation.ReturnDonCost,10),
            new(Operation.KnockOut,Aim:Aim.BothCharacters,All:true,NotSelf:true),
            new(Operation.Heal),new(Operation.OppTrashLife,OptionalTarget:true))]},
        _=>throw new ArgumentException(c.Id)
    };
}
