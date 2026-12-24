namespace CardLab;

internal static partial class EarlyRedGreen
{
    static Filter Alabasta=>new(AnyTraits:["AlabastaKingdom"]);
    static Filter Family=>new(AnyTraits:["DonquixotePirates"]);
    static Filter Vivi=>Named("Nefeltari Vivi");
    static Filter Ice=>Named("Ice Oni");
    static Instruction BottomEither(int? max=null)=>new(Operation.SendBottom,Aim:Aim.BothCharacters,Where:max==null?null:new(MaxCost:max));
    static Ability Respond(params Instruction[] steps)=>At(Timing.OpponentAttack,new(steps));
    static Ability End(Instruction action,int don=0,int? active=null)=>At(Timing.End,new([action],MinActiveDon:active),don);
    static Instruction Pay(int n)=>new(Operation.PayDon,n);
    static Instruction Reduce(int n)=>new(Operation.ReducePower,Aim:Aim.EnemyField,Value:n);
    static Instruction ReadyAlly=>new(Operation.Ready,Aim:Aim.Ally);
    static string[] KingdomIds=>[
        "OP04-002","OP04-006","OP04-009","OP04-011","OP04-040","OP04-047","OP04-048","OP04-055",
        "OP04-001","OP04-003","OP04-004","OP04-008","OP04-010","OP04-012","OP04-013","OP04-017",
        "OP04-019","OP04-020","OP04-021","OP04-022","OP04-024","OP04-025","OP04-026","OP04-027",
        "OP04-028","OP04-030","OP04-031","OP04-033","OP04-034","OP04-035","OP04-037","OP04-038",
        "OP04-039","OP04-042","OP04-043","OP04-044","OP04-046","OP04-050","OP04-052","OP04-053",
        "OP04-056","OP04-057","OP04-058","OP04-059","OP04-060","OP04-118"
    ];
    static Instruction LeaderCost=>new(Operation.LeaderPowerCost,Value:5000);
    static Instruction[] PlayIce=>[new(Operation.DiscardBottomCost,4,Where:Ice),new(Operation.FromTrash,Where:Ice,Mandatory:true)];
    static Card DefineKingdom(Card c)=>c.Id switch{
        "OP04-001"=>With(c with {Modifiers=new(CantAttack:true)},
            At(Timing.Main,new([new(Operation.Draw),new(Operation.GrantRush,Aim:Aim.Ally)],Once:true),fee:2)),
        "OP04-002"=>With(c,MainPlan(LeaderCost with {RestSource=true},new(Operation.Search,5,Where:Alabasta))),
        "OP04-003"=>With(c,OnKo(new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxOriginalPower:5000)))),
        "OP04-004"=>With(c,MainPlan(new(Operation.RestSelf),
            new(Operation.AttachRested,Where:Alabasta with {Kind=CardKind.Character},AttachRecipients:5))),
        "OP04-006"=>With(c,Attack(0,LeaderCost,new(Operation.ThroughBuff,UntilOwnStart:true,Aim:Aim.Self,Value:2000))),
        "OP04-008"=>With(c,Attack(1,new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:3000,LeaderMatches:Vivi),KoPower(0))),
        "OP04-009"=>With(c,Attack(0,LeaderCost,new(Operation.EndBounceSelf))),
        "OP04-010"=>With(c,Play(Deploy(new(MaxPower:3000,AnyTraits:["Animal"])))),
        "OP04-011"=>With(c,Attack(0,new Instruction(Operation.RevealBoostBottom,Value:3000,Where:new(Kind:CardKind.Character,MinBasePower:6000)))),
        "OP04-012"=>c with {Modifiers=new(FriendlyPower:1000,FriendlyFilter:Alabasta with {Kind=CardKind.Character},OtherAlliesOnly:true)},
        "OP04-013"=>With(c,Attack(1,KoPower(4000))),
        "OP04-017"=>With(c,At(Timing.Counter,new([Reduce(2000),Reduce(1000) with {LeaderMatches=new(Rested:false)}]))),
        "OP04-019"=>With(c,End(new(Operation.ReadyDon,2))),
        "OP04-020"=>With(c with {Modifiers=new(RivalCharacterCost:-1,MinAttached:1)},
            At(Timing.End,new([Pay(1),ReadyAlly with {Where=new(MaxCost:5)}]))),
        "OP04-021"=>With(c,Respond(Pay(2),new(Operation.RestDon))),
        "OP04-022"=>With(c,MainPlan(new(Operation.RestSelf),Rest(1))),
        "OP04-024"=>With(c,Play(Rest(4)),At(Timing.EnemyEntry,new([Rest(),new(Operation.RestSelf,Mandatory:true)],
            LeaderMatches:Family,Once:true,OwnTurnOnly:false))),
        "OP04-025"=>With(c,Respond(Pay(2),Rest(4))),
        "OP04-026"=>With(c,Attack(0,Pay(1),Rest(4) with {LeaderMatches=Family},new(Operation.EndReadyDon))),
        "OP04-027"=>With(c,End(new(Operation.Ready,Aim:Aim.Self),1)),
        "OP04-028"=>With(c with {Keywords=Keyword.Blocker},End(new(Operation.Ready,Aim:Aim.Self),1,2)),
        "OP04-030"=>With(c,Play(KoRest(5)),Respond(Pay(2),Rest(4))),
        "OP04-031"=>With(c,Play(new Instruction(Operation.Freeze,3,Aim.EnemyField,Where:new(Rested:true)))),
        "OP04-033"=>With(c,Play(Rest(5) with {LeaderMatches=Family},new(Operation.EndReadyDon))),
        "OP04-034"=>With(c,End(KoRest(3),active:3)),
        "OP04-035"=>With(c,Counter(4000,ReadyAlly),
            Trigger(new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:2000))),
        "OP04-037"=>With(c,At(Timing.Counter,new([new(Operation.TurnBoost,Aim:Aim.OwnField,Value:2000,LeaderMatches:Family)])),Trigger(KoRest(4))),
        "OP04-038"=>With(c,MainPlan(new(Operation.Rest,Aim:Aim.EnemyField),KoRest(6)),
            At(Timing.Counter,new([new(Operation.Rest,Aim:Aim.EnemyField),KoRest(6)])),
            Trigger(new Instruction(Operation.ReadyDon,5))),
        "OP04-039"=>With(c with {Modifiers=new(CantAttack:true)},At(Timing.Main,new([
            new(Operation.SearchTrash,2,Where:new(AnyTraits:["Dressrosa"]),MaxHand:6)],Once:true),fee:1)),
        "OP04-040"=>With(c,Attack(1,new Instruction(Operation.DrawOrHeal,4,Where:new(Kind:CardKind.Character,MinCost:8)))),
        "OP04-042"=>With(c,Play(new(Operation.TurnBoost,Aim:Aim.Ally,Where:new(Attribute:"Slash"),Value:3000),new(Operation.Mill))),
        "OP04-043"=>With(c,At(Timing.Attack,new([ReturnEither(2)],Alternative:[BottomEither(2)]),1)),
        "OP04-044"=>With(c,Play(ReturnEither(8) with {Count=2,SecondMaxCost=3})),
        "OP04-046"=>With(c,Play(new Instruction(Operation.Search,7,Where:new(Names:["Plague Rounds","Ice Oni"]),
            LeaderMatches:new(AnyTraits:["AnimalKingdomPirates"]),SearchLimit:2))),
        "OP04-047"=>With(c,At(Timing.AfterCharacterBattle,new([new(Operation.BottomBattleRival,Where:new(MaxCost:5))],OwnTurnOnly:true))),
        "OP04-048"=>With(c,Play(new Instruction(Operation.RedrawHand))),
        "OP04-050"=>With(c,MainPlan(new(Operation.DiscardCost,RestSource:true),new(Operation.Draw))),
        "OP04-052"=>With(c,MainPlan(new(Operation.RestSelf,Pay:2),new(Operation.Draw)),SelfTrigger),
        "OP04-053"=>With(c,At(Timing.OwnEvent,new([new(Operation.Draw),new(Operation.HandBottom)],Once:true),1)),
        "OP04-055"=>With(c,MainPlan(PlayIce),Trigger(PlayIce)),
        "OP04-056"=>With(c,MainPlan(BottomEither()),Trigger(BottomEither(4))),
        "OP04-057"=>With(c,Counter(4000,BottomEither(1)),Trigger(ReturnEither(6))),
        "OP04-058"=>With(c,At(Timing.ReturnedDon,new([new(Operation.AddDon)],Once:true,OwnReturnOnly:true,OwnTurnOnly:false))),
        "OP04-059"=>With(c,Respond(new(Operation.ReturnDonCost),new(Operation.GrantBlocker,Aim:Aim.Self,LeaderMatches:new(AnyTraits:["WaterSeven"])))),
        "OP04-060"=>With(c,Play(new(Operation.ReturnDonCost,2),new(Operation.Heal,LeaderMatches:new(AnyTraits:["BaroqueWorks","FormerBaroqueWorks"]))),
            At(Timing.OpponentAttack,new([new(Operation.ReturnDonCost),new(Operation.Draw),new(Operation.Discard)],Once:true))),
        "OP04-118"=>c with {Modifiers=new(GrantRushOthers:new(Kind:CardKind.Character,Color:"Red",MinCost:3))},
        _=>throw new ArgumentException(c.Id)
    };
}

internal sealed partial class Referee
{
    void RevealPowerBottom(int seat,Pending q,Instruction step){
        var side=s.Sides[seat];
        if(side.Draw.Count==0)return;
        ShowTop(seat,q.Uid);
        var card=pool[Pop(side.Draw)];
        if(FindSource(q) is {} unit && Effects.Matches(card,null,step.Where,card.Power))unit.TurnPower+=step.Value!.Value;
        side.KnownTop=Math.Max(0,side.KnownTop-1);side.KnownBottom=Math.Min(side.Draw.Count,side.KnownBottom)+1;
        side.Draw.Insert(0,card.Id);side.PublicTop=side.Draw.Count==1;
        s.Emit("bottomDone",seat,card.Id+" 放入牌底",card.Id);
    }
    void RedrawHand(int seat,int? newCount=null){
        var p=s.Sides[seat];int count=p.Hand.Count;
        p.Draw.AddRange(p.Hand);p.Hand.Clear();p.ShownHand=null;p.PrivatelySeen=null;
        p.PublicTop=false;p.KnownTop=p.KnownBottom=0;
        s.Shuffle(p.Draw);s.Emit("shuffle",seat,$"将 {count} 张手牌洗回牌库");
        if((newCount??count)>0)Draw(seat,newCount??count);
    }
}
