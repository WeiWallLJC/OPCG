namespace CardLab;

internal static class FirstBlue
{
    static Ability At(Timing timing,EffectPlan plan,int don=0)=>
        new(timing,Operation.Sequence,1,MinAttached:don,Plan:plan);
    static Ability Run(Timing timing,params Instruction[] steps)=>At(timing,new(steps));
    static Ability Play(Instruction step)=>Run(Timing.Played,step);
    static Ability Attack(Instruction step)=>At(Timing.Attack,new([step]),1);
    static readonly Filter Baroque=new(AnyTraits:["BaroqueWorks"]);
    static readonly Filter Seven=new(AnyTraits:["SevenWarlords"]);
    static readonly Instruction TopFive=new(Operation.ReorderTop,5);
    static readonly Instruction DrawFive=new(Operation.Draw,MaxHand:5);
    static readonly Instruction PlayAgent=new(Operation.Deploy,Where:Baroque with {Kind=CardKind.Character,MaxCost=3});
    static readonly Ability FromLife=Run(Timing.Trigger,new Instruction(Operation.PlaySelf));
    static Instruction Bottom(int cost)=>new(Operation.SendBottom,Aim:Aim.BothCharacters,Where:new(MaxCost:cost));
    static Instruction Return(int cost,bool active=false)=>new(Operation.Bounce,Aim:Aim.BothCharacters,
        Where:new(MaxCost:cost,Rested:active?false:null));
    static Instruction Guard(int boost)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:boost);

    public static readonly string[] Ids=[
        "OP01-060","OP01-061","OP01-062","OP01-063","OP01-064","OP01-067","OP01-068","OP01-069",
        "OP01-070","OP01-071","OP01-072","OP01-073","OP01-074","OP01-077","OP01-078","OP01-079",
        "OP01-082","OP01-083","OP01-084","OP01-085","OP01-086","OP01-087","OP01-088","OP01-089"
    ];
    public static Card Define(Card c)=>c.Id switch{
        "OP01-060"=>c with {Abilities=[At(Timing.Attack,new([new(Operation.PayDon),
            new(Operation.DeployTop,Where:Seven with {Kind=CardKind.Character,MaxCost=4},RestedEntry:true,TopOnly:true)]),2)]},
        "OP01-061"=>c with {Abilities=[At(Timing.EnemyKO,new([new(Operation.AddDon)],OwnTurnOnly:true,Once:true),1)]},
        "OP01-062"=>c with {Abilities=[At(Timing.OwnEvent,new([new(Operation.Draw,MaxHand:4,OptionalTarget:true)],Once:true),1)]},
        "OP01-063"=>c with {Abilities=[At(Timing.Main,new([new(Operation.RestSelf),
            new(Operation.RevealEnemyHand,Where:new(Kind:CardKind.Event)),new(Operation.OppLifeBottom)]),1)]},
        "OP01-064"=>c with {Abilities=[At(Timing.Attack,new([new(Operation.DiscardCost),
            new(Operation.Bounce,Aim:Aim.EnemyUnit,Where:new(MaxCost:3))]),1)]},
        "OP01-067"=>c with {Keywords=Keyword.Banish,Modifiers=new(MinAttached:1,
            HandDiscount:new(1,new(Kind:CardKind.Event,Color:"Blue")))},
        "OP01-068"=>c with {Modifiers=new(OwnDoubleAtHand:5)},
        "OP01-069"=>c with {Abilities=[Run(Timing.KnockedOut,new Instruction(Operation.DeployFromDeck,
            Where:new(Kind:CardKind.Character,Names:["Smiley"])))]},
        "OP01-070"=>c with {Abilities=[Play(Bottom(7))]},
        "OP01-071"=>c with {Abilities=[Play(Bottom(3)),FromLife]},
        "OP01-072"=>c with {Modifiers=new(MinAttached:1,OwnPowerPerHand:1000)},
        "OP01-073"=>c with {Keywords=Keyword.Blocker,Abilities=[Play(TopFive)]},
        "OP01-074"=>c with {Keywords=Keyword.Blocker,Abilities=[Run(Timing.KnockedOut,
            new Instruction(Operation.Deploy,Where:new(Kind:CardKind.Character,Names:["Pacifista"],MaxCost:4)))]},
        "OP01-077"=>c with {Abilities=[Play(TopFive)]},
        "OP01-078"=>c with {Keywords=Keyword.Blocker,Abilities=[Attack(DrawFive),At(Timing.Blocked,new([DrawFive]),1)]},
        "OP01-079"=>c with {Keywords=Keyword.Blocker,Abilities=[At(Timing.KnockedOut,
            new([new(Operation.Recover,Where:new(Kind:CardKind.Event))],LeaderMatches:Baroque))]},
        "OP01-082"=>c with {Abilities=[FromLife]},
        "OP01-083"=>c with {Modifiers=new(MinAttached:1,LeaderMatches:Baroque,
            OwnPowerPerTrashGroup:new(2,1000,new(Kind:CardKind.Event)))},
        "OP01-084"=>c with {Abilities=[Attack(new(Operation.Search,5,Where:Baroque with {Kind=CardKind.Event}))]},
        "OP01-085"=>c with {Abilities=[At(Timing.Played,new([new(Operation.NoAttack,Aim:Aim.EnemyUnit,
            Where:new(MaxCost:4))],LeaderMatches:Baroque))]},
        "OP01-086"=>c with {Abilities=[Run(Timing.Counter,Guard(4000),Return(3,true)),Run(Timing.Trigger,Return(4))]},
        "OP01-087"=>c with {Abilities=[Run(Timing.Counter,PlayAgent),Run(Timing.Trigger,PlayAgent)]},
        "OP01-088"=>c with {Abilities=[Run(Timing.Counter,Guard(2000),new(Operation.ReorderTop,3)),
            Run(Timing.Trigger,new(Operation.Draw,2),new(Operation.Discard))]},
        "OP01-089"=>c with {Abilities=[At(Timing.Counter,new([Return(5)],LeaderMatches:Seven))]},
        _=>throw new ArgumentException(c.Id)
    };
}
