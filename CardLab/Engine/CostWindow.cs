namespace CardLab;

internal static class CostWindow
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null);
    static Ability At(Timing timing,EffectPlan plan)=>new(timing,Operation.Sequence,1,Plan:plan);
    static readonly Filter BlackCrew=new(Kind:CardKind.Character,Color:"Black",AnyTraits:["StrawHatCrew"]);
    static readonly Instruction RaiseCrew=new(Operation.ThroughCostBoost,Aim:Aim.Ally,Where:BlackCrew,Value:2);
    static readonly Instruction Rest=new(Operation.RestSelf);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST14-001"]=new(Modifiers:new(MinAttached:1,FriendlyCost:1,AllyCostForPower:8,BothTurnPower:1000)),
        ["ST14-004"]=new([At(Timing.Main,new([RaiseCrew],Once:true))]),
        ["ST14-008"]=new([At(Timing.Main,new([Rest,RaiseCrew,new(Operation.Draw,MinAllyCost:8),new(Operation.Discard)]))]),
        ["ST14-009"]=new(Modifiers:new(MinAttached:1,OpponentOnly:true,AllyCostThreshold:6,
            EnemyTurnPower:2000,OpponentEffectKOImmune:true)),
        ["ST14-011"]=new([At(Timing.Main,new([Rest,RaiseCrew]))]),
        ["ST14-012"]=new(Modifiers:new(AllyCostThreshold:10,Rush:true)),
        ["ST14-016"]=new([
            At(Timing.Main,new([new(Operation.Draw),new(Operation.ThroughCostBoost,Aim:Aim.Ally,Value:3)])),
            At(Timing.Trigger,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:3))]))
        ]),
        ["ST14-017"]=new([At(Timing.Played,new([new(Operation.Draw)],RequiresLeaderTrait:"StrawHatCrew"))],
            new(FriendlyCost:1,FriendlyCostFilter:BlackCrew))
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var e)?c with {Abilities=e.Abilities,Modifiers=e.Modifiers}:c;
}
