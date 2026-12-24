namespace CardLab;

internal static class Pack27
{
    sealed record Entry(Ability[]? Abilities=null,Continuous? Modifiers=null,Keyword Keywords=Keyword.None);
    static Ability At(Timing when,EffectPlan plan)=>new(when,Operation.Sequence,1,Plan:plan);
    static Ability Run(Timing when,params Instruction[] steps)=>At(when,new(steps));
    static readonly Filter Six=new(Kind:CardKind.Character,MinBasePower:6000,MaxBasePower:6000);
    static readonly Filter Egghead=new(AnyTraits:["Egghead"]);
    static readonly Instruction RestSmall=new(Operation.Rest,Aim:Aim.EnemyUnit,MaxCostByLife:LifeCount.Opponent);
    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP09-081"]=new([At(Timing.Main,new([new(Operation.DiscardCost),new(Operation.SuppressEnemyOnPlay)],Once:false))],
            new(SuppressOwnOnPlay:true)),
        ["OP09-099"]=new([At(Timing.Main,new([new(Operation.DiscardCost,RestSource:true),
            new(Operation.Search,3,Where:new(AnyTraits:["BlackbeardPirates"]))],Once:false))]),
        // The card names are printed on the cards but absent from the SIM
        // action export for Pizarro's payment and Nami's trigger.
        ["ST27-001"]=new([
            At(Timing.Main,new([
                new(Operation.RestCost,Where:new(Names:["Fullalead"])),
                new(Operation.TurnBoost,Aim:Aim.Self,Value:4000,LeaderMatches:new(AnyTraits:["BlackbeardPirates"]))
            ],Once:true)),
            Run(Timing.KnockedOut,new Instruction(Operation.Draw))
        ]),
        ["ST27-003"]=new([Run(Timing.KnockedOut,new Instruction(Operation.FromTrash,
            Where:new(Kind:CardKind.Character,AnyTraits:["BlackbeardPirates"],MaxCost:5),RestedEntry:true))],
            Keywords:Keyword.Blocker),
        ["ST28-004"]=new([At(Timing.Main,new([
            new(Operation.DetachDonCost,2),new(Operation.TurnBoost,Aim:Aim.Self,Value:1000),
            new(Operation.GrantRush,Aim:Aim.Self)
        ],Once:true))],new(LeaderTurnPower:1000,MaxLife:2)),
        ["ST29-002"]=new([Run(Timing.Played,RestSmall),Run(Timing.Attack,RestSmall)]),
        ["ST29-003"]=new([Run(Timing.Trigger,new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:3)))],
            new(BothTurnPower:1000,LifeAtMostRival:true)),
        ["ST29-008"]=new([StarterThirty.LuffyTrigger],
            new(Protect:new(ProtectBy.FlipTopLife,Egghead,OnlyKO:true))),
        ["ST29-013"]=new([Run(Timing.Trigger,new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,
            MaxCostByLife:LifeCount.Combined))]),
        ["ST30-008"]=new([Run(Timing.KnockedOut,new(Operation.DiscardCost,Where:Six),
            new(Operation.Revive,RestedEntry:true))],Keywords:Keyword.Blocker),
        ["ST30-009"]=new(Modifiers:new(Protect:new(ProtectBy.TrashSelfDraw,Six))),
        ["ST30-011"]=new(Modifiers:new(Protect:new(ProtectBy.RestSelf,Six)),Keywords:Keyword.Blocker),
        ["ST30-014"]=new([Run(Timing.Main,new(Operation.RestSelf),
            new(Operation.AttachRested,2,Where:Six,AttachRecipients:2))])
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var e)
        ?c with {Abilities=e.Abilities,Modifiers=e.Modifiers,Keywords=c.Keywords|e.Keywords}:c;
}
