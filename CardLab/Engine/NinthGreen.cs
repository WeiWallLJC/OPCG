using static CardLab.GreenActions;

namespace CardLab;

internal static class GreenActions
{
    internal static Ability At(Timing when,EffectPlan plan,int don=0,int fee=0)=>new(when,Operation.Sequence,1,MinAttached:don,DonCost:fee,Plan:plan);
    internal static Card With(Card c,params Ability[] abilities)=>c with {Abilities=abilities};
    internal static Ability Played(params Instruction[] steps)=>At(Timing.Played,new(steps));
    internal static Ability Act(params Instruction[] steps)=>At(Timing.Main,new(steps));
    internal static Ability Attack(int don,params Instruction[] steps)=>At(Timing.Attack,new(steps),don);
    internal static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,new(steps));
    internal static Ability Counter(params Instruction[] steps)=>At(Timing.Counter,new(steps));
    internal static Instruction Deploy(Filter f)=>new(Operation.Deploy,Where:f with {Kind=CardKind.Character});
    internal static Instruction Boost(int value,Aim aim=Aim.Self)=>new(Operation.TurnBoost,Aim:aim,Value:value);
    internal static Instruction Draw=>new(Operation.Draw);
    internal static Instruction Discard=>new(Operation.Discard);
}

internal static class NinthGreen
{
    public static readonly string[] Ids=["OP09-010","OP09-019","OP09-020","OP09-022","OP09-023","OP09-025","OP09-028","OP09-030","OP09-034"];
    static Filter Odyssey=>new(AnyTraits:["ODYSSEY"]);
    static Filter Red=>new(AnyTraits:["RedHairedPirates"]);
    public static Card Define(Card c)=>c.Id switch{
        "OP09-010"=>With(c,Played(Deploy(new(Names:["Monster"]))),Attack(1,Boost(2000))),
        "OP09-019"=>With(c,Act(new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000,LeaderMatches:Red),
            new(Operation.Draw,MinEnemyBoard:1,EnemyBoardFilter:new(MinPower:5000))),Trigger(Draw)),
        "OP09-020"=>With(c,Act(new Instruction(Operation.Search,5,Where:Red with {ExcludedName="Come On!! We'll Fight You!!"})),Trigger(Draw)),
        "OP09-022"=>c with {Modifiers=new(CharactersEnterRested:true),Abilities=[At(Timing.Main,
            new([new(Operation.AddDon,RestedEntry:true),Deploy(Odyssey with {MaxCost=5})]),fee:3)]},
        "OP09-023"=>With(c,Played(new Instruction(Operation.ReadyDon,3,LeaderMatches:Odyssey)),
            At(Timing.OpponentAttack,new([new(Operation.PayDon),new(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000)],Once:true))),
        "OP09-025"=>c with {Modifiers=new(LeaderMatches:Odyssey,ImmuneVsLeader:true)},
        "OP09-028"=>With(c,At(Timing.KnockedOut,new([new(Operation.TakeLifeCost),new(Operation.FromTrash,RestedEntry:true,
            Where:new(MaxCost:4,Kind:CardKind.Character,AnyTraits:["ODYSSEY","StrawHatCrew"]))]))),
        "OP09-030"=>With(c,Played(new(Operation.ReturnCost),Deploy(Odyssey with {MaxCost=3,ExcludedName="Trafalgar Law"}))),
        "OP09-034"=>With(c,Played(new(Operation.Search,5,Where:new(AnyTraits:["ThrillerBarkPirates"],Names:["Dracule Mihawk"])),Discard)),
        _=>throw new ArgumentException(c.Id)
    };
}
