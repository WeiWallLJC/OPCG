namespace CardLab;

internal static partial class EarlyRedGreen
{
    static Filter East=>new(AnyTraits:["EastBlue"]);
    static Filter Named(string name)=>new(Names:[name]);
    static Filter Event=>new(Kind:CardKind.Event);
    static Filter WithTrigger=>new(MaxCost:4,OrTrigger:true);
    static Instruction Rest(int? cost=null)=>new(Operation.Rest,Aim:Aim.EnemyUnit,Where:cost==null?null:new(MaxCost:cost));
    static Instruction RestEast=>new(Operation.RestCost,Where:East with {Kind=CardKind.Character});
    static Instruction KoRest(int cost,int count=1)=>new(Operation.KnockOut,count,Aim.EnemyUnit,Where:new(Rested:true,MaxCost:cost));
    static Instruction ReturnEither(int cost)=>new(Operation.Bounce,Aim:Aim.BothCharacters,Where:new(MaxCost:cost));
    static Instruction OptionalMill(int n)=>new(Operation.Mill,n,OptionalTarget:true);
    static Ability SelfTrigger=>Trigger(new Instruction(Operation.PlaySelf));
    static Ability OnKo(params Instruction[] steps)=>At(Timing.KnockedOut,new(steps));
    static Ability Hit(int count)=>At(Timing.HitLeader,new([OptionalMill(count)]),1);
    static Ability Ace(Timing when)=>At(when,new([
        new(Operation.DiscardAny,Where:Event with {OrStage=true}),
        new(Operation.CombatPerCard,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:1000)]));
    static string[] EastIds=>[
        "OP03-001","OP03-004","OP03-005","OP03-012","OP03-016","OP03-018","OP03-021","OP03-028",
        "OP03-036","OP03-040","OP03-041","OP03-043","OP03-045","OP03-047","OP03-049","OP03-051","OP03-053","OP03-058","OP03-059",
        "OP03-002","OP03-008","OP03-009","OP03-013","OP03-014","OP03-015","OP03-019","OP03-020",
        "OP03-022","OP03-025","OP03-026","OP03-027","OP03-029","OP03-030","OP03-032","OP03-033",
        "OP03-037","OP03-039","OP03-042","OP03-044","OP03-048","OP03-050","OP03-054","OP03-055",
        "OP03-057","OP03-060",..KingdomIds
    ];

    static Card DefineEast(Card c)=>c.Id switch{
        "OP03-001"=>With(c,Ace(Timing.Attack),Ace(Timing.Defending)),
        "OP03-002"=>With(c,Attack(1,new Instruction(Operation.RestrictBlock,Where:new(MaxPower:2000)))),
        "OP03-004"=>c with {Modifiers=new(RushAttached:1,CantAttackLeaderOnEntry:true)},
        "OP03-005"=>With(c,At(Timing.Main,new([new(Operation.TurnBoost,Aim:Aim.Self,Value:2000),new(Operation.EndTrashSelf)],Once:true))),
        "OP03-008"=>With(c with {Modifiers=new(BattleAttributeImmunity:"Slash")},
            Play(new Instruction(Operation.Search,5,Where:Event with {Color="Red"}))),
        "OP03-009"=>With(c,At(Timing.Main,new([new(Operation.AttachRested)],Once:true))),
        "OP03-012"=>With(c,Attack(0,new(Operation.TrashAllyCost,Where:new(MinPower:4000,Color:"Red"),NotSelf:false),
            new(Operation.Draw),new(Operation.CombatBoost,Aim:Aim.Self,Value:1000))),
        "OP03-013"=>With(c,At(Timing.Played,new([KoPower(3000)],OwnTurnOnly:true)),
            OnKo(new(Operation.DiscardCost,Where:Event),new(Operation.Revive,RestedEntry:true))),
        "OP03-014"=>With(c,Attack(0,Deploy(RedOne))),
        "OP03-015"=>With(c with {Keywords=Keyword.Blocker},At(Timing.KnockedOut,
            new([new(Operation.ReducePower,Aim:Aim.EnemyField,Value:2000)],OwnTurnOnly:false))),
        "OP03-016"=>With(c,MainPlan(KoPower(8000) with {LeaderMatches=Named("Portgas.D.Ace")},
            new(Operation.GrantDoubleAttack,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),All:true),
            new(Operation.LeaderTurnBoost,Value:3000)),Trigger(KoPower(6000))),
        "OP03-018"=>With(c,MainPlan(new(Operation.DiscardCost,Where:Event),
            KoPower(5000) with {Count=2,SecondMaxPower=4000}),Trigger(KoPower(5000))),
        "OP03-019"=>With(c,MainPlan(new Instruction(Operation.LeaderTurnBoost,Value:4000)),
            Trigger(new Instruction(Operation.ReducePower,Aim:Aim.EnemyField,Value:10000))),
        "OP03-020"=>With(c,MainPlan(new(Operation.RestSelf,Pay:2),new(Operation.Search,5,Where:Event,LeaderMatches:Named("Portgas.D.Ace")))),
        "OP03-021"=>With(c,At(Timing.Main,new([RestEast with {Count=2,Pay=3},
            new(Operation.Ready,Aim:Aim.Self),Rest(5)],Once:false))),
        "OP03-022"=>With(c,Attack(2,new(Operation.PayDon),Deploy(WithTrigger))),
        "OP03-025"=>With(c with {Modifiers=new(DoubleAttached:1)},Play(new(Operation.DiscardCost),KoRest(4,2))),
        "OP03-026"=>With(c,Play(Rest() with {LeaderMatches=East}),SelfTrigger),
        "OP03-027"=>With(c,Play(Rest(2) with {LeaderMatches=East},
            Deploy(Named("Buchi")) with {MaxMatchingBoard=0,BoardFilter=Named("Buchi")})),
        "OP03-028"=>With(c,At(Timing.Played,new([
            new(Operation.Ready,Aim:Aim.OwnField,Where:East with {MaxCost=6})],
            Alternative:[new(Operation.RestSelf,Mandatory:true),Rest()]))),
        "OP03-029"=>With(c,Play(KoRest(4)),SelfTrigger),
        "OP03-030"=>With(c,Play(new Instruction(Operation.Search,5,Where:East with {Color="Green",ExcludedName="Nami"})),SelfTrigger),
        "OP03-032"=>c with {Modifiers=new(BattleAttributeImmunity:"Slash")},
        "OP03-033"=>With(c,At(Timing.Trigger,new([new(Operation.PlaySelf)],LeaderMatches:East))),
        "OP03-036"=>With(c,MainPlan(RestEast,new(Operation.Ready,Aim:Aim.OwnField,Where:Named("Kuro"))),Trigger(KoRest(3))),
        "OP03-037"=>With(c,MainPlan(RestEast,KoRest(3)),Trigger(Deploy(WithTrigger))),
        "OP03-039"=>With(c,MainPlan(Rest(1),new(Operation.TurnBoost,Aim:Aim.Ally,Value:1000)),Trigger(Rest(4))),
        "OP03-040"=>With(c with {Modifiers=new(DeckOutWin:true)},Hit(1)),
        "OP03-041"=>With(c with {Keywords=Keyword.Rush},Hit(7)),
        "OP03-042"=>With(c,Play(new Instruction(Operation.Recover,Where:Named("Usopp") with {Color="Blue"}))),
        "OP03-043"=>With(c,At(Timing.AllyHitLeader,new([OptionalMill(3),new(Operation.LeaveAfterMill)]))),
        "OP03-044"=>With(c,Play(new(Operation.Draw,2),new(Operation.Discard),new(Operation.Discard))),
        "OP03-045"=>c with {Keywords=Keyword.Blocker,Modifiers=new(MaxDeck:20,EnemyTurnPower:3000)},
        "OP03-047"=>With(c,Hit(7),Play(ReturnEither(3),OptionalMill(2))),
        "OP03-048"=>With(c,Play(new Instruction(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:5),LeaderMatches:Named("Nami")))),
        "OP03-049"=>With(c,At(Timing.Played,new([ReturnEither(3)],MaxDeck:20))),
        "OP03-050"=>With(c with {Keywords=Keyword.Blocker},OnKo(OptionalMill(1))),
        "OP03-051"=>With(c,Hit(7),OnKo(OptionalMill(3))),
        "OP03-053"=>c with {Modifiers=new(MaxDeck:20,MinAttached:1,BothTurnPower:2000)},
        "OP03-054"=>With(c,Counter(2000,OptionalMill(1)),Trigger(new(Operation.Draw),OptionalMill(1))),
        "OP03-055"=>With(c,At(Timing.Counter,new([new(Operation.DiscardCost),
            new(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:4000),OptionalMill(2)])),Trigger(ReturnEither(4))),
        "OP03-057"=>With(c,MainPlan(new Instruction(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:5))),
            Trigger(new Instruction(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:3)))),
        "OP03-058"=>With(c with {Modifiers=new(CantAttack:true)},At(Timing.Main,new([
            new(Operation.ReturnDonCost,RestSource:true),Deploy(new(MaxCost:5,AnyTraits:["GalleyLaCompany"]))],Once:false))),
        "OP03-059"=>With(c,Attack(0,new(Operation.ReturnDonCost),new(Operation.BattleBanish))),
        "OP03-060"=>With(c,Attack(0,new(Operation.ReturnDonCost),new(Operation.Draw,2),new(Operation.Discard))),
        _=>DefineKingdom(c)
    };
}
