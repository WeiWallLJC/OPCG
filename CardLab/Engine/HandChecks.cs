namespace CardLab;

// Check hand size once for a batch of discards. Conditions printed after a
// payment belong to that instruction: paying is legal even below the threshold.
internal static class HandChecks
{
    sealed record Entry(Ability[] Abilities,Continuous? Modifiers=null);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Run(Timing when,params Instruction[] steps)=>At(when,new(steps));
    static Instruction OpponentDiscards(int count=1,int? threshold=null)=>
        new(Operation.OpponentDiscard,Count:count,MinEnemyHand:threshold);
    static Ability ReturnOne(Timing when)=>Run(when,new Instruction(Operation.ReturnDonCost),OpponentDiscards());
    static readonly Instruction DiscardCost=new(Operation.DiscardCost);
    static readonly Filter Revolution=new(AnyTraits:["RevolutionaryArmy"]);
    static readonly Ability LoseTwoOnKO=Run(Timing.KnockedOut,OpponentDiscards(2));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["EB05-028"]=new([At(Timing.Played,new([OpponentDiscards(4)],MinEnemyHand:9))]),
        ["EB05-053"]=new([
            At(Timing.Attack,new([new(Operation.HandToLife)],Once:true,MinEnemyHand:9)),
            Run(Timing.Trigger,DiscardCost,new Instruction(Operation.PlayTrigger,AtMostLife:2))
        ]),
        ["OP01-102"]=new([ReturnOne(Timing.Attack)]),
        ["OP01-114"]=new([ReturnOne(Timing.Played)]),
        ["OP09-087"]=new([At(Timing.Played,new([OpponentDiscards()],MinEnemyHand:5))]),
        ["OP09-111"]=new([Run(Timing.Trigger,OpponentDiscards(2,6) with {LeaderMatches=new(AnyTraits:["Egghead"])})]),
        ["OP12-085"]=new([At(Timing.Attack,new([OpponentDiscards()],LeaderMatches:Revolution,MinEnemyHand:5))],
            new(FieldCost:3,LeaderMatches:Revolution)),
        ["OP12-087"]=new([Run(Timing.Played,DiscardCost,OpponentDiscards(2,5))],
            new(FieldCost:3,Blocker:true,LeaderMatches:new(Names:["Koala","Monkey.D.Luffy"]))),
        ["OP16-094"]=new([
            LoseTwoOnKO,
            At(Timing.Main,new([new(Operation.AttachRested,Where:new(AnyTraits:["LandOfWano"]))],Once:true))
        ]),
        ["OP18-089"]=new([Run(Timing.Played,DiscardCost,OpponentDiscards())],new(FieldCost:12)),
        ["P-121"]=new([Run(Timing.Played,new Instruction(Operation.Mill,3)),LoseTwoOnKO]),
        ["P-145"]=new([
            Run(Timing.Played,new Instruction(Operation.Draw),new Instruction(Operation.Discard)),
            Run(Timing.KnockedOut,OpponentDiscards(2,6))
        ]),
        ["ST33-002"]=new([
            Run(Timing.Attack,DiscardCost,OpponentDiscards(threshold:6)),
            Run(Timing.KnockedOut,new Instruction(Operation.Deploy,
                Where:new(Kind:CardKind.Character,AnyTraits:["Navy"],MaxCost:4)))
        ]),
        ["ST35-003"]=new([Run(Timing.Attack,new Instruction(Operation.Mill,2,OptionalTarget:true),
            OpponentDiscards(threshold:7))]),
        ["ST37-013"]=new([
            Run(Timing.KnockedOut,new Instruction(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:5))),
            At(Timing.Main,new([DiscardCost,new(Operation.AttachRested),OpponentDiscards(threshold:5)],Once:true))
        ])
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Modifiers=entry.Modifiers}
        : c;
}
