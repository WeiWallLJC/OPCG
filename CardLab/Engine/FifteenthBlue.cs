using static CardLab.BlueActions;
namespace CardLab;

internal static class FifteenthBlue
{
    public static readonly string[] Ids=[
        "OP15-041","OP15-042","OP15-046","OP15-048","OP15-052","OP15-053","OP15-054","OP15-055",
        "OP15-056","OP15-057","OP15-058","OP15-059","OP15-060","OP15-061","OP15-063","OP15-064",
        "OP15-066","OP15-067","OP15-069","OP15-070","OP15-071","OP15-072","OP15-074","OP15-075",
        "OP15-076","OP15-077","OP15-078","OP15-079","OP15-118"];

    static readonly Filter Dress=Tribe("Dressrosa"),Enel=Named("Enel"),Small=new(MaxBasePower:7000);
    static readonly Instruction SkyDraw=Draw with {LeaderMatches=Enel},Two=Draw with {Count=2};
    static readonly Ability SkyPlay=Play(Minus,Draw),SkyGuard=Counter(Guard(2000) with {Where=Enel});
    static readonly Continuous Immune=new(MaxDon:6,RivalRemovalImmune:true,BothTurnPower:2000);
    static readonly Instruction Thriller=new(Operation.Recover,Where:Tribe("ThrillerBarkPirates"));
    static Instruction Weaken(int amount)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:amount);
    static Instruction RestSmall=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxPower:5000));
    static Ability Twins(string name,Instruction step)=>Repeat(MinusTwo with {RestSource=true},step with {RequireBothNames=["Satori",name]});
    public static Card Define(Card c)=>c.Id switch{
        "OP15-041"=>With(c,KO(Draw),Once(new Instruction(Operation.BottomCost),Rush)),
        "OP15-042"=>With(c,Play(Trash,Rush with {LeaderMatches=Named("Rebecca")}),KO(new Instruction(Operation.RecoverSelf,Mandatory:true))),
        "OP15-046"=>Block(c,Play(new Instruction(Operation.InvokeHandEvent,Where:Dress with {Kind=CardKind.Event},LeaderMatches:Dress))),
        "OP15-048"=>With(c,Play(Trash with {Where=new(Kind:CardKind.Event)},Two),Plan(Timing.KnockedOut,new([new(Operation.OpponentHandBottom)],OwnTurnOnly:false))),
        "OP15-052"=>c with {Modifiers=new(SaveGroupByBottom:Small)},
        "OP15-053"=>With(c,Play(Search(3,Dress))) with {Modifiers=new(AlwaysBlockerDon:1)},
        "OP15-054"=>With(c,Plan(Timing.Main,new([Two,Discard,Deploy(Dress with {MaxCost=4})],LeaderMatches:Named("Lucy"),Alternative:[new(Operation.BounceStage)]))),
        "OP15-055"=>With(c,Plan(Timing.Main,new([Two],Alternative:[new(Operation.GrantBlocker,Aim:Aim.Ally,Where:Dress,ThroughOpponent:true)]))),
        "OP15-056"=>With(c,Use(Two,new(Operation.LeaderTurnBoost,Value:3000,LeaderMatches:Named("Lucy")),
            new(Operation.GrantDoubleAttack,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),All:true)),Trigger(Two)),
        "OP15-057"=>With(c,Play(Draw with {LeaderMatches=Dress}),At(Timing.OpponentAttack,Trash with {RestSource=true,Where=new(Kind:CardKind.Event,OrStage:true)},Guard(2000))),
        "OP15-058"=>With(c,Plan(Timing.Main,new([Add,Rested with {Count=4},new(Operation.AttachRested,4,Where:new(Kind:CardKind.Character))],Once:true,MinOwnTurn:2))) with {DonDeckSize=6},
        "OP15-059"=>With(c,At(Timing.OpponentAttack,RestSelf,new(Operation.ReturnActiveOrPenalty),
            new(Operation.ReducePower,Aim:Aim.EnemyField,Value:2000))),
        "OP15-060"=>With(c,Repeat(Minus,new(Operation.GrantBlocker,Aim:Aim.Self,ThroughOpponent:true),Discard)) with {Modifiers=Immune},
        "OP15-061"=>With(c,SkyPlay,Attack(Weaken(1000) with {MaxDon=6})),
        "OP15-063"=>With(c,SkyPlay,KO(new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:2000),MaxDon:6))),
        "OP15-064"=>With(c,Twins("Hotori",RestSmall)),
        "OP15-066"=>With(c,SkyPlay,Attack(new Instruction(Operation.ReorderTop,2,MaxDon:6))),
        "OP15-067"=>With(c,SkyPlay) with {Modifiers=new(MaxDon:6,Rush:true)},
        "OP15-069"=>c with {Modifiers=new(SaveByDonReturn:1,SaveGroupByDon:Small,RepeatDonSave:true)},
        "OP15-070"=>c with {Modifiers=new(Partner:new("Shura",6000,Unblockable:true))},
        "OP15-071"=>c with {Modifiers=new(Partner:new("Ohm",6000,DoubleAttack:true,CharactersOnly:true))},
        "OP15-072"=>With(c,Twins("Kotori",Weaken(3000))),
        "OP15-074"=>With(c,Use(Minus,SkyDraw,new(Operation.ThroughCostBoost,Aim:Aim.Ally,Value:2)),SkyGuard),
        "OP15-075"=>With(c,Use(Minus,Boost(1000) with {LeaderMatches=Enel},new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000))),SkyGuard),
        "OP15-076"=>With(c,Use(Minus,SkyDraw,Weaken(1000)),SkyGuard),
        "OP15-077"=>With(c,Use(Minus,Draw,new(Operation.Freeze,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxPower:6000)))),
        "OP15-078"=>With(c,Use(MinusTwo,Draw,RestSmall),Counter(Guard(1000),Draw with {MaxDon=6})),
        "OP15-079"=>With(c,KO(Thriller),Trigger(Thriller with {NotSelf=true})),
        "OP15-118"=>With(c,Play(Minus,new(Operation.SearchHidden,5),Discard)) with {Modifiers=Immune},
        _=>throw new InvalidOperationException(c.Id)
    };
}
