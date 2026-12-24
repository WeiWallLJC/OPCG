namespace CardLab;

internal static partial class EarlyDark
{
    static Filter CP=>new(AnyTraits:["CP0","CP7","CP9","FormerCP9"]);
    static Instruction PayCP=>new(Operation.TrashToBottomCost,2,Where:CP);
    static Instruction FromTop(int count,Filter cards)=>new(Operation.DeployFromLook,count,
        Where:cards with {Kind=CardKind.Character},TrashRemaining:true);
    static Instruction SearchTrash(int count,Filter cards)=>new(Operation.SearchTrash,count,Where:cards);
    static Instruction Drop=>new(Operation.Discard);
    static Instruction Guard(int power)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:power);
    static Instruction DiscardTrigger=>new(Operation.DiscardCost,Where:new(OrTrigger:true));
    static Instruction LifeCost=>new(Operation.TakeLifeCost);
    static Instruction Inspect=>new(Operation.InspectLife);
    static Instruction Heal=>new(Operation.Heal);
    static Instruction DiscardLife(int min=0)=>new(Operation.OppTrashLife,OptionalTarget:true,MinOppLife:min==0?null:min);
    static Ability DiscardAndPlay=>At(Timing.Trigger,Discard(),new(Operation.PlayTrigger));
    static Filter Linlin=>new(Names:["Charlotte Linlin"]);
    static Filter BigMom=>new(AnyTraits:["BigMomPirates"]);
    static Instruction ToLife(Filter where)=>new(Operation.CharacterToLife,Where:where,EnemyLifeEdges:true);
    static Card Pillars(Card c)=>c.Id switch{
        "OP03-078"=>c with {Modifiers=new(MinAttached:1,RivalCharacterCost:-3),Abilities=[
            At(Timing.Played,new Instruction(Operation.RandomDiscard,2,MinEnemyHand:6))]},
        "OP03-079"=>c with {Modifiers=new(BattleImmuneAtDon:0,MinAttached:1)},
        "OP03-080"=>c with {Abilities=[At(Timing.Played,PayCP,KO(3))]},
        "OP03-081"=>c with {Abilities=[At(Timing.Played,Draw(2),Drop,Drop,Reduce(2))]},
        "OP03-083"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.Search,5,SearchLimit:2,TrashSelected:true))]},
        "OP03-086"=>c with {Abilities=[Plan(Timing.Played,new([SearchTrash(3,CP with {ExcludedName="Spandam"})],LeaderMatches:CP))]},
        "OP03-088"=>c with {Keywords=Keyword.Blocker,Modifiers=new(EffectKOImmune:true)},
        "OP03-089"=>c with {Abilities=[At(Timing.Played,SearchTrash(3,new(AnyTraits:["Navy"],ExcludedName:"Brannew")))]},
        "OP03-090"=>c with {Modifiers=new(Blocker:true,MinAttached:1),Abilities=[
            At(Timing.KnockedOut,new Instruction(Operation.FromTrash,Where:CP with {Kind=CardKind.Character,MaxCost=4},RestedEntry:true))]},
        "OP03-091"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.ZeroCost,Aim:Aim.EnemyUnit,Where:new(Vanilla:true)))]},
        "OP03-092"=>c with {Abilities=[At(Timing.Played,PayCP,new(Operation.GrantRush,Aim:Aim.Self))]},
        "OP03-094"=>c with {Abilities=[Plan(Timing.Main,new([FromTop(5,CP with {MaxCost=5})],LeaderMatches:CP)),
            At(Timing.Trigger,new Instruction(Operation.FromTrash,Where:new(MaxCost:3,Kind:CardKind.Character,Color:"Black")))]},
        "OP03-095"=>c with {Abilities=[At(Timing.Main,Reduce(2) with {Count=2}),At(Timing.Trigger,new Instruction(Operation.OpponentDiscard))]},
        "OP03-096"=>c with {Abilities=[Plan(Timing.Main,new([KO(0)],Alternative:[new(Operation.StageKO,Where:new(MaxCost:3))])),
            At(Timing.Trigger,Draw(2))]},
        "OP03-097"=>c with {Abilities=[At(Timing.Counter,Discard(),Guard(3000)),At(Timing.Trigger,Draw(),KO(1))]},
        "OP03-098"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.RestSelf),Reduce(2) with {LeaderMatches=CP}],Once:false)),TriggerPlay]},
        "OP03-099"=>c with {Abilities=[Plan(Timing.Attack,new([Inspect,Combat(1000)]),1)]},
        "OP03-100"=>c with {Abilities=[At(Timing.Trigger,new Instruction(Operation.TrashLifeCost),new(Operation.PlayTrigger))]},
        "OP03-102"=>c with {Abilities=[Plan(Timing.Attack,new([LifeCost,Heal]),2)]},
        "OP03-104"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.Played,Inspect)]},
        "OP03-105"=>c with {Abilities=[Plan(Timing.Attack,new([DiscardTrigger,Combat(3000)]),1)]},
        "OP03-108"=>c with {Modifiers=new(FewerLifeThanRival:true,MinAttached:1,BothTurnPower:1000,DoubleAttached:1),
            Abilities=[DiscardAndPlay]},
        "OP03-109"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.TrashLifeCost),Heal)]},
        "OP03-110"=>c with {Abilities=[At(Timing.Attack,LifeCost,Combat(2000)),DiscardAndPlay]},
        "OP03-113"=>c with {Abilities=[At(Timing.KnockedOut,new Instruction(Operation.Search,3,Where:BigMom)),DiscardAndPlay]},
        "OP03-114"=>c with {Abilities=[Plan(Timing.Played,new([Heal,DiscardLife()],LeaderMatches:BigMom))]},
        "OP03-115"=>c with {Abilities=[At(Timing.Played,DiscardTrigger,KO(1))]},
        "OP03-116"=>c with {Abilities=[At(Timing.Played,Draw(3),Drop,Drop),TriggerPlay]},
        "OP03-117"=>c with {Abilities=[Plan(Timing.Main,new([new(Operation.RestSelf),
            new(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.OwnField,Where:Linlin,Value:1000)],Once:false)),TriggerPlay]},
        "OP03-118"=>c with {Abilities=[At(Timing.Counter,Guard(5000)),At(Timing.Trigger,Discard(2),Heal)]},
        "OP03-119"=>c with {Abilities=[At(Timing.Main,KO(4) with {LessLife=true}),
            At(Timing.Trigger,new Instruction(Operation.Deploy,Where:new(Kind:CardKind.Character,OrTrigger:true,MaxCost:4)))]},
        "OP03-120"=>c with {Abilities=[At(Timing.Main,DiscardLife(4)),At(Timing.Trigger,DiscardLife(4))]},
        "OP03-121"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.TrashLifeCost,TopOnly:true),KO(5)),At(Timing.Trigger,KO(5))]},
        "OP03-123"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.CharacterToLife,Where:new(MaxCost:8),BothLifeEdges:true))]},
        _=>throw new ArgumentException(c.Id)
    };
}
