using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class TwelfthDark
{
    public static readonly string[] Ids=[
        "OP12-080","OP12-081","OP12-086","OP12-089","OP12-091","OP12-094","OP12-095",
        "OP12-096","OP12-097","OP12-098","OP12-099","OP12-100","OP12-101","OP12-102",
        "OP12-113","OP12-115","OP12-116","OP12-117","OP12-119"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP12-080"=>Has(c,Repeat(StageBottom,Find(3,new(Kind:CardKind.Event)) with {LeaderMatches=Named("Sanji")}),SelfPlay),
        "OP12-081"=>Has(c,Plan(Attack,new([Take()],AttackingLeader:true,MinBoard:2,BoardFilter:new(MinCost:8))),
            Plan(EnemyEntry,new([new(OppTakeLife)],Once:true,EntryCostOrCharacterEffect:8))),
        "OP12-086"=>Has(c,Play(SearchMill(3,Rev with {OrName="Nico Robin",ExcludedName=c.Name}) with {LeaderMatches=Rev})),
        "OP12-089"=>Has(c,At(KnockedOut,Printed(4) with {LeaderMatches=Rev})) with {Modifiers=new(Blocker:true,FieldCost:4,LeaderMatches:Rev)},
        "OP12-091"=>Has(c,Once(Main,Recycle(3),Up(2000,Ally) with {Count=2,Where=Trait("Smile")})),
        "OP12-094"=>Has(c,Play(Recycle(3,Rev),ReviveFrom(new(MaxCost:6)) with {LeaderMatches=Rev})),
        "OP12-095"=>Has(c,Play(Take(),Drop)) with {Modifiers=new(LeaderMatches:Rev,FieldCost:4)},
        "OP12-096"=>Has(c,At(Main,KO(4) with {RaiseLimitWithAllyCost=8,RaisedMaxCost=6}),TrMill),
        "OP12-097"=>Has(c,At(Main,SearchMill(3,Rev with {ExcludedName=c.Name})),Tr(SearchMill(3,Rev with {ExcludedName=c.Name}))),
        "OP12-098"=>Has(c,At(Counter,Guard(2000) with {BoardBonus=new(1,2000,Rev with {MinCost=8})}),TrMill),
        "OP12-099"=>Has(c,Plan(LifeLeaves,new([Take(),new(LockEffectDraw)],OwnTurnOnly:true)),
            Plan(RivalLostLife,new([Take(),new(LockEffectDraw)],OwnTurnOnly:true))),
        "OP12-100"=>Has(c,Play(Life with {TopOnly=true},Take(2),Drop)) with {Modifiers=new(Blocker:true,FieldCost:3,MaxLife:3)},
        "OP12-101"=>Has(c,Repeat(Tap(),new(ThroughBuff,Aim:Leader,Where:Super,Value:1000)),TriggerPlay(Super)),
        "OP12-102"=>c with {Modifiers=new(Protect:new(ProtectBy.FlipTopLife,new(MaxOriginalCost:6)),FriendlyPower:2000,
            FriendlyFilter:Neptunian,FriendlyWindow:AuraWindow.Opponent,DisableAuraWithOther:new(Names:[c.Name!],MaxOriginalCost:2,MinOriginalCost:2))},
        "OP12-113"=>Has(c,At(KnockedOut,Hand(Super with {MaxCost=4}) with {RestedEntry=true,LeaderMatches=Super}),Tr(KO(1),new(TriggerToHand))),
        "OP12-115"=>Has(c,At(Counter,Guard(2000),RecoverFrom(Named("Trafalgar Law")) with {AtMostLife=2})),
        "OP12-116"=>Has(c,At(Main,Find(5,Shandora with {Kind=CardKind.Character,OrName="Mont Blanc Noland"}) with {SearchLimit=2}),Tr(Take())),
        "OP12-117"=>Has(c,At(Main,Cost(5),ToEitherLife(9) with {FaceDownLife=true,LeaderMatches=Super}),At(Counter,GuardLeader(3000))),
        "OP12-119"=>Has(c,Play(PayHand(),RecoverLife,new(ThroughCostBoost,Aim:Self,Value:2)),Plan(KnockedOut,new([RecoverLife],OwnTurnOnly:false))),
        _=>throw new ArgumentException(c.Id)
    };
}
