using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class TenthDark
{
    public static readonly string[] Ids=[
        "OP10-080","OP10-081","OP10-082","OP10-083","OP10-086","OP10-087","OP10-088",
        "OP10-090","OP10-091","OP10-092","OP10-095","OP10-097","OP10-098","OP10-099",
        "OP10-100","OP10-102","OP10-103","OP10-107","OP10-109","OP10-110","OP10-112",
        "OP10-113","OP10-115","OP10-116","OP10-117","OP10-118","OP10-119"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP10-080"=>Has(c,At(Counter,Guard(4000),Take() with {MinDon=7,MaxHand=5}),Tr(new Instruction(AddDon))),
        "OP10-081"=>Has(c,Play(DressTap(false),KO(2),TrashTop(2))),
        "OP10-082"=>Has(c,Repeat(TrashMe,Take(),ReviveFrom(Teach with {MaxCost=5,ExcludedName=c.Name}))) with {Modifiers=new(RivalRemovalImmune:true)},
        "OP10-083"=>Has(c,Repeat(DressTap(),Reduce(2))),
        "OP10-086"=>Has(c,Plan(Main,new([new(KnockOut,Aim:EnemyUnit,Where:new(MaxOriginalCost:3))],LeaderMatches:Teach,Once:true,EntryTurnOnly:true))) with {Modifiers=new(EnemyTurnPower:2000)},
        "OP10-087"=>Has(c,Repeat(DressTap(),EnemyDrop(5),TrashTop(2))),
        "OP10-088"=>Has(c,Repeat(DressTap(),Take(),TrashTop(2))),
        "OP10-090"=>Block(c,At(KnockedOut,ReviveFrom(Dress with {MaxCost=3},true))),
        "OP10-091"=>Has(c,Repeat(DressTap(),KO(1),TrashTop(2))),
        "OP10-092"=>Has(c,Once(Main,Recycle(2,Bark),Up(2000,Ally) with {Where=new(ExcludedName:c.Name)})),
        "OP10-095"=>Has(c,Play(DressTap(false),KO(4),TrashTop(2))),
        "OP10-097"=>Has(c,At(Main,Up(2000,Ally) with {Where=Dress,BanishAtTrash=10}),TrCycle),
        "OP10-098"=>Has(c,At(Main,new Instruction(KnockOut,2,EnemyUnit,new(MaxOriginalCost:6),SecondOriginalCost:4,BoardDeficit:2)),
            Tr(SilenceField with {Where=new(Kind:CardKind.Leader)},new(Silence,Aim:EnemyUnit))),
        "OP10-099"=>Has(c,At(End,new(FlipLifeCost),new(GrantBlocker,Aim:Ally,Where:Super with {MinCost=3,MaxCost=8},ThroughOpponent:true,ReadyFirst:true))),
        "OP10-100"=>Has(c,Hit(1,RestByLife(LifeCount.Combined)),TriggerPlay(Rev,5)),
        "OP10-102"=>Has(c,Once(Main,Up(1000,Ally) with {Where=Rev,Count=3},Life with {TopOnly=true,Mandatory=true})),
        "OP10-103"=>Has(c,Play(Life,ToLife(Super))),
        "OP10-107"=>Block(c,Play(Life,ToLife(Super with {MinCost=5,MaxCost=5}))),
        "OP10-109"=>Has(c,At(KnockedOut,LoseLife()),TrCycle),
        "OP10-110"=>Has(c,Play(RestByLife()),Plan(Trigger,new([new(PlaySelf)],MaxLife:2))),
        "OP10-112"=>Has(c,Play(Tap(),LoseLife()),At(End,Take() with {MaxOppLife=2},Drop)),
        "OP10-113"=>Has(c,Tr(PayHand(),new(PlayTrigger,LeaderMatches:Super))) with {Modifiers=new(FewerLifeThanRival:true,Rush:true)},
        "OP10-115"=>Has(c,At(Counter,Guard(4000),Take() with {AtMostLife=0}),Tr(new Instruction(KnockOut,Aim:EnemyUnit,MaxCostByLife:LifeCount.Opponent))),
        "OP10-116"=>Has(c,At(Main,new(InspectLife),KO(5)),TrCycle),
        "OP10-117"=>Has(c,At(Counter,Guard(3000) with {AtMostLife=1},new(Ready,Aim:Ally,Where:new(MaxCost:5))),Tr(Take())),
        "OP10-118"=>Has(c,Hit(0,Recycle(3),EnemyDrop(5))) with {Modifiers=new(IgnoreFirstRivalKO:true)},
        "OP10-119"=>Has(c,Play(new(HandToLife,Where:Super with {Kind=CardKind.Character},PublicReveal:true),
            new(AttachRested,Where:new(Kind:CardKind.Leader),LeaderMatches:Super))),
        _=>throw new ArgumentException(c.Id)
    };
}
