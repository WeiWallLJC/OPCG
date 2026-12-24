using static CardLab.Operation;
using static CardLab.Timing;
using static CardLab.Aim;

namespace CardLab;

internal static class FifthSeries
{
    static Ability Plan(Timing when,EffectPlan plan,int don=0)=>new(when,Sequence,1,MinAttached:don,Plan:plan);
    static Ability At(Timing when,params Instruction[] steps)=>Plan(when,new(steps));
    static Ability Once(Timing when,params Instruction[] steps)=>Plan(when,new(steps,Once:true));
    static Ability Repeat(params Instruction[] steps)=>Plan(Main,new(steps,Once:false));
    static Ability Play(params Instruction[] steps)=>At(Played,steps);
    static Ability Life(params Instruction[] steps)=>At(Trigger,steps);
    static Ability Guard(params Instruction[] steps)=>At(Counter,steps);
    static Ability[] MainAndLife(params Instruction[] steps)=>[At(Main,steps),Life(steps)];
    static Card With(Card c,params Ability[] abilities)=>c with {Abilities=abilities};
    static Card Block(Card c,params Ability[] abilities)=>c with {Keywords=Keyword.Blocker,Abilities=abilities};
    static Instruction Foe(Operation op,Filter f)=>new(op,Aim:EnemyUnit,Where:f);
    static Instruction RestUpTo(int n)=>Foe(Rest,new(MaxCost:n));
    static Instruction KO(int n)=>Foe(KnockOut,new(MaxPower:n));
    static Instruction Turn(int n)=>new(TurnBoost,Aim:OwnField,Value:n);
    static Instruction Battle(int n)=>new(CombatBoost,Aim:OwnField,Value:n);
    static Instruction Reduce(int n)=>new(ReducePower,Aim:EnemyUnit,Value:n);
    static Instruction Bottom(int n)=>new(SendBottom,Aim:BothCharacters,Where:new(MaxCost:n));
    static Instruction Return(int n)=>new(Bounce,Aim:BothCharacters,Where:new(MaxCost:n));
    static Instruction Hand(Filter where,bool rested=false)=>new(Deploy,Where:where with {Kind=CardKind.Character},RestedEntry:rested?true:null);
    static readonly Filter Army=new(AnyTraits:["RevolutionaryArmy"]),Dragon=new(AnyTraits:["CelestialDragon"]);
    static readonly Instruction Recruit=Hand(Army with {MaxBasePower=5000});
    static readonly Instruction Cost=new(DiscardCost),DonMinus=new(ReturnDonCost),Gain=new(AddDon);
    static readonly Instruction Penalty=new(ReducePower,Aim:EnemyField,Value:1000);
    static readonly Instruction Dressrosa=new(TurnBoost,Aim:Ally,Where:new(AnyTraits:["Dressrosa"]),Value:2000);
    static readonly Ability MulticolorPlay=Life(Cost,new(PlayTrigger,MinLeaderColors:2));
    static readonly Ability GainOnLife=Life(Gain);
    static Ability AttackStrong(Instruction ins)=>Plan(Attack,new([ins],SourceMinPower:7000));

    public static readonly string[] Ids=[
        "OP05-001","OP05-002","OP05-004","OP05-005","OP05-011","OP05-016","OP05-017","OP05-018",
        "OP05-019","OP05-020","OP05-022","OP05-026","OP05-029","OP05-030","OP05-031","OP05-032",
        "OP05-033","OP05-036","OP05-039","OP05-040","OP05-041","OP05-043","OP05-045","OP05-047",
        "OP05-053","OP05-055","OP05-057","OP05-058","OP05-059","OP05-068","OP05-073","OP05-074",
        "OP05-075","OP05-077","OP05-078","OP05-080","OP05-082","OP05-087","OP05-088","OP05-089",
        "OP05-090","OP05-091","OP05-093","OP05-094","OP05-096","OP05-097","OP05-098","OP05-099",
        "OP05-100","OP05-101","OP05-106","OP05-107","OP05-109","OP05-114","OP05-115","OP05-119"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP05-001"=>c with {Modifiers=new(OpponentOnly:true,MinAttached:1,SaveGroupByPower:new(MinPower:5000))},
        "OP05-002"=>With(c,Once(Main,Cost with {Where=Army},new(TurnBoost,3,Ally,Army with {OrTrigger=true},Value:3000))),
        "OP05-004"=>With(c,Plan(Main,new([Recruit with {Where=Recruit.Where! with {ExcludedName="Emporio.Ivankov"}}],
            Once:true,SourceMinPower:7000))),
        "OP05-005"=>With(c,Play(Penalty with {LeaderMatches=Army}),AttackStrong(Penalty)),
        "OP05-011"=>With(c,Play(KO(2000)),Plan(Trigger,new([new(PlaySelf)],MinLeaderColors:2))),
        "OP05-016"=>With(c,AttackStrong(new(RestrictBlock,Where:new())),MulticolorPlay),
        "OP05-017"=>With(c,AttackStrong(KO(3000)),MulticolorPlay),
        "OP05-018"=>With(c,Guard(Battle(3000),Recruit),Life(Recruit)),
        "OP05-019"=>With(c,MainAndLife(Reduce(4000),KO(0) with {AtMostLife=2})),
        "OP05-020"=>With(c,At(Main,Turn(2000),KO(2000)),Life(Turn(1000))),
        "OP05-022"=>Block(c,At(End,new Instruction(Ready,Aim:Self,MaxHand:6))),
        "OP05-026"=>With(c,Plan(Attack,new([new(RestCost,Where:new(Kind:CardKind.Character,MinCost:3)),
            new(Ready,Aim:Self)],Once:true),1)),
        "OP05-029"=>With(c,Once(OpponentAttack,new Instruction(PayDon),RestUpTo(6))),
        "OP05-030"=>c with {Keywords=Keyword.Blocker,Modifiers=new(OpponentOnly:true,
            Protect:new(ProtectBy.TrashSelf,new(Rested:true),OnlyKO:true,AnyCause:true))},
        "OP05-031"=>With(c,Once(Attack,new Instruction(Ready,Aim:Ally,Where:new(MinCost:1,MaxCost:1),
            MinBoard:2,BoardFilter:new(Rested:true)))),
        "OP05-032"=>With(c with {Modifiers=new(RestForSurvival:new(MinCost:3,ExcludedName:"Pica"))},
            At(End,new Instruction(PayDon),new(Ready,Aim:Self))),
        "OP05-033"=>With(c,At(Main,new Instruction(RestSelf,Pay:1),Hand(new(MaxCost:2,AnyTraits:["DonquixotePirates"])))),
        "OP05-036"=>Block(c,At(Blocked,RestUpTo(4))),
        "OP05-039"=>With(c,Guard(Battle(4000),Foe(KnockOut,new(Rested:true,MaxCost:3))),
            Life(Foe(KnockOut,new(Rested:true,MaxCost:5)))),
        "OP05-040"=>With(c with {Modifiers=new(LeaderName:"Donquixote Doflamingo",FreezeRefresh:new(MaxCost:5))},
            At(End,new Instruction(KnockOut,Aim:BothCharacters,All:true,Where:new(Rested:true,MaxCost:5),MinDon:10),new(EndStage))),
        "OP05-041"=>With(c,Once(Main,Cost,new(Draw)),At(Attack,new Instruction(ReduceCost,Aim:EnemyUnit,Value:1))),
        "OP05-043"=>With(c,Play(new Instruction(SearchHidden,3,MinLeaderColors:2,OrderRemainder:true))),
        "OP05-045"=>With(c,Repeat(Cost with {RestSource=true},Bottom(2))),
        "OP05-047"=>Block(c,At(Blocked,new Instruction(Draw,MaxHand:3),new(CombatBoost,Aim:Self,Value:1000))),
        "OP05-053"=>With(c,Plan(EffectDraw,new([new(TurnBoost,Aim:Self,Value:2000)],Once:true,OwnTurnOnly:true))),
        "OP05-055"=>Block(c,Play(new Instruction(ReorderTop,5))),
        "OP05-057"=>With(c,At(Main,Turn(3000),Bottom(2)),Life(Return(3))),
        "OP05-058"=>With(c,At(Main,Bottom(3) with {All=true},new(DiscardTo,5),new(RivalDiscardTo,5)),
            Life(Bottom(2) with {All=true})),
        "OP05-059"=>With(c,At(Main,new Instruction(Draw,MinLeaderColors:2),Return(5)),Life(new Instruction(Draw,2,MinLeaderColors:2))),
        "OP05-068"=>With(c,Play(new Instruction(Ready,Aim:Ally,Where:new(MaxPower:6000,
            AnyTraits:["StrawHatCrew"],Color:"Purple"),MinDon:8))),
        "OP05-073"=>With(c,Play(Cost,Gain with {RestedEntry=true}),Life(DonMinus,new(PlayTrigger))),
        "OP05-074"=>Block(c,Plan(ReturnedDon,new([Gain],Once:true,OwnTurnOnly:true))),
        "OP05-075"=>With(c,Once(OpponentAttack,DonMinus,Hand(new(MaxCost:3,AnyTraits:["BaroqueWorks","FormerBaroqueWorks"])))),
        "OP05-077"=>With(c,At(Main,DonMinus,Reduce(5000)),GainOnLife),
        "OP05-078"=>With(c,At(Main,DonMinus,Turn(5000) with {Where=new(AnyTraits:["KidPirates"])}),GainOnLife),
        "OP05-080"=>With(c,Once(Attack,new Instruction(ReturnToShuffle,20),new(CombatDouble),new(CombatBoost,Aim:Self,Value:10000))),
        "OP05-082"=>With(c,Repeat(new Instruction(TrashToBottomCost,2,RestSource:true),new(OpponentDiscard,MinEnemyHand:6))),
        "OP05-087"=>With(c,Plan(Attack,new([new(KnockOutCost,NotSelf:true),new(ReduceCost,Aim:EnemyUnit,Value:5)]),1)),
        "OP05-088"=>With(c,Repeat(new Instruction(TrashToBottomCost,2,RestSource:true,Pay:1),
            new(Recover,Where:new(Kind:CardKind.Character,Color:"Black",MinCost:3,MaxCost:5)))),
        "OP05-089"=>With(c,Repeat(new Instruction(RestCost,2,Where:new(Kind:CardKind.Character),Pay:1,SourceOnly:true),
            new(Recover,Where:new(Kind:CardKind.Character,Color:"Black",MinCost:1,MaxCost:1)))),
        "OP05-090"=>Block(c,Play(Dressrosa),At(KnockedOut,Dressrosa)),
        "OP05-091"=>Block(c,Play(new Instruction(Recover,Where:new(Kind:CardKind.Character,Color:"Black",
            MinCost:3,MaxCost:7,ExcludedName:"Rebecca")),Hand(new(Color:"Black",MaxCost:3),true))),
        "OP05-093"=>With(c,Play(new Instruction(TrashToBottomCost,3),Foe(KnockOut,new(MaxCost:2)) with {Count=2,SecondMaxCost=1})),
        "OP05-094"=>With(c,At(Main,new Instruction(ReduceCost,Aim:EnemyUnit,Value:3),Foe(Freeze,new(MaxCost:0))),
            Life(new Instruction(Draw,2),new(Discard))),
        "OP05-096"=>With(c,At(Main,new Instruction(ChooseRemoval,Where:new(MaxCost:1),EnemyLifeEdges:true),
            new(Draw,MinBoard:1,BoardFilter:Dragon)),Life(new Instruction(ChooseRemoval,Where:new(MaxCost:6)))),
        "OP05-097"=>c with {Modifiers=new(HandDiscount:new(1,Dragon with {Kind=CardKind.Character,MinCost=2}))},
        "OP05-098"=>With(c,Plan(ZeroLife,new([new(Heal,Mandatory:true),new(Discard)],Once:true,OwnTurnOnly:false))),
        "OP05-099"=>With(c,At(OpponentAttack,new Instruction(RestSelf),new(LifeOrPenalty),
            new(ReducePower,Aim:EnemyField,Value:2000))),
        "OP05-100"=>c with {Keywords=Keyword.Rush,Modifiers=new(SaveByLifeUnless:"Monkey.D.Luffy")},
        "OP05-101"=>With(c with {Modifiers=new(MaxLife:2,BothTurnPower:1000)},
            Play(new Instruction(Search,5,Where:new(Names:["Holly"])),Hand(new(Names:["Holly"])))),
        "OP05-106"=>With(c,Play(new Instruction(Search,5,Where:new(AnyTraits:["SkyIsland"],ExcludedName:"Shura"))),
            Life(new Instruction(PlaySelf))),
        "OP05-107"=>With(c,Plan(LifeToHand,new([new(TurnBoost,Aim:Self,Value:2000)],Once:true,OwnTurnOnly:true))),
        "OP05-109"=>With(c,Once(EitherTrigger,new Instruction(Draw,2),new(Discard),new(Discard))),
        "OP05-114"=>With(c,Guard(Battle(2000) with {DoubleAtOppLife=2}),Life(new Instruction(KnockOut,
            Aim:EnemyUnit,MaxCostByLife:LifeCount.Opponent))),
        "OP05-115"=>With(c,At(Main,Turn(3000),RestUpTo(4) with {AtMostLife=1}),Life(Cost with {Count=2},new(Heal))),
        "OP05-119"=>With(c,Play(new Instruction(ReturnDonCost,10),new(SendBottom,Aim:Ally,All:true,NotSelf:true),
            new(ExtraTurn)),Once(Main,new Instruction(PayDon),Gain)),
        _=>throw new ArgumentException(c.Id)
    };
}
