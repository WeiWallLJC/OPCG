namespace CardLab;

internal static class RestChecks
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null,Keyword Keywords=Keyword.None);

    static readonly Filter RestedCharacter=new(Kind:CardKind.Character,Rested:true),
        EastBlue=new(AnyTraits:["EastBlue"]);
    static readonly Continuous AttachedBonus=new(BothTurnPower:1000,MinAttached:1);
    static readonly Instruction Discard=new(Operation.Discard);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability On(Timing when,params Instruction[] steps)=>At(when,new(steps));
    static Ability AfterTwoRested(Timing when,Instruction first,string? leader=null)=>
        At(when,new([first],BoardFilter:RestedCharacter,MinBoard:2,RequiresLeaderTrait:leader));
    static Entry DrawAndDiscard(int draw)=>new([
        At(Timing.Played,new([new(Operation.Draw,draw),Discard,Discard],BoardFilter:RestedCharacter,MinBoard:2))
    ]);
    static Instruction Power(int amount)=>new(Operation.TurnBoost,Aim:Aim.OwnField,Value:amount);
    static Instruction Rest(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    static Instruction KO(int cost,int? allyCost=null,bool? rested=null)=>
        new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost,Rested:rested),MinAllyCost:allyCost);
    static Instruction ReadyLeader(Filter f)=>new(Operation.Ready,Aim:Aim.Leader,Where:f);
    static Ability ReadyAtEnd(int count)=>On(Timing.End,new Instruction(Operation.Ready,Aim:Aim.Self,
        MinBoard:count,BoardFilter:RestedCharacter));

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["ST10-003"]=new([
            On(Timing.Attack,new(Operation.ReturnDonCost),new(Operation.TurnBoost,Aim:Aim.Self,Value:2000))
        ],new(MinLife:4,OwnTurnPower:-1000)),
        ["ST11-005"]=new([
            On(Timing.Main,ReadyLeader(new(Names:["Uta"]))),
            On(Timing.Trigger,Power(1000))
        ]),
        ["ST14-015"]=new([
            On(Timing.Main,Power(3000),KO(2,8)),
            On(Timing.Trigger,KO(5,8))
        ]),
        ["ST16-003"]=new(Modifiers:new(BothTurnPower:2000,MinRestedCards:6,LeaderMatches:new(AnyTraits:["FILM"]))),

        ["EB02-003"]=new([
            At(Timing.Played,new([new(Operation.AttachRested)],RequiresLeaderTrait:"StrawHatCrew"))
        ],new(EnemyTurnPower:2000,MinAttached:2)),
        ["OP01-019"]=new(Modifiers:new(EnemyTurnPower:3000,MinAttached:2),Keywords:Keyword.Blocker),
        ["OP01-109"]=new(Modifiers:new(OwnTurnPower:1000,MinAttached:1,MinDon:8)),
        ["OP02-050"]=new(Modifiers:new(BothTurnPower:2000,MaxHand:1),Keywords:Keyword.Blocker),
        ["OP02-071"]=new([
            At(Timing.ReturnedDon,new([new(Operation.TurnBoost,Aim:Aim.Self,Value:1000)],Once:true,OwnTurnOnly:true))
        ]),
        ["OP02-114"]=new(Modifiers:new(EnemyTurnPower:1000,OpponentOnly:true,EffectKOImmune:true),Keywords:Keyword.Blocker),
        ["OP05-066"]=new(Modifiers:new(EnemyTurnPower:1000,MinDon:10),Keywords:Keyword.Blocker),
        ["OP08-028"]=new([
            At(Timing.Played,new([new(Operation.GrantRush,Aim:Aim.Self)],MinEnemyRestedCards:7))
        ]),

        // ODYSSEY checks count only characters. Katakuri above counts all
        // rested cards on our field, including the leader, stage and DON.
        ["OP09-024"]=DrawAndDiscard(2),
        ["OP09-031"]=new([ReadyAtEnd(2)],Keywords:Keyword.Blocker),
        ["OP09-035"]=new([AfterTwoRested(Timing.Played,Rest(5))]),
        ["OP09-037"]=new([
            On(Timing.Played,new Instruction(Operation.Search,5,Where:new(AnyTraits:["ODYSSEY"],ExcludedName:"Lim"))),
            ReadyAtEnd(3)
        ]),
        ["OP09-039"]=new([
            AfterTwoRested(Timing.Counter,Power(2000),"ODYSSEY"),
            On(Timing.Trigger,KO(4,rested:true))
        ]),
        ["OP09-040"]=new([AfterTwoRested(Timing.Main,KO(4)),On(Timing.Trigger,Rest(4))]),
        ["OP09-064"]=new([
            On(Timing.Played,new(Operation.ReturnDonCost),ReadyLeader(new(AnyTraits:["KidPirates"])))
        ]),
        ["OP10-025"]=DrawAndDiscard(3),
        ["OP10-029"]=new([
            AfterTwoRested(Timing.Played,new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxCost:5,AnyTraits:["ODYSSEY"])))
        ]),
        // Zoro must ready when eligible. Uta and Killer instead allow up to one target.
        ["OP12-039"]=new([
            On(Timing.Main,ReadyLeader(new(Names:["Roronoa Zoro"])) with {Mandatory=true}),
            On(Timing.Trigger,Power(1000))
        ]),
        ["OP12-063"]=new(Modifiers:new(MinTrashEvents:4,BothTurnPower:2000,FieldCost:5),Keywords:Keyword.Blocker),
        ["OP13-068"]=new([
            At(Timing.Played,new([new(Operation.AddDon,RestedEntry:true)],
                LeaderMatches:new(AnyTraits:["RogerPirates","FormerRogerPirates"])))
        ],new(MinDon:8,BothTurnPower:2000)),
        ["OP15-011"]=new([
            At(Timing.KnockedOut,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:6000))],
                LeaderMatches:EastBlue))
        ],new(EnemyTurnPower:2000,Blocker:true,OpponentOnly:true,LeaderMatches:EastBlue)),
        ["OP18-006"]=new(Modifiers:new(Rush:true,BothTurnPower:1000,FieldMatches:new(Names:["Nefeltari Vivi"]))),
        ["OP18-044"]=new([On(Timing.Played,new(Operation.Draw),Discard)],AttachedBonus),
        ["OP18-052"]=new([
            On(Timing.Played,new Instruction(Operation.Deploy,
                Where:new(Kind:CardKind.Character,MaxCost:3,AnyTraits:["BaroqueWorks","FormerBaroqueWorks"])))
        ],AttachedBonus),
        ["OP18-053"]=new([On(Timing.Played,new Instruction(Operation.ReorderTop,3))],AttachedBonus),
        ["OP18-055"]=new([
            On(Timing.Played,new Instruction(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:2)))
        ],AttachedBonus)
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var entry)
        ? c with {Abilities=entry.Abilities,Modifiers=entry.Modifiers,Keywords=entry.Keywords}
        : c;
}
