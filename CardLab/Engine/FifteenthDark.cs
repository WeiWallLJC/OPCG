using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class FifteenthDark
{
    public static readonly string[] Ids=[
        "OP15-080","OP15-082","OP15-083","OP15-085","OP15-086","OP15-087","OP15-088",
        "OP15-090","OP15-092","OP15-094","OP15-095","OP15-096","OP15-097","OP15-098",
        "OP15-099","OP15-100","OP15-101","OP15-104","OP15-105","OP15-106","OP15-109",
        "OP15-114","OP15-115","OP15-116","OP15-117"
    ];
    static Filter Sky=>Trait("SkyIsland");
    static Instruction TopLife=>Life with {TopOnly=true};
    static Instruction SkyDon=>Give() with {Where=Sky};
    static Instruction FreezeSmall=>new(NoAttack,Aim:EnemyUnit,Where:new(MaxOriginalCost:5),TrashAtLeast:10);
    public static Card Define(Card c)=>c.Id switch{
        "OP15-080"=>Has(c,At(KnockedOut,Recycle(3),new(Revive))) with {
            Modifiers=new(UniqueSelfName:true,RequiresPoweredAlly:"Gecko Moria",AllyPowerFloor:10000,BothTurnPower:7000)},
        "OP15-082"=>Has(c,Play(TrashTop(3)),At(KnockedOut,RecoverFrom(new(Kind:CardKind.Character,MaxCost:8)))),
        "OP15-083"=>Has(c,Play(TrashTop(3)),Repeat(TrashMe,Give() with {TrashAtLeast=15})),
        "OP15-085"=>Has(c,Play(TrashTop(3)),Repeat(TrashMe,RecoverFrom(Straw with {Kind=CardKind.Character,ExcludedName=c.Name}) with {LeaderMatches=Straw})),
        "OP15-086"=>Has(c,Play(ReviveFrom(Straw with {MaxCost=7}) with {LeaderMatches=Straw,GrantRushOnEntry=true})),
        "OP15-087"=>Has(c,Play(Take(2),Drop,Drop)) with {Modifiers=new(MinTrash:10,Blocker:true)},
        "OP15-088"=>Has(c,Play(TrashTop(3) with {OptionalTarget=true},ReviveFrom(Straw with {MaxCost=2}))) with {Modifiers=new(FieldCost:6)},
        "OP15-090"=>c with {Modifiers=new(SaveByDiscard:new(Allies:new(MaxBasePower:7000)))},
        "OP15-092"=>c with {Modifiers=new(FieldCost:10,MinTrash:10,TrashSelfBase:9000,LeaderBaseAura:7000,TrashLeaderAt:20,BothTurnPower:1000,TrashPowerAt:30)},
        "OP15-094"=>Block(c) with {Modifiers=new(Protect:new(ProtectBy.TrashSelf,Where:Straw,OthersOnly:true))},
        "OP15-095"=>Has(c,At(Main,Cost(1),Up(3000,Ally) with {Where=Straw,TrashAtLeast=15}),At(Counter,Guard(4000) with {TrashAtLeast=15})),
        "OP15-096"=>Has(c,At(Main,Cost(1),TrashTop(5) with {LeaderMatches=Straw}),At(Counter,PayHand(),Guard(3000))),
        "OP15-097"=>Has(c,At(Main,FreezeSmall),Tr(FreezeSmall)),
        "OP15-098"=>c with {Modifiers=new(SaveByLifeGroup:Sky with {MinBasePower=6000},RepeatLifeSave:true,LifeSaveAnyKO:true)},
        "OP15-099"=>Has(c,Play(PayHand(where:Super),new(GrantRush,Aim:Self)),Repeat(FlipDown,Give())),
        "OP15-100"=>Has(c,Play(TopLife with {TrashSource=true},KO(6))),
        "OP15-101"=>Has(c,Play(PayHand(),Find(5,Shandora with {OrName="Mont Blanc Noland"}) with {SearchLimit=2})),
        "OP15-104"=>Has(c,Play(Take(2) with {LessLife=true},Drop,Drop),TrCycle),
        "OP15-105"=>c with {Modifiers=new(SaveByLifeGroup:new(MaxBasePower:7000),RepeatLifeSave:true)},
        "OP15-106"=>Has(c,Tr(Take(),new(DeployPermanent,Where:new(Color:"Yellow",MaxCost:2)))),
        "OP15-109"=>Has(c,Play(TopLife,RecoverLife with {LeaderMatches=Straw},Hand(Sky with {MaxCost=5}))),
        "OP15-114"=>Has(c,Play(FlipUp,Weaken(2000) with {All=true},new(KnockOut,Aim:EnemyUnit,Where:new(MaxPower:0),All:true)),Once(Main,SkyDon)),
        "OP15-115"=>Has(c,At(Main,KO(4),TopLife with {Mandatory=true}),Tr(KO(4))),
        "OP15-116"=>Has(c,At(Main,new(TrashTopLife,LeaderMatches:Straw),RecoverLife,Drop),At(Counter,GuardLeader(4000))),
        "OP15-117"=>Has(c,At(Main,Take(),SkyDon),Tr(Take(2) with {LeaderMatches=Sky})),
        _=>throw new ArgumentException(c.Id)
    };
}
