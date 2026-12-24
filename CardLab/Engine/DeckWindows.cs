namespace CardLab;

internal static class DeckWindows
{
    static Ability At(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,new(steps));
    static readonly Filter Warlord=new(AnyTraits:["SevenWarlords"]);
    static readonly Instruction TopTwo=new(Operation.DeployTop,Where:new(Kind:CardKind.Character,MinCost:2,MaxCost:2));
    static readonly Instruction Three=new(Operation.ReorderTop,3);
    static readonly Dictionary<string,Ability[]> Book=new(StringComparer.Ordinal){
        ["ST12-003"]=[At(Timing.Played,new([new(Operation.Deploy,RestedEntry:true,Where:new(
            Kind:CardKind.Character,MaxCost:4,ExcludedName:"Dracule Mihawk",AnyTraits:["ShikkearuKingdom"],OrAttribute:"Slash"))],MaxBoard:2))],
        ["ST12-006"]=[At(Timing.Attack,new([new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:2))],
            Alternative:[new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:2))]),1)],
        ["ST12-010"]=[Play(TopTwo),At(Timing.Attack,new([new(Operation.Draw,MaxHand:6)],Once:true))],
        ["ST12-012"]=[At(Timing.Main,new([new(Operation.ReturnSelf)]))],
        ["ST12-013"]=[Play(Three),At(Timing.Attack,new([TopTwo with {RestedEntry=true}]))],
        ["ST12-017"]=[At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000),TopTwo]))],
        ["ST17-001"]=[Play(new(Operation.RevealTop,Where:Warlord),new(Operation.Draw,2),new(Operation.HandTop,Mandatory:true))],
        ["ST17-003"]=[Play(Three with {TopOnly=true})],
        ["ST17-004"]=[Play(Three,new(Operation.AttachRested,Where:Warlord))],
        ["ST17-005"]=[At(Timing.Main,new([new(Operation.HandTop),new(Operation.AttachRested,2)],Once:true))]
    };
    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>c with {Abilities=Book[c.Id],Keywords=c.Id=="ST17-004"?Keyword.Blocker:Keyword.None};
}
