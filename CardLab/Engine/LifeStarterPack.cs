namespace CardLab;

// Multiple life-area choices share the same projection, queue and payment code.
internal static class LifeStarterPack
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null);
    static Ability At(Timing timing,params Instruction[] steps)=>new(timing,Operation.Sequence,1,Plan:new(steps));
    static Ability Attack(int don,params Instruction[] steps)=>At(Timing.Attack,steps) with {MinAttached=don};
    static readonly Instruction Draw=new(Operation.Draw),Take=new(Operation.TakeLifeCost),
        TakeRest=Take with {RestSource=true}, Inspect=new(Operation.InspectLife), Heal=new(Operation.Heal),
        CostTwo=new(Operation.DiscardCost,2),TheirChoice=new(Operation.OpponentChoice),ToHand=new(Operation.TriggerToHand);
    static Instruction KO(int n)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:n));
    static Instruction Guard(int n)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:n);
    static readonly Dictionary<string,Entry> Book=new(){
        ["ST06-015"]=new([At(Timing.Main,Draw,new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:2)),
            At(Timing.Trigger,new Instruction(Operation.OpponentDiscard))]),
        ["ST07-001"]=new([Attack(2,Take,new(Operation.HandToLife,AtMostLife:2))]),
        ["ST07-003"]=new([At(Timing.Played,Inspect,new(Operation.GrantRush,Aim:Aim.Self,LessLife:true))]),
        ["ST07-004"]=new([Attack(1,Take,new(Operation.GrantBanish,Aim:Aim.Self),new(Operation.TurnBoost,Aim:Aim.Self,Value:1000))]),
        ["ST07-005"]=new([Attack(1,Take,Heal)]),
        ["ST07-008"]=new([At(Timing.Played,Inspect)]),
        ["ST07-009"]=new([At(Timing.Main,TakeRest,KO(3)),At(Timing.Trigger,new(Operation.DiscardCost),new(Operation.PlayTrigger))]),
        ["ST07-010"]=new([At(Timing.Played,TheirChoice)]),
        ["ST07-015"]=new([At(Timing.Main,TheirChoice),At(Timing.Trigger,TheirChoice)]),
        ["ST07-016"]=new([At(Timing.Counter,Inspect,Guard(2000)),At(Timing.Trigger,Draw,Inspect)]),
        ["ST07-017"]=new([At(Timing.Main,TakeRest,new(Operation.CharacterToLife,Where:new(MinCost:3,MaxCost:3))),
            At(Timing.Trigger,new Instruction(Operation.PlaySelf))]),
        ["ST08-001"]=new([new(Timing.AnyKO,Operation.Sequence,1,
            Plan:new([new(Operation.AttachRested,Where:new(Kind:CardKind.Leader))],OwnTurnOnly:true))]),
        ["ST08-013"]=new([At(Timing.AfterCharacterBattle,new Instruction(Operation.TradeKO)) with {MinAttached=1}]),
        ["ST09-002"]=new([At(Timing.Trigger,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:2)),ToHand)]),
        ["ST09-005"]=new([At(Timing.KnockedOut,CostTwo,Heal)],new(DoubleAttached:1)),
        ["ST09-009"]=new([At(Timing.Trigger,KO(1),ToHand)]),
        ["ST09-010"]=new(Modifiers:new(SaveByLife:true)),
        ["ST09-014"]=new([At(Timing.Counter,new Instruction(Operation.ReducePower,Aim:Aim.EnemyField,Value:3000,AtMostLife:2)),
            At(Timing.Trigger,CostTwo,Heal)]),
        ["ST09-015"]=new([At(Timing.Counter,Guard(4000),new(Operation.CharacterToLife,Where:new(MaxCost:3),EnemyLifeEdges:true,AtMostLife:2)),
            At(Timing.Trigger,Draw)]),
        ["OP04-041"]=new([At(Timing.Played,CostTwo,new(Operation.Search,5,Where:new(AnyTraits:["EastBlue"])))]),
        ["OP10-028"]=new([At(Timing.Main,new(Operation.TrashSelf,Pay:2),
            new(Operation.Search,5,Where:new(AnyTraits:["NineRedScabbards"]),SearchLimit:2))]),
        ["OP18-061"]=new([At(Timing.Played,new Instruction(Operation.Search,5,Where:new(AnyTraits:["WaterSeven"],OrStage:true),SearchLimit:2))])
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>c with {Abilities=Book[c.Id].Abilities,Modifiers=Book[c.Id].Modifiers};
}
