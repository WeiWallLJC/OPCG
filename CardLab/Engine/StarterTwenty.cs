namespace CardLab;

internal static class StarterTwenty
{
    sealed record Entry(Ability[] Abilities,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);
    static Ability At(Timing when,Instruction first,Instruction? second=null,Instruction? third=null)=>
        new(when,Operation.Sequence,1,Plan:new(third is not null?[first,second!,third]:second is not null?[first,second]:[first]));
    static Instruction AttachTwo(Filter? filter=null)=>new(Operation.AttachRested,2,Where:filter);
    static readonly Filter BlackNavy=new(AnyTraits:["Navy"],Color:"Black");
    static readonly Filter Crew=new(AnyTraits:["StrawHatCrew"]);
    static readonly Filter White=new(AnyTraits:["WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"]);
    static readonly Instruction RevealTwo=new(Operation.Reveal,2,Where:White);
    static readonly Instruction Draw=new(Operation.Draw), Discard=new(Operation.Discard);
    static readonly Instruction ReturnTwo=new(Operation.ReturnDonCost,2);
    // FieldMatches uses the printed cost, so these units cannot contribute
    // their own conditional +1 cost toward the two-character threshold.
    static readonly Continuous Bigger=new(FieldCost:1,FieldMatches:new(Kind:CardKind.Character,MinCost:5),MinFieldCount:2);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST19-001"]=new([At(Timing.Played,new(Operation.DiscardCost,Where:BlackNavy),
            new(Operation.NoAttack,2,Aim.EnemyUnit,new(MaxCost:4)))]),
        ["ST19-002"]=new([At(Timing.Played,new(Operation.DiscardCost,2,Where:BlackNavy),
            new(Operation.Draw,3,LeaderMatches:new(AnyTraits:["Navy"])))]),
        ["ST20-001"]=new([At(Timing.Main,new(Operation.FlipLifeCost),new(Operation.AttachRested))],Keyword.Blocker),
        ["ST20-003"]=new([At(Timing.Trigger,new(Operation.InspectLife),new(Operation.TriggerToHand))]),
        ["ST20-004"]=new([
            At(Timing.Played,new(Operation.TakeLifeCost,TopOnly:true),
                new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxCost:3,AnyTraits:["BigMomPirates"]))),
            At(Timing.Trigger,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:3)))
        ]),
        ["ST21-001"]=new([At(Timing.Main,AttachTwo(new(Kind:CardKind.Character))) with {MinAttached=1}]),
        ["ST21-003"]=new([At(Timing.Played,new(Operation.Unblockable,Aim:Aim.Ally,Where:Crew with {MinPower=6000}))]),
        ["ST21-009"]=new([At(Timing.Main,AttachTwo(Crew))]),
        ["ST21-012"]=new([At(Timing.Attack,AttachTwo())]),
        ["ST21-015"]=new([At(Timing.KnockedOut,new(Operation.Deploy,Where:new(
            Kind:CardKind.Character,Color:"Red",MaxBasePower:6000,ExcludedName:"Roronoa Zoro")))],
            Modifiers:new(RushAttached:2)),
        ["ST22-011"]=new([new(Timing.Played,Operation.Sequence,1,Plan:new([
            RevealTwo,new(Operation.TurnBoost,Aim:Aim.OwnField,Where:White with {Kind=CardKind.Leader},Value:2000)
        ],OwnTurnOnly:true))]),
        ["ST22-017"]=new([
            At(Timing.Main,RevealTwo,Draw,new(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:5))),
            At(Timing.Trigger,new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:3)))
        ]),
        ["ST23-003"]=new([At(Timing.Played,new(Operation.DiscardCost),new(Operation.KnockOut,Aim:Aim.EnemyUnit,
            Where:new(MaxBasePower:4000),LeaderMatches:new(AnyTraits:["RedHairedPirates"])))]),
        ["ST23-004"]=new([At(Timing.Main,new(Operation.RestSelf,Pay:1),new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000))]),
        ["ST24-002"]=new([
            At(Timing.Played,new(Operation.Search,5,Where:new(AnyTraits:["Supernovas"]))),
            At(Timing.OpponentAttack,new(Operation.TrashSelf),new(Operation.ReadyDon))
        ]),
        ["ST24-005"]=new([new(Timing.Played,Operation.Sequence,1,Plan:new([
            new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:5)),new(Operation.EndReadyDon)
        ],RequiresLeaderTrait:"Supernovas"))]),
        ["ST25-001"]=new([new(Timing.Played,Operation.Sequence,1,
            Plan:new([Draw with {Count=3},Discard,Discard],LeaderNames:["Buggy"]))],Modifiers:Bigger),
        ["ST25-005"]=new([At(Timing.KnockedOut,Draw with {LeaderMatches=new(Names:["Buggy"]),MaxHand=3})],
            Modifiers:Bigger with {Blocker=true}),
        ["ST26-003"]=new([At(Timing.Played,ReturnTwo,new(Operation.AddDon))]),
        ["ST26-004"]=new([At(Timing.Played,ReturnTwo,new(Operation.ReducePower,2,Aim.EnemyUnit,Value:2000))]),
        ["ST27-002"]=new([
            At(Timing.Main,new(Operation.TrashSelf),new(Operation.ReduceCost,Aim:Aim.EnemyUnit,
                Value:1,LeaderMatches:new(AnyTraits:["BlackbeardPirates"]))),
            At(Timing.KnockedOut,Draw)
        ]),
        ["ST28-002"]=new([At(Timing.Played,new(Operation.GrantBanish,Aim:Aim.OwnField,
            Where:new(Kind:CardKind.Leader,AnyTraits:["LandOfWano"]),All:true))],Modifiers:new(MinAttached:2,Blocker:true)),
        ["ST28-003"]=new([At(Timing.Trigger,new(Operation.PlayTrigger,
            MaxOppLife:3,LeaderMatches:new(AnyTraits:["LandOfWano"])))])
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Keywords=entry.Keywords,Modifiers=entry.Modifiers}
        : c;
}
