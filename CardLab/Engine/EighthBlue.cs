namespace CardLab;

internal static class EighthBlue
{
    static Ability Plan(Timing when,EffectPlan actions)=>new(when,Operation.Sequence,1,Plan:actions);
    static Ability Run(Timing when,params Instruction[] steps)=>Plan(when,new(steps));
    static Ability Trigger(params Instruction[] steps)=>Run(Timing.Trigger,steps);
    static Ability Play(params Instruction[] steps)=>Run(Timing.Played,steps);
    static Ability Use(params Instruction[] steps)=>Run(Timing.Main,steps);
    static Ability Once(params Instruction[] steps)=>Plan(Timing.Main,new(steps,Once:true));
    static readonly Filter White=new(AnyTraits:["WhitebeardPirates","WhitebeardPiratesSubordinates","FormerWhiteBeardPirates"]);
    static readonly Filter Beasts=new(AnyTraits:["AnimalKingdomPirates"]);
    static readonly Filter Mom=new(AnyTraits:["BigMomPirates"]);
    static readonly Instruction Reveal=new(Operation.Reveal,2,Where:White);
    static readonly Instruction Return=new(Operation.ReturnDonCost),Two=new(Operation.ReturnDonCost,2);
    static readonly Instruction Draw=new(Operation.Draw),Add=new(Operation.AddDon),Rested=new(Operation.AddDon,RestedEntry:true);
    static readonly Instruction Either=new(Operation.HandTop,Mandatory:true,EitherDeckEnd:true);
    static readonly Instruction Trash=new(Operation.TrashSelf);
    static Instruction Top(int cost)=>new(Operation.DeployTop,Where:White with {Kind=CardKind.Character,MaxCost=cost});
    static Instruction Deploy(string name,int cost)=>new(Operation.Deploy,Where:new(Names:[name],Kind:CardKind.Character,MaxCost:cost));
    static Ability Next(string name,int cost,bool opponentOnly)=>Plan(Timing.KnockedOut,new([Return,
        Deploy(name,cost) with {Op=Operation.DeployFromDeck}],OwnTurnOnly:opponentOnly?false:null));

    public static readonly string[] Ids=[
        "OP08-044","OP08-045","OP08-046","OP08-049","OP08-050","OP08-052","OP08-053","OP08-054",
        "OP08-055","OP08-056","OP08-057","OP08-059","OP08-060","OP08-062","OP08-064","OP08-068",
        "OP08-069","OP08-070","OP08-071","OP08-073","OP08-074","OP08-075","OP08-076","OP08-077","OP08-079"];
    public static Card Define(Card c)=>c.Id switch{
        "OP08-044"=>c with {Abilities=[Once(Reveal,new(Operation.TurnBoost,Aim:Aim.Self,Value:2000))]},
        "OP08-045"=>c with {Modifiers=new(Protect:new(ProtectBy.TrashSelfDraw,SelfOnly:true,AnyKO:true))},
        "OP08-046"=>c with {Abilities=[Plan(Timing.OwnEffectLeave,new([new(Operation.OpponentHandBottom,MinEnemyHand:5),
            new(Operation.RestSelf,Mandatory:true)],Once:true,OwnTurnOnly:true))]},
        "OP08-049"=>c with {Abilities=[Play(new Instruction(Operation.ReorderTop,PublicReveal:true,RushOnMatch:White))]},
        "OP08-050"=>c with {Keywords=Keyword.Blocker,Abilities=[Play(Draw with {Count=2},Either,new(Operation.HandTop,Mandatory:true))]},
        "OP08-052"=>c with {Abilities=[Play(Top(4))]},
        "OP08-053"=>c with {Abilities=[Use(new Instruction(Operation.Search,3,Where:White with {OrName="Monkey.D.Luffy"},
            OrderRemainder:true,LeaderMatches:White)),Trigger(Draw)]},
        "OP08-054"=>c with {Abilities=[Run(Timing.Counter,new(Operation.CombatBoost,Aim:Aim.OwnField,Value:3000),Top(3))]},
        "OP08-055"=>c with {Abilities=[Use(Reveal,new(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:6)))]},
        "OP08-056"=>c with {Abilities=[Plan(Timing.AllyLeaves,new([Draw,Either],Once:true,OnLeave:White,OwnTurnOnly:true,EnemyEffectOnly:false)),
            Trigger(new Instruction(Operation.PlaySelf))]},
        "OP08-057"=>c with {Abilities=[Plan(Timing.Main,new([Two,Draw with {MaxHand=5}],Once:true,
            Alternative:[Two,new(Operation.ReduceCost,Aim:Aim.EnemyUnit,Value:2)]))]},
        "OP08-059"=>c with {Abilities=[Use(Trash,Deploy("King",7) with {LeaderMatches=Beasts,MinDon=10})]},
        "OP08-060"=>c with {Abilities=[Play(Return,new(Operation.GrantRush,Aim:Aim.Self,MinOppDon:5))]},
        "OP08-062"=>c with {Abilities=[Use(Trash,new(Operation.Deploy,Where:new(Kind:CardKind.Character,Names:["Charlotte Katakuri"],
            MinCost:3),LeaderMatches:Mom,MaxCostByEnemyDon:true))]},
        "OP08-064"=>c with {Abilities=[Once(Return,new(Operation.Deploy,Where:new(Kind:CardKind.Character,Names:["Biscuit Warrior"])))]},
        "OP08-068"=>c with {Abilities=[Run(Timing.KnockedOut,Rested),Trigger(Return,new(Operation.PlayTrigger))]},
        "OP08-069"=>c with {Abilities=[Play(Return,new(Operation.Discard),new(Operation.Heal),
            new(Operation.CharacterToLife,EnemyLifeEdges:true,Where:new(MaxCost:6)))]},
        "OP08-070"=>c with {Keywords=Keyword.Blocker,Abilities=[Run(Timing.KnockedOut,Return,Deploy("Viscount Hiyoko",5))]},
        "OP08-071"=>c with {Abilities=[Next("Baron Tamago",4,true)]},
        "OP08-073"=>c with {Abilities=[Next("Count Niwatori",6,false)]},
        "OP08-074"=>c with {Abilities=[Plan(Timing.Main,new([Rested with {Count=5,ReturnExcessAtEnd=true}],Once:true,UniqueName:true))]},
        "OP08-075"=>c with {Abilities=[Use(Return,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxCost:2)),new(Operation.HideAllLife)),Trigger(Add)]},
        "OP08-076"=>c with {Abilities=[Use(Add,Add with {MinEnemyBoard=1,EnemyBoardFilter=new(MinPower:6000)}),Trigger(Add)]},
        "OP08-077"=>c with {Abilities=[Use(Two,new(Operation.KnockOut,2,Aim.EnemyUnit,new(MaxCost:6),
            LeaderMatches:new(AnyTraits:["BigMomPirates","AnimalKingdomPirates"])))]},
        "OP08-079"=>c with {Abilities=[Once(new(Operation.DiscardCost),new(Operation.TrashEnemy,Aim:Aim.EnemyUnit,Where:new(MaxCost:7),
            OnlyOnEntry:true),new(Operation.OpponentDiscard))]},
        _=>throw new InvalidOperationException(c.Id)
    };
}
