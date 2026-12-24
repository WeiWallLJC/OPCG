using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class NinthDark
{
    public static readonly string[] Ids=[
        "OP09-083","OP09-084","OP09-085","OP09-088","OP09-089","OP09-090","OP09-092",
        "OP09-093","OP09-095","OP09-096","OP09-097","OP09-098","OP09-100","OP09-101",
        "OP09-102","OP09-103","OP09-104","OP09-105","OP09-106","OP09-107","OP09-110",
        "OP09-112","OP09-114","OP09-115","OP09-117"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP09-083"=>Has(c,Repeat(Tap(),Reduce(3) with {LeaderMatches=Teach}),At(KnockedOut,Take())),
        "OP09-084"=>Has(c,Plan(Main,new([new(ChooseKeyword,ChooseOne:Keyword.DoubleAttack|Keyword.Banish|Keyword.Blocker)],LeaderMatches:Teach,Once:true))),
        "OP09-085"=>Has(c,Play(ReviveFrom(Trait("ThrillerBarkPirates") with {MaxCost=2},true))),
        "OP09-088"=>Has(c,Hit(1,PayHand(2),Take(2))),
        "OP09-089"=>Has(c,Repeat(PayHand() with {TrashSource=true},Take() with {LeaderMatches=Teach},Reduce(2))),
        "OP09-090"=>Has(c,Repeat(Tap(),KO(1) with {LeaderMatches=Teach}),At(KnockedOut,Take())),
        "OP09-092"=>Has(c,Repeat(Tap(),Take(2) with {HandDeficit=3},Drop)),
        "OP09-093"=>Block(c,Plan(Main,new([SilenceField with {Where=new(Kind:CardKind.Leader)},
            new(NoAttack,Aim:EnemyUnit,AlsoSilence:true)],EntryTurnOnly:true,Once:true,LeaderMatches:Teach))),
        "OP09-095"=>Has(c,Repeat(Tap(1),Find(5,Teach))),
        "OP09-096"=>Has(c,At(Main,new Instruction(SearchTrash,3,Where:Teach with {ExcludedName=c.Name})),
            Tr(new Instruction(SearchTrash,3,Where:Teach with {ExcludedName=c.Name}))),
        "OP09-097"=>Has(c,At(Counter,SilenceField with {SilencePenalty=4000}),Tr(SilenceField)),
        "OP09-098"=>Has(c,At(Main,new Instruction(Silence,Aim:EnemyUnit,KOAtCost:4,LeaderMatches:Teach)),Tr(SilenceField)),
        "OP09-100"=>Block(c,TriggerPlay(Rev,5)),
        "OP09-101"=>Has(c,Play(new(CharacterToLife,Where:new(MaxCost:3),EnemyLifeEdges:true,LifeMoveCost:true),new(OpponentDiscard))),
        "OP09-102"=>WithCopiedPlay(c,Find(3,Triggered) with {LeaderMatches=Named("Nico Robin")}),
        "OP09-103"=>Block(c,Play(Life,Hand(Rev with {MaxCost=4}) with {ContinueIfDeployed=true},Take())),
        "OP09-104"=>Has(c,Play(new(HandFaceLife,Where:Rev with {Kind=CardKind.Character}),Life with {Mandatory=true,MinLife=2}),
            Tr(Take(2) with {MinLeaderColors=2})),
        "OP09-105"=>Has(c,Plan(Trigger,new([RecoverLife,Drop,Drop],LeaderMatches:Egg))),
        "OP09-106"=>Has(c,Play(Up(3000) with {Where=new(Kind:CardKind.Leader,Names:["Nico Robin"])}),
            Plan(Trigger,new([Take(3),Drop,Drop],LeaderNames:["Nico Robin"]))),
        "OP09-107"=>Has(c,Play(LoseLife(3)),Tr(Hand(new(Color:"Yellow",MaxCost:3)))),
        "OP09-110"=>Has(c,Play(Take(2),Drop,Drop),SelfPlay),
        "OP09-112"=>Has(c,Play(Take() with {AtMostLife=2}),TriggerPlay(Rev,5)),
        "OP09-114"=>Has(c,Play(new Instruction(KnockOut,Aim:EnemyUnit,Where:new(MaxPower:2000),MaxTotalLife:5)),TriggerPlay(total:5)),
        "OP09-115"=>Has(c,At(Main,KO(3) with {Where=Triggered with {MaxCost=3}}),Tr(Take())),
        "OP09-117"=>Has(c,At(Main,Find(5,Triggered with {ExcludedName=c.Name}) with {SearchLimit=2}),Tr(Take())),
        _=>throw new ArgumentException(c.Id)
    };
}
