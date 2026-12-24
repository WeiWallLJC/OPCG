namespace CardLab;

// This file is a card pack. It has no access to the running game, player state or policy.
public static class DuelEffects
{
    static readonly string[] White=["WhitebeardPirates","FormerWhiteBeardPirates","WhitebeardPiratesSubordinates"];
    static readonly string[] RedHair=["RedHairedPirates","RedHairedPiratesAllies"];
    static readonly Filter Down=new(Rested:true);
    static readonly Instruction Draw=new(Operation.Draw);
    static readonly Filter Eight=new(Kind:CardKind.Character,MinBasePower:8000,MaxBasePower:8000);
    static readonly Instruction ShowOne=new(Operation.Reveal,Where:Eight);
    static readonly Instruction RestOneCard=new(Operation.RestCost);
    static readonly Instruction DiscardEight=new(Operation.DiscardCost,Where:Eight);
    static readonly Instruction RedSearch=new(Operation.Search,5,Where:new(AnyTraits:White,Names:["Monkey.D.Luffy"]));
    static readonly Instruction GreenSearch=new(Operation.Search,3,Where:new(AnyTraits:RedHair));
    static readonly Instruction KoSmall=new(Operation.KnockOut,2,Aim.EnemyUnit,new(MaxBasePower:2000));
    static readonly string[] WhiteWano=[..White,"LandOfWano"];
    static readonly Filter WanoLeader=new(Names:["Edward.Newgate"],AnyTraits:["LandOfWano"]);
    static readonly Instruction KoOne=KoSmall with {Count=1};
    static readonly Instruction DeployWhite=new(Operation.Deploy,Where:Eight with {AnyTraits=White});
    static readonly Ability TriggerPower=Run(Timing.Trigger,new Instruction(Operation.LeaderTurnBoost,Value:1000));
    static readonly Filter Prisoner=new(Names:["Prisoner of Impel Down"]);
    static readonly Instruction PlayPrisoner=new(Operation.Deploy,Where:Prisoner);
    static readonly Instruction ReturnTwo=new(Operation.ReturnCost,Where:new(MinCost:2));
    static Instruction Counter(int power)=>new(Operation.CombatBoost,Aim:Aim.OwnField,Value:power);
    static readonly Instruction KoSix=new(Operation.KnockOut,1,Aim.EnemyUnit,Down with {MaxCost=6});
    static Instruction Rest(int n,int? cost=null)=>new(Operation.Rest,n,Aim.EnemyUnit,new(MaxCost:cost));
    static Ability Run(Timing t,params Instruction[] steps)=>new(t,Operation.Sequence,1,Plan:new(steps));
    static Ability Play(params Instruction[] steps)=>Run(Timing.Played,steps);
    static readonly Dictionary<string,Ability[]> Book=new()
    {
        ["OP17-001"]=[new(Timing.OpponentAttack,Operation.Sequence,1,Plan:new(
            [new(Operation.DiscardCost),Counter(4000)],Once:true))],
        ["OP17-003"]=[new(Timing.Played,Operation.Sequence,1,Plan:new(
            [new(Operation.ReducePower,Aim:Aim.EnemyUnit,Where:Down,Value:6000)],LeaderMatches:WanoLeader))],
        ["OP17-004"]=[Play(new Instruction(Operation.GrantRush,Aim:Aim.Ally,Where:new(AnyTraits:WhiteWano)))],
        ["OP17-007"]=[new(Timing.Played,Operation.Sequence,1,Plan:new(
            [new(Operation.Deploy,Where:new(MaxBasePower:6000,AnyTraits:WhiteWano))],LeaderMatches:WanoLeader))],
        ["OP17-008"]=[new(Timing.Played,Operation.Sequence,1,Plan:new(
            [new(Operation.SetBase,Aim:Aim.Leader,Value:8000)],LeaderNames:["Edward.Newgate"]))],
        ["OP17-009"]=[Play(KoOne)],
        ["OP17-014"]=[Play(KoOne),Run(Timing.OpponentAttack,new(Operation.TrashSelf),new(Operation.LeaderCombatBoost,Value:1000))],
        ["OP16-019"]=[Run(Timing.Main,DeployWhite,DeployWhite),TriggerPower],
        ["OP17-019"]=[Run(Timing.Main,RedSearch with {Where=new(AnyTraits:White)}),TriggerPower],
        ["OP16-041"]=[new(Timing.AllyLeaves,Operation.Sequence,1,MinAttached:1,Plan:new(
            [PlayPrisoner],Once:true,OnLeave:new(AnyTraits:["ImpelDown"])))],
        ["OP16-045"]=[Play(ReturnTwo,new(Operation.Deploy,Where:new(MaxCost:2,AnyTraits:["ImpelDown"])))],
        ["OP16-048"]=[new(Timing.Played,Operation.Sequence,1,Plan:new([Draw,PlayPrisoner],RequiresLeaderTrait:"ImpelDown")),
            new(Timing.OpponentAttack,Operation.Sequence,1,Plan:new(
                [new(Operation.GrantBlocker,Aim:Aim.Ally,Where:Prisoner)],Once:true))],
        ["OP16-050"]=[Play(ReturnTwo,Draw with {Count=2},new(Operation.Discard))],
        ["OP16-054"]=[Play(Draw)],
        ["OP16-056"]=[Run(Timing.Main,new(Operation.TrashSelf),Draw with {Count=2},new(Operation.NoAttack,Aim:Aim.EnemyUnit,Where:new(MaxCost:9)))],
        ["OP16-058"]=[new(Timing.Main,Operation.Sequence,1,Plan:new([new(Operation.SetFieldBase,Where:Prisoner,Value:7000)],MinDon:10)),
            new(Timing.Counter,Operation.CombatBoost,4000,Aim.Defender,CounterTarget:new(Names:["Buggy"]))],
        ["OP16-001"]=[Run(Timing.Main,new Instruction(Operation.GrantRush,1,Aim.Ally,
            new(MinPower:8000,AnyTraits:White,Names:["Monkey.D.Luffy"])))],
        ["OP13-016"]=[new(Timing.Played,Operation.Sequence,1,Plan:new(
            [new(Operation.Search,4,Where:new(MinCost:3))],LeaderNames:["Portgas.D.Ace","Sabo","Monkey.D.Luffy"]))],
        ["OP16-003"]=[Play(ShowOne with {Count=2},new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:6000))],
        ["OP16-011"]=[Play(ShowOne,Draw),Run(Timing.Attack,KoSmall) with {MinAttached=1}],
        ["OP16-014"]=[Run(Timing.KnockedOut,DiscardEight,new(Operation.Revive))],
        ["OP16-015"]=[Run(Timing.OpponentAttack,DiscardEight,new(Operation.SetBase,Aim:Aim.SelfAndLeader,Value:7000))],
        ["OP16-020"]=[Run(Timing.Main,ShowOne with {Pay=1},Draw),
            Run(Timing.Counter,new(Operation.DiscardCost),Counter(3000))],
        ["OP16-021"]=[new(Timing.Played,Operation.Sequence,1,Plan:new([new(Operation.SearchHidden,3)],RequiresLeaderTrait:"WhitebeardPirates")),
            Run(Timing.Main,new(Operation.TrashSelf),new(Operation.AttachRested))],
        ["OP16-118"]=[Play(RedSearch),Run(Timing.KnockedOut,RedSearch)],
        ["OP17-005"]=[new(Timing.Played,Operation.Sequence,1,Plan:new(
            [new(Operation.SetBase,Aim:Aim.Leader,Value:8000)],MaxLeaderColors:1))],
        ["OP17-016"]=[Play(KoSmall)],
        ["OP17-018"]=[Run(Timing.Main,new(Operation.PayDon,2),new(Operation.StageKO)),
            new(Timing.Counter,Operation.Sequence,1,Plan:new([Counter(4000)],BoardFilter:new(MinBasePower:8000),MinBoard:2))],
        ["OP17-032"]=[Play(GreenSearch)],
        ["OP17-033"]=[Play(GreenSearch),Run(Timing.OpponentAttack,new(Operation.TrashSelf),new(Operation.Rest,Aim:Aim.EnemyField))],
        ["OP17-037"]=[Run(Timing.Main,GreenSearch with {Count=5}),Run(Timing.Counter,RestOneCard,Counter(3000))],
        ["ST24-004"]=[Play(new(Operation.RestFreeze,Aim:Aim.EnemyUnit),new(Operation.LeaderBonus,Aim:Aim.Leader,Value:2000,MinRestedEnemies:2))],
        ["ST32-001"]=[Play(RestOneCard with {LeaderAttribute="Slash"},Draw with {Count=2},new(Operation.Discard))],
        ["ST32-002"]=[Play(Draw,new(Operation.NoRest,Aim:Aim.EnemyUnit,Where:new(MaxCost:6)))],
        ["OP17-020"]=[new(Timing.Main,Operation.Sequence,1,DonCost:1,
            Plan:new([new(Operation.Freeze,1,Aim.EnemyUnit,Down)],AllowDiscardInstead:true))],
        ["OP17-022"]=[Play(new(Operation.ReadyDon,2),new(Operation.Rest,Aim:Aim.EnemyUnit,All:true))],
        ["OP17-027"]=[new(Timing.Played,Operation.Sequence,1,Plan:new([Draw,Rest(2)],RequiresLeaderTrait:"RedHairedPirates"))],
        ["OP17-028"]=[Play(KoSix)],
        ["OP17-029"]=[Play(new(Operation.ReadyDon),Rest(2,2))],
        ["OP17-031"]=[Play(Draw,Rest(1,8)),Run(Timing.End,new Instruction(Operation.Ready,1,Aim.Ally,Down with {AnyTraits=RedHair}))],
        ["OP17-036"]=[Run(Timing.Main,new(Operation.PayDon,6),Rest(1),KoSix with {Count=2}),
            new(Timing.Counter,Operation.CombatBoost,4000,Aim.Defender,CounterTarget:new(Names:["Shanks"]))],
        ["ST16-004"]=[Play(KoSix with {Where=Down})]
    };
    static readonly Dictionary<string,Keyword> Keywords=new()
    {
        ["OP17-003"]=Keyword.RushCharacter,["OP09-118"]=Keyword.Rush,
        ["OP16-044"]=Keyword.Blocker,["OP16-045"]=Keyword.Blocker,["OP16-050"]=Keyword.Blocker,
        ["OP16-005"]=Keyword.Blocker,["OP16-017"]=Keyword.Blocker,["OP17-022"]=Keyword.Rush,["OP17-027"]=Keyword.RushCharacter,
        ["OP17-028"]=Keyword.Blocker,["OP17-029"]=Keyword.Blocker
    };
    static readonly Dictionary<string,PassivePower> Continuous=new()
    {
        ["OP16-017"]=new(new(MinCost:8,AnyTraits:White),-4000)
    };
    static readonly Dictionary<string,Continuous> Modifiers=new()
    {
        ["OP09-118"]=new(BlockWin:true),["OP17-009"]=new(EnemyTurnPower:3000),
        ["OP16-054"]=new(OwnTurnPower:3000,MinAttached:1,MinHand:5),
        ["OP16-003"]=new(LeaderTurnPower:2000,LeaderTurnKeyword:Keyword.DoubleAttack),
        ["OP16-005"]=new(Discount:new(3,Friendly:new(MinPower:8000,AnyTraits:White))),
        ["OP16-014"]=new(Protect:new(ProtectBy.KnockOutSelf)),
        ["OP16-015"]=new(Discount:new(2,MinDon:6,LeaderContains:"Ace")),
        ["OP16-118"]=new(CounterAtPower:8000,SetCounter:2000),
        ["OP17-005"]=new(Discount:new(4,Enemy:new(MinPower:10000))),
        ["OP17-021"]=new(Protect:new(ProtectBy.RestCard,new(AnyTraits:RedHair)))
    };
    public static Card Define(Card printed)=>printed with {
        Attribute=printed.Id switch {"OP17-020" or "OP16-041"=>"Slash","OP16-001" or "OP17-001"=>"Special",_=>printed.Attribute},
        CopyLimit=printed.Id=="OP16-042"?50:printed.CopyLimit,
        Modifiers=Modifiers.GetValueOrDefault(printed.Id)??printed.Modifiers,
        Abilities=Book.GetValueOrDefault(printed.Id)??printed.Abilities,
        Keywords=Keywords.GetValueOrDefault(printed.Id,printed.Keywords),
        Passive=Continuous.GetValueOrDefault(printed.Id)??printed.Passive
    };
}
