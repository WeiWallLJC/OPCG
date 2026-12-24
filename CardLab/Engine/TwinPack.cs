namespace CardLab;

// Red/blue Ace additions. CardLibrary supplies all printed values and applies
// the previously reviewed definitions shared with the other decks.
internal static class TwinPack
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    static readonly Filter Whitebeard=new(AnyTraits:[
        "WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"]);
    static readonly Instruction DrawTwo=new(Operation.Draw,2);
    static readonly Instruction Discard=new(Operation.Discard);
    static readonly Instruction BoostLeader=new(Operation.LeaderBonus,Aim:Aim.Leader,Value:2000);

    static Ability At(Timing timing,EffectPlan plan,int attached=0)=>
        new(timing,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,new(steps));
    static Ability LowLifeDraw(Instruction then)=>At(Timing.Played,new([DrawTwo,then],MaxLife:3));
    static Instruction Attach(CardKind kind,int count=1)=>new(Operation.AttachRested,count,Where:new(Kind:kind));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP13-002"]=new([
            At(Timing.OpponentAttack,new([new(Operation.DiscardCost),
                new(Operation.CombatPenalty,Aim:Aim.EnemyField,Value:2000)],Once:true)),
            At(Timing.DamageOrKO,new([new(Operation.Draw)],Once:true,KOOriginalMinPower:6000),attached:1)
        ]),
        ["EB04-007"]=new([
            Play(BoostLeader),
            At(Timing.Main,new([new(Operation.RushVsCharacter)],EnemyPower:8000))
        ]),
        ["OP08-043"]=new([
            At(Timing.Played,new([new(Operation.AttackTax,2)],LeaderMatches:Whitebeard,MaxLife:2))
        ]),
        ["OP08-047"]=new([
            Play(new(Operation.ReturnCost,NotSelf:true),new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:6)))
        ]),
        ["OP13-042"]=new([
            Play(DrawTwo,Discard,Attach(CardKind.Leader,2),Attach(CardKind.Character,2))
        ],Keyword.Blocker),
        ["OP13-043"]=new([LowLifeDraw(Discard)]),
        ["OP13-054"]=new([LowLifeDraw(Attach(CardKind.Leader))]),
        ["PRB02-008"]=new([At(Timing.KnockedOut,new([DrawTwo]))],Keyword.Blocker),
        ["ST23-001"]=new(Keywords:Keyword.Blocker,Modifiers:new(Discount:new(4,Friendly:new(MinPower:10000)))),
        ["OP17-017"]=new([
            At(Timing.Counter,new([
                new(Operation.CombatBoost,Aim:Aim.OwnField,Where:Whitebeard,Value:2000),
                new(Operation.ReducePower,Aim:Aim.EnemyField,Value:2000)
            ]))
        ]),
        ["ST22-015"]=new([
            At(Timing.Main,new([
                new(Operation.Deploy,Where:new(Kind:CardKind.Character,Names:["Edward.Newgate"])),
                new(Operation.TakeLifeCost),BoostLeader with {OptionalTarget=true}
            ],LeaderMatches:Whitebeard))
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var e)
        ?c with {Abilities=e.Abilities,Keywords=e.Keywords,Modifiers=e.Modifiers}
        :c;
}
