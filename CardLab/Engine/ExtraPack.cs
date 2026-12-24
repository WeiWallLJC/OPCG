namespace CardLab;

// Local feature rows can omit names, leader restrictions and alternatives.
// Reuse the reviewed action parts while supplying the missing predicates here.
internal static class ExtraPack
{
    public static readonly string[] Ids=[
        "OP01-075","OP08-072","OP18-093","EB02-012","EB02-033","OP02-031","OP04-005","OP07-030",
        "EB02-016","EB03-029","EB04-021","EB05-038","P-096","P-118","P-128","ST23-002"
    ];

    static Card Blocker(Card card,string name,bool character=false)=>card with {
        Modifiers=new(BlockerIfOther:new(Names:[name],Kind:character?CardKind.Character:null))};
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Instruction Attach(string? name=null)=>new(Operation.AttachRested,Where:name==null?null:new(Names:[name]));
    static Ability Cycle(int n,string? leader=null)=>At(Timing.Played,new([
        new(Operation.Draw,n),new(Operation.Discard)],LeaderNames:leader==null?null:[leader]));

    public static Card Define(Card c)=>c.Id switch{
        "OP01-075" or "OP08-072" or "OP18-093"=>c with {Keywords=Keyword.Blocker,CopyLimit=50},
        "EB02-012"=>Blocker(c,"Sarfunkel"),
        "EB02-033"=>Blocker(c,"Merry Go"),
        "OP02-031"=>Blocker(c,"Kouzuki Oden",true),
        "OP04-005"=>Blocker(c,"Kung Fu Jugon"),
        "OP07-030"=>Blocker(c,"Camie",true),
        "EB02-016"=>c with {Aliases=["Tony Tony.Chopper"],Abilities=[
            At(Timing.Played,new([new(Operation.Deploy,Where:new(MaxCost:3,AnyTraits:["Animal"],Kind:CardKind.Character))]))]},
        "EB03-029"=>c with {Abilities=[
            At(Timing.Main,new([new(Operation.PayDon,4),new(Operation.Deploy,LeaderMatches:new(Names:["Boa Hancock"]),
                Where:new(MaxCost:6,AnyTraits:["AmazonLily","KujaPirates"],Kind:CardKind.Character))])),
            At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Names:["Boa Hancock"]),Value:3000)]))]},
        "EB04-021"=>c with {Abilities=[Cycle(2,"Nefeltari Vivi"),At(Timing.Main,new([new(Operation.DiscardCost),Attach()]))]},
        "EB05-038"=>c with {Abilities=[
            At(Timing.Played,new([new(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Names:["Senor Pink"]),Value:3000)]))]},
        "P-096"=>c with {Abilities=[Cycle(1),At(Timing.Main,new([Attach("Nami")]))]},
        "P-118"=>c with {Abilities=[At(Timing.Played,new([new(Operation.Deploy,
            Where:new(MaxCost:5,Kind:CardKind.Character,AnyTraits:["Egghead"],OrTrigger:true))],RequiresLeaderTrait:"Egghead"))]},
        "P-128"=>c with {Abilities=[At(Timing.Played,new([new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000)],
            FieldNames:["Sabo","Monkey.D.Luffy"]))]},
        "ST23-002"=>c with {Modifiers=new(Discount:new(3,Enemy:new(MinBasePower:8000))),Abilities=[
            At(Timing.Played,new([new(Operation.LeaderBonus,Aim:Aim.Leader,Value:2000)],
                LeaderMatches:new(AnyTraits:["RedHairedPirates"],Names:["Uta"])))]},
        _=>throw new RuleException("definition",c.Id)
    };
}
