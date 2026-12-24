namespace CardLab;

internal static class SeventhBlue
{
    static Ability At(Timing when,params Instruction[] steps)=>new(when,Operation.Sequence,1,Plan:new(steps));
    static Ability Play(params Instruction[] steps)=>At(Timing.Played,steps);
    static Ability Trigger(params Instruction[] steps)=>At(Timing.Trigger,steps);
    static Ability Counter(params Instruction[] steps)=>At(Timing.Counter,steps);
    static Ability Once(params Instruction[] steps)=>new(Timing.Main,Operation.Sequence,1,Plan:new(steps,Once:true));
    static Instruction Guard(int n)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:n);
    static readonly Filter Seven=new(AnyTraits:["SevenWarlords"]);
    static readonly Filter Island=new(AnyTraits:["KujaPirates","AmazonLily"]);
    static readonly Filter Foxy=new(AnyTraits:["FoxyPirates"]);
    static readonly Instruction Minus=new(Operation.ReturnDonCost),Add=new(Operation.AddDon),Rested=new(Operation.AddDon,RestedEntry:true);
    static Instruction Lock(Aim aim,CardKind kind)=>new(Operation.Freeze,Aim:aim,Where:new(Rested:true,Kind:kind),MinBoard:3,BoardFilter:Foxy);
    public static readonly string[] Ids=[
        "OP07-042","OP07-045","OP07-047","OP07-048","OP07-050","OP07-052","OP07-053",
        "OP07-055","OP07-056","OP07-057","OP07-058","OP07-059","OP07-061","OP07-063",
        "OP07-066","OP07-070","OP07-071","OP07-072","OP07-075","OP07-076","OP07-078"];
    public static Card Define(Card c)=>c.Id switch{
        "OP07-042"=>c with {Modifiers=new(LeaderMatches:Seven,SaveByBottom:new(ExcludedName:"Gecko Moria"))},
        "OP07-045"=>c with {Abilities=[Play(new Instruction(Operation.Deploy,Where:Seven with {Kind=CardKind.Character,MaxCost=4,ExcludedName="Jinbe"}))]},
        "OP07-047"=>c with {Abilities=[At(Timing.Main,new(Operation.ReturnSelf),new(Operation.OpponentHandBottom,MinEnemyHand:6))]},
        "OP07-048"=>c with {Abilities=[new(Timing.Main,Operation.Sequence,1,Plan:new([new(Operation.PayDon,2),
            new(Operation.DeployTop,Where:Seven with {Kind=CardKind.Character,MaxCost=4},RestedEntry:true,BottomOnly:true)],Once:true,MinActiveDon:2))]},
        "OP07-050"=>c with {Abilities=[Play(new Instruction(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:3),MinBoard:2,BoardFilter:Island))]},
        "OP07-052"=>c with {Abilities=[Play(new Instruction(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:2),MinBoard:2,BoardFilter:Island))]},
        "OP07-053"=>c with {Keywords=Keyword.Blocker,Abilities=[Play(new(Operation.Draw,2),new(Operation.HandTop,Mandatory:true,EitherDeckEnd:true),
            new(Operation.HandTop,Mandatory:true))]},
        "OP07-055"=>c with {Abilities=[Counter(Guard(4000),new(Operation.Bounce,Aim:Aim.Ally)),
            Trigger(new(Operation.ReturnCost),new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:5)))]},
        "OP07-056"=>c with {Abilities=[Counter(new(Operation.ReturnCost,Where:new(MinCost:2)),Guard(4000)),
            Trigger(new(Operation.Draw,2),new(Operation.HandBottom),new(Operation.HandBottom))]},
        "OP07-057"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.TurnBoost,Aim:Aim.OwnField,Where:Seven,Value:2000,AlsoUnblockable:true)),
            Trigger(new Instruction(Operation.Draw))]},
        "OP07-058"=>c with {Abilities=[new(Timing.Main,Operation.Sequence,1,Plan:new([new(Operation.DiscardCost,RestSource:true),
            new(Operation.Bounce,Aim:Aim.Ally,Where:Island,LeaderMatches:new(AnyTraits:["KujaPirates"]))],Once:false))]},
        "OP07-059"=>c with {Abilities=[At(Timing.Attack,Minus with {Count=3},Lock(Aim.EnemyField,CardKind.Leader),Lock(Aim.EnemyUnit,CardKind.Character))]},
        "OP07-061"=>c with {Abilities=[Play(Minus,new(Operation.Draw,LeaderMatches:new(AnyTraits:["VinsmokeFamily"])))]},
        "OP07-063"=>c with {Abilities=[Play(Minus,new(Operation.NoAttack,Aim:Aim.EnemyUnit,Where:new(MaxCost:6),LeaderMatches:Foxy))]},
        "OP07-066"=>c with {Keywords=Keyword.Blocker,Abilities=[Play(Rested with {NoMoreDon=true})]},
        "OP07-070"=>c with {Abilities=[Play(new Instruction(Operation.Deploy,Where:Foxy with {Kind=CardKind.Character,MaxCost=4},NoMoreDon:true))]},
        "OP07-071"=>c with {Modifiers=new(OpponentOnly:true,LeaderMatches:Foxy,EnemyCharacterAura:-1000),Abilities=[Once(Rested)]},
        "OP07-072"=>c with {Abilities=[Play(Minus,new(Operation.Search,5,Where:Foxy),
            new(Operation.Deploy,Where:new(Kind:CardKind.Character,Color:"Purple",MaxBasePower:4000)))]},
        "OP07-075"=>c with {Abilities=[Counter(Minus,new(Operation.ReducePower,Aim:Aim.EnemyField,Where:new(Kind:CardKind.Leader),Value:2000),
            new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:2000))]},
        "OP07-076"=>c with {Abilities=[Counter(Minus,Guard(2000),new(Operation.Rest,Aim:Aim.EnemyUnit)),Trigger(Add)]},
        "OP07-078"=>c with {Abilities=[At(Timing.Main,new Instruction(Operation.Ready,Aim:Aim.OwnField,Where:new(Names:["Foxy"]),NoMoreDon:true)),Trigger(Add)]},
        _=>throw new InvalidOperationException(c.Id)
    };
}
