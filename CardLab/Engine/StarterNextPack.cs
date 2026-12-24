namespace CardLab;

// ST03–ST05. The referee handles timing, payment, DON!! identity, zone
// changes, and the on-play effects of cards entering from Life.
internal static class StarterNextPack
{
    sealed record Entry(Ability[]? Abilities=null, Keyword Keywords=Keyword.None, Continuous? Modifiers=null);

    static Ability At(Timing when, params Instruction[] steps) =>
        new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability OnPlay(params Instruction[] steps) => At(Timing.Played,steps);
    static Ability Once(params Instruction[] steps) =>
        new(Timing.Main,Operation.Sequence,1,Plan:new(steps,Once:true));
    static Instruction ReturnDon(int count) => new(Operation.ReturnDonCost,count);
    static Instruction Bounce(int max) => new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:max));
    static Instruction KO(int max) => new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:max));

    static readonly Ability PlaySelf=At(Timing.Trigger,new Instruction(Operation.PlaySelf));
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Instruction Discard=new(Operation.Discard);
    static readonly Instruction AddActive=new(Operation.AddDon);
    static readonly Instruction AddRested=new(Operation.AddDon,RestedEntry:true);
    static readonly Instruction Counter4k=new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000);
    static readonly Filter Film=new(AnyTraits:["FILM"]);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST03-001"]=new([Once(ReturnDon(4),Bounce(5))]),
        ["ST03-003"]=new([
            At(Timing.Blocked,new Instruction(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:2)))
                with {MinAttached=1}
        ],Keyword.Blocker),
        ["ST03-004"]=new([
            OnPlay(new Instruction(Operation.Recover,Where:new(Kind:CardKind.Character,MaxCost:4,
                AnyTraits:["SevenWarlords","ThrillerBarkPirates"],ExcludedName:"Gecko Moria")))
        ]),
        ["ST03-005"]=new([
            At(Timing.Attack,Draw with {Count=2},Discard,Discard) with {MinAttached=1}
        ]),
        ["ST03-007"]=new([
            Once(new Instruction(Operation.DeployFromDeck,
                Where:new(Kind:CardKind.Character,Names:["Pacifista"],MaxCost:4))) with {MinAttached=1,DonCost=2}
        ]),
        ["ST03-009"]=new([OnPlay(Bounce(7))]),
        ["ST03-010"]=new([OnPlay(new Instruction(Operation.ReorderTop,3)),PlaySelf]),
        ["ST03-013"]=new([PlaySelf],Keyword.Blocker),
        ["ST03-014"]=new([OnPlay(Bounce(3))]),
        ["ST03-015"]=new([At(Timing.Main,Bounce(7)),At(Timing.Trigger,Bounce(7))]),
        ["ST03-016"]=new([At(Timing.Counter,Bounce(3)),At(Timing.Trigger,Bounce(3))]),
        ["ST03-017"]=new([At(Timing.Counter,Counter4k,Draw with {MaxHand=3})]),

        ["ST04-001"]=new([Once(ReturnDon(7),new(Operation.OppTrashLife,OptionalTarget:true))]),
        ["ST04-002"]=new([
            OnPlay(ReturnDon(1),new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxCost:4,Names:["Page One"])))
        ]),
        ["ST04-003"]=new([OnPlay(ReturnDon(5),KO(6),new(Operation.GrantRush,Aim:Aim.Self))]),
        ["ST04-004"]=new([OnPlay(ReturnDon(1),KO(4))]),
        ["ST04-005"]=new([OnPlay(ReturnDon(1),Draw with {Count=2},Discard)],Keyword.Blocker),
        ["ST04-006"]=new([OnPlay(ReturnDon(1),Draw)]),
        ["ST04-008"]=new([OnPlay(new(Operation.DiscardCost),AddActive)]),
        ["ST04-010"]=new([OnPlay(ReturnDon(1),KO(3)),PlaySelf]),
        ["ST04-014"]=new([At(Timing.Main,Draw,AddActive),At(Timing.Trigger,Draw,AddActive)]),
        ["ST04-015"]=new([At(Timing.Main,KO(6),AddActive),At(Timing.Trigger,AddActive)]),
        ["ST04-016"]=new([At(Timing.Counter,ReturnDon(1),Counter4k)]),
        ["ST04-017"]=new([
            At(Timing.Main,new(Operation.RestSelf),AddRested with {LeaderMatches=new(AnyTraits:["AnimalKingdomPirates"])})
        ]),

        ["ST05-001"]=new([
            Once(ReturnDon(3),new(Operation.TurnBoost,Aim:Aim.Ally,Where:Film,All:true,Value:2000))
        ]),
        ["ST05-002"]=new([OnPlay(AddRested)]),
        ["ST05-004"]=new([
            At(Timing.Blocked,ReturnDon(1),new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:5)))
        ],Keyword.Blocker),
        ["ST05-005"]=new([
            Once(new(Operation.DiscardCost,Where:Film,RestSource:true),
                AddRested with {Count=2,BehindDon=true,Mandatory=true})
        ]),
        ["ST05-006"]=new([At(Timing.Attack,ReturnDon(2),Draw with {Count=2})]),
        ["ST05-008"]=new(Modifiers:new(BattleImmuneAtDon:8)),
        ["ST05-009"]=new([PlaySelf]),
        ["ST05-010"]=new([
            Once(ReturnDon(1),new(Operation.TurnBoost,Aim:Aim.Self,Value:2000))
        ],Modifiers:new(BattleAttribute:"Strike",BattleAttributePower:3000)),
        ["ST05-011"]=new([
            Once(ReturnDon(4),new(Operation.Rest,2,Aim.EnemyUnit,new(MaxCost:6)),new(Operation.SelfDoubleAttack))
        ]),
        ["ST05-014"]=new([
            OnPlay(new Instruction(Operation.Search,5,Where:Film with {ExcludedName="Buena Festa"}))
        ]),
        ["ST05-016"]=new([At(Timing.Main,ReturnDon(2),KO(5)),At(Timing.Trigger,AddActive)]),
        ["ST05-017"]=new([
            At(Timing.Counter,Counter4k with {Where=Film,ProtectCharacter=true}),
            At(Timing.Trigger,AddActive)
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
