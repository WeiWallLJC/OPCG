using static CardLab.BlueActions;
namespace CardLab;

internal static class EighteenthBlue
{
    public static readonly string[] Ids=[
        "OP18-041","OP18-042","OP18-046","OP18-047","OP18-049","OP18-051","OP18-054","OP18-056",
        "OP18-057","OP18-058","OP18-059","OP18-060","OP18-064","OP18-065","OP18-068","OP18-069",
        "OP18-070","OP18-071","OP18-072","OP18-074","OP18-075","OP18-076","OP18-077","OP18-078"];

    static readonly Filter Baroque=Tribe("BaroqueWorks","FormerBaroqueWorks"),Donquixote=Tribe("DonquixotePirates");
    static readonly Instruction DrawPair=Draw with {Count=2},StageRecovery=new(Operation.Recover,Where:new(Kind:CardKind.Stage));
    static readonly Instruction Back=new(Operation.ReturnCost),BottomFour=Bottom(4),Attach=new(Operation.AttachRested);
    static readonly Continuous Powered=new(MinAttached:1,BothTurnPower:1000);
    static readonly Ability Ship=Play(Draw,Rested);
    public static Card Define(Card c)=>c.Id switch{
        "OP18-041"=>With(c,Plan(Timing.MatchingAllyKO,new([Draw,new(Operation.OpponentDiscard)],OnLeave:Baroque with {MinBasePower=3000}))),
        "OP18-042"=>With(c,KO(Draw),Once(Attach with {Where=Tribe("Dressrosa")})),
        "OP18-046"=>With(c,Play(DrawPair,Attach with {Count=2,AttachRecipients=6}),At(Timing.OpponentAttack,Trash,new(Operation.SetBase,Aim:Aim.Leader,ThisTurn:true,Value:7000,LeaderMatches:Baroque))),
        "OP18-047"=>With(c,Play(new Instruction(Operation.Unblockable,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),All:true,LeaderMatches:Tribe("CrossGuild","BaroqueWorks","FormerBaroqueWorks")))),
        "OP18-049"=>With(c,Play(Search(5,Baroque),Attach)),
        "OP18-051"=>With(c,Play(Pay with {Count=5},Bottom(6) with {Count=2,SecondMaxCost=5})) with {Modifiers=Powered},
        "OP18-054"=>c with {Modifiers=Powered with {SaveByDiscard=new(Once:true,Allies:Baroque,RivalTurnOnly:true)}},
        "OP18-056"=>With(c,Play(new Instruction(Operation.BottomCost,Where:Baroque,NotSelf:true),new(Operation.OpponentDiscard))) with {Modifiers=Powered},
        "OP18-057"=>With(c,Use(Pay with {Count=3},Bounce(5)),Counter(new Instruction(Operation.LeaderCombatBoost,Value:3000))),
        "OP18-058"=>With(c,Use(Back,BottomFour),Trigger(Back,BottomFour)),
        "OP18-059"=>With(c,Use(Trash with {Pay=1,Where=Baroque},DrawPair),Counter(Trash,Guard(3000))),
        "OP18-060"=>With(c,Plan(Timing.OwnEntry,new([DrawPair,Discard],Once:true,OnEntry:new(Kind:CardKind.Character),EntryFromTrash:true)),
            Once(Trash,Add with {MinBoard=1,BoardFilter=new(MinBasePower:8000)})),
        "OP18-064"=>With(c,Plan(Timing.Played,new([Minus,new(Operation.NoAttack,2,Aim.EnemyUnit,new(MaxBasePower:7000),SecondMaxPower:5000)],OwnTurnOnly:true)),
            KO(Minus,new(Operation.Revive))),
        "OP18-065"=>Block(c,Play(Minus,new(Operation.FromTrash,Where:new(Kind:CardKind.Character,MaxPower:6000,AnyTraits:["CelestialDragon"])))),
        "OP18-068"=>With(c,Play(Minus,new(Operation.NoRest,Aim:Aim.EnemyUnit,Where:new(MaxCost:7)))) with {Modifiers=new(ReturnDonOnKO:true,OnceDonKO:true)},
        "OP18-069"=>c with {Modifiers=new(RestAndReturnForKO:Tribe("FrankyFamily"))},
        "OP18-070"=>With(c,Play(Minus,Discard,StageRecovery,StageRecovery)),
        "OP18-071"=>c with {Modifiers=new(OpponentOnly:true,LeaderMatches:Named("Sugar"),Blocker:true,EnemyTurnPower:2000,
            SaveByDonReturn:1,SaveGroupByDon:Donquixote,UnconditionalDonSave:true)},
        "OP18-072"=>Block(c,Once(new Instruction(Operation.BreakStageCost,Where:new(Kind:CardKind.Stage,MaxCost:5)),
            new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000,OnlyOnEntry:true))),
        "OP18-074"=>With(c,Counter(Guard(4000) with {MinStageCost=5}),Trigger(Minus,StageRecovery,StageRecovery)),
        "OP18-075"=>With(c,Ship,Repeat(MinusTwo with {RestSource=true},new(Operation.Ready,Aim:Aim.Ally,Where:Crew with {MaxPower=7000}))),
        "OP18-076"=>With(c,Ship,At(Timing.OpponentAttack,RestSelf,Boost(1000,new(Kind:CardKind.Leader,MaxPower:5000)) with {All=true},new(Operation.TurnBoost,2,Aim.Ally,Value:1000))),
        "OP18-077"=>With(c,Ship,Repeat(RestSelf,new(Operation.GrantCharacterRush,Aim:Aim.Ally,Where:Crew))),
        "OP18-078"=>With(c,Ship,Repeat(RestSelf,Attach with {AttachRecipients=4})),
        _=>throw new InvalidOperationException(c.Id)
    };
}
