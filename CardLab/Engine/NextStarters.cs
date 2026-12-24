namespace CardLab;

internal static class NextStarters
{
    sealed record Entry(Ability[] Abilities,Continuous? Modifiers=null,Keyword Keywords=Keyword.None);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Recycle(Instruction effect)=>At(Timing.Main,
        new([new(Operation.TrashToBottomCost),effect],Once:true,MinTrash:1));
    static readonly Instruction Discard=new(Operation.DiscardCost);
    static readonly Filter Small=new(MaxPower:4000);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        // Smoker gates only the on-play reduction, not the first-turn removal.
        ["ST19-003"]=new([
            At(Timing.Played,new([new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:4)],LeaderNames:["Smoker"])),
            At(Timing.Main,new([new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxCost:0))],
                Once:true,EntryTurnOnly:true))
        ]),
        ["ST19-004"]=new([Recycle(new(Operation.AttachRested))],
            new(FieldCost:4,MinAttached:1,OpponentOnly:true)),
        ["ST19-005"]=new([Recycle(new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:1))],Keywords:Keyword.Blocker),
        ["ST20-002"]=new([At(Timing.Trigger,new([Discard,new(Operation.PlayTrigger)]))],
            new(SaveByTopLifeEffect:true)),
        ["ST20-005"]=new([At(Timing.Played,new([Discard,new(Operation.OppDiscardOrLife,2)]))]),
        ["ST21-016"]=new([
            At(Timing.Main,new([new(Operation.TurnBoost,Aim:Aim.OwnField,Value:1000),
                new(Operation.NoBlock,Aim:Aim.EnemyUnit,Where:Small)])),
            At(Timing.Trigger,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:Small)]))
        ])
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var e)
        ?c with {Abilities=e.Abilities,Modifiers=e.Modifiers,Keywords=c.Keywords|e.Keywords}:c;
}
