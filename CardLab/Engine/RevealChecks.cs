namespace CardLab;

// A revealed top card stays in the deck. Only a successful check enables the
// later instructions, including any discards following a conditional draw.
internal static class RevealChecks
{
    sealed record Entry(Ability[] Abilities,Keyword Keywords=Keyword.None);
    static Ability At(Timing timing,params Instruction[] steps)=>
        new(timing,Operation.Sequence,1,Plan:new(steps));
    static Instruction CheckTop(params string[] traits)=>new(Operation.RevealTop,Where:new(AnyTraits:traits));
    static Instruction Weaken(int amount)=>new(Operation.ThroughDebuff,Aim:Aim.EnemyField,
        Where:new(Kind:CardKind.Character),Value:amount);
    static readonly Instruction White=CheckTop("WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates");
    static readonly Instruction DrawTwo=new(Operation.Draw,2);
    static readonly Ability WhiteExchange=At(Timing.Played,White,DrawTwo,new Instruction(Operation.Discard));
    static readonly Instruction RandomOne=new(Operation.RandomDiscard);
    static readonly Instruction ProtectRevolutionary=new(Operation.OwnEndBoost,Aim:Aim.Ally,
        Where:new(AnyTraits:["RevolutionaryArmy"]),Value:2000);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST22-003"]=new([At(Timing.Played,White,DrawTwo)],Keyword.DoubleAttack),
        ["ST22-006"]=new([WhiteExchange]),
        ["ST22-007"]=new([At(Timing.Main,White,new Instruction(Operation.AttachRested))]),
        ["ST22-016"]=new([
            At(Timing.Counter,White,new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000)),
            At(Timing.Trigger,new Instruction(Operation.Draw))
        ]),
        ["OP14-044"]=new([WhiteExchange],Keyword.Blocker),
        ["OP15-065"]=new([At(Timing.Played,new Instruction(Operation.RevealTop,Where:new(MaxCost:2)),
            new Instruction(Operation.AddDon,RestedEntry:true))]),
        ["OP17-039"]=new([At(Timing.Attack,new Instruction(Operation.DiscardCost),
            CheckTop("RocksPirates","OriginalRockPirates"),DrawTwo)]),
        ["OP06-048"]=new([new(Timing.EnemyEventOrBlock,Operation.Sequence,1,
            Plan:new([new(Operation.Mill,4,OptionalTarget:true)],RequiresLeaderTrait:"EastBlue",OwnTurnOnly:true))]),
        ["OP06-097"]=new([At(Timing.Main,RandomOne),At(Timing.Trigger,RandomOne)]),
        ["OP17-075"]=new([At(Timing.Played,new Instruction(Operation.ReturnDonCost,2),RandomOne)]),
        ["OP07-018"]=new([At(Timing.Counter,ProtectRevolutionary),At(Timing.Trigger,ProtectRevolutionary)]),
        ["OP07-099"]=new([At(Timing.Trigger,new Instruction(Operation.OwnEndBoost,Aim:Aim.OwnField,
            Where:new(AnyTraits:["Egghead"]),Value:2000))]),
        ["OP11-009"]=new([At(Timing.Attack,Weaken(2000)) with {MinAttached=2}]),
        ["OP15-020"]=new([At(Timing.Main,
            new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:3000),
            Weaken(8000),new Instruction(Operation.DiscardCost,2),
            new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:0)))]),
        ["OP16-065"]=new([
            At(Timing.Played,new Instruction(Operation.ReturnDonCost),Weaken(6000)),
            At(Timing.Main,new Instruction(Operation.AddDon,2,LeaderMatches:new(AnyTraits:["Navy"]))) with {DonCost=1}
        ])
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords}
        : c;
}
