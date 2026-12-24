namespace CardLab;

internal static class FirstRed
{
    sealed record Entry(Ability[]? Rules=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);
    static Ability At(Timing timing,params Instruction[] steps)=>new(timing,Operation.Sequence,1,Plan:new(steps));
    static Instruction KO(int power)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:power));
    static Instruction Weaken(int amount)=>new(Operation.ReducePower,Aim:Aim.EnemyField,Value:amount);
    static readonly Instruction Discard=new(Operation.DiscardCost);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal){
        ["OP01-001"]=new(Modifiers:new(FriendlyPower:1000,FriendlyFilter:new(Kind:CardKind.Character),MinAttached:1)),
        ["OP01-002"]=new([new(Timing.Main,Operation.Sequence,1,DonCost:2,Plan:new([
            new(Operation.ReturnCost,Mandatory:true),
            new(Operation.Deploy,Where:new(MaxCost:5),DifferentColor:true)
        ],MinBoard:5))]),
        ["OP01-003"]=new([At(Timing.Main,new Instruction(Operation.TurnBoost,Aim:Aim.Ally,Value:1000,ReadyFirst:true,
            Where:new(MaxCost:5,AnyTraits:["Supernovas","StrawHatCrew"]))) with {DonCost=4}]),
        ["OP01-005"]=new([At(Timing.Played,new Instruction(Operation.Recover,
            Where:new(Kind:CardKind.Character,Color:"Red",MaxCost:3,ExcludedName:"Uta")))]),
        ["OP01-007"]=new([At(Timing.KnockedOut,KO(4000))]),
        ["OP01-009"]=new([At(Timing.Trigger,new Instruction(Operation.PlaySelf))]),
        ["OP01-011"]=new([At(Timing.Played,new(Operation.HandBottom,OptionalTarget:true),new(Operation.Draw))]),
        ["OP01-014"]=new([At(Timing.Blocked,new Instruction(Operation.Deploy,Where:new(Color:"Red",MaxCost:2)))
            with {MinAttached=1}],Keyword.Blocker),
        ["OP01-015"]=new([At(Timing.Attack,Discard,new(Operation.Recover,
            Where:new(Kind:CardKind.Character,AnyTraits:["StrawHatCrew"],MaxCost:4,ExcludedName:"Tony Tony.Chopper")))
            with {MinAttached=1}]),
        ["OP01-017"]=new([At(Timing.Attack,KO(3000)) with {MinAttached=1}]),
        ["OP01-020"]=new([At(Timing.Main,new(Operation.RestSelf),new(Operation.TurnBoost,Aim:Aim.OwnField,Value:2000))]),
        ["OP01-021"]=new(Modifiers:new(AttackActive:true,MinAttached:1)),
        ["OP01-024"]=new([At(Timing.Main,new Instruction(Operation.AttachRested,2,SourceOnly:true))],
            Modifiers:new(ImmuneVsCharacterAttribute:"Strike",MinAttached:2)),
        ["OP01-026"]=new([At(Timing.Counter,new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000),KO(4000)),
            At(Timing.Trigger,Weaken(10000))]),
        ["OP01-028"]=new([At(Timing.Counter,Weaken(2000)),At(Timing.Trigger,Weaken(2000))]),
        ["OP01-029"]=new([At(Timing.Counter,new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000,DoubleAtLife:2)),
            At(Timing.Trigger,new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000))]),
        ["OP01-120"]=new([At(Timing.Attack,new Instruction(Operation.RestrictBlock,Where:new(MaxPower:2000)))],Keyword.Rush)
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var rule)
        ?c with {Abilities=rule.Rules,Keywords=c.Keywords|rule.Keywords,Modifiers=rule.Modifiers}:c;
}
