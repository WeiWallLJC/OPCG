using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class FourteenthDark
{
    public static readonly string[] Ids=[
        "OP14-080","OP14-082","OP14-084","OP14-086","OP14-087","OP14-088","OP14-089",
        "OP14-090","OP14-091","OP14-092","OP14-093","OP14-094","OP14-097","OP14-098",
        "OP14-099","OP14-100","OP14-102","OP14-103","OP14-104","OP14-105","OP14-107",
        "OP14-108","OP14-109","OP14-110","OP14-111","OP14-112","OP14-113","OP14-114",
        "OP14-115","OP14-117","OP14-118","OP14-120"
    ];
    static Filter BW=>Trait("BaroqueWorks","FormerBaroqueWorks");
    static Filter Amazon=>Trait("AmazonLily","KujaPirates");
    static Filter Kuja=>Trait("KujaPirates");
    static Instruction Frozen(int cap)=>new(NoAttack,Aim:EnemyUnit,Where:new(MaxCost:cap));
    static Ability BarkTrigger(int n=4)=>Tr(ReviveFrom(Bark with {MaxCost=n},true) with {NotSelf=true});
    static Ability HandTrigger=>Tr(Hand(Triggered with {MaxBasePower=6000}));
    static Card MillEvent(Card c,Filter f){
        var find=SearchMill(3,f with {ExcludedName=c.Name});
        return Has(c,At(Main,find),Tr(find));
    }
    public static Card Define(Card c)=>c.Id switch{
        "OP14-080"=>Has(c,Once(Main,new(KnockOutCost,Where:Bark),Up(1000) with {All=true}),Hit(0,PayHand(3),RecoverLife)),
        "OP14-082"=>Has(c,At(KnockedOut,CostUp(4) with {All=true,Where=Bark}),BarkTrigger(2)),
        "OP14-084"=>Has(c,Plan(Played,new([ReviveFrom(BW with {MaxCost=4}),ReviveFrom(BW with {MinCost=1,MaxCost=1})],LeaderMatches:BW))),
        "OP14-086"=>c with {Modifiers=new(MinTrash:7,BothTurnPower:1000,FriendlyCost:2,FriendlyCostFilter:BW)},
        "OP14-087"=>Has(c,Play(SearchMill(4,BW with {ExcludedName=c.Name}) with {LeaderMatches=BW})),
        "OP14-088"=>Has(c,Plan(KnockedOut,new([Take(),new(StageKO,Where:new(MaxCost:1))],LeaderMatches:BW))),
        "OP14-089"=>Has(c,At(KnockedOut,Take(2),Drop,Drop),BarkTrigger()),
        "OP14-090"=>Has(c,Play(TapEnemy(0))) with {Modifiers=new(EitherCharacterCost:8,OrZeroCost:true,RushCharacter:true)},
        "OP14-091"=>Has(c,At(KnockedOut,new Instruction(FromEither,Where:BW with {Kind=CardKind.Character,MaxCost=5,ExcludedName=c.Name}))),
        "OP14-092"=>c with {Modifiers=new(SaveByRecycling:new(Kind:CardKind.Character),SelfRecycleOnly:true)},
        "OP14-093"=>Block(c,At(KnockedOut,RecoverFrom(BW with {Kind=CardKind.Character,MaxCost=8}))),
        "OP14-094"=>Block(c,Play(Take(2) with {EitherCharacterCost=8,ZeroOrMore=true},Drop)),
        "OP14-097"=>MillEvent(c,Bark),
        "OP14-098"=>Has(c,At(Main,CostUp(3) with {All=true,Where=BW,EitherCharacterCost=8,ZeroOrMore=true}),At(Counter,GuardLeader(3000))),
        "OP14-099"=>MillEvent(c,BW),
        "OP14-100"=>Has(c,At(KnockedOut,Find(3,Bark)),BarkTrigger()),
        "OP14-102"=>Has(c,BarkTrigger()),
        "OP14-103"=>Has(c,Play(Life,new(HandToLife)),SelfPlay),
        "OP14-104"=>Has(c,Plan(Played,new([ReviveFrom(Bark with {MaxCost=4})],Alternative:[new(AddFaceLife,TrashOnly:true,Where:Bark with {Kind=CardKind.Character,MaxCost=4})])),
            Tr(ReviveFrom(new(MaxCost:4)))),
        "OP14-105"=>Has(c,Once(Main,new(Reveal,3,Where:Amazon),Give() with {AttachRecipients=6}),TriggerPlay(Kuja)),
        "OP14-107"=>Has(c,Play(Take(2) with {MaxOppLife=3},Drop,Drop),TriggerPlay(Kuja)),
        "OP14-108"=>WithCopiedPlay(c,new Instruction(KnockOut,Aim:EnemyUnit,Where:new(MaxBasePower:7000),MinLeaderColors:2,MaxOppLife:3)),
        "OP14-109"=>Block(c,BarkTrigger()),
        "OP14-110"=>Has(c,At(KnockedOut,ReviveFrom(Triggered with {MaxCost=4,ExcludedName=c.Name})),BarkTrigger()),
        "OP14-111"=>Has(c,Play(Frozen(6)),At(KnockedOut,Frozen(6)),BarkTrigger()),
        "OP14-112"=>Has(c,Plan(Played,new([RecoverLife,new(OppTakeLife,Mandatory:true)],LeaderMatches:Trait("SevenWarlords"))),HandTrigger),
        "OP14-113"=>Has(c,Play(Find(5,Amazon),Drop),TriggerPlay(Kuja)),
        "OP14-114"=>Has(c,Once(Main,Give() with {Where=Kuja}),TriggerPlay(Kuja)),
        "OP14-115"=>Has(c,Plan(KnockedOut,new([RecoverLife,new(DirectDamage,SelfDamage:true)],OwnTurnOnly:false)),TriggerPlay(Kuja)),
        "OP14-117"=>Has(c,At(Counter,Guard(3000) with {Where=Bark}),BarkTrigger()),
        "OP14-118"=>Has(c,At(Counter,Frozen(100) with {ThisTurn=true,Where=new(Rested:false),AtMostLife=2}),HandTrigger),
        "OP14-120"=>Has(c,Play(Frozen(9),Take() with {EitherCharacterCost=8,ZeroOrMore=true,RivalCostOnly=true}),At(KnockedOut,PayHand(),new(Revive))),
        _=>throw new ArgumentException(c.Id)
    };
}
