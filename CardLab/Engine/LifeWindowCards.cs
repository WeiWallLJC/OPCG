namespace CardLab;

internal static class LifeWindowCards
{
    static readonly Filter Five=new(Kind:CardKind.Character,MinCost:5,MaxCost:5);
    static readonly Instruction Sort=new(Operation.OrderLife);
    static readonly Instruction ReturnOne=Sort with {MoveOneToDeck=true};
    static readonly Instruction FromEither=new(Operation.AddFaceLife,Where:Five);
    static readonly Instruction PayLife=new(Operation.TakeLifeCost);
    static Ability At(Timing timing,params Instruction[] steps)=>new(timing,Operation.Sequence,1,Plan:new(steps));
    static Ability Leader(params Instruction[] steps)=>new(Timing.Main,Operation.Sequence,1,MinAttached:2,Plan:new(steps,Once:true));
    public static readonly string[] Ids=["ST13-002","ST13-003","ST13-004","ST13-012","ST13-016","ST13-017"];
    public static Card Define(Card c)=>c.Id switch{
        "ST13-002"=>c with {Abilities=[
            Leader(new Instruction(Operation.SearchLife,5,Where:Five)),
            At(Timing.End,new Instruction(Operation.TrashFaceLife))]},
        "ST13-003"=>c with {Modifiers=new(FaceUpLifeToBottom:true),Abilities=[
            Leader(new(Operation.DiscardCost),FromEither with {AtMostLife=0},FromEither)]},
        "ST13-004"=>c with {Abilities=[At(Timing.Played,new(Operation.Heal,Mandatory:true),ReturnOne)]},
        "ST13-012"=>c with {Abilities=[At(Timing.Played,PayLife,Sort)]},
        "ST13-016"=>c with {Keywords=Keyword.Rush,Abilities=[At(Timing.Played,ReturnOne)]},
        "ST13-017"=>c with {Abilities=[
            At(Timing.Counter,new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000),Sort),
            At(Timing.Trigger,PayLife,new(Operation.HandToLife))]},
        _=>throw new ArgumentException(c.Id)
    };
}
