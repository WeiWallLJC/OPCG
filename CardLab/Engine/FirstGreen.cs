namespace CardLab;

internal static class FirstGreen
{
    const string Oden="Kouzuki Oden",Kid="Eustass\"Captain\"Kid";
    static readonly Filter Wano=new(AnyTraits:["LandOfWano"]);
    static readonly Filter SmallWano=Wano with {MaxCost=3};
    static readonly Filter Scabbards=new(MaxCost:3,AnyTraits:["NineRedScabbards"]);
    static readonly Instruction DiscardWano=new(Operation.DiscardCost,Where:Wano);
    static Instruction Deploy(Filter f)=>new(Operation.Deploy,Where:f with {Kind=CardKind.Character});
    static Instruction Ready(Filter? f=null)=>new(Operation.Ready,Aim:Aim.Ally,Where:f);
    static Instruction Rest(int? cost=null)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:cost==null?null:new(MaxCost:cost));
    static Instruction KnockOut(int cost)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:cost));
    static Instruction Boost(int value)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:value);
    static Ability At(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Attack(Instruction step,bool once=false)=>At(Timing.Attack,new([step],Once:once?true:null),1);
    static Ability Trigger(Instruction step)=>At(Timing.Trigger,new([step]));
    static Ability Partner(string name){
        var partner=new Filter(Names:[name]);
        return At(Timing.Played,new([Deploy(partner)],MaxBoard:0,BoardFilter:partner));
    }

    public static readonly string[] Ids=[
        "OP01-031","OP01-032","OP01-035","OP01-037","OP01-038","OP01-039","OP01-040",
        "OP01-042","OP01-044","OP01-047","OP01-049","OP01-050","OP01-051","OP01-057",
        "OP01-058","OP01-059","OP01-121"
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP01-031"=>c with {Abilities=[At(Timing.Main,new([DiscardWano,new(Operation.ReadyDon,2)],Once:true))]},
        "OP01-032"=>c with {Modifiers=new(MinAttached:1,MinRestedEnemies:2,BothTurnPower:2000)},
        "OP01-035"=>c with {Abilities=[Attack(Rest(5),once:true)]},
        "OP01-037"=>c with {Abilities=[Trigger(new(Operation.PlaySelf))]},
        "OP01-038"=>c with {Abilities=[
            Attack(KnockOut(2)),At(Timing.KnockedOut,new([new(Operation.BlindDiscard)]))]},
        "OP01-039"=>c with {Keywords=Keyword.Blocker,Abilities=[
            At(Timing.Blocked,new([new(Operation.Draw)],MinBoard:3),1)]},
        // The leader only gates the on-play deployment. The attack requires
        // an attached DON!! and can activate with any leader.
        "OP01-040"=>c with {Abilities=[
            At(Timing.Played,new([Deploy(Scabbards)],LeaderNames:[Oden])),Attack(Ready(Scabbards),once:true)]},
        "OP01-042"=>c with {Abilities=[At(Timing.Played,new([
            new(Operation.PayDon,3),Ready(SmallWano) with {LeaderMatches=new(Names:[Oden])}]))]},
        "OP01-044"=>c with {Keywords=Keyword.Blocker,Abilities=[Partner("Penguin")]},
        "OP01-047"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.Played,
            new([new(Operation.ReturnCost),Deploy(new(MaxCost:3))]))]},
        "OP01-049"=>c with {Abilities=[Attack(Deploy(new(MaxCost:4,AnyTraits:["HeartPirates"],ExcludedName:"Bepo")))]},
        "OP01-050"=>c with {Keywords=Keyword.Blocker,Abilities=[Partner("Shachi")]},
        "OP01-051"=>c with {Modifiers=new(MinAttached:1,WhileRested:true,OpponentOnly:true,OnlyAttackCharacterNamed:Kid),
            Abilities=[At(Timing.Main,new([new(Operation.RestSelf),Deploy(new(MaxCost:3))],Once:true))]},
        "OP01-057"=>c with {Abilities=[
            At(Timing.Counter,new([Boost(2000),Ready()])),Trigger(KnockOut(4))]},
        "OP01-058"=>c with {Abilities=[
            At(Timing.Counter,new([Boost(4000),Rest(4)])),Trigger(Rest())]},
        "OP01-059"=>c with {Abilities=[At(Timing.Main,new([DiscardWano,Ready(SmallWano)]))]},
        "OP01-121"=>c with {Aliases=[Oden],Keywords=Keyword.DoubleAttack|Keyword.Banish},
        _=>throw new ArgumentException(c.Id)
    };
}

internal sealed partial class Referee
{
    // Restrict attack declarations only. Blocking and effect-based redirection
    // happen after declaration, where this restriction no longer applies.
    bool PermittedAttackTarget(Side defender,Piece target){
        foreach(var source in defender.Board){
            if(pool[source.Id].Modifiers?.OnlyAttackCharacterNamed is not string name ||
               ActiveText(source) is not {} rule || source.Attached<rule.MinAttached)continue;
            if(target==defender.Leader || !pool[target.Id].Named(name))return false;
        }
        return true;
    }
}
