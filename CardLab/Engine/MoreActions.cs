namespace CardLab;

// The same actions occur on many different timings. Keep limits on an
// individual selection in the instruction and activation gates on the plan.
internal static class MoreActions
{
    static Ability At(Timing when,EffectPlan plan,int don=0)=>
        new(when,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Play(Instruction step)=>At(Timing.Played,new([step]));
    static Ability Attack(Instruction step,int don=0)=>At(Timing.Attack,new([step]),don);
    static Ability OwnOnce(Timing when,Instruction step,int don=0)=>
        At(when,new([step],Once:true,OwnTurnOnly:true),don);
    static Ability OnReturn(Instruction step)=>OwnOnce(Timing.ReturnedDon,step);
    static Ability WithBoard(Timing when,Instruction step,int count,Filter filter,int don=0,bool? once=null)=>
        At(when,new([step],MinBoard:count,BoardFilter:filter,Once:once),don);
    static Ability RestedDraw(int count)=>WithBoard(Timing.Attack,Draw, count,Rested,once:true);
    static Ability WithLargeAlly(Timing when,int minimum,int victim,int don=0)=>
        WithBoard(when,ByCost(victim),1,new(MinCost:minimum),don);
    static Instruction ByCost(int cost,bool? rested=null)=>
        new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxCost:cost,Rested:rested));
    static Instruction ByPower(int power)=>new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:power));
    static Instruction Boost(int amount,Aim aim,Filter? where=null)=>
        new(Operation.TurnBoost,Aim:aim,Where:where,Value:amount);
    static Instruction Lower(int amount)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:amount);
    static Instruction Named(string name,int amount)=>Boost(amount,Aim.OwnField,new(Names:[name]));
    static Ability OnPlayNamed(string name)=>At(Timing.Played,new([Named(name,2000)],OwnTurnOnly:true));
    static Ability ZeroLeader(Instruction step)=>At(Timing.Played,new([step],LeaderMatches:new(MaxPower:0)));

    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Filter Rested=new(Rested:true);
    static readonly Filter Whitebeard=new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    static readonly Ability DrawOnKO=At(Timing.KnockedOut,new([Draw]),2);
    static readonly Ability AttackLarge=WithLargeAlly(Timing.Attack,8,4,1);

    static readonly Dictionary<string,Ability> Book=new(StringComparer.Ordinal)
    {
        ["EB01-022"]=At(Timing.End,new([Draw with {Count=2,MaxHand=2}])),
        ["EB02-026"]=At(Timing.Played,new([Draw with {Count=2,MaxHand=5}],MinLeaderColors:2)),
        ["EB03-032"]=OnPlayNamed("Charlotte Katakuri"),

        ["OP01-004"]=OwnOnce(Timing.EnemyEvent,Draw,1),
        ["OP01-052"]=RestedDraw(2),
        ["OP05-009"]=ZeroLeader(Draw),
        ["OP05-050"]=Play(Draw with {MaxHand=5}),
        ["OP05-071"]=Attack(Lower(2000) with {BehindDon=true}),
        ["OP05-118"]=Play(Draw with {Count=4,MaxOppLife=3}),
        ["OP06-007"]=Play(ByPower(10000)),
        ["OP06-042"]=OnReturn(Draw),
        ["OP06-069"]=Play(Draw with {Count=2,MaxHand=5,NoMoreDon=true}),
        ["OP06-076"]=OnReturn(ByCost(2)),

        ["OP07-011"]=Attack(ByPower(2000),1),
        ["OP07-014"]=OnPlayNamed("Portgas.D.Ace"),
        ["OP07-034"]=WithBoard(Timing.Attack,Boost(2000,Aim.Self),3,new(Kind:CardKind.Character)),
        ["OP07-043"]=OnPlayNamed("Boa Hancock"),
        ["OP07-088"]=OnPlayNamed("Rob Lucci"),
        ["OP07-106"]=At(Timing.Attack,new([ByCost(3)],MaxLife:1),1),
        ["OP08-004"]=At(Timing.Played,new([ByPower(3000)],FieldNames:["Chess"])),
        ["OP08-010"]=At(Timing.Main,new([
            Boost(1000,Aim.Ally,new(AnyTraits:["Animal"])) with {NotSelf=true}
        ],Once:true),1),
        ["OP08-012"]=At(Timing.Attack,new([ByPower(4000)],RequiresLeaderTrait:"DrumKingdom"),2),
        ["OP08-033"]=At(Timing.Played,new([ByCost(2,true)],RequiresLeaderTrait:"MinkTribe",MinEnemyRestedCards:7)),
        ["OP08-051"]=OnPlayNamed("Edward Weevil"),
        ["OP08-085"]=AttackLarge,
        ["OP09-001"]=At(Timing.OpponentAttack,new([Lower(1000) with {Aim=Aim.EnemyField}],Once:true)),
        ["OP09-026"]=WithBoard(Timing.Played,ByCost(5),2,Rested),
        ["OP09-027"]=RestedDraw(3),
        ["OP09-066"]=Play(ByCost(3) with {BehindDon=true}),
        ["OP09-074"]=OnReturn(Boost(1000,Aim.OwnField)),

        ["OP10-010"]=At(Timing.Attack,new([Boost(1000,Aim.Self)],BoardFilter:new(MinPower:6000),MaxBoard:1)),
        ["OP11-006"]=Attack(Lower(5000) with {Where=new(Attribute:"Special")},1),
        ["OP11-012"]=OwnOnce(Timing.EnemyEvent,Boost(2000,Aim.Ally) with {All=true}),
        ["OP12-105"]=OnPlayNamed("Trafalgar Law"),
        ["OP13-013"]=Play(ByPower(0)),
        ["OP13-045"]=Attack(Draw with {MaxHand=4}),
        ["OP13-051"]=At(Timing.KnockedOut,new([Draw with {Count=2}],MinLeaderColors:2,OrLeaderName:"Boa Hancock")),
        ["OP13-055"]=Attack(Boost(1000,Aim.Ally,Whitebeard) with {All=true,MaxHand=4}),
        ["OP13-094"]=Play(Boost(2000,Aim.Ally,new(AnyTraits:["CelestialDragon"]))),
        ["OP14-006"]=At(Timing.Attack,new([Lower(2000)],SourceMinPower:5000)),
        ["OP14-051"]=DrawOnKO,
        ["OP15-004"]=ZeroLeader(Lower(3000)),
        ["OP15-005"]=At(Timing.Attack,new([Boost(2000,Aim.Self)],MinEnemyAttached:1)),
        ["OP15-018"]=Attack(new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxPower:3000,MinAttached:1))),
        ["OP15-034"]=OnPlayNamed("Brook"),
        ["OP16-051"]=Play(Draw with {Count=2,MaxHand=5}),
        ["OP16-053"]=Attack(Draw with {MaxHand=6}),
        ["OP18-012"]=Attack(Boost(1000,Aim.Ally,new(AllTraits:["Animal","AlabastaKingdom"]))),

        ["P-019"]=Attack(ByPower(3000),1),
        ["P-037"]=WithBoard(Timing.Attack,Boost(1000,Aim.Self),2,Rested),
        ["P-122"]=At(Timing.Main,new([
            Named("Sabo",1000),Named("Portgas.D.Ace",1000),Named("Monkey.D.Luffy",1000)
        ],Once:true)),
        ["P-129"]=Play(Boost(2000,Aim.Ally,new(MinBasePower:6000,MaxBasePower:6000))),
        ["ST10-007"]=OnReturn(ByCost(3,true)),
        ["ST14-002"]=AttackLarge,
        ["ST14-003"]=WithLargeAlly(Timing.Played,6,5),
        ["ST18-003"]=At(Timing.Attack,new([Draw],MinDon:8,Once:true)),
        ["ST21-004"]=DrawOnKO,
        ["ST21-010"]=Attack(ByPower(4000),2),
        ["ST28-001"]=At(Timing.Played,new([
            new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:new(MaxOriginalCost:5),MinOppLife:3)
        ],RequiresLeaderTrait:"LandOfWano"))
    };

    public static string[] Ids=>[..Book.Keys];
    public static Card Define(Card c)=>Book.TryGetValue(c.Id,out var ability)?c with {Abilities=[ability]}:c;
}
