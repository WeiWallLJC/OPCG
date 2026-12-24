namespace CardLab;

// ST37 and ST38. Official Q&A 1563–1564 require at least one character
// for the Alabasta-only condition. A matching leader alone is insufficient.
internal static class Pack37
{
    const string AlabastaTrait="AlabastaKingdom";
    static readonly Filter Alabasta=new(AnyTraits:[AlabastaTrait]);
    static readonly Filter Baroque=new(AnyTraits:["BaroqueWorks","FormerBaroqueWorks"]);
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Instruction Discard=new(Operation.DiscardCost);
    static readonly Instruction EnemyKO=new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:5));
    static readonly Instruction AllyKO=new(Operation.KnockOut,Aim:Aim.Ally,Where:Baroque);
    static readonly Instruction Bounce=new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:2),LeaderMatches:Baroque);
    static readonly EffectPlan CrocodileChoice=new([
        new(Operation.FromTrash,Where:Baroque with {Kind=CardKind.Character,MaxCost=5})
    ],Alternative:[EnemyKO]);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);

    public static readonly string[] Ids=["ST37-001","ST37-012","ST37-015","ST37-017",
        "ST38-001","ST38-008","ST38-015","ST38-017"];
    public static Card Define(Card c)=>c.Id switch{
        "ST37-001"=>c with {DeckTrait=AlabastaTrait,Abilities=[
            At(Timing.Attack,new([Draw with {Count=2},new(Operation.EndDiscardTo,7)]))]},
        "ST37-012"=>c with {Keywords=Keyword.Rush,Abilities=[
            At(Timing.OpponentAttack,new([Discard,new(Operation.ChangeTarget,Aim:Aim.Self,LeaderMatches:Alabasta)],Once:true))]},
        "ST37-015"=>c with {Abilities=[
            At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:4000,OnlyCharacters:Alabasta)])),
            At(Timing.Trigger,new([new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxPower:5000))]))]},
        // The published trigger affects one card, despite the SIM export's three.
        "ST37-017"=>c with {Abilities=[
            At(Timing.Main,new([new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:10000),OnlyCharacters:Alabasta)])),
            At(Timing.Trigger,new([new(Operation.ReducePower,Aim:Aim.EnemyField,Value:3000)]))]},

        "ST38-001"=>c with {Abilities=[
            At(Timing.Attack,new([Discard,Draw])),
            At(Timing.Main,new([new(Operation.KnockOutCost,Where:Baroque with {MinOriginalCost=3}),Draw],Once:true))]},
        "ST38-008"=>c with {Abilities=[
            At(Timing.Played,CrocodileChoice),At(Timing.KnockedOut,CrocodileChoice)]},
        "ST38-015"=>c with {Abilities=[
            At(Timing.Main,new([Bounce],Alternative:[Bounce with {Op=Operation.SendBottom}])),
            At(Timing.Counter,new([new(Operation.LeaderCombatBoost,Value:3000)]))]},
        "ST38-017"=>c with {Abilities=[
            At(Timing.Main,new([EnemyKO,AllyKO])),At(Timing.Trigger,new([EnemyKO,AllyKO]))]},
        _=>throw new ArgumentException(c.Id)
    };
}
