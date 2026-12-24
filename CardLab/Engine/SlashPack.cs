namespace CardLab;

// Additions for the Mihawk and red/green Luffy lists. Numeric print data and
// trait tokens stay with the reviewed table. Timing and choices belong to Referee.
internal static class SlashPack
{
    sealed record Entry(string Name,string? Attribute,Ability[]? Abilities=null,
        int Life=0,Keyword Keywords=Keyword.None,Continuous? Modifiers=null);

    const string Wano="LandOfWano",Supernovas="Supernovas",Mihawk="Dracule Mihawk",
        Luffy="Monkey.D.Luffy",Hiyori="Kouzuki Hiyori",Otama="Otama",Ark="The Ark Noah";
    static readonly Filter Down=new(Rested:true);
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Instruction Discard=new(Operation.Discard);
    static readonly Instruction SmallCharacter=new(Operation.Deploy,
        Where:new(Kind:CardKind.Character,MaxBasePower:2000));
    static readonly Instruction RestTwo=new(Operation.RestCost,2);
    static readonly Instruction ReadyTwo=new(Operation.ReadyDon,2);

    static Ability At(Timing timing,EffectPlan plan,int attached=0)=>
        new(timing,Operation.Sequence,1,MinAttached:attached,Plan:plan);
    static Ability Run(Timing timing,params Instruction[] steps)=>At(timing,new(steps));
    static Ability ForMihawk(Timing timing,Instruction step)=>At(timing,new([step],LeaderNames:[Mihawk]));
    static Ability Cavendish(Timing timing)=>At(timing,new([ReadyTwo],RequiresLeaderTrait:Supernovas,UniqueName:true));
    static Instruction Search(Filter where)=>new(Operation.Search,5,Where:where);

    static readonly Dictionary<string,Entry> Book=new(StringComparer.Ordinal)
    {
        ["OP14-020"]=new(Mihawk,"Slash",[
            At(Timing.Main,new([new(Operation.RestCost),new(Operation.ReadyDon,3),
                new(Operation.LockHandDeploy)],EitherCharacterCost:5))
        ],Life:5,Modifiers:new(EnemyLeaderAttribute:"Slash",AttributePower:1000)),
        ["OP13-001"]=new(Luffy,"Strike",[
            At(Timing.OpponentAttack,new([new(Operation.PayAnyDon,5),
                new(Operation.CombatPerDon,Aim:Aim.OwnField,Where:new(AnyTraits:["StrawHatCrew"]),Value:2000)],
                MaxActiveDon:5),attached:1)
        ],Life:4),

        ["EB01-012"]=new("Cavendish","Slash",[Cavendish(Timing.Played),Cavendish(Timing.Attack)]),
        ["EB01-013"]=new(Hiyori,"Wisdom",[
            Run(Timing.Main,new(Operation.TrashSelf),
                new(Operation.Deploy,Where:new(MaxCost:5,AnyTraits:[Wano],ExcludedName:Hiyori)),Draw)
        ]),
        ["EB05-001"]=new("Jewelry Bonney","Special",[
            At(Timing.Played,new([Draw with {Count=2},SmallCharacter,SmallCharacter],RequiresLeaderTrait:Supernovas)),
            Run(Timing.Main,new Instruction(Operation.ThroughDebuff,Aim:Aim.EnemyField,Where:new(MinPower:6000),Value:1000))
        ]),
        ["OP06-033"]=new("Vander Decken IX","Ranged",[
            Run(Timing.Played,new(Operation.DiscardCost,Where:new(AnyTraits:["FishMan"],Names:[Ark]),StageAlternative:Ark),
                new(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:Down))
        ]),
        ["OP07-022"]=new(Otama,"Special",[
            Run(Timing.Played,Search(new(AnyTraits:[Wano],Color:"Green",ExcludedName:Otama)))
        ]),
        ["OP07-026"]=new("Jewelry Bonney","Special",[
            Run(Timing.Played,new Instruction(Operation.FreezeOne,Aim:Aim.EnemyUnit,Where:Down))
        ]),
        ["OP12-023"]=new("Kawamatsu","Slash"),
        ["OP12-034"]=new("Perona","Special",[
            At(Timing.Played,new([Search(new(Attribute:"Slash",OrEventColor:"Green"))],
                LeaderMatches:new(Attribute:"Slash")))
        ]),
        ["OP13-031"]=new("Trafalgar Law","Slash",[
            Run(Timing.Played,new(Operation.ReturnCost),new(Operation.Deploy,Where:new(MaxCost:5),RestedEntry:true))
        ],Modifiers:new(BlockerAtLife:1)),
        ["OP14-013"]=new(Luffy,"Strike",[
            Run(Timing.Played,Search(new(AnyTraits:[Supernovas],ExcludedName:Luffy))),
            Run(Timing.Attack,new Instruction(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:1000))
        ]),
        ["OP14-031"]=new("Nami","Special",[
            Run(Timing.Played,new(Operation.Rest,2,Aim.EnemyUnit,new(MaxCost:8)),new(Operation.EndReadyDon,5))
        ],Keywords:Keyword.Blocker),
        ["ST30-004"]=new("Emporio.Ivankov","Special",[
            Run(Timing.Played,new(Operation.Reveal,2,Where:new(Kind:CardKind.Character,MinBasePower:6000,MaxBasePower:6000)),
                Draw with {Count=3},Discard,Discard)
        ]),

        ["OP01-055"]=new("You Can Be My Samurai!!",null,[
            Run(Timing.Main,RestTwo with {Where=new(Kind:CardKind.Character)},Draw with {Count=2})
        ]),
        ["OP06-038"]=new("The Billion-fold World Trichiliocosm",null,[
            Run(Timing.Counter,new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Value:2000,DoubleAtRested:8)),
            Run(Timing.Trigger,new Instruction(Operation.KnockOut,Aim:Aim.EnemyUnit,Where:Down with {MaxCost=3}))
        ]),
        ["OP08-036"]=new("Electrical Luna",null,[
            Run(Timing.Main,new Instruction(Operation.Freeze,Aim:Aim.EnemyUnit,Where:Down with {MaxCost=7},All:true)),
            Run(Timing.Trigger,new Instruction(Operation.Rest,Aim:Aim.EnemyUnit))
        ]),
        ["OP13-040"]=new("I Know You're Strong... So I'll Go All Out from the Very Start!!!",null,[
            Run(Timing.Main,new(Operation.PayDon,2),new(Operation.Freeze,2,Aim.EnemyUnit,Down with {MaxCost=7})),
            Run(Timing.Counter,new Instruction(Operation.LeaderCombatBoost,Value:3000))
        ]),
        ["OP14-038"]=new("I Never Bother to Remember the Faces of Trash",null,[
            Run(Timing.Main,RestTwo,Draw,new(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MaxBasePower:7000))),
            Run(Timing.Counter,new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Kind:CardKind.Leader),Value:3000))
        ]),
        ["OP14-039"]=new("Coffin Boat",null,[
            ForMihawk(Timing.Played,Draw),ForMihawk(Timing.End,new(Operation.ReadyDon))
        ])
    };

    public static string[] Ids=>[..Book.Keys];

    public static Card Define(Card c)
    {
        if(Book.TryGetValue(c.Id,out var e))
            return c with {Name=e.Name,Attribute=e.Attribute,Abilities=e.Abilities,
                Life=e.Life,Keywords=e.Keywords,Modifiers=e.Modifiers};
        // Previously reviewed cards that can be seen by Perona's attribute search.
        return c.Id switch {
            "ST32-001" or "ST32-002" or "OP17-022"=>c with {Attribute="Slash"},
            "OP17-031"=>c with {Attribute="Ranged"},
            "OP13-016"=>c with {Attribute="Strike"},
            _=>c
        };
    }
}
