using static CardLab.GreenActions;

namespace CardLab;

internal static class SixteenthGreen
{
    public static readonly string[] Ids=["OP16-002","OP16-007","OP16-009","OP16-010","OP16-012","OP16-018","OP16-022","OP16-026","OP16-030","OP16-033","OP16-034","OP16-035","OP16-036","OP16-038","OP16-039","OP16-040"];
    static Filter Eight=>new(Kind:CardKind.Character,MinPower:8000,MaxPower:8000);
    static Filter RedHair=>new(AnyTraits:["RedHairedPirates"]);
    static Filter Prison=>new(AnyTraits:["ImpelDown"]);
    static Instruction Show=>new(Operation.Reveal,Where:Eight);
    static Instruction Search=>new(Operation.Search,3,Where:Prison);
    static Ability Guard=>Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000));
    public static Card Define(Card c)=>c.Id switch{
        "OP16-002"=>With(c,Played(Show,Draw)),
        "OP16-007"=>With(c with {Keywords=Keyword.Blocker},Played(Show,new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000))),
        "OP16-009"=>With(c,Played(new(Operation.DiscardCost,Where:Eight),new(Operation.GrantRush,Aim:Aim.Self),
            new(Operation.ThroughBuff,Aim:Aim.Self,Value:2000))),
        "OP16-010"=>With(c,Played(Show,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:2000)))),
        "OP16-012"=>With(c with {Keywords=Keyword.Blocker},Played(new(Operation.PayDon),
            Deploy(new(Names:["Shanks"])) with {LeaderMatches=RedHair,MinDon=10})),
        "OP16-018"=>c with {Modifiers=new(SaveByDiscard:new(OnlyKO:true,AnyKO:true,Once:true,Allies:RedHair with {Kind=CardKind.Character},
            Payment:new(Kind:CardKind.Character,MinPower:6000)))},
        "OP16-022"=>With(c,Act(new Instruction(Operation.ReadyDon,2,OnlyCharacters:Prison))),
        "OP16-026"=>With(c,Played(Search,Deploy(new(MaxCost:2)))),
        "OP16-030"=>With(c,Played(new Instruction(Operation.Freeze,Aim:Aim.EnemyUnit,Where:new(Rested:true))),
            At(Timing.End,new([new(Operation.Ready,Aim:Aim.Ally,All:true,Where:new(Color:"Green",MaxCost:5))]))),
        "OP16-033"=>c with {Modifiers=new(Unblockable:true,Protect:new(ProtectBy.RestPair,SelfOnly:true,AnyCause:true,OnlyKO:true))},
        "OP16-034"=>With(c with {Modifiers=new(MinAttached:1,PerDifferentName:1000)},Played(Search)),
        "OP16-035"=>With(c,Played(new(Operation.RestCardsOrDon,IncludeLeaderStage:true),new(Operation.DiscardCost),
            new(Operation.AttachRested,3,Where:new(Kind:CardKind.Leader)))),
        "OP16-036"=>With(c,Played(new Instruction(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:4))),Attack(0,new Instruction(Operation.MirrorLeader,ThisTurn:true))),
        "OP16-038"=>With(c,Act(new(Operation.PayDon,6),new(Operation.Ready,Aim:Aim.OwnField,All:true,OnlyCharacters:Prison,DifferentNames:5)),Guard),
        "OP16-039"=>With(c,Act(new(Operation.GrantDoubleAttack,Aim:Aim.OwnField,Where:new(Names:["Monkey.D.Luffy"])),
            new(Operation.Rest,2,Aim.EnemyUnit,new(MaxCost:3),LeaderMatches:Prison)),
            Trigger(new Instruction(Operation.Rest,Aim:Aim.EnemyField,All:true,Where:new(Kind:CardKind.Leader)))),
        "OP16-040"=>With(c,Act(new Instruction(Operation.Freeze,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:6),RequireBothNames:["Monkey.D.Luffy","Mr.3(Galdino)"])),Guard),
        _=>throw new ArgumentException(c.Id)
    };
}
