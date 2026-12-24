using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class ThirteenthDark
{
    public static readonly string[] Ids=[
        "OP13-080","OP13-081","OP13-082","OP13-083","OP13-084","OP13-086","OP13-091",
        "OP13-092","OP13-093","OP13-095","OP13-096","OP13-097","OP13-098","OP13-099",
        "OP13-100","OP13-102","OP13-104","OP13-106","OP13-108","OP13-109","OP13-110",
        "OP13-113","OP13-114","OP13-115","OP13-117","OP13-120"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP13-080"=>Has(c,Hit(0,Weaken(2000) with {TrashAtLeast=10})) with {Modifiers=ElderShield with {Rush=true}},
        "OP13-081"=>Has(c,Once(Main,Recycle(1),Give(3))) with {Modifiers=new(FieldCost:3,LeaderMatches:Rev)},
        "OP13-082"=>Has(c,Plan(Main,new([PayHand() with {Pay=1},new(TrashAllies),Elder,Elder,Elder,Elder,Elder],LeaderMatches:Imu,Once:false))),
        "OP13-083"=>Has(c,Play(Find(5,Elders))) with {Modifiers=ElderShield},
        "OP13-084"=>c with {Modifiers=ElderShield with {FriendlyBase=7000,SetBaseFor=Elders,BaseAtTrash=10}},
        "OP13-086"=>Has(c,Play(SearchMill(3,Dragon with {ExcludedName=c.Name}),Drop)),
        "OP13-091"=>Has(c,Play(PayHand(),Printed(5))) with {Modifiers=ElderShield with {Blocker=true}},
        "OP13-092"=>Has(c,Play(new Instruction(FromTrash,Where:new(Kind:CardKind.Stage,AnyTraits:["TheHolyLandMaryGeoise"],MaxCost:1,MinCost:1),AtMostLife:3))),
        "OP13-093"=>Block(c,Play(Take(2),Drop,Drop)),
        "OP13-095"=>Has(c,Play(PayHand(),Printed(3) with {Count=2,OnlyCharacters=Dragon})),
        "OP13-096"=>Has(c,At(Main,SearchMill(3,Dragon with {ExcludedName=c.Name})),Tr(SearchMill(3,Dragon with {ExcludedName=c.Name}))),
        "OP13-097"=>Has(c,At(Main,Cost(5),Printed(6) with {OnlyCharacters=Dragon}),At(Counter,GuardLeader(3000))),
        "OP13-098"=>Has(c,At(Main,Cost(1),new(StageKO,Where:new(MaxCost:7,MinCost:7),LeaderMatches:Imu)),At(Counter,Guard(4000) with {LeaderMatches=Imu})),
        "OP13-099"=>Has(c,Repeat(Tap(3),Hand(Elders with {Color="Black"}) with {MaxCostByOwnDon=true})) with {
            Modifiers=new(FriendlyPower:1000,FriendlyFilter:new(Kind:CardKind.Leader),MinTrash:19)},
        "OP13-100"=>Has(c,Plan(OwnEntry,new([Give(2)],Once:true,OwnTurnOnly:true,OnEntry:Triggered))),
        "OP13-102"=>Has(c,Repeat(TrashMe,Take() with {NoMoreLife=true},TapEnemy(3)),Tr(Take(),TapEnemy(3))),
        "OP13-104"=>Block(c,At(KnockedOut,PayHand(),RecoverLife with {MinLeaderColors=2})),
        "OP13-106"=>Has(c,Plan(OwnTrigger,new([new(GrantBlocker,Aim:Self)],OwnTurnOnly:false)),SelfPlay),
        "OP13-108"=>Has(c,Plan(Played,new([new(GrantRush,Aim:Self),new(OppTakeLife,Mandatory:true)],LeaderMatches:Egg)),
            Tr(TapEnemy(7) with {AtMostLife=1})),
        "OP13-109"=>Has(c,TrCycle) with {Modifiers=new(Protect:new(ProtectBy.FlipTopLife,SelfOnly:true))},
        "OP13-110"=>Block(c,Play(Hand(Triggered with {MaxCost=5}) with {LeaderMatches=Egg})),
        "OP13-113"=>WithCopiedPlay(c,Find(4,Triggered with {ExcludedName=c.Name})),
        "OP13-114"=>Has(c,Play(FlipUp,Weaken(2000)),Hit(0,FlipUp,Weaken(2000)),TriggerDiscardPlay),
        "OP13-115"=>Has(c,At(Counter,Guard(3000),Up(1000) with {MaxOppLife=2}),Tr(Take())),
        "OP13-117"=>Has(c,At(Main,FlipUp,Printed(6)),Tr(Take())),
        "OP13-120"=>Block(c,Once(Main,CostUp(2),LeaderDon)),
        _=>throw new ArgumentException(c.Id)
    };
}
