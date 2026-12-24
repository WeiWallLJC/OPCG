namespace CardLab;

internal static class WhiteStarter
{
    static readonly Filter Whitebeard=new(AnyTraits:[
        "WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"
    ]);
    static Ability At(Timing timing,EffectPlan plan)=>new(timing,Operation.Sequence,1,Plan:plan);

    public static readonly string[] Ids=["ST15-001","ST15-003","ST15-004","ST15-005"];

    public static Card Define(Card c)=>c.Id switch{
        "ST15-001"=>c with {Abilities=[At(Timing.Attack,new([
            new(Operation.NoOwnLifeToHand)
        ],LeaderNames:["Edward.Newgate"]))]},
        "ST15-003"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.EffectKO,new([
            new(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:2000)
        ],OwnTurnOnly:false))]},
        "ST15-004"=>c with {Abilities=[At(Timing.Played,new([
            new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000),
            new(Operation.TakeLifeCost,TopOnly:true,Mandatory:true)
        ],LeaderMatches:Whitebeard))]},
        // The leader condition applies to Rush alone. The leave-field
        // replacement has its own timing and once-per-turn limit.
        "ST15-005"=>c with {Modifiers=new(Rush:true,LeaderMatches:Whitebeard,SaveByPower:2000)},
        _=>throw new ArgumentException(c.Id)
    };
}
