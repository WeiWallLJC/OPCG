namespace CardLab;

// Each entry describes either a conditional continuous effect or the exact
// window and price for adding rested DON. Printed identity comes from the catalog.
internal static class MorePassive
{
    sealed record Entry(Continuous? Modifiers=null,Ability[]? Abilities=null);

    static readonly Instruction Add=new(Operation.AddDon,RestedEntry:true);
    static readonly Instruction CatchUp=Add with {NoMoreDon=true};
    static readonly Filter Roger=new(AnyTraits:["RogerPirates","FormerRogerPirates"]);
    static readonly Entry LowLife=new(new(OwnTurnPower:2000,MinAttached:1,MaxLife:2));

    static Entry When(Timing timing,EffectPlan plan,int attached=0)=>
        new(Abilities:[new(timing,Operation.Sequence,1,MinAttached:attached,Plan:plan)]);
    static Entry OnReturn(bool ownTurn,string? leaderTrait=null,bool? ownEffectOnly=null)=>
        When(Timing.ReturnedDon,new([Add],Once:true,OwnTurnOnly:ownTurn,
            RequiresLeaderTrait:leaderTrait,OwnReturnOnly:ownEffectOnly));
    static Entry PlayAndAttack(Instruction step,string? leaderTrait=null)
    {
        var play=new Ability(Timing.Played,Operation.Sequence,1,Plan:new([step],RequiresLeaderTrait:leaderTrait));
        return new(Abilities:[play,play with {When=Timing.Attack}]);
    }
    static Entry BlockWithAlly(string trait,string except,string? color=null)=>
        new(new(BlockerIfOther:new(Kind:CardKind.Character,AnyTraits:[trait],ExcludedName:except,Color:color)));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["EB01-058"]=LowLife,
        ["EB02-037"]=PlayAndAttack(CatchUp,"StrawHatCrew"),
        ["EB03-033"]=OnReturn(false,"BigMomPirates",ownEffectOnly:true),
        ["EB04-056"]=new(new(MaxLife:0,BlockerIfOther:new(Names:["Jewelry Bonney"]))),
        ["OP01-093"]=When(Timing.Played,new([new(Operation.PayDon),Add])),
        ["OP01-101"]=When(Timing.Attack,new([new(Operation.DiscardCost),Add]),attached:1),
        ["OP01-113"]=When(Timing.KnockedOut,new([Add])),
        ["OP03-064"]=When(Timing.KnockedOut,new([Add],RequiresLeaderTrait:"GalleyLaCompany")),
        ["OP03-067"]=When(Timing.Attack,new([Add],RequiresLeaderTrait:"GalleyLaCompany"),attached:1),
        // The leader condition is evaluated after the stage/character cost.
        ["OP03-075"]=When(Timing.Main,new([
            new(Operation.RestSelf),Add with {LeaderMatches=new(Names:["Iceburg"])}
        ])),
        ["OP04-061"]=When(Timing.Main,new([
            new(Operation.TrashSelf),Add with {LeaderMatches=new(AnyTraits:["WaterSeven"])}
        ])),
        ["OP05-062"]=new(new(Blocker:true,MinDon:10,MaxDon:10)),
        ["OP05-086"]=new(new(Blocker:true,MinTrash:10)),
        ["OP06-010"]=new(new(Blocker:true,LeaderMatches:new(AnyTraits:["FILM"]))),
        ["OP06-054"]=new(new(Blocker:true,MaxHand:5)),
        ["OP06-088"]=new(new(BothTurnPower:2000,LeaderMatches:new(Rested:false,AnyTraits:["Dressrosa"]))),
        ["OP06-113"]=BlockWithAlly("ShandoraWarrior","Raki"),
        ["OP07-060"]=When(Timing.Main,new([Add],RequiresLeaderTrait:"FoxyPirates",UniqueName:true)),
        ["OP07-068"]=When(Timing.Attack,new([CatchUp]),attached:1),
        ["OP08-067"]=OnReturn(true),
        ["OP10-038"]=new(new(EnemyTurnPower:2000,
            FieldMatches:new(Kind:CardKind.Character,Rested:true),MinFieldCount:2)),
        ["OP10-053"]=BlockWithAlly("Tontatta","Bian"),
        ["OP10-108"]=BlockWithAlly("Supernovas","Scratchmen Apoo","Yellow"),
        ["OP11-057"]=new(new(Blocker:true,MaxHand:4)),
        ["OP11-065"]=BlockWithAlly("BigMomPirates","Charlotte Anana","Purple"),
        ["OP11-096"]=BlockWithAlly("Navy","Ripper","Black"),
        ["OP12-066"]=new(new(Blocker:true,MinTrashEvents:4)),
        ["OP13-072"]=When(Timing.Played,new([Add with {MinTotalAttached=1}],LeaderMatches:Roger)),
        ["OP13-112"]=new(new(Blocker:true,MinTotalAttached:2)),
        ["OP14-011"]=new(new(Blocker:true,MinAttached:2)),
        ["OP14-026"]=new(new(EnemyTurnPower:2000,WhileRested:true)),
        ["OP14-068"]=OnReturn(false,"DonquixotePirates"),
        ["OP15-006"]=new(new(BothTurnPower:2000,MinTrashEvents:4)),
        ["OP15-050"]=new(new(BothTurnPower:3000,FieldMatches:new(Names:["Kelly Funk"]))),
        ["OP15-051"]=new(new(EnemyTurnPower:3000,LeaderMatches:new(AnyTraits:["Dressrosa"]))),
        ["OP15-068"]=new(new(Blocker:true,MaxDon:6)),
        ["OP16-027"]=new(new(BothTurnPower:2000,MinAttached:1)),
        ["OP18-030"]=new(new(EnemyTurnPower:-2000,WhileRested:true)),
        ["P-004"]=new(new(Blocker:true,MinAttached:1)),
        ["P-031"]=When(Timing.Played,new([Add])),
        ["P-034"]=LowLife,
        ["P-044"]=new(new(BothTurnPower:2000,MaxHand:4,MinAttached:1)),
        ["P-078"]=new(new(BothTurnPower:1000,
            FieldMatches:new(Kind:CardKind.Character,Rested:true,AnyTraits:["ODYSSEY"]),MinFieldCount:2)),
        ["ST10-008"]=When(Timing.Played,new([Add with {Count=2,MaxDon=3}])),
        ["ST10-012"]=PlayAndAttack(Add with {BehindDon=true}),
        ["ST16-005"]=new(new(BothTurnPower:1000,FieldMatches:new(Names:["Uta"],Rested:true))),
        ["ST21-002"]=new(new(EnemyTurnPower:2000,MinAttached:2))
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Modifiers=entry.Modifiers}
        : c;
}
