using static CardLab.GreenActions;

namespace CardLab;

internal static class FifteenthGreen
{
    public static readonly string[] Ids=["OP15-001","OP15-002","OP15-003","OP15-008","OP15-009","OP15-014","OP15-017","OP15-019","OP15-021","OP15-022","OP15-023","OP15-024","OP15-025","OP15-026","OP15-032","OP15-035","OP15-037","OP15-038","OP15-039"];
    static Filter East=>new(AnyTraits:["EastBlue"]);
    static Filter Dressrosa=>new(AnyTraits:["Dressrosa"]);
    static Instruction Down(int power)=>new(Operation.ReducePower,Aim:Aim.EnemyUnit,Value:power);
    static Ability Redirect(bool rested)=>Act(new(Operation.RivalDonCost),new(Operation.GiveEitherDon,RestedEntry:rested));
    static Ability DiscardBoost(Timing timing)=>At(timing,new([new(Operation.DiscardAny,Where:new(Kind:CardKind.Event,OrStage:true)),
        new(Operation.CombatPerCard,Aim:Aim.OwnField,Value:1000,Where:new(Kind:CardKind.Leader))]));
    public static Card Define(Card c)=>c.Id switch{
        "OP15-001"=>With(c with {Modifiers=new(MinAttached:1,OpponentOnly:true,OnlyFriendlyCharacters:East,EnemyCharacterAura:-2000)},
            Act(new Instruction(Operation.Rest,Aim:Aim.EnemyUnit,Where:new(MinAttached:2)))),
        "OP15-002"=>With(c,DiscardBoost(Timing.Attack),DiscardBoost(Timing.OpponentAttack),At(Timing.Main,new([Draw],MinEventPlayed:3))),
        "OP15-003"=>With(c with {Modifiers=new(SaveByDiscard:new(OnlyKO:true,AnyKO:true,Payment:new(Kind:CardKind.Character,MaxPower:6000)))},Redirect(true)),
        "OP15-008"=>With(c,Played(new(Operation.GiveRivalDonFromField,3,RestedEntry:true),new(Operation.GrantRush,Aim:Aim.Self)),
            At(Timing.Main,new([new(Operation.WeakenByGiven)],EntryTurnOnly:true))),
        "OP15-009"=>c with {Modifiers=new(SaveAllBySelfPower:new(MaxBasePower:7000),ChargeLeaderForSave:true,RepeatPowerSave:true)},
        "OP15-014"=>With(c with {Modifiers=new(SaveByDiscard:new(OnlyKO:true,AnyKO:true,Payment:new(Kind:CardKind.Event)))},
            Played(new Instruction(Operation.InvokeHandEvent,Where:new(Kind:CardKind.Event,AnyTraits:["Dressrosa"],MaxOriginalCost:3)))),
        "OP15-017"=>With(c with {Keywords=Keyword.Blocker},Redirect(true)),
        "OP15-019"=>With(c,Act(Draw,new(Operation.LeaderBonus,Aim:Aim.Leader,Value:1000)),Trigger(Down(4000))),
        "OP15-021"=>With(c with {Modifiers=new(Discount:new(3,MinTrashEvents:4))},Act(Down(3000)),Counter(Down(3000))),
        "OP15-022"=>With(c with {Modifiers=new(DelayDeckOut:true)},Act(new(Operation.Mill,4),new(Operation.Ready,Aim:Aim.Ally,EmptyDeck:true))),
        "OP15-023"=>With(c,At(Timing.KnockedOut,new([new(Operation.FreezeAny,2)])),Redirect(false)),
        "OP15-024"=>With(c with {Modifiers=new(OpponentOnly:true,Blocker:true,IgnoreUnitRest:true)},
            At(Timing.KnockedOut,new([new(Operation.Rest,Aim:Aim.EnemyField,Where:new(MaxCost:7))]))),
        "OP15-025"=>With(c with {Keywords=Keyword.Blocker},Played(new(Operation.GiveRivalDonFromField,2),
            new(Operation.EndFreeze,Where:new(Rested:true,MinAttached:3)))),
        "OP15-026"=>With(c,Played(new Instruction(Operation.Search,3,Where:East)),Act(new(Operation.TrashSelf),new(Operation.GiveRivalDonFromField,RestedEntry:true))),
        "OP15-032"=>With(c,Played(new Instruction(Operation.RestCardsOrDon,IncludeLeaderStage:true)),Act(new(Operation.TrashSelf),
            new(Operation.Ready,Aim:Aim.Ally,Where:new(MaxOriginalCost:8),LeaderMatches:new(AnyTraits:["StrawHatCrew"])))),
        "OP15-035"=>c with {Modifiers=new(Protect:new(ProtectBy.RestPair,new(MaxBasePower:7000)))},
        "OP15-037"=>With(c,Act(new Instruction(Operation.Search,5,Where:East with {ExcludedName="The Outcome Will Tell Us Who's Strong and Who's Weak"})),Trigger(Draw)),
        "OP15-038"=>With(c,Act(new Instruction(Operation.Freeze,Aim:Aim.EnemyUnit,Where:new(Rested:true,MaxCost:8,MinAttached:2))),
            Counter(new Instruction(Operation.CombatBoost,Aim:Aim.OwnField,Where:new(Names:["Krieg"]),Value:4000))),
        "OP15-039"=>With(c with {Modifiers=new(CantAttack:true)},At(Timing.Main,new([new(Operation.ReturnCost,RestSource:true,Where:Dressrosa),
            Deploy(Dressrosa with {MinCost=3,MaxCost=3})],Once:false))),
        _=>throw new ArgumentException(c.Id)
    };
}
