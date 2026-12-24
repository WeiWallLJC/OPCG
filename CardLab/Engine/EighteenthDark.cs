using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class EighteenthDark
{
    public static readonly string[] Ids=[
        "OP18-079","OP18-081","OP18-082","OP18-083","OP18-084","OP18-085","OP18-088","OP18-091",
        "OP18-094","OP18-096","OP18-097","OP18-099","OP18-100","OP18-101","OP18-103",
        "OP18-105","OP18-107","OP18-108","OP18-109","OP18-110","OP18-113","OP18-114",
        "OP18-115","OP18-116","OP18-117","OP18-119"
    ];
    static Filter Knights=>Trait("HolyKnightsOfGod");
    static Filter CP=>Trait("CP0","CP7","CP9","FormerCP9");
    static Instruction Knight=>ReviveFrom(Knights with {MaxCost=6});
    static Instruction CPLife=>new(HandFaceLife,Where:CP,OwnLifeEdges:true);
    static Instruction Bottom(int n)=>new(SendBottom,Aim:BothCharacters,Where:new(MaxCost:n));
    static Ability ReviveTwo=>At(KnockedOut,PayHand(2),new(Revive));
    static Ability CPTrigger(params Instruction[] steps)=>Plan(Trigger,new(steps,LeaderMatches:CP));
    static Ability CPDrawBottom(int cost=8)=>CPTrigger(Take(),Bottom(cost));
    static Ability CPKOOrRest=>Plan(Trigger,new([KO(6)],Alternative:[TapEnemy(6)],LeaderMatches:CP));
    public static Card Define(Card c)=>c.Id switch{
        "OP18-079"=>Has(c,Repeat(PayHand(where:CP) with {RestSource=true,Pay=2},RecoverLife)),
        "OP18-081"=>Has(c,Tr(ReviveFrom(Bark with {MaxCost=4},true))) with {
            Modifiers=new(FieldMatches:Named("Gecko Moria") with {Kind=CardKind.Character},Blocker:true,DoubleIfAnother:Named("Gecko Moria"))},
        "OP18-082"=>Has(c,Hit(0,new Instruction(CopyEnemyPower,Aim:EnemyField,Where:new(Kind:CardKind.Leader),Mandatory:true)),
            At(KnockedOut,PayHand(),new(Revive,LeaderMatches:Teach,RestedEntry:true))),
        "OP18-083"=>Has(c,Plan(Played,new([ReviveFrom(Named("Sleeptids"))],OwnTurnOnly:true)),ReviveTwo),
        "OP18-084"=>Has(c,Play(SearchMill(4,Knights)),Repeat(Cost(4),Knight)),
        "OP18-085"=>Has(c,Repeat(new(ReturnSelf),new(ChooseTurnKeyword,Where:Named("Saint Shamrock")))),
        "OP18-088"=>Has(c,Plan(Played,new([Printed(4)],MinDon:6,OwnTurnOnly:true)),ReviveTwo),
        "OP18-091"=>Has(c,Hit(0,PayHand(),RecoverFrom(new(Kind:CardKind.Character,MaxCost:2)))) with {Modifiers=new(FieldCost:12)},
        "OP18-094"=>Has(c,At(Main,Find(5,Trait("Elbaph"))),Tr(Take())),
        "OP18-096"=>Has(c,At(Main,Cost(3),Knight),At(Counter,Guard(4000) with {TrashAtLeast=10})),
        "OP18-097"=>Has(c,Play(Take(),TrashTop(2))) with {Modifiers=new(LeaderMatches:Dragon,HandDiscount:new(1,new(
            Kind:CardKind.Character,MinCost:2,AnyTraits:["FiveElders","HolyKnightsOfGod"])))},
        "OP18-099"=>Has(c,Play(CPLife),CPDrawBottom()),
        "OP18-100"=>Has(c,Play(Take(),CPLife),CPTrigger(Take(),new(Rest,Aim:EnemyField))),
        "OP18-101"=>Has(c,At(KnockedOut,CPLife),CPKOOrRest),
        "OP18-103"=>Has(c,At(KnockedOut,RecoverLife,LoseLife()),CPDrawBottom()),
        "OP18-105"=>Has(c,CPTrigger(new Instruction(InvokeHandTrigger,Where:CP with {ExcludedName=c.Name}))),
        "OP18-107"=>Block(c,CPTrigger(Bottom(5))),
        "OP18-108"=>Has(c,Play(PayHand(where:CP),Take(2)),Repeat(Tap(),Up(1000) with {Where=Named("Spandam")})),
        "OP18-109"=>Block(c,CPKOOrRest),
        "OP18-110"=>Has(c,Play(Find(4,CP with {ExcludedName=c.Name})),Tr(Take(),KO(2))),
        "OP18-113"=>Has(c,Play(LoseLife()),At(KnockedOut,LoseLife()),CPDrawBottom()),
        "OP18-114"=>Has(c,Play(new Instruction(OrderLife)),CPTrigger(Bottom(5))),
        "OP18-115"=>Has(c,At(Main,KO(5)),CPDrawBottom(7)),
        "OP18-116"=>Has(c,At(Counter,PayHand(),Guard(3000)),CPTrigger(new Instruction(Rest,Aim:EnemyUnit))),
        "OP18-117"=>Has(c,At(Main,new(TrashAllLifeCost),new(TrashAllies,BothFields:true,LeaderMatches:Named("Spandam")),
            new(DeployFromDeck,5,Where:Trait("ViceAdmiral") with {Kind=CardKind.Character},IncludeTrash:true,DistinctNames:true))),
        "OP18-119"=>Has(c,At(KnockedOut,PayHand(),new(Revive)),Plan(Main,new([Knight],EntryTurnOnly:true,Once:true))),
        _=>throw new ArgumentException(c.Id)
    };
}
