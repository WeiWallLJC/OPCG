namespace CardLab;

// Several older SIM rows have no do.* tokens at all. Their effects come
// directly from the card faces and must not fall back to the vanilla pool.
internal static class LifeAndNames
{
    static readonly Instruction Life=new(Operation.TakeLifeCost);
    static readonly Instruction Top=Life with {TopOnly=true};
    static readonly Instruction Required=Top with {Mandatory=true};
    static Ability At(Timing timing,EffectPlan plan)=>new(timing,Operation.Sequence,1,Plan:plan);
    public static readonly string[] Ids=["OP01-008","OP01-013","OP02-001","OP02-009","OP02-074","OP05-060","OP18-005"];
    public static Card Define(Card c)=>c.Id switch{
        "OP01-008"=>c with {Abilities=[At(Timing.Played,new([Life,new(Operation.GrantRush,Aim:Aim.Self)]))]},
        "OP01-013"=>c with {Abilities=[At(Timing.Main,new([Life,new(Operation.TurnBoost,Aim:Aim.Self,Value:2000),
            new(Operation.AttachRested,2,SourceOnly:true)],Once:true))]},
        "OP02-001"=>c with {Abilities=[At(Timing.End,new([Required]))]},
        "OP02-009"=>c with {Abilities=[At(Timing.Played,new([new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:4000),Required],
            LeaderMatches:new(AnyTraits:["WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"])))]},
        "OP02-074"=>c with {Modifiers=new(GrantBlockerTo:new(Names:["Blugori"]))},
        "OP05-060"=>c with {Abilities=[At(Timing.Main,new([Top,new(Operation.AddDon,MinDon:3,OrNoDon:true)],Once:true))]},
        "OP18-005"=>c with {Modifiers=new(CountName:c.Name,OwnPowerPerMatch:1000)},
        _=>throw new ArgumentException(c.Id)
    };
}
