namespace CardLab;

// Card definitions for yamato.deck. Printed data and identity come from the
// reviewed catalog. The referee owns payment, target selection and timing.
internal static class WanoPack
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    const string Wano="LandOfWano",Momo="Kouzuki Momonosuke",Yamato="Yamato";
    static readonly Filter WanoCard=new(AnyTraits:[Wano]);
    static readonly Filter SmallWano=WanoCard with {Kind=CardKind.Character,MaxCost=6};
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Instruction TrashSelf=new(Operation.TrashSelf);
    static readonly Instruction PlaySmall=new(Operation.FromTrash,Where:SmallWano);

    static Ability At(Timing timing,EffectPlan plan)=>new(timing,Operation.Sequence,1,Plan:plan);
    static Ability Run(Timing timing,params Instruction[] steps)=>At(timing,new(steps));
    static Ability Search(int depth,string? except=null)=>At(Timing.Played,new(
        [new(Operation.SearchTrash,depth,Where:WanoCard with {ExcludedName=except})],RequiresLeaderTrait:Wano));
    static readonly Ability Exchange=Run(Timing.Played,
        new(Operation.DiscardCost,Where:new(Kind:CardKind.Character,MinCost:8)),Draw with {Count=2});

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP16-079"]=new(Modifiers:new(TrashRushTrait:Wano)),
        ["OP16-081"]=new([
            At(Timing.Main,new([new(Operation.RestSelf),new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000)],
                OwnCharacterCost:8))
        ]),
        ["OP16-082"]=new([Search(5)],Modifiers:new(FieldCost:3)),
        ["OP16-083"]=new([Exchange],Keyword.Blocker),
        // The source's field cost is a payment requirement. The DON condition
        // applies to playing the other Momonosuke from the trash (Q1375).
        ["OP16-084"]=new([
            At(Timing.Main,new([TrashSelf,new(Operation.FromTrash,
                Where:new(Kind:CardKind.Character,Names:[Momo],MinCost:9,MaxCost:9))],
                SourceMinCost:20,MinDon:9))
        ]),
        ["OP16-085"]=new([
            Run(Timing.Played,PlaySmall with {Where=SmallWano with {ExcludedName=Momo}})
        ],Keyword.Blocker),
        ["OP16-087"]=new([
            At(Timing.Played,new([TrashSelf,Draw,
                new(Operation.FieldCostBoost,Aim:Aim.Ally,Where:new(Names:[Momo]),Value:20)],
                RequiresLeaderTrait:Wano))
        ]),
        ["OP16-088"]=new(Keywords:Keyword.Blocker),
        ["OP16-091"]=new([Search(4,"Nami")]),
        ["OP16-092"]=new([Exchange]),
        ["OP16-095"]=new([
            Run(Timing.Played,new Instruction(Operation.Unblockable,Aim:Aim.Ally,Where:WanoCard with {Color="Black"}))
        ]),
        ["OP16-096"]=new([
            Run(Timing.KnockedOut,new Instruction(Operation.FromTrash,
                Where:new(Kind:CardKind.Character,Names:[Yamato],MaxCost:6)))
        ],Modifiers:new(Unblockable:true)),
        // Q1378: declining recovery still permits the second instruction.
        ["OP16-097"]=new([
            Run(Timing.Played,new(Operation.Recover,Where:SmallWano),
                new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:2)))
        ]),
        ["OP16-098"]=new([
            Run(Timing.Played,Draw,new(Operation.Discard)),
            Run(Timing.Main,TrashSelf,new(Operation.FromTrash,
                Where:new(Kind:CardKind.Character,Names:[Yamato],Color:"Black",MinCost:8,MaxCost:8)))
        ]),
        ["OP16-099"]=new([
            Run(Timing.Main,new(Operation.PayDon,6),new(Operation.Mill,5),PlaySmall),
            Run(Timing.Counter,new Instruction(Operation.LeaderCombatBoost,Value:3000))
        ]),
        ["OP14-096"]=new([
            Run(Timing.Main,new(Operation.PayDon,2),new(Operation.Silence,Aim:Aim.EnemyUnit,Where:new(MaxCost:5))),
            // Q1154: the event itself counts toward the ten cards.
            At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000)],MinTrash:10))
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
