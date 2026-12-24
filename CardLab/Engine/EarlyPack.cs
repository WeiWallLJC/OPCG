namespace CardLab;

// Corrections for early prints where the local action data loses information.
// The ordinary reviewed translations are in inputs/reviewed-early.tsv.
internal static class EarlyPack
{
    sealed record Entry(Ability[]? Abilities=null, Keyword Keywords=Keyword.None,
        Continuous? Modifiers=null, string[]? Aliases=null);

    const string Oden="Kouzuki Oden";
    static readonly Filter Whitebeard=new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    static readonly Filter CipherPol=new(AnyTraits:["CP0","CP6","CP7","CP8","CP9","FormerCP9"]);
    static readonly Filter Alabasta=new(AnyTraits:["AlabastaKingdom"]);

    static Ability At(Timing when, EffectPlan plan, int attached=0)=>
        new(when,Operation.Sequence,1,MinAttached:attached,Plan:plan);

    // Check the leader at resolution so players may still use the event.
    // Main, counter (when present) and life trigger resolve the same instruction.
    static Ability[] Debuff(Filter leader, int count, int power, params Timing[] timings)
    {
        var step=new Instruction(Operation.ReducePower,count,Aim.EnemyUnit,Value:power,LeaderMatches:leader);
        return timings.Select(t=>At(t,new([step]))).ToArray();
    }

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP01-046"]=new([
            At(Timing.Attack,new([new(Operation.ReadyDon,2)],LeaderNames:[Oden]),attached:1)
        ]),
        ["OP02-042"]=new([
            At(Timing.Played,new([new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:6))]))
        ],Aliases:[Oden]),
        ["OP02-052"]=new([
            At(Timing.Played,new([new(Operation.Draw,2),new(Operation.Discard)],FieldNames:["Mohji"]))
        ]),
        ["OP03-017"]=new(Debuff(Whitebeard,1,4000,Timing.Main,Timing.Counter,Timing.Trigger)),
        ["OP03-093"]=new([
            At(Timing.Played,new([
                new(Operation.DiscardCost),
                new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:1),LeaderMatches:CipherPol)
            ]))
        ]),
        ["OP04-018"]=new(Debuff(Alabasta,2,2000,Timing.Main,Timing.Trigger)),
        ["OP05-112"]=new([
            At(Timing.KnockedOut,new([new(Operation.Deploy,
                Where:new(Kind:CardKind.Character,MinCost:1,MaxCost:1,AnyTraits:["SkyIsland"]))]))
        ],Keyword.Blocker),
        ["OP08-006"]=new(Modifiers:new(OwnTurnPower:2000,TrashNames:["Kuromarimo","Chess"]))
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers,Aliases=entry.Aliases}
        : c;
}
