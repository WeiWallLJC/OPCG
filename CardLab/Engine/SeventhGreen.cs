namespace CardLab;

internal static class SeventhGreen
{
    public static readonly string[] Ids=[
        "OP07-006","OP07-015","OP07-016","OP07-017","OP07-019","OP07-020","OP07-024","OP07-029",
        "OP07-031","OP07-032","OP07-035","OP07-036","OP07-037","OP07-038","OP07-039"
    ];
    static Ability At(Timing when,EffectPlan plan,int don=0)=>new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Card Repeat(Card c,params Instruction[] steps)=>c with {Abilities=[At(Timing.Main,new(steps)),At(Timing.Trigger,new(steps))]};
    static Filter Fish=>new(AnyTraits:["FishMan","Merfolk"]);
    static Filter Super=>new(AnyTraits:["Supernovas"]);
    static Instruction Tap(int cost)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost));
    public static Card Define(Card c)=>c.Id switch{
        "OP07-006"=>c with {Abilities=[At(Timing.Played,new([new(Operation.LeaderPowerCost,Value:5000),new(Operation.Draw),new(Operation.Discard)]))]},
        "OP07-015"=>c with {Keywords=Keyword.Rush,Abilities=[At(Timing.Played,new([new(Operation.AttachRested,2)]))]},
        "OP07-016"=>Repeat(c,new(Operation.TurnBoost,Aim:Aim.Ally,Where:new(AnyTraits:["RevolutionaryArmy"]),Value:2000),
            new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000)),
        "OP07-017"=>Repeat(c,new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000)),new(Operation.StageKO,Where:new(MaxCost:1))),
        "OP07-019"=>c with {Abilities=[At(Timing.OpponentAttack,new([new(Operation.PayDon),new(Operation.Rest,Aim:Aim.EnemyField)],Once:true))]},
        "OP07-020"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.KnockedOut,new([
            new(Operation.Deploy,Where:Fish with {Kind=CardKind.Character,MaxCost=3})],RequiresLeaderTrait:"FishMan"))]},
        "OP07-024"=>c with {Abilities=[At(Timing.OpponentAttack,new([new(Operation.RestSelf),
            new(Operation.GrantBlocker,Aim:Aim.Ally,Where:new(MaxCost:5,AnyTraits:["FishMan"]))]))]},
        "OP07-029"=>c with {Modifiers=new(Blocker:true,LeaderMatches:Super,SaveByRestingEnemy:true)},
        "OP07-031"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.OwnEffectRest,new([new(Operation.Draw),
            new(Operation.Discard)],Once:true,OwnTurnOnly:true))]},
        "OP07-032"=>c with {Keywords=Keyword.RushCharacter,Abilities=[At(Timing.Played,new([Tap(6) with {LeaderMatches=Fish}]))]},
        "OP07-035"=>c with {Abilities=[
            At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000,BoardBonus:new(3,1000,new(Kind:CardKind.Character)))])),
            At(Timing.Trigger,new([new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:4))]))]},
        "OP07-036"=>c with {Abilities=[At(Timing.Main,new([new(Operation.TurnBoost,Aim:Aim.OwnField,Value:3000),
            new(Operation.RestCost,Where:new(Kind:CardKind.Character,MinCost:3)),Tap(5)])),At(Timing.Trigger,new([Tap(4)]))]},
        "OP07-037"=>c with {Abilities=[At(Timing.Main,new([new(Operation.Search,5,Where:Super with {ExcludedName="More Pizza!!"})])),
            At(Timing.Trigger,new([new(Operation.Draw)]))]},
        "OP07-038"=>c with {Abilities=[At(Timing.OwnEffectLeave,new([new(Operation.Draw,MaxHand:5,OptionalTarget:true)],Once:true,OwnTurnOnly:true))]},
        "OP07-039"=>c with {Abilities=[At(Timing.Attack,new([new(Operation.ReorderTop,3)]),1)]},
        _=>throw new ArgumentException(c.Id)
    };
}
