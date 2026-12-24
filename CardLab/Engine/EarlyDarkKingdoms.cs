namespace CardLab;

internal static partial class EarlyDark
{
    static Filter Dressrosa=>new(AnyTraits:["Dressrosa"]);
    static Filter Wano=>new(AnyTraits:["LandOfWano"]);
    static Instruction RestLeader=>new(Operation.RestCost,Where:new(Kind:CardKind.Leader));
    static Instruction Mill(int n)=>new(Operation.Mill,n);
    static Ability Suleiman(Timing when)=>Plan(when,new([Reduce(2),Mill(1)],LeaderMatches:Dressrosa));
    static Instruction Power(int value,Filter? where=null)=>new(Operation.TurnBoost,Aim:Aim.OwnField,Where:where,Value:value);
    static Card Kingdoms(Card c)=>c.Id switch{
        "OP04-080"=>c with {Abilities=[At(Timing.Played,new Instruction(Operation.AttackActive,Aim:Aim.Ally,Where:Dressrosa))]},
        "OP04-081"=>c with {Modifiers=new(AttackActive:true,MinAttached:1),Abilities=[At(Timing.Attack,RestLeader,KO(1),Mill(2))]},
        "OP04-082"=>c with {Modifiers=new(SaveByLeaderOrStage:"Corrida Coliseum"),
            Abilities=[Plan(Timing.Played,new([KO(1),Mill(1)],LeaderNames:["Rebecca"]))]},
        "OP04-083"=>c with {Keywords=Keyword.Blocker,Abilities=[
            At(Timing.Played,new Instruction(Operation.ProtectBoardFromEffects),Draw(2),Drop,Drop)]},
        "OP04-084"=>c with {Abilities=[At(Timing.Played,FromTop(3,CP with {MaxCost=2,ExcludedName="Stussy"}))]},
        "OP04-085"=>c with {Abilities=[Suleiman(Timing.Played),Suleiman(Timing.Attack)]},
        "OP04-086"=>c with {Abilities=[Plan(Timing.BattleKO,new([Draw(2),Drop,Drop]),1)]},
        "OP04-088"=>c with {Abilities=[Plan(Timing.Main,new([RestLeader,Reduce(4)],Once:false))]},
        "OP04-090"=>c with {Modifiers=new(AttackActive:true),Abilities=[Plan(Timing.Main,new([
            new(Operation.TrashToBottomCost,7),new(Operation.Ready,Aim:Aim.Self,SkipRefresh:true)],Once:true,MinTrash:7))]},
        "OP04-091"=>c with {Abilities=[At(Timing.Played,RestLeader,KO(1) with {LeaderMatches=Dressrosa},Mill(2))]},
        "OP04-092"=>c with {Abilities=[At(Timing.Played,SearchTrash(3,Dressrosa with {ExcludedName="Rebecca"}))]},
        // Events are already in trash when their steps resolve.
        "OP04-093"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.TurnBoost,Aim:Aim.Ally,
            Where:Dressrosa,Value:6000,TrashBonus:new(15,DoubleAttack:true))),At(Timing.Trigger,Draw(3),Drop,Drop)]},
        "OP04-094"=>c with {Abilities=[At(Timing.Main,KO(4) with {TrashBonus=new(15,MaxCost:6)}),At(Timing.Trigger,RestLeader,KO(5))]},
        "OP04-095"=>c with {Abilities=[At(Timing.Counter,Guard(2000) with {TrashBonus=new(15,Power:2000)}),At(Timing.Trigger,Draw(2),Drop)]},
        "OP04-096"=>c with {Modifiers=new(LeaderMatches:Dressrosa,GrantRushVsCharacter:Dressrosa)},

        "OP04-097"=>c with {Abilities=[At(Timing.Played,ToLife(new(MaxCost:3,AnyTraits:["Animal","Smile"])) with {TopOnly=true})]},
        "OP04-098"=>c with {Abilities=[At(Timing.Played,Discard(2) with {Where=Wano},Heal with {Mandatory=true,AtMostLife=1})]},
        "OP04-099"=>c with {Aliases=["Charlotte Linlin"],Abilities=[Plan(Timing.Trigger,new([PlaySelf],MaxLife:1))]},
        "OP04-100"=>c with {Abilities=[At(Timing.Trigger,new Instruction(Operation.NoAttack,Aim:Aim.EnemyField,ThisTurn:true))]},
        "OP04-101"=>c with {Abilities=[Plan(Timing.Played,new([Draw()],OwnTurnOnly:true)),
            At(Timing.Trigger,new Instruction(Operation.PlayTrigger),KO(2))]},
        "OP04-102"=>c with {Abilities=[Plan(Timing.Main,new([LifeCost with {Pay=1},new(Operation.Ready,Aim:Aim.Self)],Once:true))]},
        "OP04-103"=>c with {Abilities=[At(Timing.Played,Power(1000,Wano)),TriggerPlay]},
        "OP04-104"=>c with {Keywords=Keyword.Blocker,Abilities=[DiscardAndPlay]},
        "OP04-105"=>c with {Abilities=[Plan(Timing.Main,new([DiscardTrigger,
            new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:2))],Once:true))]},
        "OP04-106"=>c with {Modifiers=new(MinAttached:1,FewerLifeThanRival:true,BothTurnPower:1000),Abilities=[DiscardAndPlay]},
        "OP04-108"=>c with {Modifiers=new(BanishAttached:1),Abilities=[DiscardAndPlay]},
        "OP04-109"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.TrashSelf),Power(3000,Wano))]},
        "OP04-110"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.KnockedOut,ToLife(new(MaxCost:3)))]},
        "OP04-111"=>c with {Abilities=[Plan(Timing.Main,new([
            new(Operation.TrashAllyCost,Where:new(AnyTraits:["Homies"]),RestSource:true),
            new(Operation.Ready,Aim:Aim.Ally,Where:Linlin)],Once:false)),TriggerPlay]},
        "OP04-112"=>c with {Abilities=[At(Timing.Played,
            new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,MaxCostByLife:LifeCount.Combined),Heal with {AtMostLife=1})]},
        "OP04-113"=>c with {Abilities=[TriggerPlay]},
        "OP04-115"=>c with {Abilities=[At(Timing.Main,LifeCost,
            new(Operation.GrantDoubleAttack,Aim:Aim.OwnField,Where:Wano with {Kind=CardKind.Character})),
            At(Timing.Trigger,Power(1000))]},
        "OP04-116"=>c with {Abilities=[At(Timing.Counter,Guard(6000),KO(2) with {MaxTotalLife=4}),At(Timing.Trigger,Draw())]},
        "OP04-117"=>c with {Abilities=[At(Timing.Main,ToLife(new(MaxCost:3))),
            At(Timing.Trigger,LifeCost,new(Operation.HandToLife))]},
        _=>throw new ArgumentException(c.Id)
    };
}
