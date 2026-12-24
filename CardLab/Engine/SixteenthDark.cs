using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class SixteenthDark
{
    public static readonly string[] Ids=[
        "OP16-080","OP16-089","OP16-090","OP16-093","OP16-100","OP16-101","OP16-102",
        "OP16-103","OP16-104","OP16-105","OP16-106","OP16-107","OP16-108","OP16-109",
        "OP16-110","OP16-113","OP16-114","OP16-115","OP16-116","OP16-117","OP16-119"
    ];
    static Instruction BarkMember=>ReviveFrom(Named("Absalom","Dr. Hogback","Perona") with {MaxCost=4}) with {DistinctNames=true};
    static Card TriggerKO(Card c,EffectPlan plan)=>Has(c,Plan(KnockedOut,plan),Plan(Trigger,plan));
    public static Card Define(Card c)=>c.Id switch{
        "OP16-080"=>Has(c,Once(OpponentAttack,PayHand(where:Triggered),new(ChangeTarget,Aim:OwnField,Where:Teach))) with {
            Modifiers=new(FriendlyCost:1,OpponentOnly:true)},
        "OP16-089"=>Has(c,Play(Take(2),Drop,Drop,Reduce(4))) with {Keywords=Keyword.RushCharacter},
        "OP16-090"=>Has(c,Play(Take(2),Drop,Drop,KO(1))),
        "OP16-093"=>Has(c,Play(Take(2),Drop,Drop,Give())),
        "OP16-100"=>Has(c,At(Main,Cost(2),new(Ready,Aim:Leader,Where:Named("Yamato") with {Rested=true},Mandatory:true,RequiresEnemyKO:true)),At(Counter,GuardLeader(3000))),
        "OP16-101"=>Has(c,At(Main,Up(3000),KO(2) with {TrashAtLeast=10}),Tr(RecoverFrom(Named("Yamato")))),
        "OP16-102"=>TriggerKO(c,new([Take(),new(FromEither,Where:Named("Fullalead") with {Kind=CardKind.Stage})])),
        "OP16-103"=>Has(c,Plan(KnockedOut,new([Take(),Weaken(3000) with {Aim=EnemyField}],LeaderMatches:Teach,OwnTurnOnly:false)),
            Plan(Trigger,new([Take() with {RivalTurnOnly=true},Weaken(3000) with {Aim=EnemyField}],LeaderMatches:Teach))),
        "OP16-104"=>Has(c,Hit(0,new Instruction(CopyEnemyPower,Aim:EnemyUnit)),Tr(Take(),ReviveFrom(Teach with {MinCost=1,MaxCost=1}))),
        "OP16-105"=>Has(c,Tr(BarkMember with {AtMostLife=1},BarkMember,BarkMember)),
        "OP16-106"=>TriggerKO(c,new([Take(),new(SetBase,Aim:OwnField,Value:7000,ThisTurn:true)],LeaderMatches:Teach)),
        "OP16-107"=>Has(c,At(KnockedOut,new Instruction(OppTakeLife)),TriggerDiscardPlay),
        "OP16-108"=>Has(c,Play(PayHand(),new(AddFaceLife,TrashOnly:true,Where:Teach with {MaxCost=6})),Tr(Take(2))),
        "OP16-109"=>TriggerKO(c,new([Take(),KO(1) with {Count=2}],LeaderMatches:Teach)),
        "OP16-110"=>TriggerKO(c,new([Take(),TapEnemy(6)])),
        "OP16-113"=>Has(c,TriggerPlay(Trait("KujaPirates"))) with {Modifiers=new(BlockerAtLife:2)},
        "OP16-114"=>TriggerKO(c,new([KO(4)])),
        "OP16-115"=>Has(c,At(Main,RecoverFrom(Triggered with {ExcludedName=c.Name}) with {LeaderMatches=Teach}),Tr(SilenceField)),
        "OP16-116"=>Has(c,At(Main,Hand(Named("Marshall.D.Teach")) with {MinDon=10},new(OppTakeLife)),TrCycle),
        "OP16-117"=>Has(c,At(Main,PayHand(where:Triggered),new(Silence,Aim:EnemyUnit,Where:new(MaxCost:8))),Tr(RecoverFrom(Teach) with {NotSelf=true})),
        "OP16-119"=>Has(c,Play(new Instruction(SearchLife,3,FaceDownLife:true)),Tr(new(Silence,Aim:EnemyUnit),KO(5))),
        _=>throw new ArgumentException(c.Id)
    };
}
