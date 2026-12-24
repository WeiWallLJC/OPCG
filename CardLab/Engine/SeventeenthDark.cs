using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class SeventeenthDark
{
    public static readonly string[] Ids=[
        "OP17-081","OP17-085","OP17-089","OP17-092","OP17-095","OP17-097","OP17-099",
        "OP17-101","OP17-102","OP17-103","OP17-104","OP17-109","OP17-110","OP17-111",
        "OP17-112","OP17-114","OP17-115","OP17-116","OP17-117","OP17-119"
    ];
    static Filter Elbaph=>Trait("Elbaph");
    static Filter Mom=>Trait("BigMomPirates");
    static Filter Linlin=>Named("Charlotte Linlin");
    static Ability OwnPlay(params Instruction[] steps)=>Plan(Played,new(steps,OwnTurnOnly:true));
    static Card Giant(Card c,string partner)=>Has(c,Play(new(FromEither,Where:Named(partner) with {MaxCost=5,Kind=CardKind.Character},LeaderMatches:Elbaph),
        new(LockHandDeploy))) with {Modifiers=new(FieldCost:12)};
    public static Card Define(Card c)=>c.Id switch{
        "OP17-081"=>Has(c,Play(PayHand(),RecoverFrom(new(Kind:CardKind.Character,MaxCost:8,ExcludedName:c.Name)))) with {Modifiers=new(FieldCost:12,LeaderMatches:Elbaph)},
        "OP17-085"=>Giant(c,"Brogy"),
        "OP17-089"=>Has(c,Play(SearchMill(3,Elbaph))) with {Modifiers=new(FieldCost:12)},
        "OP17-092"=>Giant(c,"Dorry"),
        "OP17-095"=>c with {Modifiers=new(EitherCharacterCost:12,BothTurnPower:3000,SaveByRecycling:new(Kind:CardKind.Character),RepeatRecycleGroup:true)},
        "OP17-097"=>Has(c,At(Main,Reduce(1) with {All=true}),At(Counter,GuardLeader(3000))),
        "OP17-099"=>Has(c,Hit(0,PayHand(),new(OpponentChoice,OtherRandomChoice:true),Drop,RecoverLife)),
        "OP17-101"=>Has(c,Once(Main,Life with {TopOnly=true},Weaken(3000)),Tr(PayHand(),KO(5))),
        "OP17-102"=>Has(c,At(KnockedOut,ReviveFrom(new(MaxBasePower:4000,ExcludedName:c.Name))),SelfPlay),
        "OP17-103"=>Has(c,OwnPlay(RecoverLife with {LeaderMatches=Mom},Weaken(3000)),SelfPlay),
        "OP17-104"=>Has(c,OwnPlay(Cost(2),RecoverLife with {LeaderMatches=Mom}),SelfPlay),
        "OP17-109"=>Has(c,Play(PayHand(where:Triggered),Take(3)),Tr(Find(5,Mom))),
        "OP17-110"=>Has(c,OwnPlay(Hand(Mom with {MaxCost=6}),new(GrantRush,Aim:Self)),SelfPlay),
        "OP17-111"=>Has(c,Play(new(Reveal,2,Where:Triggered),KO(1) with {Count=2}),SelfPlay),
        "OP17-112"=>Has(c,Plan(Played,new([Take(),RecoverLife],Alternative:[Take(),new(OppTakeLife)]))) with {
            Modifiers=new(FriendlyBase:8000,SetBaseFor:Triggered with {MinBasePower=4000,MaxBasePower=4000},BaseAtTrash:0)},
        "OP17-114"=>Has(c,OwnPlay(Cost(2),Take(),RecoverLife,Weaken(3000) with {Count=2}),SelfPlay),
        "OP17-115"=>Has(c,At(Main,new Instruction(Unblockable,Aim:OwnField,Where:Linlin with {Kind=CardKind.Leader},All:true)),At(Counter,Guard(4000) with {Where=Linlin})),
        "OP17-116"=>Has(c,At(Main,Cost(2),new(StageKO)),At(Counter,Guard(4000) with {MinBoard=2,BoardFilter=Triggered})),
        "OP17-117"=>Has(c,At(Counter,Guard(3000) with {Where=Linlin}),Tr(new(OpponentDiscard,3,OptionalTarget:true),KO(6))),
        "OP17-119"=>Has(c,Play(new Instruction(KnockOut,5,Aim:EnemyUnit,MaxTotalCost:4))) with {Modifiers=new(FieldCost:12,EnemyTurnPower:3000)},
        _=>throw new ArgumentException(c.Id)
    };
}
