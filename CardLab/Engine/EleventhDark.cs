using static CardLab.DarkSet;
using static CardLab.Timing;
using static CardLab.Operation;
using static CardLab.Aim;
namespace CardLab;

internal static class EleventhDark
{
    public static readonly string[] Ids=[
        "OP11-080","OP11-081","OP11-082","OP11-086","OP11-088","OP11-091","OP11-092",
        "OP11-095","OP11-097","OP11-098","OP11-099","OP11-101","OP11-102","OP11-103",
        "OP11-104","OP11-106","OP11-107","OP11-108","OP11-110","OP11-114","OP11-115",
        "OP11-116","OP11-117","OP11-119"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP11-080"=>Has(c,At(Main,Cost(2),new(AddDon,RestedEntry:true,LeaderMatches:new(Color:"Blue"))),At(Counter,GuardLeader(3000))),
        "OP11-081"=>Has(c,At(Main,new(DeclareRivalCost),Printed(8)),Tr(new Instruction(AddDon))),
        "OP11-082"=>Has(c,Repeat(TrashMe,new(AttackActive,Aim:Ally,Where:Navy,LeaderMatches:Navy),TrashTop(2))),
        "OP11-086"=>Has(c,Play(Drop),Repeat(TrashMe,ReviveFrom(new(Names:["Caribou"],MaxCost:4)))),
        "OP11-088"=>Block(c,Once(OpponentAttack,new Instruction(CombatBoost,Aim:Self,Value:5000,AttackerMatches:new(Kind:CardKind.Character,Attribute:"Slash")))),
        "OP11-091"=>Has(c,Play(new Instruction(OpponentRecycle,3,Where:new(Kind:CardKind.Event)))),
        "OP11-092"=>Has(c,Play(PayHand(),Take(),ReviveFrom(Trait("Sword") with {ExcludedName=c.Name,MaxCost=8}) with {BottomAtEnd=true})),
        "OP11-095"=>Has(c,Play(Recycle(3,Navy),LeaderDon,KO(7) with {EitherCharacterCost=9})),
        "OP11-097"=>Has(c,At(Counter,Guard(1000),new(Recover,Where:new(Kind:CardKind.Character,Color:"Black",MaxCost:3),TrashAtLeast:10))),
        "OP11-098"=>Has(c,At(Main,TrashTop(3) with {OptionalTarget=true},KO(2)),Tr(Up(1000))),
        "OP11-099"=>Has(c,At(Main,SearchMill(3,Navy with {ExcludedName=c.Name})),Tr(SearchMill(3,Navy with {ExcludedName=c.Name}))),
        "OP11-101"=>c with {Keywords=Keyword.Blocker,Modifiers=new(SaveAllyToLife:Super with {ExcludedName=c.Name})},
        "OP11-102"=>Has(c,Plan(EnemyEventOrTrigger,new([new(BothTrashLife,MinOppLife:2)],OwnTurnOnly:true,Once:true))),
        "OP11-103"=>Has(c,Plan(Main,new([FlipDown with {RestSource=true},KO(3)],LeaderMatches:Mermaid,Once:false))),
        "OP11-104"=>Block(c,Play(FlipDown,Find(3,Trait("FishmanIsland")) with {OrderRemainder=true})),
        "OP11-106"=>Has(c,Play(Life,KO(5))),
        "OP11-107"=>Block(c,Plan(Main,new([FlipDown,new(ReadyAtEnd)],LeaderMatches:Mermaid,Once:true))),
        "OP11-108"=>Has(c,Plan(Played,new([FlipDown,Take(2),Drop],LeaderMatches:Mermaid))),
        "OP11-110"=>Has(c,Play(Life,KO(1))) with {Modifiers=new(SaveByLeaderOrStage:"Fish-Man Island",SaveByRestingNamedLeader:"Shirahoshi")},
        "OP11-114"=>Has(c,At(Main,Cost(3),Printed(5) with {MinCombinedLife=5}),At(Counter,GuardLeader(3000))),
        "OP11-115"=>Has(c,At(Counter,Guard(4000) with {LeaderMatches=Mermaid}),Tr(KO(2))),
        "OP11-116"=>Has(c,At(Main,ToEitherLife(6)),Tr(ToEnemyLife(4))),
        "OP11-117"=>Has(c,Plan(Main,new([FlipUp,Up(1000,Ally) with {Where=Trait("Neptunian","FishMan","Merfolk")}],LeaderMatches:Mermaid,Once:true))),
        "OP11-119"=>Has(c,Play(new Instruction(AttackActive,Aim:Ally)),Hit(0,Recycle(2),new(ThroughBuff,Aim:OwnField,Value:1000))),
        _=>throw new ArgumentException(c.Id)
    };
}
