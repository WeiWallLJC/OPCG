namespace CardLab;

internal static partial class EarlyRedGreen
{
    static Filter White=>new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    static Filter RedOne=>new(Kind:CardKind.Character,Color:"Red",MinCost:1,MaxCost:1);
    static Filter Impel=>new(AnyTraits:["ImpelDown"],Color:"Blue");
    static Filter Wano=>new(AnyTraits:["LandOfWano"]);
    static Instruction Deploy(Filter f)=>new(Operation.Deploy,Where:f with {Kind=CardKind.Character});
    static Instruction KoPower(int max)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:max));
    static Instruction BoostOne=>new(Operation.TurnBoost,Aim:Aim.Ally,Value:3000,Where:RedOne);
    static Ability At(Timing timing,EffectPlan plan,int don=0,int fee=0)=>new(timing,Operation.Sequence,1,MinAttached:don,DonCost:fee,Plan:plan);
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,new(steps));
    static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,new(steps));
    static Ability MainPlan(params Instruction[] steps)=>At(Timing.Main,new(steps,Once:steps[0].Op==Operation.RestSelf || steps[0].RestSource==true?false:null));
    static Ability Attack(int don,params Instruction[] steps)=>At(Timing.Attack,new(steps),don);
    static Ability Counter(int value,params Instruction[] then)=>At(Timing.Counter,new([new(Operation.CombatBoost,Aim:Aim.OwnField,Value:value),..then]));
    static Card With(Card c,params Ability[] effects)=>c with {Abilities=effects};

    public static readonly string[] Ids=[
        "OP02-002","OP02-004","OP02-005","OP02-008","OP02-010","OP02-011","OP02-013","OP02-014","OP02-015",
        "OP02-016","OP02-017","OP02-018","OP02-019","OP02-021","OP02-023",
        "OP02-025","OP02-026","OP02-027","OP02-030","OP02-032","OP02-035","OP02-044","OP02-045","OP02-046","OP02-048","OP02-051","OP02-056","OP02-057","OP02-058","OP02-059",..EastIds
    ];

    public static Card Define(Card c)=>c.Id switch{
        "OP02-002"=>With(c,At(Timing.DonGiven,new([new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Where:new(MaxCost:7),Value:1)],OwnTurnOnly:true))),
        "OP02-004"=>With(c,Play(new(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.Leader,Value:2000),new(Operation.NoOwnLifeToHand)),
            Attack(2,KoPower(3000))),
        "OP02-005"=>With(c,Play(new Instruction(Operation.Search,5,Where:RedOne))),
        "OP02-008"=>c with {Modifiers=new(RushAttached:1,MaxLife:2,LeaderMatches:White)},
        "OP02-010"=>With(c,MainPlan(new(Operation.RestSelf),Deploy(RedOne with {ExcludedName="Dogura"}))),
        "OP02-011"=>With(c,Play(KoPower(3000))),
        "OP02-013"=>With(c,Play(new(Operation.ReducePower,2,Aim.EnemyUnit,Value:3000),
            new(Operation.GrantRush,Aim:Aim.Self,LeaderMatches:White))),
        "OP02-014"=>c with {Modifiers=new(MinAttached:1,AttackActive:true)},
        "OP02-015"=>With(c,MainPlan(new(Operation.RestSelf),BoostOne)),
        "OP02-016"=>With(c,Play(BoostOne)),
        "OP02-017"=>With(c,Attack(2,KoPower(2000))),
        "OP02-018"=>With(c with {Keywords=Keyword.Blocker},At(Timing.KnockedOut,new([
            new(Operation.DiscardCost,Where:White),new(Operation.Revive,RestedEntry:true,AtMostLife:2)]))),
        "OP02-019"=>c with {Modifiers=new(FriendlyPower:1000,MinAttached:1,FriendlyFilter:White with {Kind=CardKind.Character})},
        "OP02-021"=>With(c,MainPlan(KoPower(3000) with {LeaderMatches=White}),
            Trigger(new Instruction(Operation.ReducePower,Aim:Aim.EnemyField,Value:3000))),
        "OP02-023"=>With(c,MainPlan(new Instruction(Operation.NoOwnLifeToHand,AtMostLife:3)),
            Trigger(new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:1000))),
        "OP02-025"=>With(c,At(Timing.Main,new([
            new(Operation.NextPlayDiscount,Where:Wano with {Kind=CardKind.Character,MinCost=3})],Once:true,MaxBoard:1))),
        "OP02-026"=>With(c,At(Timing.FromHandPlayed,new([new(Operation.ReadyDon,2)],Once:true,MaxBoard:3,OnHandEntry:new(Kind:CardKind.Character,Vanilla:true)))),
        "OP02-027"=>c with {Modifiers=new(RemovalImmuneWhenDonRested:true)},
        "OP02-030"=>With(c,At(Timing.Main,new([new(Operation.Ready,Aim:Aim.Self)],Once:true),fee:3),
            At(Timing.KnockedOut,new([new(Operation.DeployFromDeck,Where:Wano with {Kind=CardKind.Character,Color="Green",MinCost=3,MaxCost=3})]))),
        "OP02-032"=>With(c,Play(new(Operation.PayDon,2),new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxCost:5,AnyTraits:["MinkTribe"])))),
        "OP02-035"=>With(c,At(Timing.Main,new([new(Operation.ReturnSelf),Deploy(new(MinCost:3,MaxCost:3))]),fee:1)),
        "OP02-044"=>With(c,Play(Deploy(new(MaxCost:3,AnyTraits:["MinkTribe"],ExcludedName:"Wanda")))),
        "OP02-045"=>With(c,Counter(6000,Deploy(new(MaxCost:3,Vanilla:true))),
            Trigger(new Instruction(Operation.Rest,Aim:Aim.EnemyField,Where:new(MaxCost:5)))),
        "OP02-046"=>With(c,MainPlan(new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:4))),
            Trigger(Deploy(new(MaxCost:4,Vanilla:true)))),
        "OP02-048"=>With(c,MainPlan(new(Operation.DiscardCost,Where:Wano,RestSource:true),new(Operation.ReadyDon))),
        "OP02-051"=>With(c,Play(new(Operation.DrawTo,3),Deploy(Impel with {MaxCost=6}))),
        "OP02-056"=>With(c,Play(new Instruction(Operation.ReorderTop,3)),
            Attack(1,new(Operation.DiscardCost),new(Operation.SendBottom,Aim:Aim.EnemyUnit,Where:new(MaxCost:1)))),
        "OP02-057"=>With(c,Play(new Instruction(Operation.Search,2,Where:new(AnyTraits:["SevenWarlords"]),OrderRemainder:true))),
        "OP02-058"=>With(c,Play(new Instruction(Operation.Search,5,Where:Impel with {ExcludedName="Buggy"}))),
        "OP02-059"=>With(c,Attack(0,new(Operation.Draw),new(Operation.Discard),new(Operation.DiscardAny,3))),
        _=>DefineEast(c)
    };
}

internal sealed partial class Referee
{
    bool GivenDon(int seat,int count){
        if(count<1 || At(pool[s.Sides[seat].Leader.Id],Timing.DonGiven)==null)return false;
        int before=s.Queue.Count;
        for(int n=0;n<count;n++)LeaderResponse(seat,Timing.DonGiven);
        return s.Queue.Count>before;
    }
    void FromHandEntry(int seat,Card card,bool paid=false){
        var p=s.Sides[seat];
        // Free effects do not consume "the next time you pay to play".
        if(paid && p.NextPlayDiscount is {} discount && Effects.Matches(card,null,discount.Where,card.Power))
            p.NextPlayDiscount=null;
        if(At(pool[p.Leader.Id],Timing.FromHandPlayed) is not {Plan:{} plan} || !Effects.Matches(card,null,plan.OnHandEntry,card.Power))return;
        if(plan.Once==true && s.Queue.Any(q=>q.Uid==p.Leader.Uid && q.Ability.When==Timing.FromHandPlayed))return;
        LeaderResponse(seat,Timing.FromHandPlayed);
    }
}
