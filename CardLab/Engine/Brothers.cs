namespace CardLab;

internal static class Brothers
{
    sealed record Entry(Ability Ability,Keyword Keywords=Keyword.None);
    static Ability Play(params Instruction[] steps)=>new(Timing.Played,Operation.Sequence,1,Plan:new(steps));

    static readonly Instruction PayLife=new(Operation.TrashLifeCost);
    static readonly Instruction Child=new(Operation.Deploy,DistinctNames:true,
        Where:new(Kind:CardKind.Character,MinCost:2,MaxCost:2,Names:["Sabo","Portgas.D.Ace","Monkey.D.Luffy"]));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST13-005"]=new(Play(PayLife,new Instruction(Operation.HandToLife,PublicReveal:true,
            Where:new(Kind:CardKind.Character,MinCost:5,MaxCost:5))),Keyword.Blocker),
        // Each step can stop the sequence. Distinctness concerns only the
        // names played by this effect, regardless of later board replacement.
        ["ST13-006"]=new(Play(Child,Child,Child),Keyword.Blocker),
        ["ST13-008"]=new(Play(PayLife,new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:5)))),
        ["ST13-009"]=new(Play(new Instruction(Operation.FlipLifeDownCost),
            new Instruction(Operation.OppTrashLife,MinEnemyHand:7,OptionalTarget:true))),
        ["ST13-015"]=new(new(Timing.Main,Operation.Sequence,1,Plan:new([
            new(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.Self,Value:2000),
            new(Operation.Draw,MinLife:1),
            new(Operation.TrashTopLife)
        ],Once:true)))
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=[entry.Ability],Keywords=entry.Keywords}
        : c;
}
