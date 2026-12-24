namespace CardLab;

// Shared shorthand for sequences which still run through the same resolver.
internal static class BlueActions
{
    internal static Ability Plan(Timing when,EffectPlan plan,int attached=0)=>new(when,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    internal static Ability At(Timing when,params Instruction[] steps)=>Plan(when,new(steps));
    internal static Ability Play(params Instruction[] steps)=>At(Timing.Played,steps);
    internal static Ability Attack(params Instruction[] steps)=>At(Timing.Attack,steps);
    internal static Ability AttackDon(int don,params Instruction[] steps)=>Plan(Timing.Attack,new(steps),don);
    internal static Ability Counter(params Instruction[] steps)=>At(Timing.Counter,steps);
    internal static Ability Use(params Instruction[] steps)=>At(Timing.Main,steps);
    internal static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,steps);
    internal static Ability Once(params Instruction[] steps)=>Plan(Timing.Main,new(steps,Once:true));
    internal static Ability Repeat(params Instruction[] steps)=>Plan(Timing.Main,new(steps,Once:false));
    internal static Ability KO(params Instruction[] steps)=>At(Timing.KnockedOut,steps);
    internal static Ability End(params Instruction[] steps)=>At(Timing.End,steps);
    internal static Card With(Card c,params Ability[] a)=>c with {Abilities=a};
    internal static Card Block(Card c,params Ability[] a)=>c with {Keywords=Keyword.Blocker,Abilities=a};
    internal static Filter Tribe(params string[] traits)=>new(AnyTraits:traits);
    internal static Filter Named(params string[] names)=>new(Names:names);
    internal static readonly Instruction Draw=new(Operation.Draw),Discard=new(Operation.Discard),Trash=new(Operation.DiscardCost);
    internal static readonly Instruction Pay=new(Operation.PayDon),Minus=new(Operation.ReturnDonCost),MinusTwo=new(Operation.ReturnDonCost,2);
    internal static readonly Instruction Add=new(Operation.AddDon),Rested=new(Operation.AddDon,RestedEntry:true);
    internal static readonly Instruction Rush=new(Operation.GrantRush,Aim:Aim.Self),Stand=new(Operation.Ready,Aim:Aim.Self);
    internal static readonly Instruction RestSelf=new(Operation.RestSelf),TrashSelf=new(Operation.TrashSelf),ReadyDon=new(Operation.ReadyDon);
    internal static readonly Instruction TopOrBottom=new(Operation.HandTop,Mandatory:true,EitherDeckEnd:true);
    internal static readonly Ability Enter=Trigger(new Instruction(Operation.PlaySelf));
    internal static Instruction Guard(int n)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:n);
    internal static Instruction Self(int n)=>new(Operation.TurnBoost,Aim:Aim.Self,Value:n);
    internal static Instruction Boost(int n,Filter? where=null)=>new(Operation.TurnBoost,Aim:Aim.OwnField,Where:where,Value:n);
    internal static Instruction Rest(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    internal static Instruction Bounce(int cost,Aim aim=Aim.BothCharacters)=>new(Operation.Bounce,Aim:aim,Where:new(MaxCost:cost));
    internal static Instruction Bottom(int cost,Aim aim=Aim.BothCharacters)=>new(Operation.SendBottom,Aim:aim,Where:new(MaxCost:cost));
    internal static Instruction Kill(int cost,int count=1)=>new(Operation.KnockOut,count,Aim.EnemyUnit,new(MaxCost:cost));
    internal static Instruction Deploy(Filter filter)=>new(Operation.Deploy,Where:filter with {Kind=CardKind.Character});
    internal static Instruction Search(int amount,Filter filter)=>new(Operation.Search,amount,Where:filter);
    internal static readonly Filter Crew=Tribe("StrawHatCrew"),White=Tribe("WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates");
}
