namespace CardLab;

internal static class FinalStarters
{
    static Ability Do(Timing t,EffectPlan plan,int attached=0)=>
        new(t,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Instruction KO(int max)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:max));
    public static readonly string[] Ids=["ST10-002","ST10-006","ST10-010","ST10-016","ST11-001","ST11-003"];
    public static Card Define(Card c)=>c.Id switch{
        "ST10-002"=>c with {Abilities=[Do(Timing.Main,new([new(Operation.AddDon)],MinDon:8,OrNoDon:true))]},
        "ST10-006"=>c with {Keywords=Keyword.Rush,Abilities=[Do(Timing.EnemyBlock,new([KO(8000)],Once:true))]},
        "ST10-010"=>c with {Keywords=Keyword.Blocker,Abilities=[Do(Timing.Played,new([
            new(Operation.ReturnDonCost),new(Operation.RandomDiscard,2,MinEnemyHand:7)
        ]))]},
        "ST10-016"=>c with {Abilities=[
            Do(Timing.Main,new([KO(7000)])),Do(Timing.Trigger,new([new(Operation.OwnEndBoost,Aim:Aim.Leader,Value:1000)]))
        ]},
        "ST11-001"=>c with {Abilities=[Do(Timing.Attack,new([
            new(Operation.Search,Where:new(AnyTraits:["FILM"]),PublicReveal:true)
        ],Once:true),1)]},
        "ST11-003"=>c with {Abilities=[Do(Timing.Main,new([
            new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:5))
        ],LeaderNames:["Uta"],Alternative:[
            new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:5))
        ]))]},
        _=>throw new ArgumentException(c.Id)
    };
}
