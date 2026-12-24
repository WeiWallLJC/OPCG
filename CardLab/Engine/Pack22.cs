namespace CardLab;

internal static class Pack22
{
    static readonly Filter White=new(AnyTraits:["WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"]);
    static readonly Filter Guild=new(Kind:CardKind.Character,AnyTraits:["CrossGuild"]);
    static readonly Filter Sanji=new(Names:["Sanji","San-Gorou"]);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Run(Timing when,params Instruction[] steps)=>At(when,new(steps));
    static Ability RaiseLeader(Timing when)=>Run(when,new(Operation.ReturnDonCost,2),
        new(Operation.SetBase,Aim:Aim.Leader,Value:7000,LeaderMatches:new(AnyTraits:["StrawHatCrew"]),MinLeaderColors:2,MinOppDon:5));

    public static readonly string[] Ids=[
        "ST22-001","ST22-002","ST22-005","ST22-012","ST25-002","ST25-003","ST25-004","ST26-001","ST26-002","ST26-005"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "ST22-001"=>c with {Abilities=[Run(Timing.Main,new(Operation.Reveal,Where:White),new(Operation.Draw),new(Operation.ReturnRevealedTop))]},
        "ST22-002"=>c with {Abilities=[
            Run(Timing.Played,new Instruction(Operation.Search,5,Where:White with {ExcludedName="Izo"})),
            Run(Timing.OpponentAttack,new(Operation.TrashSelf),new(Operation.Draw),new(Operation.HandBottom))]},
        "ST22-005"=>c with {Modifiers=new(SaveByDiscard:new(Count:2)),Abilities=[
            At(Timing.Main,new([new(Operation.ReturnCost,Pay:3,NotSelf:true),new(Operation.Ready,Aim:Aim.Self)],MinBoard:2))]},
        "ST22-012"=>c with {Modifiers=new(SaveByDiscard:new(Once:true,OnlyKO:true)),Abilities=[
            Run(Timing.Attack,new(Operation.RevealTop,Where:White),new(Operation.ThroughBuff,Aim:Aim.Self,Value:1000))]},
        "ST25-002"=>c with {Modifiers=new(FieldCost:1,Blocker:true,FieldMatches:new(Kind:CardKind.Character,MinCost:5),
            MinFieldCount:2,UnconditionalEnemyPower:5000)},
        "ST25-003"=>c with {Modifiers=new(SaveByDiscard:new(Once:true,Allies:Guild)),Abilities=[
            Run(Timing.Played,new(Operation.Draw,2),new(Operation.Discard),new(Operation.Deploy,Where:Guild with {MaxCost=4}))]},
        "ST25-004"=>c with {Abilities=[Run(Timing.Main,new(Operation.DiscardCost,TrashSource:true),
            new(Operation.Deploy,Where:Guild with {MaxCost=6},LeaderMatches:new(Names:["Buggy"])))]},
        "ST26-001"=>c with {Modifiers=new(Discount:new(5,Friendly:Sanji with {MinBasePower=7000})),
            Abilities=[Run(Timing.Played,new Instruction(Operation.Bounce,Aim:Aim.Ally,Where:Sanji,All:true))]},
        "ST26-002"=>c with {Keywords=Keyword.Blocker,Abilities=[Run(Timing.Played,new(Operation.ReturnDonCost,2),
            new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:1),OrRestDon:true))]},
        "ST26-005"=>c with {Abilities=[RaiseLeader(Timing.Played),RaiseLeader(Timing.Attack)]},
        _=>throw new ArgumentException(c.Id)
    };
}
