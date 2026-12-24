namespace CardLab;

// Conditions on a paid effect are tested after the payment, not while
// generating its initial choices. Continuous checks follow the live board.
internal static class OpponentChecks
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null,Keyword Keywords=Keyword.None);
    static Ability At(Timing timing,EffectPlan plan)=>new(timing,Operation.Sequence,1,Plan:plan);
    static Ability Played(params Instruction[] steps)=>At(Timing.Played,new(steps));
    static Ability AtTwelve(Instruction step)=>At(Timing.Played,new([step],EitherCharacterCost:12));
    static readonly Continuous GiantBonus=new(EitherCharacterCost:12,BothTurnPower:3000);
    static readonly Instruction DrawTwo=new(Operation.Draw,2),Discard=new(Operation.Discard);
    static readonly Instruction ReturnOne=new(Operation.ReturnDonCost),ForceDiscard=new(Operation.OpponentDiscard);
    static readonly Filter Baroque=new(AnyTraits:["BaroqueWorks","FormerBaroqueWorks"]);
    static readonly Filter Elbaph=new(AnyTraits:["Elbaph"]);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        // ST38-013: the SIM action export omits the two opposing characters
        // condition. The official ST38 card list checks their original cost.
        ["ST38-013"]=new([
            At(Timing.Played,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:5))],
                LeaderMatches:Baroque,MinEnemyBoard:2,EnemyBoardFilter:new(MinOriginalCost:4))),
            At(Timing.KnockedOut,new([ForceDiscard with {Count=2}],MinEnemyHand:6))
        ]),
        ["EB04-045"]=new([At(Timing.Main,new([
            new(Operation.RestSelf),
            new(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(AnyTraits:["RevolutionaryArmy"]),
                Value:1000,MinBoard:2,BoardFilter:new(MinCost:8))
        ]))]),
        ["OP07-073"]=new([At(Timing.Main,new([
            new(Operation.ReturnDonCost,3),new(Operation.Ready,Aim:Aim.Self,MinEnemyBoard:3)
        ],Once:true))]),
        ["OP09-005"]=new([At(Timing.Played,new([DrawTwo,Discard],
            MinEnemyBoard:2,EnemyBoardFilter:new(MinBasePower:5000)))],Keywords:Keyword.Blocker),
        ["OP12-042"]=new([Played(new Instruction(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:1)))],
            new(FieldCost:1,FieldMatches:new(Kind:CardKind.Character,MinOriginalCost:5),MinFieldCount:2)),
        ["OP17-066"]=new([Played(ReturnOne,DrawTwo with {MinAllyCost=10},Discard)]),
        ["OP17-067"]=new([Played(ReturnOne,new Instruction(Operation.Rest,Aim:Aim.EnemyUnit,MinAllyCost:10))]),
        ["OP17-080"]=new([Played(new Instruction(Operation.SearchTrash,3,Where:Elbaph))],GiantBonus),
        ["OP17-082"]=new([Played(DrawTwo,Discard,Discard)],GiantBonus),
        ["OP17-083"]=new(Modifiers:GiantBonus with {Blocker=true}),
        ["OP17-084"]=new([AtTwelve(new(Operation.Unblockable,Aim:Aim.Ally))]),
        ["OP17-087"]=new([AtTwelve(new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000))],GiantBonus),
        ["OP17-090"]=new([AtTwelve(new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:2)))],GiantBonus),
        ["OP17-091"]=new([AtTwelve(ForceDiscard)],GiantBonus),
        ["OP17-093"]=new([Played(new Instruction(Operation.Draw),new Instruction(Operation.FromTrash,
            Where:new(Kind:CardKind.Character,MaxCost:2)))],new(EitherCharacterCost:12,Rush:true)),
        ["OP17-096"]=new([
            At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000,EitherCharacterCost:12)])),
            At(Timing.Trigger,new([new(Operation.Recover,Where:Elbaph,NotSelf:true)]))
        ]),
        ["OP17-098"]=new([
            At(Timing.Main,new([new(Operation.PayDon,6),new(Operation.KnockOut,2,Aim.EnemyUnit,
                new(MaxCost:6),EitherCharacterCost:12)])),
            At(Timing.Counter,new([new(Operation.LeaderCombatBoost,Value:3000)]))
        ]),
        ["OP17-106"]=new([
            At(Timing.Played,new([new(Operation.PayDon,2),new(Operation.Heal),ForceDiscard],OwnTurnOnly:true)),
            At(Timing.Trigger,new([new(Operation.PlaySelf)]))
        ]),
        ["P-009"]=new([At(Timing.Played,new([new(Operation.OppTakeLife,Mandatory:true)],MinEnemyHand:6))]),
        ["P-075"]=new([
            Played(new Instruction(Operation.AttachRested)),
            At(Timing.Attack,new([new(Operation.Draw),Discard],BoardFilter:new(MinCost:8),MinBoard:1))
        ]),
        ["P-163"]=new([At(Timing.Main,new([new(Operation.RestCost),
            new(Operation.AttachRested,3,Where:new(Kind:CardKind.Leader),EitherCharacterCost:5)],Once:true))])
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Modifiers=entry.Modifiers,Keywords=entry.Keywords}
        : c;
}
