namespace CardLab;

internal static class StarterThirty
{
    sealed record Entry(Ability[]? Abilities=null,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);
    static Ability Plan(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability At(Timing when,Instruction first,params Instruction[] rest)=>Plan(when,new([first,..rest]));
    static Ability MainOnce(Instruction first,params Instruction[] rest)=>Plan(Timing.Main,new([first,..rest],Once:true));
    static Ability Play(Instruction first,params Instruction[] rest)=>At(Timing.Played,first,rest);
    static Ability Trigger(Instruction first,params Instruction[] rest)=>At(Timing.Trigger,first,rest);
    static Instruction KO(Filter where)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:where);
    static Instruction Counter(int power)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:power);
    static Instruction Weaken(int power)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:power);

    static readonly Filter Luffy=new(Names:["Monkey.D.Luffy"]);
    static readonly Filter SixThousand=new(Kind:CardKind.Character,MinBasePower:6000,MaxBasePower:6000);
    static readonly Filter Slash=new(Attribute:"Slash");
    static readonly Filter Alabasta=new(AnyTraits:["AlabastaKingdom"]);
    static readonly Filter Baroque=new(AnyTraits:["BaroqueWorks","FormerBaroqueWorks"]);
    static readonly Instruction Draw=new(Operation.Draw),Discard=new(Operation.Discard),DiscardCost=new(Operation.DiscardCost);
    static readonly Instruction RestSmall=new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:2));
    static readonly Instruction BounceSmall=new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:2));
    static readonly Instruction AddRested=new(Operation.AddDon,RestedEntry:true);
    static readonly Instruction DeployBaroque=new(Operation.Deploy,Where:Baroque with {Kind=CardKind.Character,MaxCost=5});
    internal static readonly Ability LuffyTrigger=Trigger(new(Operation.PlayTrigger,LeaderMatches:Luffy));
    static readonly Ability RushForOne=Play(new(Operation.PayDon),new Instruction(Operation.GrantRush,Aim:Aim.Self));
    static readonly Ability LeaderCounter=At(Timing.Counter,new(Operation.LeaderCombatBoost,Value:3000));
    static readonly Ability Revolution=Play(new(Operation.AttachRested,Where:new(Kind:CardKind.Leader)),
        new Instruction(Operation.FromEither,Where:new(Kind:CardKind.Character,MaxPower:4000,AnyTraits:["RevolutionaryArmy"])));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST29-001"]=new([At(Timing.Attack,Draw with {AtMostLife=2},Discard)]),
        ["ST29-004"]=new([
            Play(new(Operation.Search,4,Where:new(AnyTraits:["StrawHatCrew"]))),
            Trigger(DiscardCost,new Instruction(Operation.PlayTrigger))
        ]),
        ["ST29-005"]=new([LuffyTrigger]),
        ["ST29-007"]=new([
            At(Timing.KnockedOut,new(Operation.TakeLifeCost),new Instruction(Operation.HandToLife)),
            Trigger(new(Operation.TurnBoost,Aim:Aim.OwnField,Where:Luffy,Value:2000))
        ]),
        ["ST29-009"]=new([LuffyTrigger],Keyword.Blocker),
        ["ST29-012"]=new([MainOnce(new(Operation.AttachRested,Where:Luffy)),Trigger(new(Operation.PlaySelf))]),
        ["ST29-014"]=new([MainOnce(DiscardCost with {Where=new(OrTrigger:true)},Draw,new(Operation.AttachRested))],
            Keyword.RushCharacter),
        ["ST29-015"]=new([
            At(Timing.Counter,Counter(2000),Weaken(2000) with {Aim=Aim.EnemyField,AtMostLife=1}),
            Trigger(Draw)
        ]),
        ["ST29-016"]=new([
            At(Timing.Main,new(Operation.Unblockable,Aim:Aim.OwnField,Where:Luffy with {Kind=CardKind.Leader},All:true)),
            LeaderCounter
        ]),
        ["ST29-017"]=new([
            At(Timing.Counter,Counter(4000),KO(new(MaxCost:3)) with {AtMostLife=2}),
            Trigger(Draw with {Count=2},Discard)
        ]),

        ["ST30-003"]=new(Modifiers:new(FriendlyPower:1000,FriendlyFilter:SixThousand)),
        ["ST30-007"]=new([RushForOne,At(Timing.Attack,Weaken(1000))]),
        ["ST30-012"]=new([RushForOne,At(Timing.Attack,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(Blocker:true)))]),
        ["ST30-015"]=new([
            Plan(Timing.Counter,new([Counter(4000)],BoardFilter:SixThousand,MinBoard:2)),
            Trigger(KO(new(MaxPower:6000)))
        ]),
        ["ST31-002"]=new([Play(Draw,new Instruction(Operation.DeployPermanent,
            Where:new(MinCost:1,MaxCost:1,AnyTraits:["StrawHatCrew"])))],Keyword.Blocker),
        ["ST32-004"]=new([Play(RestSmall with {Count=2})],Modifiers:new(RushCharacter:true,LeaderMatches:Slash)),
        ["ST32-005"]=new([Play(RestSmall with {LeaderMatches=Slash})],Keyword.RushCharacter),
        ["ST33-005"]=new([Play(new(Operation.Deploy,LeaderMatches:new(AnyTraits:["Navy"]),
            Where:new(Kind:CardKind.Character,Color:"Blue",AnyTraits:["Navy"],MaxPower:8000,ExcludedName:"Monkey.D.Garp")))]),

        ["ST34-001"]=new([
            Plan(Timing.ReturnedDon,new([AddRested with {Count=2}],RequiresLeaderTrait:"BigMomPirates",Once:true,OwnTurnOnly:true)),
            At(Timing.KnockedOut,new(Operation.Deploy,Where:new(Kind:CardKind.Character,MaxPower:8000)))
        ]),
        ["ST34-002"]=new([Plan(Timing.Played,new([AddRested,KO(new(MaxCost:2))],RequiresLeaderTrait:"BigMomPirates"))]),
        ["ST34-005"]=new([At(Timing.Attack,new(Operation.ReturnDonCost),KO(new(MaxBasePower:2000)))]),
        ["ST35-004"]=new([Revolution],Keyword.Blocker,new(FieldCost:1)),
        ["ST35-005"]=new([Revolution],Modifiers:new(FieldCost:3)),
        ["ST36-001"]=new([At(Timing.KnockedOut,DiscardCost,new Instruction(Operation.Heal))]),
        ["ST36-002"]=new([
            Plan(Timing.Played,new([new(Operation.Heal)],RequiresLeaderTrait:"KidPirates",OwnTurnOnly:true)),
            Trigger(new(Operation.PlayTrigger,MaxOppLife:3))
        ]),
        // A life trigger has no permanent source. This turn-only base change
        // therefore applies just to the leader, even during the owner's turn.
        ["ST36-003"]=new([Trigger(Draw,new Instruction(Operation.SetBase,Aim:Aim.Leader,Value:7000,ThisTurn:true,
            LeaderMatches:new(AnyTraits:["Supernovas"])))]),

        ["ST37-005"]=new([At(Timing.Main,new(Operation.TrashSelf),Weaken(2000) with {LeaderMatches=Alabasta})]),
        ["ST37-007"]=new([MainOnce(DiscardCost,new Instruction(Operation.Silence,Aim:Aim.EnemyUnit,Where:new(MaxPower:10000)))],
            Keyword.Rush),
        ["ST37-016"]=new([At(Timing.Main,KO(new(MaxBasePower:3000)) with {LeaderMatches=Alabasta}),LeaderCounter]),
        ["ST38-003"]=new([
            Play(new(Operation.OpponentDiscard)),
            At(Timing.KnockedOut,DeployBaroque with {Where=DeployBaroque.Where! with {ExcludedName="Ms. All Sunday"}},Weaken(2000))
        ]),
        ["ST38-004"]=new([Play(BounceSmall),At(Timing.KnockedOut,BounceSmall)]),
        ["ST38-010"]=new([At(Timing.KnockedOut,DeployBaroque)]),
        ["ST38-016"]=new([
            At(Timing.Main,new(Operation.PayDon),new Instruction(Operation.Recover,Where:Baroque)),
            Plan(Timing.Counter,new([Counter(4000)],MinTrash:10))
        ])
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
