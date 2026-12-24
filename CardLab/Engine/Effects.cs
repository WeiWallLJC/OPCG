namespace CardLab;

// Name and trait alternatives form a union. Numerical and posture predicates are conjunctive.
// Only base-stat filters are legal inside continuous power conditions, to avoid cyclic evaluation.
public sealed record Filter(bool? Rested=null,int? MinCost=null,int? MaxCost=null,int? MinPower=null,
    int? MaxBasePower=null,string[]? AnyTraits=null,string[]? Names=null,
    int? MinBasePower=null,CardKind? Kind=null,string? Attribute=null,string? Color=null,string? ExcludedName=null,string? OrEventColor=null,string? OrName=null,
    int? MaxOriginalCost=null,bool? OrTrigger=null,int? MaxPower=null,bool? Blocker=null,string[]? AllTraits=null,int? MinAttached=null,bool? OrStage=null,
    int? MinOriginalCost=null,string? OrAttribute=null,bool? HasOnPlay=null,bool? CostEqualsAttached=null,bool? Vanilla=null,int? MaxOriginalPower=null,string[]? AnyAttributes=null,bool? NoAttackAction=null,bool? OrAnyEvent=null,bool? LeaderOrStage=null);
public sealed record PassivePower(Filter AbsentOnOwnField,int Delta);
public enum AuraWindow { Own, Opponent, Both }
public enum ProtectBy { RestCard, KnockOutSelf, FlipTopLife, RestSelf, TrashSelfDraw, TrashSelf, ReturnSelf, RestCharacterOnce, RestPair }
public enum LifeCount { Opponent, Combined, Own }
public sealed record Protection(ProtectBy Cost,Filter? Where=null,bool? OnlyKO=null,bool? AnyCause=null,bool? SelfOnly=null,bool? AnyKO=null,bool? OthersOnly=null);
public sealed record Discount(int Amount,Filter? Friendly=null,Filter? Enemy=null,int? MinDon=null,string? LeaderContains=null,bool? AfterHandTrash=null,int? RequiredDeficit=null,bool? RivalLostLife=null,int? MaxLeaderPower=null,int? RequiredTrash=null,int? MaxLife=null,int? MinEnemyRested=null,Filter? LeaderMatches=null,int? MinTrashEvents=null);
public sealed record CostReduction(int Amount,Filter Where);
public sealed record GroupPower(int Size,int Power,Filter Where);
public sealed record TrashBonus(int Threshold,int? MaxCost=null,int? Power=null,bool? DoubleAttack=null);
public sealed record Continuous(Discount? Discount=null,Protection? Protect=null,int? CounterAtPower=null,
    int? SetCounter=null,int? LeaderTurnPower=null,Keyword? LeaderTurnKeyword=null,
    int? EnemyTurnPower=null,int? OwnTurnPower=null,int? MinHand=null,int? MinAttached=null,bool? BlockWin=null,
    int? BlockerAtLife=null,string? EnemyLeaderAttribute=null,int? AttributePower=null,
    string? TrashRushTrait=null,int? FieldCost=null,bool? Unblockable=null,
    int? AlwaysBlockerDon=null,bool? TrashInsteadOfDamage=null,Filter? RivalCharacterPresent=null,Filter? SaveByLifeGroup=null,Filter? ShieldRivalRemoval=null,bool? ReturnDonOnKO=null,int? MinEitherBase=null,int? LeaderBaseAura=null,int? TrashCostMultiplier=null,Filter? NoAllyMatch=null,int? EnemyCount=null,int? LeaderColorCount=null,int? RushAtTrash=null,int? RushAtDon=null,int? RushAttached=null,int? BothTurnPower=null,int? MinTotalAttached=null,
    string? LeaderName=null,bool? RushCharacter=null,string[]? TrashNames=null,Filter? BlockerIfOther=null,
    int? UnblockableAttached=null,int? MinCharacters=null,int? FriendlyPower=null,Filter? FriendlyFilter=null,bool? WhileRested=null,
    int? BattleImmuneAtDon=null,string? BattleAttribute=null,int? BattleAttributePower=null,
    bool? EffectKOImmune=null,bool? DoubleAtZeroCost=null,bool? ImmuneVsLeader=null,int? MaxLife=null,int? DoubleAttached=null,
    Filter? LeaderMatches=null,int? MaxHand=null,int? MinTrash=null,int? MinTrashEvents=null,int? MinDon=null,int? MaxDon=null,bool? Blocker=null,
    Filter? FieldMatches=null,int? MinFieldCount=null,bool? SaveByLife=null,
    AuraWindow? FriendlyWindow=null,bool? OpponentOnly=null,int? TrashPerCost=null,string? BoostLeaderName=null,
    int? AllyBaseThreshold=null,int? ConditionalSelfPower=null,int? MinLife=null,int? MinRestedCards=null,
    int? EitherCharacterCost=null,bool? Rush=null,Filter? GrantBlockerTo=null,
    string? CountName=null,int? OwnPowerPerMatch=null,int? FriendlyCost=null,Filter? FriendlyCostFilter=null,
    int? AllyCostThreshold=null,int? AllyCostForPower=null,bool? OpponentEffectKOImmune=null,bool? FaceUpLifeToBottom=null,
    int? SaveByPower=null,bool? SaveByTopLifeEffect=null,bool? LifeAtMostRival=null,
    DiscardReplacement? SaveByDiscard=null,int? UnconditionalEnemyPower=null,bool? SuppressOwnOnPlay=null,
    int? RivalCharacterPower=null,Filter? ProtectBattleAllies=null,
    bool? AttackActive=null,string? ImmuneVsCharacterAttribute=null,
    int? MinRestedEnemies=null,string? OnlyAttackCharacterNamed=null,
    CostReduction? HandDiscount=null,int? OwnDoubleAtHand=null,int? OwnPowerPerHand=null,GroupPower? OwnPowerPerTrashGroup=null,
    int? RivalCharacterCost=null,bool? BanishAtZeroCost=null,
    int? RushAtPower=null,int? BanishAtPower=null,int? RushIfOtherPower=null,int? EnemyBaseForBattleImmunity=null,
    string? BattleAttributeImmunity=null,string? VulnerableCharacterAttribute=null,GroupPower? PowerPerTrashGroup=null,
    int? RequireEnemyBaseToAttack=null,int? RequiredEnemies=null,int? RemovalImmuneAtEitherDon=null,
    bool? SaveByTakingLife=null,Filter? SaveFromStage=null,Filter? CounterForZero=null,int? AttackBlockedAtHand=null,int? PowerIfAllAlliesCost=null,bool? AlwaysImmuneRivalKO=null,int? RivalMinLife=null,int? RushIfLeaderPower=null,string? VulnerableEffectAttribute=null,int? MinRivalDon=null,int? MinRestedDon=null,bool? WhileActive=null,
    Filter? DoubleIfAnother=null,int? DonDeficit=null,Filter? ProtectFromEnemyKO=null,int? EnemyCharacterAura=null,bool? RivalZeroCost=null,
    int? ImmuneKOByCharacterBase=null,Filter? OnlyFriendlyCharacters=null,int? OwnPowerPerRestedDonGroup=null,bool? RemovalImmuneWhenDonRested=null,
    bool? FewerLifeThanRival=null,int? BanishAttached=null,int? EnemyLifeLimit=null,int? EffectImmuneAttached=null,
    string? SaveByLeaderOrStage=null,Filter? GrantRushVsCharacter=null,
    Filter? ProtectEffectAllies=null,
    bool? CantAttack=null,bool? CantAttackLeaderOnEntry=null,bool? DeckOutWin=null,int? MaxDeck=null,
    Filter? SaveGroupByRestDon=null,Filter? LockAttacks=null,string? LockWithLeader=null,bool? RedirectRest=null,Filter? SaveGroupByPower=null,Filter? RestForSurvival=null,string? SaveByLifeUnless=null,Filter? FreezeRefresh=null,Filter? GrantRushOthers=null,bool? OtherAlliesOnly=null,bool? MatchLeaderBase=null,bool? SaveByRestingEnemy=null,Filter? SaveByBottom=null,
    int? SaveEffectKOByRestDon=null,bool? RivalRestImmune=null,bool? RivalRemovalImmune=null,bool? CharactersEnterRested=null,bool? IgnoreFirstRivalKO=null,Filter? RestToPreventRivalRemoval=null,
    Filter? SaveAllyToLife=null,string? SaveByRestingNamedLeader=null,Filter? SaveByRecycling=null,Filter? DisableAuraWithOther=null,bool? PaidHandPlayOnly=null,
    int? FriendlyBase=null,Filter? SetBaseFor=null,int? BaseAtTrash=null,Filter? SaveAllyByLife=null,int? SaveByDonReturn=null,
    bool? AttachOnDonPhase=null,int? LosePowerAtLife=null,int? PowerAuraAllyCost=null,Filter? SaveAllBySelfPower=null,Filter? SilenceAlliesExcept=null,bool? OrZeroCost=null,bool? SelfRecycleOnly=null,bool? ChargeLeaderForSave=null,int? TrashSelfBase=null,int? TrashLeaderAt=null,int? TrashPowerAt=null,string? RequiresPoweredAlly=null,int? AllyPowerFloor=null,bool? UniqueSelfName=null,bool? RepeatLifeSave=null,bool? LifeSaveAnyKO=null,Filter? SaveGroupByDon=null,bool? CannotRemoveRivals=null,
    bool? RepeatPowerSave=null,bool? DelayDeckOut=null,bool? IgnoreUnitRest=null,int? PerDifferentName=null,bool? RepeatRecycleGroup=null,Filter? SaveGroupByBottom=null,bool? RepeatDonSave=null,PartnerAura? Partner=null,
    int? StageCounter=null,bool? OpponentBlocker=null,int? UnblockableAtPower=null,int? CounterIfAllZero=null,bool? OnceDonKO=null,Filter? RestAndReturnForKO=null,bool? UnconditionalDonSave=null);
public sealed record Instruction(Operation Op,int Count=1,Aim Aim=Aim.None,Filter? Where=null,bool All=false,
    int? Value=null,int? MinRestedEnemies=null,string? LeaderAttribute=null,int? Pay=null,
    bool? RestedEntry=null,string? StageAlternative=null,int? DoubleAtRested=null,bool? OptionalTarget=null,bool? NotSelf=null,
    string[]? RequireBothNames=null,int? BothBasePower=null,int? MinOppLife=null,Filter? LeaderMatches=null,int? MaxHand=null,
    bool? RestSource=null,bool? TopOnly=null,bool? BehindDon=null,bool? Mandatory=null,bool? ProtectCharacter=null,
    bool? NoMoreDon=null,int? MaxOppLife=null,int? MaxDon=null,int? MinTotalAttached=null,
    int? AtMostLife=null,bool? LessLife=null,int? SearchLimit=null,bool? EnemyLifeEdges=null,
    int? MinEnemyHand=null,int? MaxEnemyHand=null,int? MinAllyPower=null,int? MinAllyCost=null,
    int? MinEnemyBoard=null,Filter? EnemyBoardFilter=null,int? MinBoard=null,Filter? BoardFilter=null,
    int? EitherCharacterCost=null,bool? ThisTurn=null,bool? PublicReveal=null,
    int? MinDon=null,bool? OrNoDon=null,bool? SourceOnly=null,
    int? MinLife=null,bool? DistinctNames=null,bool? MoveOneToDeck=null,Filter? PerFriendly=null,
    LifeCount? MaxCostByLife=null,bool? DrawOnMiss=null,bool? IndependentDeploy=null,int? AttachRecipients=null,
    bool? TrashSource=null,bool? OrRestDon=null,int? MinOppDon=null,int? MinLeaderColors=null,
    Filter? OnlyCharacters=null,int? MaxMatchingBoard=null,int? EitherDon=null,int? MaxTotalLife=null,string? ExtraAttribute=null,bool? ZeroOrMore=null,bool? ThroughOpponent=null,int? TrashAtLeast=null,int? MaxTotalPower=null,int? SecondMaxPower=null,int? SecondMaxCost=null,bool? DifferentColor=null,bool? ReadyFirst=null,int? DoubleAtLife=null,bool? AnyZeroCost=null,
    TrashBonus? TrashBonus=null,int? KOAtPower=null,int? LeaderPerKO=null,int? PairMaxCost=null,bool? SkipRefresh=null,
    bool? BothStages=null,bool? OwnLifeEdges=null,bool? ReturnThenTrashSelf=null,
    bool? TrashRemaining=null,bool? TrashSelected=null,bool? OrderRemainder=null,bool? BothLifeEdges=null,int? DoubleAtOppLife=null,bool? UntilOwnStart=null,GroupPower? BoardBonus=null,
    bool? BottomOnly=null,bool? EitherDeckEnd=null,bool? AlsoUnblockable=null,bool? ExcludePrior=null,bool? RivalEffectsOnly=null,bool? AttachLeaderAsCost=null,bool? BounceAfterSilence=null,int? DonBehind=null,bool? FewerUnits=null,int? MinEventTrash=null,int? MaxRivalBoard=null,bool? SameDiscardName=null,bool? ActiveDonOnly=null,bool? NoMoreLife=null,bool? ContinueIfUnmet=null,
    bool? MaxCostByOwnDon=null,bool? ContinueIfDeployed=null,
    Filter? RushOnMatch=null,bool? MaxCostByEnemyDon=null,bool? OnlyOnEntry=null,bool? ReturnExcessAtEnd=null,bool? ReturnAnyExtra=null,bool? MillForDiscarded=null,
    int? HandDeficit=null,Keyword? ChooseOne=null,bool? AlsoSilence=null,int? KOAtCost=null,int? SilencePenalty=null,bool? LifeMoveCost=null,
    int? SecondOriginalCost=null,int? BoardDeficit=null,int? BanishAtTrash=null,
    Filter? ReturnWithRest=null,bool? PrepareDeploy=null,bool? RevealedOnly=null,
    bool? BottomAtEnd=null,int? MinCombinedLife=null,Filter? AttackerMatches=null,int? DoubleAtHand=null,bool? BounceOrBottom=null,
    int? RaiseLimitWithAllyCost=null,int? RaisedMaxCost=null,bool? FaceDownLife=null,bool? GrantRushOnEntry=null,bool? IncludeLeaderStage=null,bool? OrDiscard=null,int? RivalDeployOnBounce=null,bool? SelfDamage=null,bool? TrashOnly=null,bool? RivalCostOnly=null,int? EitherPower=null,int? AlsoTurnPower=null,bool? RequiresEnemyKO=null,bool? EmptyDeck=null,int? DifferentNames=null,int? MaxTotalCost=null,bool? OtherRandomChoice=null,bool? BothFields=null,bool? IncludeTrash=null,
    bool? WhileSourceRested=null,int? MinStageCost=null,bool? KOAfterSilence=null,bool? RivalTurnOnly=null);
public sealed record EffectPlan(Instruction[] Steps,string? RequiresLeaderTrait=null,bool AllowDiscardInstead=false,
    string[]? LeaderNames=null,int? MaxLeaderColors=null,Filter? BoardFilter=null,int? MinBoard=null,
    Filter? LeaderMatches=null,bool? Once=null,Filter? OnLeave=null,Filter? DiscardSource=null,bool? EnemyEffectOnly=null,int? MinDon=null,
    bool? UniqueName=null,int? MaxActiveDon=null,int? EitherCharacterCost=null,
    int? OwnCharacterCost=null,int? MinTrash=null,int? SourceMinCost=null,int? KOOriginalMinPower=null,
    int? EnemyPower=null,int? MaxLife=null,bool? AnyFaceUp=null,string[]? FieldNames=null,bool? AnyZeroCost=null,
    bool? OwnTurnOnly=null,int? MinLeaderColors=null,int? MinEnemyAttached=null,int? SourceMinPower=null,
    int? MinEnemyRestedCards=null,int? MaxBoard=null,string? OrLeaderName=null,bool? OwnReturnOnly=null,
    int? MinEnemyHand=null,int? MaxEnemyHand=null,int? MinRestedCards=null,
    int? MinEnemyBoard=null,Filter? EnemyBoardFilter=null,bool? OrNoDon=null,Instruction[]? Alternative=null,bool? EntryTurnOnly=null,Filter? OnHandEntry=null,int? MaxDeck=null,int? MinActiveDon=null,
    bool? UsesOnPlay=null,int? MinReturned=null,int? MinOwnTotalCost=null,
    int? EntryCostOrCharacterEffect=null,bool? AttackingLeader=null,Filter? OnEntry=null,bool? ByRivalCharacter=null,int? MinEventPlayed=null,int? MinOwnTurn=null,int? MinRivalLeaderPower=null,bool? EntryFromTrash=null);

internal static class Effects
{
    public static bool Extended(Card c)=>c.DonDeckSize!=null || c.MaxDeckEventCost!=null || c.MaxDeckCost!=null || c.DeckTrait!=null || c.Traits!=null || c.Name!=null || c.Passive!=null || c.Modifiers!=null || c.Attribute!=null ||
        c.Keywords.HasFlag(Keyword.RushCharacter) || (c.Abilities??[]).Any(a=>a.Plan!=null || a.CounterTarget!=null);
    static bool Labels(string[]? list)=>list==null || list.Length is >0 and <=64 &&
        list.All(s=>!string.IsNullOrWhiteSpace(s) && s.Length<=128 && !s.Any(char.IsControl));
    static bool Valid(Filter? f)=>f==null || Labels(f.Names) && Labels(f.AnyTraits) && Labels(f.AllTraits) && f.MinAttached is not (<0 or >10) &&
        f.MinCost is not (<0 or >100) && f.MaxCost is not (<0 or >100) && (f.MaxCost??100)>=(f.MinCost??0) &&
        f.MinPower is not (<0 or >100000) && f.MaxBasePower is not (<0 or >100000) &&
        f.MinBasePower is not (<0 or >100000) && (f.MinBasePower??0)<=(f.MaxBasePower??100000) &&
        f.MaxOriginalPower is not (<0 or >100000) && f.MaxOriginalCost is not (<0 or >100) && f.MaxPower is not (<0 or >100000) &&
        f.MinOriginalCost is not (<0 or >100) && (f.MinOriginalCost??0)<=(f.MaxOriginalCost??100) &&
        new[]{f.OrAttribute,f.Attribute,f.Color,f.ExcludedName,f.OrEventColor,f.OrName}.All(x=>x==null || Labels([x]));
    static void Check(Card c,bool valid,[System.Runtime.CompilerServices.CallerLineNumber] int line=0)
    {
        if(!valid)throw new RuleException("effect_plan",c.Id+" 的效果组合不受支持，请核对时机、条件与目标 (Effects.cs "+line+")");
    }
    public static void CheckCard(Card c)
    {
        Check(c,Labels(c.Traits) && (c.Name==null||Labels([c.Name])) && Labels(c.Aliases) && (c.Aliases==null||c.Name!=null));
        if(c.Attribute!=null)Check(c,Labels([c.Attribute]));
        if(c.DeckTrait!=null)Check(c,c.Kind==CardKind.Leader && Labels([c.DeckTrait]));
        if(c.MaxDeckCost!=null)Check(c,c.Kind==CardKind.Leader && c.MaxDeckCost is >=0 and <=100);
        if(c.MaxDeckEventCost!=null)Check(c,c.Kind==CardKind.Leader && c.MaxDeckEventCost is >=0 and <=100);
        if(c.DonDeckSize!=null)Check(c,c.Kind==CardKind.Leader && c.DonDeckSize is >=1 and <=10);
        if(c.Modifiers is {} m){
            if(m.SaveGroupByRestDon!=null)Check(c,c.Kind==CardKind.Character && Valid(m.SaveGroupByRestDon));
            if(m.LockAttacks!=null || m.LockWithLeader!=null)Check(c,c.Kind==CardKind.Character && m.LockWithLeader!=null && m.LockAttacks!=null && Valid(m.LockAttacks));
            if(m.RedirectRest!=null)Check(c,c.Kind==CardKind.Character);
            Check(c,(c.Kind==CardKind.Character || c.Kind==CardKind.Leader && (m.StageCounter!=null || m.DelayDeckOut==true || m.EnemyCharacterAura!=null || m.AttachOnDonPhase==true || m.CannotRemoveRivals==true || m.SaveAllyByLife!=null || m.SaveByLifeGroup!=null || m.SaveByDiscard!=null || m.SaveByRecycling!=null || m.GrantRushVsCharacter!=null || m.CharactersEnterRested==true || m.CounterForZero!=null || m.SaveGroupByPower!=null || m.RivalCharacterCost!=null || m.DeckOutWin==true || m.CantAttack==true || m.GrantBlockerTo!=null || m.EnemyLeaderAttribute!=null || m.TrashRushTrait!=null || m.EnemyTurnPower!=null || m.FriendlyPower!=null || m.OwnTurnPower!=null || m.FriendlyCost!=null || m.FaceUpLifeToBottom==true || m.SuppressOwnOnPlay==true || m.RivalCharacterPower!=null)
                    || c.Kind==CardKind.Event && m.Discount!=null && m==new Continuous(Discount:m.Discount)
                    || c.Kind==CardKind.Stage && (m.SaveFromStage!=null || m.FreezeRefresh!=null || m.HandDiscount!=null || m.FriendlyPower!=null || m.FriendlyCost!=null || m.GrantRushVsCharacter!=null))
                && (m.FaceUpLifeToBottom==null || c.Kind==CardKind.Leader)
                && (m.SuppressOwnOnPlay==null || c.Kind==CardKind.Leader)
                && (m.RivalCharacterPower==null || c.Kind==CardKind.Leader && m.RivalCharacterPower is >=-100000 and <=100000)
                && (m.RivalCharacterCost==null || c.Kind is CardKind.Character or CardKind.Leader && m.RivalCharacterCost is >=-100 and <=100 &&
                    m.EitherCharacterCost==null && m.AllyCostThreshold==null)
                && (m.BanishAtZeroCost==null || c.Kind==CardKind.Character)
                && m.BanishAttached is not (<0 or >10)
                && m.EnemyLifeLimit is not (<0 or >50) && m.EffectImmuneAttached is not (<0 or >10)
                && (m.FewerLifeThanRival==null || m.LifeAtMostRival==null)
                && (m.SaveByLeaderOrStage==null || c.Kind==CardKind.Character && Labels([m.SaveByLeaderOrStage]))
                && (m.SaveAllyToLife==null || c.Kind==CardKind.Character && Valid(m.SaveAllyToLife))
                && (m.SaveAllyByLife==null || c.Kind==CardKind.Leader && Valid(m.SaveAllyByLife))
                && (m.SilenceAlliesExcept==null || c.Kind==CardKind.Character && Valid(m.SilenceAlliesExcept))
                && (m.SaveByDonReturn==null || c.Kind==CardKind.Character && m.SaveByDonReturn is >=1 and <=10)
                && (m.SaveGroupByDon==null || m.SaveByDonReturn!=null && Valid(m.SaveGroupByDon))
                && (m.RepeatDonSave==null || m.SaveGroupByDon!=null)
                && (m.SaveGroupByBottom==null || c.Kind==CardKind.Character && Valid(m.SaveGroupByBottom))
                && (m.CounterIfAllZero==null || c.Kind==CardKind.Character && m.CounterIfAllZero is >0 and <=10000)
                && (m.OnceDonKO==null || m.ReturnDonOnKO==true)
                && (m.UnconditionalDonSave==null || m.SaveGroupByDon!=null)
                && (m.RestAndReturnForKO==null || c.Kind==CardKind.Character && Valid(m.RestAndReturnForKO))
                && (m.Partner==null || c.Kind==CardKind.Character && Labels([m.Partner.Name]) && m.Partner.EnemyBase is >=0 and <=100000)
                && (m.DisableAuraWithOther==null || m.FriendlyPower!=null && Valid(m.DisableAuraWithOther))
                && (m.FriendlyBase==null && m.SetBaseFor==null && m.BaseAtTrash==null || c.Kind==CardKind.Character &&
                    m.FriendlyBase is >0 and <=100000 && m.SetBaseFor!=null && Valid(m.SetBaseFor) && m.BaseAtTrash is >=0 and <=50)
                && (m.SaveByRestingNamedLeader==null || m.SaveByLeaderOrStage!=null && Labels([m.SaveByRestingNamedLeader]))
                && Valid(m.GrantRushOthers) && m.GrantRushOthers?.Blocker==null && m.GrantRushOthers?.MaxPower==null && m.GrantRushOthers?.MinPower==null
                && (m.OtherAlliesOnly==null || m.FriendlyPower!=null)
                && (m.GrantRushVsCharacter==null || c.Kind is CardKind.Stage or CardKind.Leader && Valid(m.GrantRushVsCharacter)
                    && m.GrantRushVsCharacter is {MinPower:null,MaxPower:null,Blocker:null})
                && m.DonDeficit is not (<0 or >10) && Valid(m.ProtectFromEnemyKO) && m.EnemyCharacterAura is not (<-100000 or >100000)
                && m.MinRivalDon is not (<0 or >10) && m.MinRestedDon is not (<0 or >10)
                && m.AttackBlockedAtHand is not (<0 or >50)
                && (m.SaveFromStage==null || c.Kind==CardKind.Stage && Valid(m.SaveFromStage))
                && (m.SaveByTakingLife==null || c.Kind==CardKind.Character)
                && (m.CounterForZero==null || c.Kind is CardKind.Leader or CardKind.Character && Valid(m.CounterForZero))
                && (m.PowerIfAllAlliesCost==null || m.BothTurnPower!=null && m.PowerIfAllAlliesCost is >=0 and <=100)
                && m.RivalMinLife is not (<0 or >10) && m.RushIfLeaderPower is not (<0 or >100000)
                && (m.VulnerableEffectAttribute==null || Labels([m.VulnerableEffectAttribute]))
                && Valid(m.DoubleIfAnother) && m.DoubleIfAnother?.Blocker==null
                && (m.RivalZeroCost==null || m.OwnTurnPower!=null && m.FieldCost==null && m.FriendlyCost==null)
                && m.RushAtTrash is not (<0 or >50) && m.RushAtPower is not (<0 or >100000) && m.BanishAtPower is not (<0 or >100000)
                && m.RushIfOtherPower is not (<0 or >100000) && m.EnemyBaseForBattleImmunity is not (<0 or >100000)
                && (m.RequireEnemyBaseToAttack==null)==(m.RequiredEnemies==null) && m.RequiredEnemies is not (<1 or >5)
                && m.RequireEnemyBaseToAttack is not (<0 or >100000) && m.RemovalImmuneAtEitherDon is not (<0 or >10)
                && m.ImmuneKOByCharacterBase is not (<0 or >100000) && m.OwnPowerPerRestedDonGroup is not (<1 or >10)
                && Valid(m.OnlyFriendlyCharacters) && m.OnlyFriendlyCharacters?.MinCost==null && m.OnlyFriendlyCharacters?.MaxCost==null
                && m.OnlyFriendlyCharacters?.MinPower==null && m.OnlyFriendlyCharacters?.MaxPower==null && m.OnlyFriendlyCharacters?.Blocker==null
                && (m.PowerPerTrashGroup==null || m.PowerPerTrashGroup.Size is >=1 and <=50 &&
                    m.PowerPerTrashGroup.Power is >=-100000 and <=100000 && Valid(m.PowerPerTrashGroup.Where))
                && (m.ProtectBattleAllies==null || c.Kind==CardKind.Character && Valid(m.ProtectBattleAllies))
                && m.MaxDeck is not (<0 or >50) && (m.DeckOutWin==null || c.Kind==CardKind.Leader)
                && (m.CantAttackLeaderOnEntry==null || c.Kind==CardKind.Character)
                && (m.ProtectEffectAllies==null || c.Kind==CardKind.Character && Valid(m.ProtectEffectAllies))
                && (m.SaveGroupByPower==null || c.Kind==CardKind.Leader && Valid(m.SaveGroupByPower))
                && (m.RestForSurvival==null || c.Kind==CardKind.Character && Valid(m.RestForSurvival))
                && (m.RestToPreventRivalRemoval==null || c.Kind==CardKind.Character && Valid(m.RestToPreventRivalRemoval))
                && (m.SaveByRecycling==null || c.Kind is CardKind.Character or CardKind.Leader && Valid(m.SaveByRecycling))
                && (m.SaveAllBySelfPower==null || c.Kind==CardKind.Character && Valid(m.SaveAllBySelfPower))
                && m.LosePowerAtLife is not (<1 or >50) && m.PowerAuraAllyCost is not (<1 or >100)
                && (m.SaveByLifeUnless==null || c.Kind==CardKind.Character && Labels([m.SaveByLifeUnless]))
                && (m.SaveEffectKOByRestDon==null || c.Kind==CardKind.Character && m.SaveEffectKOByRestDon is >=1 and <=10)
                && (m.RivalRestImmune==null && m.RivalRemovalImmune==null || c.Kind==CardKind.Character)
                && (m.SaveByBottom==null || c.Kind==CardKind.Character && Valid(m.SaveByBottom))
                && (m.FreezeRefresh==null || c.Kind==CardKind.Stage && Valid(m.FreezeRefresh))
                && (m.MinRestedEnemies==null || m.MinRestedEnemies is >=1 and <=5 && m.BothTurnPower!=null)
                && (m.OnlyAttackCharacterNamed==null || c.Kind==CardKind.Character && Labels([m.OnlyAttackCharacterNamed]))
                && (m.AttackActive==null || c.Kind==CardKind.Character)
                && (m.ImmuneVsCharacterAttribute==null || c.Kind==CardKind.Character && Labels([m.ImmuneVsCharacterAttribute]))
                && Valid(m.FriendlyCostFilter) && (m.FriendlyCostFilter==null || m.FriendlyCost!=null)
                && (m.FriendlyCostFilter?.MinCost==null || c.Kind==CardKind.Leader && m.FriendlyCost>0) && m.FriendlyCostFilter?.MaxCost==null
                && m.FriendlyCostFilter?.MinPower==null && m.FriendlyCostFilter?.MaxPower==null && m.FriendlyCostFilter?.Blocker==null
                && m.FriendlyCost is not (<-100 or >100)
                && (m.AllyCostForPower==null || m.AllyCostForPower is >=1 and <=100 && m.BothTurnPower!=null)
                && (m.AllyCostThreshold==null || m.AllyCostThreshold is >=1 and <=100 && m.FieldCost==null && m.FriendlyCost==null && m.TrashPerCost==null)
                && (m.FriendlyCost==null || m.EitherCharacterCost==null)
                && (m.FriendlyWindow==null || m.FriendlyPower!=null && Enum.IsDefined(m.FriendlyWindow.Value))
                && (m.BoostLeaderName==null || m.LeaderTurnPower!=null && Labels([m.BoostLeaderName]))
                && m.TrashPerCost is not (<1 or >50)
                && Valid(m.GrantBlockerTo) && m.GrantBlockerTo?.Blocker==null && m.GrantBlockerTo?.MinPower==null && m.GrantBlockerTo?.MaxPower==null
                && (m.CountName==null)==(m.OwnPowerPerMatch==null) && (m.CountName==null || Labels([m.CountName]))
                && m.OwnPowerPerMatch is not (<-100000 or >100000)
                && (m.EitherCharacterCost==null || m.EitherCharacterCost is >=1 and <=100 && m.TrashPerCost==null && m.FieldCost==null)
                && m.MinRestedCards is not (<0 or >17) && m.MinLife is not (<0 or >50) && (m.MinLife??0)<=(m.MaxLife??50)
                && (m.AllyBaseThreshold==null)==(m.ConditionalSelfPower==null)
                && m.AllyBaseThreshold is not (<0 or >100000) && m.ConditionalSelfPower is not (<-100000 or >100000)
                && (m.LeaderName==null || Labels([m.LeaderName])) && Labels(m.TrashNames) && Valid(m.BlockerIfOther)
                && Valid(m.LeaderMatches) && m.MinDon is not (<0 or >10) && m.MaxDon is not (<0 or >10)
                && Valid(m.FieldMatches) && m.MinFieldCount is not (<1 or >7)
                && m.MinTrash is not (<0 or >50) && m.MinTrashEvents is not (<0 or >50) && m.MaxHand is not (<0 or >50)
                && m.BlockerIfOther?.Blocker==null && m.MinCharacters is not (<0 or >5) && m.UnblockableAttached is not (<1 or >10)
                && Valid(m.FriendlyFilter) && m.FriendlyPower is not (<-100000 or >100000)
                && m.BattleImmuneAtDon is not (<0 or >10) && (m.BattleAttribute==null)==(m.BattleAttributePower==null)
                && m.BattleAttributePower is not (<-100000 or >100000)
                && m.FriendlyFilter?.MinPower==null && m.FriendlyFilter?.MaxPower==null && m.FriendlyFilter?.Blocker==null
                && (m.CounterAtPower==null)==(m.SetCounter==null)
                && m.BlockerAtLife is not (<0 or >10) && (m.EnemyLeaderAttribute==null)==(m.AttributePower==null)
                && m.AttributePower is not (<-100000 or >100000)
                && m.SetCounter is not (<0 or >10000) && m.CounterAtPower is not (<0 or >100000)
                && m.LeaderTurnPower is not (<-100000 or >100000)
                && m.LeaderTurnKeyword is null or Keyword.DoubleAttack or Keyword.Banish && Valid(m.Protect?.Where)
                && (m.Protect==null || Enum.IsDefined(m.Protect.Cost) && (m.Protect.AnyCause==null || m.Protect.OnlyKO==true))
                && (m.Protect?.SelfOnly!=true || c.Kind==CardKind.Character && m.Protect.Where==null)
                && (m.Protect?.AnyKO!=true || m.Protect.AnyCause==null && m.Protect.OnlyKO==null)
                && (m.HandDiscount==null || m.HandDiscount.Amount is >=1 and <=10 && Valid(m.HandDiscount.Where))
                && (m.OwnPowerPerTrashGroup==null || m.OwnPowerPerTrashGroup.Size is >=1 and <=50 &&
                    m.OwnPowerPerTrashGroup.Power is >=-100000 and <=100000 && Valid(m.OwnPowerPerTrashGroup.Where))
                && m.OwnDoubleAtHand is not (<0 or >50) && m.OwnPowerPerHand is not (<-100000 or >100000)
                && m.SaveByPower is not (<1 or >100000)
                && m.UnconditionalEnemyPower is not (<-100000 or >100000)
                && (m.SaveByDiscard==null || (c.Kind==CardKind.Character || c.Kind==CardKind.Leader && m.SaveByDiscard.Allies!=null) && m.SaveByDiscard.Count is 1 or 2 && Valid(m.SaveByDiscard.Allies) && Valid(m.SaveByDiscard.Payment))
                && m.MinHand is not (<0 or >50) && m.MinAttached is not (<0 or >10)
                && m.EnemyTurnPower is not (<-100000 or >100000) && m.OwnTurnPower is not (<-100000 or >100000));
            if(m.Discount is {} d)Check(c,d.RequiredTrash is not (<0 or >50) && d.MaxLeaderPower is not (<-100000 or >100000) && d.RequiredDeficit is not (<0 or >10) && d.Amount is >=1 and <=10 && Valid(d.Friendly) && Valid(d.Enemy)
                && d.MaxLife is not (<0 or >50) && d.MinEnemyRested is not (<0 or >17) && Valid(d.LeaderMatches)
                && d.MinDon is not (<1 or >10) && (d.LeaderContains==null || Labels([d.LeaderContains])));
        }
        if(c.Passive is {} p)Check(c,c.Kind==CardKind.Character && p.Delta is >=-100000 and <=100000 &&
            p.AbsentOnOwnField is {MinPower:null} f && Valid(f));
    }
    public static void Validate(Card c,Ability a)
    {
        Check(c,a.Plan?.MinActiveDon is not (<0 or >10) && a.Plan?.MaxDeck is not (<0 or >50));
        if(a.Plan?.OnHandEntry is {} entry)Check(c,a.When==Timing.FromHandPlayed && Valid(entry));
        if(a.Plan?.EntryTurnOnly==true)Check(c,a.When==Timing.Main && c.Kind==CardKind.Character);
        if(a.CounterTarget!=null)Check(c,a.When==Timing.Counter && Valid(a.CounterTarget));
        if(a.Op!=Operation.Sequence){Check(c,a.Plan==null);return;}
        if(a.Plan is not {Steps.Length:>0 and <=12} plan)throw new RuleException("effect_plan",c.Id+" 缺少有效步骤");
        if(plan.Alternative is {} second){
            Check(c,c.Kind==CardKind.Leader && a.When==Timing.Main || c.Kind==CardKind.Event && a.When is Timing.Main or Timing.Trigger or Timing.Counter ||
                c.Kind==CardKind.Character && (a.When==Timing.Main || a.When is Timing.Attack or Timing.Played or Timing.KnockedOut or Timing.Trigger && plan.Once!=true));
            Validate(c,a with {Plan=plan with {Steps=second,Alternative=null}});
        }
        // Main actions go through Enabled and pay at activation. A queued plan
        // goes straight to its first instruction. Reject modifiers that would
        // otherwise be silently ignored when a new card pack is registered.
        Check(c,!a.Optional && (a.When==Timing.Main ||
            a.DonCost==0 && (a.MinAttached==0 || a.When is Timing.MatchingAllyKO or Timing.RivalLostLife or Timing.HitLeader or Timing.AllyHitLeader or Timing.BattleKO or Timing.OwnEvent or Timing.EnemyKO or Timing.Attack or Timing.AllyLeaves or Timing.OpponentAttack or Timing.DamageOrKO or Timing.End or Timing.AfterCharacterBattle or Timing.Blocked or Timing.KnockedOut or Timing.EnemyEvent or Timing.ReturnedDon) && a.MaxHand==100));
        Check(c,a.Aim==Aim.None && a.Amount==1 && a.MaxCost==100 &&
            Enum.IsDefined(a.When) &&
            (plan.RequiresLeaderTrait==null || Labels([plan.RequiresLeaderTrait])) && Labels(plan.LeaderNames)
            && plan.MaxLeaderColors is not (<1 or >6) && plan.MinLeaderColors is not (<1 or >6) && Valid(plan.BoardFilter)
            && plan.MinBoard is not (<1 or >5) && (plan.BoardFilter==null || plan.MinBoard!=null || plan.MaxBoard!=null) && a.CounterTarget==null);
        Check(c,Valid(plan.DiscardSource) && (plan.DiscardSource==null || a.When==Timing.OwnDiscard) && (a.When!=Timing.OwnDiscard || c.Kind==CardKind.Character || plan.DiscardSource!=null));
        Check(c,plan.EnemyEffectOnly==null || a.When is Timing.EffectKO or Timing.Rested || a.When==Timing.AllyLeaves && c.Kind is CardKind.Stage or CardKind.Leader);
        if(plan.EntryCostOrCharacterEffect!=null)Check(c,a.When==Timing.EnemyEntry && c.Kind==CardKind.Leader && plan.EntryCostOrCharacterEffect is >0 and <=100);
        if(plan.OnEntry!=null)Check(c,a.When==Timing.OwnEntry && Valid(plan.OnEntry));
        if(plan.EntryFromTrash!=null)Check(c,a.When==Timing.OwnEntry && plan.OnEntry?.Kind==CardKind.Character);
        if(plan.ByRivalCharacter!=null)Check(c,a.When==Timing.Rested);
        if(plan.MinOwnTurn!=null)Check(c,a.When==Timing.Main && c.DonDeckSize!=null && plan.MinOwnTurn>0);
        if(plan.AttackingLeader!=null)Check(c,a.When==Timing.Attack);
        if(plan.UsesOnPlay==true)Check(c,a.When==Timing.Trigger && c.Kind==CardKind.Character &&
            c.Abilities?.Any(ability=>ability.When==Timing.Played && ability.Plan!=null)==true);
        Check(c,Valid(plan.LeaderMatches) && Labels(plan.FieldNames) && Valid(plan.OnLeave) && (plan.OnLeave==null)==(a.When is not (Timing.AllyLeaves or Timing.MatchingAllyKO))
            && (plan.Once==null || a.When is Timing.LeaderBattle or Timing.MatchingAllyKO or Timing.OwnEntry or Timing.OwnTrigger or Timing.LifeLeaves or Timing.EnemyEventOrTrigger or Timing.EnemyBounced or Timing.OwnDiscard or Timing.RivalLostLife or Timing.OwnEffectRest or Timing.OwnEffectLeave or Timing.Blocked or Timing.EnemyEntry or Timing.EffectDraw or Timing.LifeToHand or Timing.EitherTrigger or Timing.ZeroLife or Timing.AnyKO or Timing.FromHandPlayed or Timing.BattleKO or Timing.OwnEvent or Timing.EnemyKO or Timing.AllyLeaves or Timing.OpponentAttack or Timing.Main or Timing.DamageOrKO or Timing.AfterCharacterBattle or Timing.Attack or Timing.ReturnedDon or Timing.EnemyEvent or Timing.EnemyBlock)
            && (plan.OrNoDon==null || plan.MinDon!=null)
            && (plan.OrLeaderName==null || plan.MinLeaderColors!=null && Labels([plan.OrLeaderName]))
            && plan.MinEnemyAttached is not (<0 or >10) && plan.MinEnemyRestedCards is not (<0 or >17) && plan.MaxBoard is not (<0 or >5)
            && plan.MinRestedCards is not (<0 or >17) && (plan.OwnReturnOnly==null || a.When==Timing.ReturnedDon)
            && Valid(plan.EnemyBoardFilter) && (plan.EnemyBoardFilter==null || plan.MinEnemyBoard!=null) && plan.MinEnemyBoard is not (<1 or >5)
            && (plan.MinEnemyHand??0)>=0 && (plan.MaxEnemyHand??50)<=50 && (plan.MinEnemyHand??0)<=(plan.MaxEnemyHand??50)
            && plan.SourceMinCost is not (<0 or >100) && plan.OwnCharacterCost is not (<0 or >100) &&
            plan.MinOwnTotalCost is not (<1 or >100) &&
            plan.MinTrash is not (<0 or >50) && plan.MaxLife is not (<0 or >10) && plan.KOOriginalMinPower is not (<0 or >100000)
            && plan.MinDon is not (<1 or >10) && plan.MaxActiveDon is not (<0 or >10)
            && plan.EitherCharacterCost is not (<1 or >100));
        if(plan.MinReturned!=null)Check(c,a.When==Timing.ReturnedDon && plan.MinReturned is >0 and <=10);
        if(plan.AllowDiscardInstead)Check(c,c.Kind!=CardKind.Event && a.When==Timing.Main && a.DonCost>0);
        for(int i=0;i<plan.Steps.Length;i++){
            var e=plan.Steps[i];
            if(e==null)throw new RuleException("effect_plan",c.Id+" 含空步骤");
            if(e.OrderRemainder!=null)Check(c,e.Op is Operation.Search or Operation.SearchHidden && e.Count<=5 && i==plan.Steps.Length-1);
            if(e.DoubleAtOppLife!=null)Check(c,e.Op==Operation.CombatBoost && e.Aim==Aim.OwnField && e.DoubleAtOppLife is >=0 and <=10);
            if(e.DrawOnMiss!=null)Check(c,e.Op==Operation.Search && e.SearchLimit==null && e.TrashRemaining==null);
            if(e.IndependentDeploy!=null)Check(c,e.Op==Operation.Deploy && i+1<plan.Steps.Length && plan.Steps[i+1].Op==Operation.Deploy);
            if(e.PerFriendly!=null)Check(c,e.Op is Operation.ReducePower or Operation.LeaderTurnBoost && Valid(e.PerFriendly));
            if(e.MaxTotalCost!=null)Check(c,(e.Op==Operation.KnockOut && e.Aim==Aim.EnemyUnit || e.Op==Operation.DeployPermanent && e.DistinctNames==true) && e.MaxTotalCost is >=0 and <=50);
            if(e.OtherRandomChoice!=null)Check(c,e.Op==Operation.OpponentChoice);
            if(e.SecondMaxPower is int power)Check(c,e.Op is Operation.KnockOut or Operation.NoAttack && e.Count==2 && e.Aim==Aim.EnemyUnit && power>=0 && power<=(e.Where?.MaxPower??e.Where?.MaxOriginalPower??e.Where?.MaxBasePower));
            if(e.SecondMaxCost is int limit)Check(c,(e.Op is Operation.KnockOut or Operation.SendBottom && e.Aim==Aim.EnemyUnit || e.Op is Operation.Bounce or Operation.SendBottom && e.Aim==Aim.BothCharacters) && e.Count==2 && limit>=0 && limit<=e.Where?.MaxCost);
            if(e.MaxTotalPower is int cap)Check(c,e.Op==Operation.KnockOut && e.Aim==Aim.EnemyUnit && !e.All && cap is >=0 and <=100000);
            if(e.ZeroOrMore!=null)Check(c,e.EitherCharacterCost!=null);
            if(e.SelfDamage!=null)Check(c,e.Op==Operation.DirectDamage);
            if(e.TrashOnly!=null)Check(c,e.Op==Operation.AddFaceLife);
            if(e.RivalCostOnly!=null)Check(c,e.ZeroOrMore==true);
            if(e.MaxCostByOwnDon!=null)Check(c,e.Op==Operation.Deploy && e.Where?.Kind==CardKind.Character);
            if(e.ContinueIfDeployed!=null)Check(c,e.Op is Operation.Deploy or Operation.DeployPermanent && i<plan.Steps.Length-1);
            if(e.MaxTotalLife!=null)Check(c,e.MaxTotalLife is >=0 and <=100);
            if(e.MinCombinedLife!=null)Check(c,e.MinCombinedLife is >0 and <=100);
            if(e.RaiseLimitWithAllyCost!=null || e.RaisedMaxCost!=null)Check(c,e.Op==Operation.KnockOut &&
                e.RaiseLimitWithAllyCost is >0 and <=100 && e.RaisedMaxCost is >0 and <=100 && e.RaisedMaxCost>e.Where?.MaxCost);
            if(e.FaceDownLife!=null)Check(c,e.Op is Operation.CharacterToLife or Operation.SearchLife);
            if(e.AttackerMatches!=null)Check(c,a.When==Timing.OpponentAttack && Valid(e.AttackerMatches));
            if(e.BottomAtEnd!=null)Check(c,e.Op==Operation.FromTrash && e.Count==1);
            if(e.SecondOriginalCost is int printed)Check(c,e.Op==Operation.KnockOut && e.Aim==Aim.EnemyUnit && e.Count==2 &&
                e.SecondMaxCost==null && printed>=0 && printed<=e.Where?.MaxOriginalCost);
            if(e.BoardDeficit!=null)Check(c,e.BoardDeficit is >=1 and <=5);
            if(e.BanishAtTrash!=null)Check(c,e.Op==Operation.TurnBoost && e.Aim==Aim.Ally && e.BanishAtTrash is >0 and <=50);
            if(e.HandDeficit!=null)Check(c,e.HandDeficit is >=1 and <=50);
            if(e.AlsoSilence!=null)Check(c,e.Op==Operation.NoAttack && e.Aim==Aim.EnemyUnit && e.UntilOwnStart==null);
            if(e.KOAtCost!=null)Check(c,e.Op==Operation.Silence && e.Aim==Aim.EnemyUnit && e.Count==1 && e.KOAtCost is >=0 and <=100);
            if(e.KOAfterSilence!=null)Check(c,e.Op==Operation.Silence && e.Aim==Aim.EnemyUnit && e.Count==1);
            if(e.SilencePenalty!=null)Check(c,e.Op==Operation.Silence && e.SilencePenalty is >0 and <=100000);
            if(e.LifeMoveCost!=null)Check(c,e.Op==Operation.CharacterToLife && e.EnemyLifeEdges==true && i==0 && plan.Steps.Length>1);
            if(e.ChooseOne!=null)Check(c,e.Op==Operation.ChooseKeyword);
            if(e.BothFields!=null)Check(c,e.Op==Operation.TrashAllies);
            if(e.IncludeTrash!=null)Check(c,e.Op==Operation.DeployFromDeck && e.DistinctNames==true);
            if(e.ExtraAttribute!=null)Check(c,e.Op==Operation.GrantCharacterRush && Labels([e.ExtraAttribute]));
            if(e.EitherDon!=null)Check(c,e.EitherDon is >=0 and <=10);
            if(e.TrashAtLeast!=null)Check(c,e.TrashAtLeast is >=1 and <=50);
            if(e.KOAtPower!=null)Check(c,e.Op==Operation.Silence && e.Count==1 && !e.All && e.KOAtPower is >=0 and <=100000);
            if(e.LeaderPerKO!=null)Check(c,e.Op==Operation.KnockOut && e.Aim==Aim.Ally && e.LeaderPerKO is >0 and <=100000);
            if(e.PairMaxCost!=null)Check(c,e.Op==Operation.FromTrash && e.RestedEntry==true &&
                e.PairMaxCost is >=0 and <=10 && i>0 && plan.Steps[i-1].Op==Operation.FromTrash);
            if(e.SkipRefresh!=null)Check(c,e.Op==Operation.Ready && e.Aim==Aim.Self || e.Op==Operation.TurnBoost && e.Aim==Aim.Ally);
            if(e.ExcludePrior!=null)Check(c,i>0 && e.Op==Operation.ThroughDebuff && plan.Steps[i-1].Op==e.Op && e.Count==1 && plan.Steps[i-1].Count==1);
            if(e.ContinueIfUnmet!=null)Check(c,i+1<plan.Steps.Length && (e.Op==Operation.Draw && e.NoMoreDon==true || e.Op==Operation.OpponentDiscard && e.MinEnemyHand!=null));
            if(e.RivalEffectsOnly!=null)Check(c,e.Op==Operation.ProtectBoardFromEffects && e.ThroughOpponent==true);
            if(e.BoardBonus is {} board)Check(c,e.Op==Operation.CombatBoost && board.Size is >=1 and <=5 && board.Power is >=1 and <=100000 && Valid(board.Where));
            if(e.TrashBonus is {} bonus)Check(c,bonus.Threshold is >=1 and <=50 && (e.Op switch{
                Operation.TurnBoost=>e.Aim==Aim.Ally && bonus is {DoubleAttack:true,MaxCost:null,Power:null},
                Operation.KnockOut=>e.Aim==Aim.EnemyUnit && bonus is {MaxCost:>=0 and <=10,DoubleAttack:null,Power:null} && bonus.MaxCost>e.Where?.MaxCost,
                Operation.CombatBoost=>e.Aim==Aim.OwnField && bonus is {Power:>0 and <=100000,DoubleAttack:null,MaxCost:null},
                _=>false}));
            if(e.DifferentColor!=null)Check(c,e.Op==Operation.Deploy && i>0 && plan.Steps[i-1].Op==Operation.ReturnCost);
            if(e.ReadyFirst!=null)Check(c,e.Op is Operation.GrantBlocker or Operation.TurnBoost && e.Aim==Aim.Ally);
            if(e.BottomOnly!=null)Check(c,e.Op==Operation.DeployTop && e.TopOnly==null);
            if(e.GrantRushOnEntry!=null)Check(c,e.Op is Operation.DeployTop or Operation.FromTrash);
            if(e.OrDiscard!=null)Check(c,e.Op==Operation.TrashAllyCost && e.RestSource==null);
            if(e.RivalDeployOnBounce!=null)Check(c,e.Op==Operation.Bounce && e.Aim==Aim.EnemyUnit && e.Count==1 && !e.All && e.RivalDeployOnBounce is >=0 and <=10);
            if(e.AlsoTurnPower!=null)Check(c,e.Op==Operation.CombatBoost && e.AlsoTurnPower is >=0 and <=100000);
            if(e.MinEventTrash!=null)Check(c,e.MinEventTrash is >=1 and <=50);
            if(e.BounceOrBottom!=null)Check(c,e.Op==Operation.ChooseRemoval && e.EnemyLifeEdges==null);
            if(e.DoubleAtHand!=null)Check(c,e.Op==Operation.CombatBoost && e.DoubleAtHand is >=0 and <=50);
            if(e.ReturnWithRest!=null)Check(c,e.Op==Operation.RestCost && e.Count==1 && e.Where?.LeaderOrStage==true && Valid(e.ReturnWithRest));
            if(e.PrepareDeploy!=null)Check(c,e.Op==Operation.Reveal && e.Count==2 && i+2<plan.Steps.Length &&
                plan.Steps[i+1].RevealedOnly==true && plan.Steps[i+2].RevealedOnly==true);
            if(e.RevealedOnly!=null)Check(c,e.Op==Operation.Deploy && i>0 && (plan.Steps[i-1].PrepareDeploy==true || plan.Steps[i-1].RevealedOnly==true));
            if(e.ReturnAnyExtra!=null)Check(c,e.Op==Operation.ReturnDonCost);
            if(e.MillForDiscarded!=null)Check(c,e.Op==Operation.DiscardAny && e.Count>=2);
            if(e.RushOnMatch!=null)Check(c,e.Op==Operation.ReorderTop && e.Count==1 && e.PublicReveal==true && Valid(e.RushOnMatch) && c.Kind==CardKind.Character);
            if(e.MaxCostByEnemyDon!=null)Check(c,e.Op==Operation.Deploy && e.MaxCostByOwnDon==null);
            if(e.OnlyOnEntry!=null)Check(c,i>0 && a.When==Timing.Main && c.Kind==CardKind.Character);
            if(e.ReturnExcessAtEnd!=null)Check(c,e.Op==Operation.AddDon && a.When==Timing.Main && i==plan.Steps.Length-1);
            if(e.EitherDeckEnd!=null)Check(c,e.Op==Operation.HandTop && e.Mandatory==true);
            if(e.AlsoUnblockable!=null)Check(c,e.Op==Operation.AttachActiveCost || e.Op==Operation.TurnBoost && e.Aim is Aim.OwnField or Aim.Ally && e.ReadyFirst==null);
            if(e.TrashRemaining!=null)Check(c,e.Op==Operation.DeployFromLook);
            if(e.BothLifeEdges!=null)Check(c,e.Op==Operation.CharacterToLife && e.EnemyLifeEdges==null && e.TopOnly==null);
            if(e.BothStages!=null)Check(c,e.Op==Operation.BottomCost && e.Where?.Kind==CardKind.Stage);
            if(e.OwnLifeEdges!=null)Check(c,e.Op is Operation.CharacterToLife or Operation.HandFaceLife && e.EnemyLifeEdges==null && e.BothLifeEdges==null);
            if(e.ReturnThenTrashSelf!=null)Check(c,e.Op==Operation.ReturnDonCost && i==0 && a.When==Timing.Main && c.Kind==CardKind.Character && e.RestSource==null);
            if(e.TrashSelected!=null)Check(c,e.Op==Operation.Search);
            if(e.DoubleAtLife!=null)Check(c,e.Op==Operation.CombatBoost && e.Aim==Aim.OwnField &&
                e.DoubleAtLife is >=0 and <=10 && e.DoubleAtRested==null);
            Check(c,Valid(e.Where) && Valid(e.LeaderMatches) && Valid(e.OnlyCharacters) && e.Count>0 && e.MinRestedEnemies is not (<1 or >5) &&
                (e.MinEnemyHand??0)>=0 && (e.MaxEnemyHand??50)<=50 && (e.MinEnemyHand??0)<=(e.MaxEnemyHand??50) &&
                e.MinAllyPower is not (<0 or >100000) &&
                e.MinOppDon is not (<0 or >10) && e.MinLeaderColors is not (<1 or >6) &&
                (e.OrRestDon==null || e.Op==Operation.Rest && e.Aim==Aim.EnemyUnit && !e.All && e.Count==1) &&
                (e.TrashSource==null || e.Op is Operation.AttachActiveCost or Operation.TakeLifeCost && c.Kind==CardKind.Character || e.Op==Operation.DiscardCost && e.Count==1 && e.RestSource==null && e.StageAlternative==null && c.Kind==CardKind.Character && i==0) &&
                e.MinAllyCost is not (<0 or >100) && Valid(e.EnemyBoardFilter) &&
                (e.EnemyBoardFilter==null || e.MinEnemyBoard!=null) && e.MinEnemyBoard is not (<1 or >5) &&
                (e.BoardFilter==null || e.MinBoard!=null || e.MaxMatchingBoard!=null) && e.MaxMatchingBoard is not (<0 or >5) && (e.ThroughOpponent==null || e.Op is Operation.GrantBlocker or Operation.ProtectBoardFromEffects) && e.MinBoard is not (<1 or >5) && Valid(e.BoardFilter) &&
                (e.PublicReveal==null || e.Op==Operation.ReorderTop && e.RushOnMatch!=null || e.Op is Operation.Search or Operation.HandToLife && e.Count==1) &&
                (e.DistinctNames==null || e.Op is Operation.FromTrash or Operation.DeployFromDeck || e.Op is Operation.Deploy or Operation.DeployPermanent && e.Where!=null) && e.MinLife is not (<0 or >50) &&
                e.MinDon is not (<1 or >10) && (e.OrNoDon==null || e.MinDon!=null) &&
                (e.SourceOnly==null || e.Op==Operation.RestCost && c.Kind==CardKind.Stage && a.When==Timing.Main || e.Op is Operation.AttachRested or Operation.RestCost or Operation.BottomCost && c.Kind==CardKind.Character && a.When==Timing.Main) &&
                (e.AttachRecipients==null || e.Op==Operation.AttachRested && e.AttachRecipients is >=1 and <=6 && e.SourceOnly!=true) &&
                (e.MaxCostByLife==null || Enum.IsDefined(e.MaxCostByLife.Value) && e.Aim==Aim.EnemyUnit && e.Op is Operation.Rest or Operation.KnockOut) &&
                e.EitherCharacterCost is not (<1 or >100) && (e.ThisTurn==null || e.Op is Operation.MirrorLeader or Operation.NoAttack or Operation.BattleGuard || e.Op==Operation.SetBase && e.Aim is Aim.Leader or Aim.OwnField) &&
                (e.UntilOwnStart==null || e.ThisTurn==null && e.Op is Operation.ThroughBuff or Operation.LeaderBonus or Operation.NoAttack) &&
                (e.RestSource==null || e.Op is Operation.ReturnCost or Operation.Reveal or Operation.FlipLifeDownCost or Operation.BottomCost or Operation.HandBottom or Operation.LeaderPowerCost or Operation.TrashToBottomCost or Operation.TrashAllyCost or Operation.DiscardCost or Operation.TakeLifeCost ||
                    e.Op==Operation.ReturnDonCost && (a.When==Timing.OpponentAttack && c.Kind==CardKind.Character || a.When==Timing.Main && c.Kind is CardKind.Leader or CardKind.Character or CardKind.Stage) && i==0) && (e.TopOnly==null || e.Op is Operation.FlipLifeDownCost or Operation.TrashLifeCost or Operation.CharacterToLife or Operation.DeployTop or Operation.TakeLifeCost or Operation.ReorderTop) &&
                (e.SearchLimit==null || e.Op is Operation.Search or Operation.SearchTrash or Operation.DeployFromLook && e.SearchLimit==2) && e.AtMostLife is not (<0 or >10) &&
                (e.ProtectCharacter==null || e.Op==Operation.CombatBoost) &&
                (e.MoveOneToDeck==null || e.Op==Operation.OrderLife) &&
                (e.Mandatory==null || e.Op==Operation.ReducePower && e.Where?.Kind==CardKind.Leader || e.Op==Operation.CopyEnemyPower && e.Aim==Aim.EnemyField && e.Where?.Kind==CardKind.Leader || e.Op==Operation.FromTrash && i==1 && plan.Steps[0].Op==Operation.DiscardBottomCost || e.Op==Operation.RestSelf && a.When is Timing.Played or Timing.EnemyEntry or Timing.OwnEffectLeave || e.Op==Operation.KnockOut && e.Aim==Aim.Ally && e.Count==1 && !e.All ||
                    e.Op is Operation.RecoverSelf or Operation.ReadyDon or Operation.AddDon or Operation.OppTakeLife or Operation.ReturnCost or Operation.HandTop or Operation.Heal || e.Op==Operation.Ready && e.Aim==Aim.Leader ||
                    e.Op==Operation.TakeLifeCost && e.RestSource==null && i==plan.Steps.Length-1) &&
                (e.Op!=Operation.Recover || e.NotSelf!=true || a.When==Timing.Trigger && i==0) &&
                (e.MinRestedEnemies==null || e.Op==Operation.LeaderBonus) &&
                (e.RestedEntry==null || e.Op is Operation.GiveRivalDonFromField or Operation.GiveEitherDon || e.Op==Operation.DeployFromLook && e.Where?.Kind==CardKind.Character || e.Op is Operation.GiveRivalDon or Operation.Deploy or Operation.AddDon or Operation.DeployTop or Operation.Revive or Operation.FromTrash) && e.MaxHand is not (<0 or >50) &&
                (e.StageAlternative==null || e.Op==Operation.DiscardCost && Labels([e.StageAlternative])) &&
                (e.DoubleAtRested==null || e.Op==Operation.CombatBoost && e.DoubleAtRested is >0 and <=17) &&
                (e.LeaderAttribute==null || e.Op==Operation.RestCost && Labels([e.LeaderAttribute])) &&
                (e.Pay==null || e.Op==Operation.KnockOutCost && e.Pay is >=1 and <=10 || e.Op==Operation.TrashToBottomCost && e.RestSource==true && e.Pay is >=1 and <=10 || e.Op==Operation.RestCost && e.Count==2 && e.Where!=null && e.Pay is >=1 and <=10 || e.Op is Operation.FlipLifeCost or Operation.TakeLifeCost or Operation.Reveal or Operation.RestSelf or Operation.DiscardCost or Operation.TrashSelf or Operation.ReturnCost && e.Pay is >=1 and <=10));
            bool valued=e.Op is Operation.RecycleForPower or Operation.LeaderPowerCost or Operation.RevealBoostBottom or Operation.TurnBoost or Operation.CombatBoost or Operation.SetBase or Operation.LeaderBonus or Operation.ReducePower or Operation.ReduceCost
                or Operation.SetFieldBase or Operation.LeaderTurnBoost or Operation.LeaderCombatBoost or Operation.ThroughDebuff or Operation.CombatPerDon or Operation.CombatPerCard
                or Operation.FieldCostBoost or Operation.ThroughCostBoost or Operation.CombatPenalty or Operation.ThroughBuff or Operation.LifePower or Operation.OwnEndBoost;
            Check(c,valued?e.Value is >=1 and <=100000 ||
                e.Op==Operation.TurnBoost && e.Aim==Aim.Self && e.Value is >100000 and <=1000000:e.Value==null);
            if(e.Op==Operation.AttackActive && e.Aim is Aim.Ally or Aim.OwnField){Check(c,e.Count==1 && !e.All);continue;}
            if(e.Op is Operation.Search or Operation.SearchHidden or Operation.Reveal or Operation.Discard or Operation.DiscardCost
                or Operation.RestCost or Operation.TrashSelf or Operation.Revive or Operation.AttachRested or Operation.StageKO
                or Operation.BottomCost or Operation.ReturnCost or Operation.Deploy or Operation.SetFieldBase or Operation.LeaderTurnBoost or Operation.LeaderCombatBoost
                or Operation.EndReadyDon or Operation.EndHeal or Operation.PayAnyDon or Operation.LockHandDeploy
                or Operation.ReturnPairCost or Operation.LockCharacterReadyDon
                or Operation.OpponentBottomCharacter or Operation.BottomHandRedraw or Operation.RestNextMain
                or Operation.PlaySelf or Operation.DeployPermanent or Operation.RestrictBlock or Operation.RestDon
                or Operation.AddDon or Operation.ReturnDonCost or Operation.DetachDonCost or Operation.OppTrashLife or Operation.OppLifeBottom or Operation.SelfDoubleAttack
                or Operation.SearchDeck or Operation.DeployFromLook or Operation.RevealEnemyHand
                or Operation.DeployFromDeck or Operation.ReorderTop or Operation.ProtectBoardKO
                or Operation.ProtectBoardFromEffects or Operation.TrashAllyCost
                or Operation.RecoverSelf or Operation.GiveRivalDon or Operation.BreakStageCost or Operation.LockBlockers or Operation.TransferDon or Operation.ReadySelfOrDon or Operation.FreezeDon or Operation.DiscardHand
                or Operation.InspectLife or Operation.Heal or Operation.HandToLife or Operation.OpponentRecycle or Operation.OpponentChoice or Operation.OpponentDiscard
                or Operation.LeaderPowerCost or Operation.EndBounceSelf or Operation.RevealBoostBottom or Operation.DrawOrHeal
                or Operation.BottomBattleRival or Operation.RedrawHand or Operation.DiscardBottomCost
                or Operation.EndTrashAlly or Operation.MirrorLeader or Operation.LockLeaderTarget or Operation.BattleGuard
                or Operation.OpponentHandBottom or Operation.OpponentReturnCharacter or Operation.ResetOpponentHand
                or Operation.TrashAllLifeCost or Operation.ChooseTurnKeyword or Operation.InvokeHandTrigger or Operation.PeekRivalTop or Operation.TrashAllies or Operation.LockEffectDraw or Operation.DeclareRivalCost or Operation.ReadyAtEnd or Operation.BothTrashLife or Operation.ChooseKeyword or Operation.SilenceSelf or Operation.RestCardsOrDon or Operation.DirectDamage
                or Operation.ReadyAfterDuel or Operation.LimitHighCostPlays or Operation.LockPaidPlay
                or Operation.SwapLeaderCombat or Operation.FreezeUnitOrStage or Operation.TakeAllLifeCost or Operation.ReadyPermanent
                or Operation.RivalDonCost or Operation.GiveRivalDonFromField or Operation.GiveEitherDon or Operation.WeakenByGiven or Operation.FreezeAny or Operation.EndFreeze
                or Operation.DiscardAny or Operation.EndTrashSelf or Operation.LeaveAfterMill or Operation.BattleBanish or Operation.NoOwnLifeToHand or Operation.NextPlayDiscount or Operation.TrashToBottomCost or Operation.OppDiscardOrLife
                or Operation.SuppressEnemyOnPlay
                or Operation.EndDiscardTo or Operation.KnockOutCost
                or Operation.BottomAfterBattle or Operation.OpponentReturnDon
                or Operation.EndStage or Operation.DiscardTo or Operation.RivalDiscardTo or Operation.ReturnToShuffle
                or Operation.CombatDouble or Operation.ChooseRemoval or Operation.LifeOrPenalty or Operation.ExtraTurn
                or Operation.CopyAttackerPower or Operation.BattleBlocker
                or Operation.RandomDiscard or Operation.BlindDiscard or Operation.RevealTop or Operation.DeployTop or Operation.HandTop or Operation.ReturnSelf
                or Operation.ReturnRevealedTop or Operation.HandBottom or Operation.AttackActive
                or Operation.FlipEdgeUp or Operation.FlipEdgeDown or Operation.TrashLifeCost or Operation.FlipLifeDownCost or Operation.TrashTopLife
                or Operation.OrderLife or Operation.SearchLife or Operation.AddFaceLife or Operation.TrashFaceLife
                or Operation.HandFaceLife or Operation.RevealRivalAndDraw or Operation.RecycleRival or Operation.RecycleForPower
                or Operation.BattleDiscardShield or Operation.TrimLife or Operation.MatchRivalLeader or Operation.MillEither or Operation.ShieldGroupBattle or Operation.CycleForBoard or Operation.AttachActiveCost or Operation.InvokeTrashEvent or Operation.InvokeHandEvent or Operation.BounceStage or Operation.ReturnActiveOrPenalty or Operation.OpponentAddDon or Operation.EndAddDon or Operation.StageWithHand or Operation.BottomRevealed or Operation.HideAllLife or Operation.RepayExcessDon
                or Operation.CharacterToLife or Operation.TriggerToHand or Operation.TradeKO or Operation.PlayTrigger
                or Operation.RestSelf or Operation.SearchTrash or Operation.FromTrash or Operation.Recover or Operation.Mill
                or Operation.RushVsCharacter or Operation.AttackTax or Operation.TakeLifeCost or Operation.LifeTopCost
                or Operation.FlipLifeCost or Operation.PlayTopLife or Operation.LifePower or Operation.FromEither or Operation.OppTakeLife){
                Check(c,e.Aim==Aim.None && !e.All && (e.Op switch{
                    Operation.Search or Operation.SearchHidden or Operation.SearchTrash=>e.Count<=10 && e.Where?.Rested==null,
                    Operation.SearchLife=>e.Count<=10 && e.Where?.Rested==null && i==plan.Steps.Length-1,
                    Operation.HandFaceLife=>e.Count==1 && e.Where?.Rested==null,
                    Operation.RevealRivalAndDraw or Operation.RecycleRival=>e.Count==1 && e.Where==null,
                    Operation.RecycleForPower=>e.Count<=50 && e.Where?.Kind==CardKind.Character && c.Kind==CardKind.Character,
                    Operation.HideAllLife=>e.Count==1 && e.Where==null,
                    Operation.StageWithHand=>c.Kind==CardKind.Stage && i==0 && e.Count==1,
                    Operation.BounceStage or Operation.ReturnActiveOrPenalty or Operation.EndAddDon or Operation.OpponentAddDon=>e.Count==1 && e.Where==null,
                    Operation.InvokeTrashEvent or Operation.InvokeHandEvent=>e.Count==1 && e.Where?.Kind==CardKind.Event && i==plan.Steps.Length-1,
                    Operation.ShieldGroupBattle or Operation.MatchRivalLeader=>e.Count==1 && e.Where!=null,
                    Operation.MillEither=>e.Count<=50 && e.Where==null,
                    Operation.CycleForBoard=>e.Count==1 && e.Where!=null,
                    Operation.BottomRevealed=>i>=1 && plan.Steps[i-1].Op==Operation.RevealTop || i>=2 && plan.Steps[i-2].Op==Operation.RevealTop,
                    Operation.OpponentBottomCharacter or Operation.BottomHandRedraw or Operation.RestNextMain=>e.Count==1 && e.Where==null,
                    Operation.OpponentReturnCharacter=>e.Count==1 && Valid(e.Where),
                    Operation.RepayExcessDon=>e.Count==1 && e.Where==null && a.When==Timing.End,
                    Operation.AddFaceLife=>e.Count==1 && e.Where?.Rested==null,
                    Operation.FromTrash or Operation.Recover or Operation.LifeTopCost or Operation.PlayTopLife or Operation.FromEither=>e.Count==1,
                    Operation.EndTrashSelf=>c.Kind==CardKind.Character && a.When==Timing.Main && e.Count==1 && e.Where==null,
                    Operation.LeaderPowerCost=>c.Kind==CardKind.Character && a.When is Timing.Main or Timing.Attack or Timing.Played && e.Count==1 && e.Where==null && i==0,
                    Operation.EndBounceSelf=>a.When==Timing.Attack && c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.RevealBoostBottom=>a.When==Timing.Attack && e.Count==1 && e.Where!=null,
                    Operation.DrawOrHeal=>e.Count<=50 && e.Where?.Kind==CardKind.Character,
                    Operation.BottomBattleRival=>a.When==Timing.AfterCharacterBattle && e.Count==1,
                    Operation.EndTrashAlly=>a.When is Timing.Attack or Timing.End && e.Count==1,
                    Operation.MirrorLeader=>a.When is Timing.Blocked or Timing.Attack && c.Kind==CardKind.Character && e.Count==1,
                    Operation.BattleGuard=>e.Count==1 && (e.Where!=null || c.Kind==CardKind.Character),
                    Operation.RestCardsOrDon=>e.Count is >=1 and <=2,
                    Operation.GiveRivalDonFromField=>e.Count<=3 && e.Where==null,
                    Operation.FreezeAny=>e.Count<=2 && e.Where==null,
                    Operation.TakeAllLifeCost=>e.Count==1 && e.Where==null && i==0,
                    Operation.ReadyPermanent=>e.Count==1 && e.Where!=null,
                    Operation.EndFreeze=>e.Count==1 && e.Where!=null && a.When==Timing.Played,
                    Operation.AttachActiveCost=>e.Count<=10 && e.Where!=null && i==0,
                    Operation.ReadyAfterDuel=>e.Count<=100 && e.Where==null && c.Kind==CardKind.Leader,
                    Operation.LimitHighCostPlays=>e.Count<=100 && e.Where==null,
                    Operation.DirectDamage=>c.Kind==CardKind.Character && a.When==Timing.KnockedOut && (e.OptionalTarget==true || e.SelfDamage==true) && e.Count==1 || c.Kind==CardKind.Event && a.When==Timing.Main && e.Count==1 && e.MinOppLife==1 && e.MaxOppLife==1,
                    Operation.ResetOpponentHand=>e.Count<=50 && e.Where==null,
                    Operation.SilenceSelf=>c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.ChooseKeyword=>e.ChooseOne is {} chosen && chosen!=Keyword.None && (chosen&~(Keyword.Banish|Keyword.DoubleAttack|Keyword.Blocker))==0 &&
                        c.Kind==CardKind.Character && a.When==Timing.Main && e.Count==1 && e.Where==null,
                    Operation.RedrawHand=>e.Count==1 && e.Where==null,
                    Operation.DiscardBottomCost=>e.Count<=10 && i==0 && plan.Steps.Length==2 && (plan.Steps[1] is {Op:Operation.TurnBoost,Aim:Aim.Self} ||
                        plan.Steps[1] is {Op:Operation.FromTrash,Mandatory:true}),
                    Operation.LeaveAfterMill=>c.Kind==CardKind.Character && a.When==Timing.AllyHitLeader && e.Count==1 && e.Where==null && i>0 && plan.Steps[i-1].Op==Operation.Mill,
                    Operation.BattleBanish=>a.When==Timing.Attack && e.Count==1 && e.Where==null,
                    Operation.Mill=>e.Count<=50 && (e.Where==null || e.Count==1 && e.Where.Rested==null && i<plan.Steps.Length-1),
                    Operation.DiscardAny=>e.MillForDiscarded==true && e.Count<=10 && a.When==Timing.Counter || e.Count==1 && i==0 && a.When is Timing.OpponentAttack or Timing.Attack or Timing.Defending && e.Where!=null ||
                        e.Count is >=2 and <=10 && a.When is Timing.Main or Timing.Attack && i==plan.Steps.Length-1,
                    Operation.BottomAfterBattle=>a.When==Timing.Attack && c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.EndStage=>a.When==Timing.End && c.Kind==CardKind.Stage && e.Where==null && e.Count==1,
                    Operation.DiscardTo or Operation.RivalDiscardTo=>e.Count<=50 && e.Where==null,
                    Operation.ReturnToShuffle=>e.Count<=50 && e.Where==null && i==0,
                    Operation.CombatDouble=>a.When==Timing.Attack && c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.ChooseRemoval=>e.Count==1 && e.Where!=null,
                    Operation.LifeOrPenalty=>a.When==Timing.OpponentAttack && e.Count==1 && e.Where==null && i+1<plan.Steps.Length,
                    Operation.ExtraTurn=>c.Kind==CardKind.Character && e.Count==1 && e.Where==null && a.When==Timing.Played,
                    Operation.CopyAttackerPower or Operation.BattleBlocker=>a.When==Timing.OpponentAttack && c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.OpponentReturnDon=>e.Count<=10 && e.Where==null,
                    Operation.EndDiscardTo=>e.Count<=50 && e.Where==null && a.When is Timing.Attack or Timing.Played or Timing.End,
                    Operation.KnockOutCost=>e.Count==1 && i==0 && a.When is Timing.Main or Timing.Attack or Timing.Played or Timing.Counter,
                    Operation.SuppressEnemyOnPlay=>e.Count==1 && e.Where==null && a.When==Timing.Main,
                    Operation.TrashAllyCost=>c.Kind is CardKind.Character or CardKind.Event or CardKind.Leader && e.Count==1 && a.When is Timing.Main or Timing.Attack or Timing.Played && i==0,
                    Operation.TrashToBottomCost=>e.Count<=50 && e.Where?.Rested==null && i==0,
                    Operation.ReturnPairCost=>e.Count==1 && i==0 && e.Where?.Rested==null && c.Kind==CardKind.Character,
                    Operation.OpponentRecycle=>e.Count<=50 && e.Where?.Rested==null,
                    Operation.PeekRivalTop=>e.Count==1 && e.Where==null,
                    Operation.DeclareRivalCost=>e.Count==1 && e.Where==null && i<plan.Steps.Length-1,
                    Operation.ReadyAtEnd=>e.Count==1 && (c.Kind==CardKind.Character && e.Where==null || c.Kind==CardKind.Event && e.Where!=null),
                    Operation.LockEffectDraw=>e.Count==1 && e.Where==null,
                    Operation.TrashAllLifeCost=>e.Count==1 && i==0 && e.Where==null,
                    Operation.ChooseTurnKeyword=>e.Count==1 && e.Where!=null,
                    Operation.InvokeHandTrigger=>e.Count==1 && a.When==Timing.Trigger && e.Where!=null && i==plan.Steps.Length-1,
                    Operation.TrashAllies=>e.Count==1 && e.Where==null,
                    Operation.BothTrashLife=>e.Count==1 && e.Where==null,
                    Operation.OpponentDiscard or Operation.OppDiscardOrLife or Operation.RandomDiscard=>e.Count<=50 && e.Where==null,
                    Operation.RevealTop=>e.Count==1 && e.Where?.Rested==null,
                    Operation.ReturnRevealedTop=>e.Count==1 && e.Where==null && i==2 && plan.Steps[0] is {Op:Operation.Reveal,Count:1} && plan.Steps[1].Op==Operation.Draw,
                    Operation.HandBottom=>e.Where==null && (e.Count==1 && e.RestSource==null || e.Count==2 && e.RestSource==true && i==0 && a.When==Timing.Main),

                    Operation.AttackActive=>c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.AttackTax=>e.Count<=5 && e.Where==null,
                    Operation.TransferDon=>e.Count<=10,
                    Operation.RecoverSelf=>a.When==Timing.KnockedOut && e.Count==1 && e.Where==null,
                    Operation.BreakStageCost=>e.Count==1 && i==0 && e.Where?.Kind==CardKind.Stage,
                    Operation.ReadySelfOrDon=>e.Count==1 && c.Kind==CardKind.Character && e.Where==null,
                    Operation.FlipLifeCost=>e.Count<=5 && e.Where==null,
                    Operation.AttachRested=>e.Count<=10,
                    Operation.AddDon or Operation.ReturnDonCost=>e.Count<=10 && (e.Where==null || e.Op==Operation.ReturnDonCost && i==0 && e.Where.Kind==CardKind.Character),
                    Operation.DetachDonCost=>e.Count<=10 && e.Where==null && i==0 && a.When==Timing.Main,
                    Operation.Reveal=>e.Count<=3 && e.Where?.Rested==null && (i==0 || e.PrepareDeploy==true),
                    Operation.Discard or Operation.DiscardCost=>(e.Count==1 || e.Count is 2 or 3 && e.Op==Operation.DiscardCost) && e.Where?.Rested==null,
                    Operation.ReturnCost or Operation.BottomCost=>e.Count==1 && i==0,
                    Operation.Deploy or Operation.DeployPermanent=>e.Count==1 && e.Where?.Rested==null,
                    Operation.PlaySelf=>a.When==Timing.Trigger && c.Kind is CardKind.Character or CardKind.Stage && plan.Steps.Length==1 && e.Count==1 && e.Where==null,
                    Operation.PlayTrigger or Operation.TriggerToHand=>a.When==Timing.Trigger && c.Kind==CardKind.Character && e.Count==1 && e.Where==null,
                    Operation.CharacterToLife=>e.Count==1,
                    Operation.TradeKO=>a.When==Timing.AfterCharacterBattle && e.Count==1,
                    Operation.RevealEnemyHand=>e.Count is 1 or 2 && (e.Where==null || e.Count==1),
                    Operation.DeployFromLook=>e.Count<=10 && e.Where?.Kind is CardKind.Character or CardKind.Stage,
                    Operation.SearchDeck=>e.Count==1 && e.Where!=null && i==plan.Steps.Length-1,
                    Operation.DeployFromDeck=>(e.Count==1 || e.IncludeTrash==true && e.Count<=5) && i==plan.Steps.Length-1,
                    Operation.NextPlayDiscount=>e.Count<=10 && e.Where?.Kind==CardKind.Character && a.When==Timing.Main && plan.Once==true,
                    Operation.ReorderTop=>e.Count<=5 && e.Where==null,
                    Operation.DeployTop=>e.Count==1 && e.Where?.Kind==CardKind.Character && i==plan.Steps.Length-1,
                    Operation.HandToLife=>e.Count==1 && (e.Where==null || e.PublicReveal==true),
                    Operation.ReturnSelf=>e.Count==1 && e.Where==null && c.Kind==CardKind.Character && a.When==Timing.Main,
                    Operation.HandTop=>e.Count==1 && e.Where==null && (e.Mandatory==true || i==0),
                    Operation.StageKO=>e.Count==1,
                    Operation.RestrictBlock=>a.When==Timing.Attack && e.Where!=null && e.Count==1,
                    Operation.SetFieldBase=>e.Count==1,
                    Operation.LeaderCombatBoost=>e.Count==1 && e.Where==null && a.When is Timing.LeaderBattle or Timing.OpponentAttack or Timing.Counter or Timing.Attack,
                    Operation.RestCost=>(e.Count<=2 || e.Count is 3 or 4 && e.Where==null && e.LeaderAttribute==null) && (i==0 || e.Count==1 && c.Kind==CardKind.Event && e.Where?.Kind==CardKind.Character && i<plan.Steps.Length-1) && (e.Where==null || e.LeaderAttribute==null),
                    Operation.EndReadyDon=>e.Count<=10 && e.Where==null && a.When is Timing.Played or Timing.Attack or Timing.Main,
                    Operation.EndHeal=>e.Count==1 && e.Where==null && a.When==Timing.Main,
                    Operation.ProtectBoardFromEffects=>e.Count==1 && Valid(e.Where),
                    Operation.PayAnyDon=>e.Count<=10 && e.Where==null && i==0 && a.When==Timing.OpponentAttack,
                    Operation.TrashSelf=>e.Count==1 && i==0 && c.Kind is CardKind.Character or CardKind.Stage,
                    Operation.Revive=>e.Count==1 && e.Where==null && (a.When is Timing.KnockedOut or Timing.EffectKO) && i==plan.Steps.Length-1,
                    _=>e.Count==1 && e.Where==null}));
                continue;
            }
            if(e.Op is Operation.ReadyDon or Operation.Draw or Operation.DrawTo or Operation.PayDon){
                Check(c,e.Aim==Aim.None && e.Where==null && !e.All && e.Count<=10);
                if(e.Op==Operation.PayDon)Check(c,(c.Kind==CardKind.Event && (i==0 || a.When==Timing.Counter)
                    || c.Kind is CardKind.Character or CardKind.Leader && i==0 && a.When is Timing.EffectKO or Timing.Played or Timing.Attack or Timing.End or Timing.OpponentAttack or Timing.Blocked or Timing.Main) && i<plan.Steps.Length-1);
            }else{
                Check(c,e.Count<=5 && (!e.All||e.Count==1) && (e.Op switch{
                    Operation.Rest => e.Aim is Aim.EnemyUnit or Aim.EnemyField,
                    Operation.ReducePower => e.Aim is Aim.EnemyUnit or Aim.EnemyField or Aim.BothCharacters,
                    Operation.CombatPenalty=>e.Aim==Aim.EnemyField && a.When==Timing.OpponentAttack,
                    Operation.ChangeTarget=>(a.When is Timing.OpponentAttack or Timing.Counter) && e.Count==1 && !e.All && e.Aim is Aim.Self or Aim.OwnField or Aim.Ally,
                    Operation.ZeroBasePower or Operation.ZeroCost=>e.Aim==Aim.EnemyUnit && e.Count==1 && !e.All,
                    Operation.CopyEnemyPower=>e.Count==1 && !e.All && (e.Aim==Aim.EnemyUnit || e.Aim==Aim.EnemyField && e.Where?.Kind==CardKind.Leader),
                    Operation.Bounce=>e.Aim==Aim.Ally && e.Count==5 && a.When==Timing.Counter || e.Count==1 && e.Aim is Aim.Ally or Aim.BothCharacters or Aim.EnemyUnit || e.SecondMaxCost!=null,
                    Operation.SendBottom=>e.Aim==Aim.Self && e.Count==1 && e.Where==null && c.Kind==CardKind.Character || e.Aim is Aim.Ally or Aim.BothCharacters or Aim.EnemyUnit &&
                        (e.Count==1 || e.Count==2 && e.Aim is Aim.EnemyUnit or Aim.BothCharacters && !e.All),
                    Operation.OwnEndBoost=>e.Aim is Aim.Ally or Aim.Leader or Aim.OwnField,
                    Operation.ThroughBuff=>e.Aim is Aim.Ally or Aim.Leader or Aim.Self or Aim.OwnField,
                    Operation.GrantBanish or Operation.GrantDoubleAttack=>e.Aim is Aim.OwnField or Aim.Self,
                    Operation.FieldCostBoost or Operation.ThroughCostBoost=>e.Aim==Aim.Ally || e.Op==Operation.ThroughCostBoost && e.Aim==Aim.Self && c.Kind==CardKind.Character,
                    Operation.Unblockable=>e.Aim is Aim.Ally or Aim.OwnField,
                    Operation.ThroughDebuff => e.Aim is Aim.EnemyField or Aim.EnemyUnit,
                    Operation.ZeroCurrentPower=>e.Aim==Aim.EnemyUnit && e.Count==1 && !e.All,
                    Operation.SwapBase=>e.Count==2 && e.Aim is Aim.EnemyUnit or Aim.Ally && !e.All,
                    Operation.FreezeOne => e.Aim==Aim.EnemyUnit && e.Count==1 && e.Where?.Rested==true && !e.All,
                    Operation.TrashEnemy=>e.Aim==Aim.EnemyUnit && e.Count==1 && !e.All,
                    Operation.NoBlock=>e.Aim==Aim.EnemyUnit,
                    Operation.CombatPerCard=>e.Aim is Aim.OwnField or Aim.Self && i>0 && plan.Steps[i-1].Op is Operation.DiscardAny or Operation.Bounce && e.Count==1 && !e.All,
                    Operation.CombatPerDon => e.Aim==Aim.OwnField && i>0 && plan.Steps[i-1].Op==Operation.PayAnyDon && e.Count==1 && !e.All,
                    Operation.NoAttack=>e.Aim is Aim.EnemyUnit or Aim.EnemyField,
                    Operation.RestFreeze or Operation.NoRest or Operation.ReduceCost => e.Aim==Aim.EnemyUnit,
                    Operation.Freeze=>e.Aim is Aim.EnemyUnit or Aim.EnemyField,
                    Operation.Silence=>e.Aim is Aim.EnemyUnit or Aim.EnemyField,
                    Operation.KnockOut=>e.Aim is Aim.EnemyUnit or Aim.Ally || e.Aim==Aim.BothCharacters && (e.All || e.Count==1),
                    Operation.SetBase => e.Aim is Aim.Leader or Aim.SelfAndLeader or Aim.OwnField && e.Count==1 && e.Where==null && !e.All,
                    Operation.LeaderBonus => e.Aim==Aim.Leader && e.Count==1 && e.Where==null && !e.All,
                    Operation.CombatBoost => (a.When is Timing.Counter or Timing.OpponentAttack && e.Aim==Aim.OwnField ||
                        e.Aim==Aim.Self && a.When is Timing.Blocked or Timing.Attack or Timing.OpponentAttack) && e.Count==1 && !e.All,
                    Operation.Ready => e.Aim is Aim.Ally or Aim.OwnField || e.Aim==Aim.Leader && e.Count==1 || e.Aim==Aim.Self && e.Count==1 && e.Where==null,
                    Operation.ProtectInBattle=>a.When==Timing.Counter && e.Aim==Aim.Ally && e.Count==1 && !e.All,
                    Operation.GrantCharacterRush=>e.Aim==Aim.Ally,
                    Operation.GrantBlocker => e.Aim==Aim.Ally || e.Aim==Aim.Self && e.Count==1 && c.Kind==CardKind.Character,
                    Operation.TurnBoost when e.Aim==Aim.BothCharacters => e.Count==1,
                    Operation.TurnBoost or Operation.GrantRush => e.Aim is Aim.Ally or Aim.OwnField or Aim.Self,
                    _=>false}));
            }
        }
    }
    public static bool IsVanilla(Card c)=>c.Kind==CardKind.Character && c.Keywords==Keyword.None && c.Abilities is not {Length:>0}
        && c.Passive==null && c.Modifiers==null && c.Aliases==null && c.CopyLimit==null;
    internal static bool HasAttribute(Card card,Piece? unit,string attribute)=>
        unit?.ExtraAttribute==attribute || card.Attribute?.Split(',').Contains(attribute)==true;
    public static bool Matches(Card c,Piece? piece,Filter? f,int power=0,int? basePower=null,int? fieldCost=null,Keyword? current=null)
    {
        if(f==null)return true;
        if(f.AnyAttributes!=null && !f.AnyAttributes.Any(attribute=>HasAttribute(c,piece,attribute)))return false;
        if(f.OrAnyEvent==true && c.Kind==CardKind.Event)return true;
        if(f.NoAttackAction==true && piece?.Silenced!=true && c.Abilities?.Any(a=>a.When==Timing.Attack)==true)return false;
        if(power>f.MaxPower || f.Blocker is bool flag && (current??c.Keywords).HasFlag(Keyword.Blocker)!=flag)return false;
        if(f.CostEqualsAttached==true && (piece==null || (fieldCost??c.Cost)!=piece.Attached))return false;
        if(c.Power>f.MaxOriginalPower)return false;
        if(f.HasOnPlay is bool present && (c.Abilities?.Any(a=>a.When==Timing.Played)==true)!=present)return false;
        if(f.Vanilla!=null && f.Vanilla!=IsVanilla(c))return false;
        if(f.ExcludedName!=null && c.Named(f.ExcludedName))return false;
        if(f.OrName!=null && c.Named(f.OrName))return true;
        if(f.LeaderOrStage==true && c.Kind is not (CardKind.Stage or CardKind.Leader))return false;
        if(f.OrStage==true && c.Kind==CardKind.Stage)return true;
        if((piece?.Attached??0)<f.MinAttached || f.AllTraits?.Any(tag=>c.Traits?.Contains(tag)!=true)==true)return false;
        if(f.OrEventColor!=null && c.Kind==CardKind.Event && c.Colors.Contains(f.OrEventColor))return true;
        if(f.Attribute!=null && !HasAttribute(c,piece,f.Attribute) || f.Color!=null && !c.Colors.Contains(f.Color))return false;
        if(f.Rested!=null && piece?.Rested!=f.Rested || (fieldCost??c.Cost)<f.MinCost || (fieldCost??c.Cost)>f.MaxCost || c.Cost>f.MaxOriginalCost || c.Cost<f.MinOriginalCost ||
            f.Kind!=null && c.Kind!=f.Kind || (basePower??c.Power)>f.MaxBasePower || (basePower??c.Power)<f.MinBasePower || power<f.MinPower)return false;
        return f.Names==null && f.AnyTraits==null && f.OrTrigger!=true && f.OrAttribute==null ||
            f.OrAttribute!=null && HasAttribute(c,piece,f.OrAttribute) ||
            f.OrTrigger==true && piece?.Silenced!=true && c.Abilities?.Any(a=>a.When==Timing.Trigger)==true ||
            f.Names?.Any(c.Named)==true ||
            c.Traits!=null && f.AnyTraits?.Any(c.Traits.Contains)==true;
    }
    public static string Condition(Filter? f)
    {
        if(f==null)return "";
        List<string> parts=[];
        if(f.Rested is bool rested)parts.Add(rested?"已横置":"活动");
        if(f.MinCost!=null)parts.Add($"费用≥{f.MinCost}");
        if(f.MaxCost!=null)parts.Add($"费用≤{f.MaxCost}");
          if(f.MaxOriginalCost!=null)parts.Add($"原本费用≤{f.MaxOriginalCost}");
          if(f.MinOriginalCost!=null)parts.Add($"原本费用≥{f.MinOriginalCost}");
        if(f.MinPower!=null)parts.Add($"当前力量≥{f.MinPower}");
        if(f.MaxPower!=null)parts.Add($"当前力量≤{f.MaxPower}");
        if(f.Blocker!=null)parts.Add(f.Blocker==true?"有阻挡":"无阻挡");
        if(f.AllTraits!=null)parts.Add(string.Join(" 且 ",f.AllTraits));
        if(f.MinAttached!=null)parts.Add($"贴咚≥{f.MinAttached}");
        if(f.MaxBasePower!=null)parts.Add($"原始力量≤{f.MaxBasePower}");
        if(f.MinBasePower!=null)parts.Add($"基础力量≥{f.MinBasePower}");
        if(f.Kind==CardKind.Character)parts.Add("人物");
        if(f.MaxOriginalPower!=null)parts.Add($"原本力量≤{f.MaxOriginalPower}");
        if(f.Vanilla==true)parts.Add("原本无效果");
        if(f.HasOnPlay is bool present)parts.Add(present?"有登场时效果":"没有登场时效果");
        if(f.CostEqualsAttached==true)parts.Add("当前费用等于所贴咚数");
        if(f.Kind==CardKind.Leader)parts.Add("领袖");
        if(f.LeaderOrStage==true)parts.Add("领袖或舞台");
        if(f.Kind==CardKind.Event)parts.Add("事件");
        if(f.Kind==CardKind.Stage)parts.Add("舞台");
        if(f.Attribute!=null)parts.Add("属性 "+f.Attribute);
        if(f.Color!=null)parts.Add("颜色 "+f.Color);
        if(f.ExcludedName!=null)parts.Add("除 "+f.ExcludedName);
        if(f.OrEventColor!=null)parts.Add("或 "+f.OrEventColor+" 事件");
        if(f.OrName!=null)parts.Add("或 "+f.OrName);
        if(f.OrStage==true)parts.Add("或舞台");
        if(f.AnyAttributes!=null)parts.Add("属性 "+string.Join(" 或 ",f.AnyAttributes));
        if(f.OrAnyEvent==true)parts.Add("或事件");
        if(f.NoAttackAction==true)parts.Add("没有攻击时效果");
        string[] ids=[..f.Names??[],..f.AnyTraits??[],..f.OrAttribute==null?Array.Empty<string>():new[]{"属性 "+f.OrAttribute},..f.OrTrigger==true?new[]{"含触发"}:Array.Empty<string>()];
        if(ids.Length>0)parts.Add("("+string.Join(" 或 ",ids)+")");
        return parts.Count==0?"":" ["+string.Join("，",parts)+"]";
    }
    internal static IEnumerable<(Keyword key,string name)> KeywordOptions(Instruction ins){
        foreach(var (key,name) in new[]{(Keyword.DoubleAttack,"双重攻击"),(Keyword.Banish,"放逐"),(Keyword.Blocker,"阻挡")})
            if((ins.ChooseOne&key)==key)yield return (key,name);
    }
    internal static string Duration(Instruction e,string prefix="至")=>prefix+(e.UntilOwnStart==true?"己方下个回合开始":"对方下个回合结束");
    public static string Describe(Instruction e)
    {
        string filter=Condition(e.Where);
        if(e.DoubleAtHand!=null)return Describe(e with {DoubleAtHand=null})+$"，己方手牌≤{e.DoubleAtHand} 张时加成翻倍";
        if(e.OnlyOnEntry==true)return "仅在此人物登场回合继续，"+Describe(e with {OnlyOnEntry=null});
        if(e.HandDeficit!=null)return $"手牌比对方少至少 {e.HandDeficit} 张时，"+Describe(e with {HandDeficit=null});
        if(e.RaisedMaxCost!=null)return Describe(e with {RaisedMaxCost=null,RaiseLimitWithAllyCost=null})+$"，己方有费用≥{e.RaiseLimitWithAllyCost} 的人物时改为费用≤{e.RaisedMaxCost}";
        if(e.RivalTurnOnly==true)return "仅限对方回合，"+Describe(e with {RivalTurnOnly=null});
        if(e.RequiresEnemyKO==true)return "本回合对方有人物被击倒时，"+Describe(e with {RequiresEnemyKO=null});
        if(e.FaceDownLife==true)return Describe(e with {FaceDownLife=null}).Replace("正面","背面");
        if(e.Op==Operation.ThroughCostBoost && e.Aim==Aim.Self)return $"至对方下个回合结束时，本卡费用 +{e.Value}";
        if(e.MinCombinedLife!=null)return $"双方生命合计≥{e.MinCombinedLife} 时，"+Describe(e with {MinCombinedLife=null});
        if(e.AttackerMatches!=null)return "攻击者"+Condition(e.AttackerMatches)+"时，"+Describe(e with {AttackerMatches=null});
        if(e.BottomAtEnd==true)return Describe(e with {BottomAtEnd=null})+"，回合结束将其放回牌底";
        if(e.BanishAtTrash!=null)return Describe(e with {BanishAtTrash=null})+$"，废弃区≥{e.BanishAtTrash} 张时该人物本回合获得放逐";
        if(e.BoardDeficit!=null)return $"己方人物比对方少至少 {e.BoardDeficit} 名时，"+Describe(e with {BoardDeficit=null});
        if(e.SecondOriginalCost!=null)return $"同时击倒至多 1 名原本费用≤{e.Where!.MaxOriginalCost} 和另外至多 1 名原本费用≤{e.SecondOriginalCost} 的对方人物";
        if(e.Op==Operation.GrantBlocker && e.ReadyFirst==true)return "重置该目标并"+Describe(e with {ReadyFirst=null});
        if(e.AlsoSilence==true)return Describe(e with {AlsoSilence=null})+"，该人物的效果同时无效";
        if(e.KOAtCost!=null)return Describe(e with {KOAtCost=null})+$"，若该人物费用≤{e.KOAtCost} 则将其击倒";
        if(e.KOAfterSilence==true)return Describe(e with {KOAfterSilence=null})+"，然后将该人物击倒";
        if(e.Op==Operation.DeployPermanent && e.MaxTotalCost is int budget)return Describe(e with {MaxTotalCost=null})+$"（合计费用≤{budget}）";
        if(e.SilencePenalty!=null)return Describe(e with {SilencePenalty=null})+$"，同一目标本回合力量 -{e.SilencePenalty}";
        if(e.LifeMoveCost==true)return Describe(e with {LifeMoveCost=null})+"，成功后继续";
        if(e.MaxCostByEnemyDon==true)return "费用不高于对方场上咚数，"+Describe(e with {MaxCostByEnemyDon=null});
        if(e.ReturnExcessAtEnd==true)return Describe(e with {ReturnExcessAtEnd=null})+"，本回合结束时将场上超过对方数量的咚放回咚卡组";
        if(e.LeaderMatches!=null)return "领袖"+Condition(e.LeaderMatches)+" 时，"+Describe(e with {LeaderMatches=null});
        if(e.Pay!=null && e.Op!=Operation.Reveal)return $"支付 {e.Pay} 咚并"+Describe(e with {Pay=null});
        if(e.ContinueIfDeployed==true)return Describe(e with {ContinueIfDeployed=null})+"，仅登场后继续";
        if(e.MaxCostByOwnDon==true)return Describe(e with {MaxCostByOwnDon=null})+"（费用不高于己方场上咚总数）";
        if(e.NotSelf==true)return Describe(e with {NotSelf=null})+"（自身除外）";
        if(e.Op==Operation.SendBottom && e.Aim==Aim.Self)return "将本卡放回牌库底";
        if(e.Op==Operation.Ready && e.Aim==Aim.Self)return "重置本卡";
        if(e.MaxHand!=null)return $"手牌≤{e.MaxHand} 时，"+Describe(e with {MaxHand=null});
        if(e.MinEnemyHand!=null)return $"对方手牌≥{e.MinEnemyHand} 时，"+Describe(e with {MinEnemyHand=null});
        if(e.OnlyCharacters!=null)return "己方至少有 1 名人物且所有己方人物都符合"+Condition(e.OnlyCharacters)+" 时，"+Describe(e with {OnlyCharacters=null});
        if(e.MaxEnemyHand!=null)return $"对方手牌≤{e.MaxEnemyHand} 时，"+Describe(e with {MaxEnemyHand=null});
        if(e.MinAllyPower!=null)return $"己方有人物力量≥{e.MinAllyPower} 时，"+Describe(e with {MinAllyPower=null});
        if(e.MinOppDon!=null)return $"对方场上咚≥{e.MinOppDon} 时，"+Describe(e with {MinOppDon=null});
        if(e.MinLeaderColors!=null)return $"己方领袖颜色≥{e.MinLeaderColors} 种时，"+Describe(e with {MinLeaderColors=null});
        if(e.MinAllyCost!=null)return $"己方有人物费用≥{e.MinAllyCost} 时，"+Describe(e with {MinAllyCost=null});
        if(e.MinEnemyBoard!=null)return $"对方至少有 {e.MinEnemyBoard} 名人物{Condition(e.EnemyBoardFilter)}时，"+Describe(e with {MinEnemyBoard=null});
        if(e.MinBoard!=null)return $"己方至少有 {e.MinBoard} 名人物{Condition(e.BoardFilter)}时，"+Describe(e with {MinBoard=null});
        if(e.MaxMatchingBoard!=null)return $"己方至多有 {e.MaxMatchingBoard} 名人物{Condition(e.BoardFilter)}时，"+Describe(e with {MaxMatchingBoard=null});
        if(e.ThroughOpponent==true && e.Op==Operation.GrantBlocker)return e.Aim==Aim.Self?"至对方下回合结束，本卡获得阻挡":"至对方下回合结束，赋予至多 1 名己方人物阻挡"+filter;
        if(e.KOAtPower!=null)return Describe(e with {KOAtPower=null})+$"，该人物力量≤{e.KOAtPower} 则将其击倒";
        if(e.LeaderPerKO!=null)return Describe(e with {LeaderPerKO=null})+$"，每实际击倒 1 人，本回合领袖 +{e.LeaderPerKO}";
        if(e.PairMaxCost!=null)return $"另选 1 名横置登场，两人中至少 1 人费用≤{e.PairMaxCost}"+filter;
        if(e.AttachLeaderAsCost==true)return "给领袖附着 1 张活动咚，并"+Describe(e with {AttachLeaderAsCost=null});
        if(e.BounceAfterSilence==true)return Describe(e with {BounceAfterSilence=null})+"，并收回持有者手牌";
        if(e.DonBehind!=null)return $"己方比对方少至少 {e.DonBehind} 张咚时，"+Describe(e with {DonBehind=null});
        if(e.FewerUnits==true)return "己方人物少于对方时，"+Describe(e with {FewerUnits=null});
        if(e.MinEventTrash is int nEvent)return $"己方废弃区有至少 {nEvent} 张事件时，"+Describe(e with {MinEventTrash=null});
        if(e.RivalDeployOnBounce is int limit)return Describe(e with {RivalDeployOnBounce=null})+$"，若返回成功，对方可从手牌登场至多 1 名费用≤{limit}的人物";
        if(e.AlsoTurnPower is int more)return Describe(e with {AlsoTurnPower=null})+$"，所选卡牌本回合再获得力量 +{more}";
        if(e.OrDiscard==true)return Describe(e with {OrDiscard=null})+"，也可改为弃置 1 张手牌";
        if(e.MaxRivalBoard!=null)return $"对方至多有 {e.MaxRivalBoard} 名人物时，"+Describe(e with {MaxRivalBoard=null});
        if(e.SameDiscardName==true)return "仅限与弃牌同名，"+Describe(e with {SameDiscardName=null});
        if(e.ActiveDonOnly==true)return $"可将 {e.Count} 张活动咚放回咚卡组继续";
        if(e.SkipRefresh==true)return e.Op==Operation.Ready?"重置自身，下次刷新阶段不重置":Describe(e with {SkipRefresh=null})+"，该人物下次刷新时不重置";
        if(e.BoardBonus is {} board)return Describe(e with {BoardBonus=null})+$"，己方人物{Condition(board.Where)}≥{board.Size} 时同一目标再 +{board.Power}";
        if(e.TrashBonus is {} bonus)return Describe(e with {TrashBonus=null})+$"，废弃区≥{bonus.Threshold} 张时"+
            (bonus.MaxCost!=null?$"改为费用≤{bonus.MaxCost}":bonus.Power!=null?$"同一目标再 +{bonus.Power}":"同一目标还获得双重攻击");
        if(e.AnyZeroCost==true)return "任一方有零费人物时，"+Describe(e with {AnyZeroCost=null});
        if(e.ZeroOrMore==true)return (e.RivalCostOnly==true?"对方":"任一方")+$"有费用为 0 或≥{e.EitherCharacterCost} 的人物时，"+Describe(e with {ZeroOrMore=null,EitherCharacterCost=null});
        if(e.MaxTotalLife!=null)return $"双方生命合计≤{e.MaxTotalLife} 时，"+Describe(e with {MaxTotalLife=null});
        if(e.EitherDon!=null)return $"任一方场上咚≥{e.EitherDon} 时，"+Describe(e with {EitherDon=null});
        if(e.TrashAtLeast is int trash)return $"己方废弃区至少 {trash} 张时，"+Describe(e with {TrashAtLeast=null});
        if(e.EitherCharacterCost!=null)return $"任一方有人物费用≥{e.EitherCharacterCost} 时，"+Describe(e with {EitherCharacterCost=null});
        if(e.LessLife==true)return "己方生命少于对方时，"+Describe(e with {LessLife=null});
        if(e.NoMoreLife==true)return "己方生命不多于对方时，"+Describe(e with {NoMoreLife=null});
        if(e.MaxCostByLife is {} life)return Describe(e with {MaxCostByLife=null})+
            (life==LifeCount.Own?"（费用不高于己方生命数）":life==LifeCount.Combined?"（费用不高于双方生命之和）":"（费用不高于对方生命数）");
        if(e.MinLife!=null)return $"己方生命≥{e.MinLife} 时，"+Describe(e with {MinLife=null});
        if(e.DistinctNames==true)return Describe(e with {DistinctNames=null})+"（不能与已选人物同名）";
        if(e.AtMostLife!=null)return $"己方生命≤{e.AtMostLife} 时，"+Describe(e with {AtMostLife=null});
        if(e.MinDon!=null)return (e.OrNoDon==true?"场上咚为 0 或":"")+$"场上咚≥{e.MinDon} 时，"+Describe(e with {MinDon=null});
        if(e.BehindDon==true)return "己方场上咚更少时，"+Describe(e with {BehindDon=null});
        if(e.NoMoreDon==true)return "己方场上咚不多于对方时，"+Describe(e with {NoMoreDon=null});
        if(e.MaxOppLife!=null)return $"对方生命≤{e.MaxOppLife} 时，"+Describe(e with {MaxOppLife=null});
        if(e.MinOppLife!=null && e.Op!=Operation.OppTakeLife)return $"对方生命≥{e.MinOppLife} 时，"+Describe(e with {MinOppLife=null});
        if(e.MaxDon!=null)return $"己方场上咚≤{e.MaxDon} 时，"+Describe(e with {MaxDon=null});
        if(e.EitherPower!=null)return $"任一方场上有人物力量≥{e.EitherPower} 时，"+Describe(e with {EitherPower=null});
        if(e.DifferentNames!=null)return $"己方人物有至少 {e.DifferentNames} 个不同名字时，"+Describe(e with {DifferentNames=null});
        if(e.RequireBothNames!=null)return "己方人物同时有 "+string.Join(" 和 ",e.RequireBothNames)+(e.BothBasePower!=null?$" 且基础力量均为 {e.BothBasePower}":"")+" 时，"+Describe(e with {RequireBothNames=null});
        if(e.EmptyDeck==true)return "己方牌库为空时，"+Describe(e with {EmptyDeck=null});
        if(e.MinStageCost!=null)return $"己方舞台费用≥{e.MinStageCost} 时，"+Describe(e with {MinStageCost=null});
        if(e.WhileSourceRested==true)return "本卡横置时，"+Describe(e with {WhileSourceRested=null});
        if(e.MinTotalAttached!=null)return $"己方共附着至少 {e.MinTotalAttached} 咚时，"+Describe(e with {MinTotalAttached=null});
        if(e.RestSource==true)return "横置本卡并"+Describe(e with {RestSource=null});
        if(e.ProtectCharacter==true)return Describe(e with {ProtectCharacter=null})+"，若选择人物，本回合该人物不会被击倒";
        if(e.Op==Operation.GrantRush && e.Aim==Aim.Self)return "本卡本回合获得速攻";
        if(e.Aim==Aim.Self && e.Op is Operation.TurnBoost or Operation.ThroughBuff or Operation.CombatBoost)
            return (e.Op==Operation.CombatBoost?"本次战斗":e.Op==Operation.TurnBoost?"本回合":Duration(e))+$"自身力量 +{e.Value}";
        switch(e.Op){
            case Operation.Search when e.DrawOnMiss==true:return Describe(e with {DrawOnMiss=null})+"，若没有加入手牌则抽 1 张";
            case Operation.Search:case Operation.SearchHidden:
                if(e.PublicReveal==true)return "公开牌顶 1 张，至多取 1 张"+filter+"加入手牌，其余放底";
                if(e.TrashSelected==true)return $"看牌顶 {e.Count} 张，弃置至多 {e.SearchLimit??1} 张"+filter+(e.OrderRemainder==true?"，余牌自选顺序放顶或放底":"，余牌自选顺序放底");
                if(e.OrderRemainder==true)return $"看牌顶 {e.Count} 张，"+(e.Op==Operation.Search?"公开":"私下")+"取至多 1 张"+filter+"加入手牌，余牌自选顺序放顶或放底";
                return $"看牌顶 {e.Count} 张，"+(e.Op==Operation.Search?"公开":"私下")+$"取至多 {e.SearchLimit??1} 张"+filter+"，余牌自选顺序放底";
            case Operation.InspectLife:return "可查看任一方最上方生命，放回生命区顶部或底部";
            case Operation.Heal:return (e.Mandatory==true?"":"可")+"将牌库顶 1 张加入生命区顶部";
            case Operation.OrderLife:return (e.EnemyLifeEdges==true?"查看对方全部生命，":"查看己方全部生命，")+(e.MoveOneToDeck==true?"将其中 1 张移到牌库顶，":"")+"按任意顺序放回生命区";
            case Operation.SearchLife:return $"查看牌库顶 {e.Count} 张，将至多 1 张"+filter+"正面放入生命区顶部，剩余自选顺序放底";
            case Operation.TrashFaceLife:return "弃置自己全部正面生命牌";
            case Operation.AddFaceLife:return (e.TrashOnly==true?"从废弃区":"从手牌或废弃区")+"将至多 1 张"+filter+"正面放入生命区顶部";
            case Operation.HandFaceLife:return "从手牌将至多 1 张"+filter+"正面放入生命区顶部"+(e.OwnLifeEdges==true?"或底部":"");
            case Operation.RevealRivalAndDraw:return "对方公开当前所有手牌，然后对方抽 1 张";
            case Operation.RecycleRival:return "从对方废弃区选择至多 1 张放回对方牌底";
            case Operation.RecycleForPower:return $"从废弃区选任意张{filter}放回牌底，每 {e.Count} 张使本卡本回合力量 +{e.Value}";
            case Operation.HideAllLife:return "己方所有正面生命牌翻回背面";
            case Operation.StageWithHand:return "可将本舞台和 1 张手牌按任意顺序放到牌底继续";
            case Operation.InvokeTrashEvent:return "可发动废弃区 1 张事件的主要效果"+filter;
            case Operation.InvokeHandEvent:return "可免费发动手牌中至多 1 张事件"+filter;
            case Operation.OpponentAddDon:return "对方可从咚卡组添加 1 张活动咚";
            case Operation.BounceStage:return "将任一方至多 1 张舞台收回持有者手牌";
            case Operation.ReturnActiveOrPenalty:return "对方可将 1 张活动咚放回咚卡组，否则继续";
            case Operation.EndAddDon:return "本回合结束时可从咚卡组添加 1 张活动咚";
            case Operation.MatchRivalLeader:return "己方场上有 5 名不同名称人物且都符合"+filter+"时，本回合其基础力量改为对方领袖当前力量";
            case Operation.MillEither:return $"可选一方，从其牌顶弃置 {e.Count} 张";
            case Operation.ShieldGroupBattle:return "直到下个对方回合结束，己方当前人物"+filter+"不会被战斗击倒";
            case Operation.CycleForBoard:return "按己方人物数量"+filter+"抽牌，然后弃置相同张数的手牌";

            case Operation.TrimLife:return $"从生命顶弃置至剩余 {e.Count} 张";
            case Operation.BattleDiscardShield:return "本回合己方在场人物被战斗击倒时可改为弃置 1 张手牌";
            case Operation.BottomRevealed:return "将公开的牌顶放到牌底";
            case Operation.RepayExcessDon:return "将场上的咚放回咚卡组，直至与对方数量相同";
            case Operation.HandToLife:return e.PublicReveal==true?"展示至多 1 张手牌"+filter+"，背面放入生命区顶部":"可将手牌 1 张加入生命区顶部";
            case Operation.EndTrashSelf:return "本回合结束时将此人物放入废弃区";
            case Operation.LeaderPowerCost:return (e.RestSource==true?"可横置自身并":"可")+$"令己方活动领袖本回合 -{e.Value} 继续";
            case Operation.EndBounceSelf:return "本回合结束时此人物返回手牌";
            case Operation.RevealBoostBottom:return $"公开牌顶 1 张，符合{filter}时此卡本回合 +{e.Value}，然后将公开的牌放底";
            case Operation.DrawOrHeal:return $"手牌与生命合计≤{e.Count} 时抽 1 张，若有己方人物{filter}则可改为用牌顶补 1 生命";
            case Operation.BottomBattleRival:return "将本次交战的对方人物"+filter+"放回牌底";
            case Operation.EndTrashAlly:return "回合结束时弃置己方 1 名人物"+filter;
            case Operation.MirrorLeader:return e.ThisTurn==true?"本回合自身基础力量变为对方领袖当前力量":"直到己方下回合开始，自身基础力量改为对方领袖的当前力量";
            case Operation.LockLeaderTarget:return "本回合己方不能攻击对方领袖";
            case Operation.BattleGuard:return (e.Where==null?"自身":"己方当前所有人物"+filter)+(e.ThisTurn==true?"本回合":"直到己方下回合开始")+"不会被战斗击倒";
            case Operation.OpponentHandBottom:return "对方选 1 张手牌放入其牌库底";
            case Operation.OpponentBottomCharacter:return "对方自选 1 名己方人物放到牌库底";
            case Operation.BottomHandRedraw:return "可将全部手牌按自选顺序放在牌底，抽相同数量";
            case Operation.RestNextMain:return "对方场上至多 7 咚时，对方下个主阶段开始时须横置 1 张活动咚";

            case Operation.OpponentReturnCharacter:return "对方选 1 名人物收回自己的手牌"+filter;
            case Operation.ResetOpponentHand:return $"对方将整手牌洗回牌库，再抽 {e.Count} 张";
            case Operation.SilenceSelf:return "本回合自身效果无效";
            case Operation.ChooseKeyword:return "直到对方下回合结束，本卡获得以下一项效果："+string.Join("、",KeywordOptions(e).Select(o=>o.name));
            case Operation.RestCardsOrDon:return $"将对方合计至多 {e.Count} 张{(e.IncludeLeaderStage==true?"卡":"人物或咚")}横置";
            case Operation.DirectDamage:return e.SelfDamage==true?"自己受到 1 点伤害":"对对方造成 1 点伤害";
            case Operation.RedrawHand:return "将整手牌洗回牌库，再抽相同数量";
            case Operation.DiscardBottomCost:return $"可弃 1 张手牌{filter}并将任一方 1 名费用≤{e.Count} 的人物放回牌底继续";
            case Operation.LeaveAfterMill:return "然后将此人物放入废弃区";
            case Operation.BattleBanish:return "本次战斗获得放逐";
            case Operation.NextPlayDiscount:return $"本回合下次从手牌登场{filter}时，费用 -{e.Count}";
            case Operation.NoOwnLifeToHand:return "本回合不能因己方效果将生命加入手牌";
            case Operation.SuppressEnemyOnPlay:return "直到下个对方回合结束，对方的登场时效果无效";
            case Operation.EndStage:return "将此舞台放入废弃区";
            case Operation.DiscardTo:return $"将己方手牌弃至 {e.Count} 张";
            case Operation.RivalDiscardTo:return $"对方将手牌弃至 {e.Count} 张";
            case Operation.ReturnToShuffle:return $"可将废弃区 {e.Count} 张洗回牌库继续";
            case Operation.CombatDouble:return "本卡本次战斗获得双重攻击";
            case Operation.ChooseRemoval when e.BounceOrBottom==true:return "将至多 1 名双方人物"+filter+"放回手牌或牌底";
            case Operation.ChooseRemoval:return "对方至多 1 名人物"+filter+"击倒、返回手牌"+(e.EnemyLifeEdges==true?"或正面加入生命顶或底":"");
            case Operation.LifeOrPenalty:return "对方可弃置最上方生命，否则继续结算";
            case Operation.ExtraTurn:return "本回合结束后追加一个己方回合";
            case Operation.DiscardAny:return e.MillForDiscarded==true?$"可弃至多 {e.Count} 张手牌，弃置等量牌顶":e.Count>1?$"可弃至多 {e.Count} 张手牌"+filter:"可弃任意张符合条件的手牌"+filter;
            case Operation.BottomAfterBattle:return "本次战斗结束时将本卡放回牌库底";
            case Operation.CopyAttackerPower:return "本回合本卡基础力量变为攻击者当前力量";
            case Operation.BattleBlocker:return "本次战斗本卡获得阻挡";
            case Operation.OpponentReturnDon:return $"对方选择自己场上 {e.Count} 张咚放回咚卡组";
            case Operation.EndDiscardTo:return $"本回合结束时，手牌超过 {e.Count} 张则弃至 {e.Count} 张";
            case Operation.KnockOutCost:return "可击倒 1 名己方人物"+filter+" 继续";
            case Operation.CombatPerCard when e.OptionalTarget==true:return $"每收回 1 名人物，可使领袖或 1 名人物本次战斗 +{e.Value}";
            case Operation.CombatPerCard when e.Aim==Aim.Self:return $"每弃 1 张手牌，本次战斗自身 +{e.Value}";
            case Operation.CombatPerCard:return $"每弃 1 张，让{(e.Where?.Kind==CardKind.Leader?"领袖":"领袖或 1 名人物")}本次战斗 +{e.Value}";
            case Operation.TrashToBottomCost:return (e.Pay>0?$"支付 {e.Pay} 咚并":"")+$"可将废弃区 {e.Count} 张卡"+filter+(e.Count>1?"自选顺序":"")+"放回牌底继续";
            case Operation.TrashEnemy:return "可直接弃置 1 名对方人物"+filter;
            case Operation.OppDiscardOrLife:return $"对方选择弃置 {e.Count} 张手牌或最上方 1 张生命";
            case Operation.NoBlock:return (e.All?"对方所有人物":"可使 1 名对方人物")+"本回合不能发动阻挡"+filter;
            case Operation.CopyEnemyPower:return e.Where?.Kind==CardKind.Leader?"本回合将自身基础力量改为对方领袖当前的力量":"本回合将自身基础力量改为所选对方人物当前的力量";
            case Operation.BottomCost:return e.BothStages==true?"可将任一方 1 张舞台"+filter+"放回持有者牌库底继续":"可将"+(e.SourceOnly==true?"自身":e.Where?.Kind==CardKind.Stage?"己方舞台":"己方 1 名"+(e.NotSelf==true?"其他":"")+"人物"+filter)+"放回牌库底继续";
            case Operation.OpponentChoice when e.OtherRandomChoice==true:return "由对方选择自己手牌随机弃置 1 张并终止后续效果，或继续结算";
            case Operation.OpponentChoice:return "由对方选择弃置其最上方生命或让我方从牌顶补 1 生命";
            case Operation.DrawTo:return $"抽至 {e.Count} 张手牌";
            case Operation.RandomDiscard:return $"随机弃置对方 {e.Count} 张手牌";
            case Operation.BlindDiscard:return "对方从己方手牌中盲选 1 张弃置";
            case Operation.RevealTop:return "公开牌顶 1 张"+(e.Where==null?"":"，符合"+filter+"时继续");
            case Operation.ReturnRevealedTop:return "把刚才展示的那张手牌放到牌库顶";
            case Operation.HandBottom:return e.Count==2?"将 2 张手牌按自选顺序放回牌底继续":e.OptionalTarget==true?"可将 1 张手牌放到牌库底继续":"将 1 张手牌放到牌库底";
            case Operation.AttackActive:return e.Aim==Aim.OwnField?"本回合己方至多 1 张领袖或人物"+filter+"可以攻击活动人物":e.Aim==Aim.Ally?"本回合己方至多 1 名人物"+filter+"可以攻击活动人物":"本回合本卡也能攻击对方活动人物";
            case Operation.SwapBase:return "本回合交换 2 名"+(e.Aim==Aim.Ally?"己方":"对方")+"人物的基础力量"+filter;
            case Operation.TurnBoost when e.ReadyFirst==true:return $"可重置 1 名己方人物{filter}，该人物本回合力量 +{e.Value}";
            case Operation.TurnBoost when e.AlsoUnblockable==true:return $"己方至多 1 张{filter}本回合力量 +{e.Value} 且攻击不可阻挡";
            case Operation.Rest when e.OrRestDon==true:return "横置至多 1 名对方人物"+filter+"或 1 张对方的咚";
            case Operation.OpponentDiscard when e.OptionalTarget==true:return $"对方可弃置 {e.Count} 张手牌，使后续效果不结算";
            case Operation.OpponentDiscard:return $"对方选择弃 {e.Count} 张手牌";
            case Operation.PeekRivalTop:return "私下查看对方牌库顶 1 张";
            case Operation.DeclareRivalCost:return "宣言一个费用并公开对方牌顶 1 张，符合时继续";
            case Operation.LockEffectDraw:return "本回合不能再通过己方效果抽牌";
            case Operation.TrashAllLifeCost:return "可弃置自己的所有生命牌以继续";
            case Operation.ChooseTurnKeyword:return "本回合，己方至多 1 名"+filter+"人物获得速攻、放逐、不可阻挡中的一项";
            case Operation.InvokeHandTrigger:return "从手牌展示至多 1 张"+filter+"，发动所展示卡的触发效果";
            case Operation.TrashAllies:return e.BothFields==true?"将双方全部人物放入废弃区":"将己方全部人物放入废弃区";
            case Operation.ReadyAtEnd:return e.Where!=null?"回合结束时重置己方全部人物"+filter: "本回合结束时重置自身";
            case Operation.BothTrashLife:return "可将双方最上方各 1 张生命牌弃置";
            case Operation.OpponentRecycle:return $"对方从自己的废弃区选 {e.Count} 张{filter}，以任意顺序放回牌库底";
            case Operation.CharacterToLife:return e.OwnLifeEdges==true?"可将己方人物正面放入己方生命顶或底"+filter:e.BothLifeEdges==true?"可将任一方人物正面放入其持有者生命顶或底"+filter:
                e.EnemyLifeEdges==true?(e.TopOnly==true?"可将对方人物正面放入其生命顶":"可将对方人物正面放入其生命顶或底")+filter:
                "可将己方人物正面放入生命顶"+filter;
            case Operation.TriggerToHand:return "将此触发牌加入手牌";
            case Operation.PlayTrigger:return "登场本次触发的人物";
            case Operation.TradeKO:return "可击倒本次战斗的对方人物，成功时击倒自身";
            case Operation.Reveal when e.PrepareDeploy==true:return "可公开至多 2 张手牌"+filter;
            case Operation.Reveal:return (e.RestSource==true?"横置本卡并":"")+(e.Pay!=null?$"横置 {e.Pay} 咚并":"")+$"可展示 {e.Count} 张手牌"+filter;
            case Operation.Discard:return "弃 1 张手牌"+filter;
            case Operation.DiscardCost:return $"可弃 {e.Count} 张手牌"+filter+(e.TrashSource==true?"并弃置自身":"")+"继续";
            case Operation.TrashSelf:return e.Where==null?"可弃置此卡继续":"可弃置此卡和另 1 名己方人物"+filter+"继续";
            case Operation.Revive:return "从废弃区重新"+(e.RestedEntry==true?"横置":"")+"登场";
            case Operation.AttachRested when e.AttachRecipients!=null:
                return $"给己方至多 {e.AttachRecipients} 个目标"+filter+$"各贴至多 {e.Count} 张横置咚";
            case Operation.ReturnCost:return (e.RestSource==true?"横置自身并":"")+(e.Mandatory==true?"将":"可将")+"己方 1 名"+(e.NotSelf==true?"其他":"")+"人物"+filter+"收回手牌继续";
            case Operation.Deploy when e.RevealedOnly==true:return "从已公开的牌中"+(e.RestedEntry==true?"将剩余符合条件的人物横置登场":"选择 1 名人物登场")+filter;
            case Operation.Deploy:return "从手牌"+(e.RestedEntry==true?"横置":"")+"登场至多 1 张"+(e.DifferentColor==true?"与收回牌不同颜色的":"")+"人物"+filter;
            case Operation.PayAnyDon:return $"可横置至多 {e.Count} 张咚";
            case Operation.CombatPerDon:return $"每张支付的咚使领袖或指定人物本次战斗 +{e.Value}"+filter;
            case Operation.LockHandDeploy:return "本回合不能再登场人物";
            case Operation.ReturnPairCost:return "可将本卡和废弃区 1 张卡"+filter+"自选顺序放回牌底继续";
            case Operation.LockCharacterReadyDon:return "本回合己方不能用人物效果重置咚";
            case Operation.AttachActiveCost:return $"可给己方目标{filter}附着 {e.Count} 张活动咚"+(e.TrashSource==true?"并弃置本卡":"")+(e.AlsoUnblockable==true?"，本回合攻击不可阻挡":"");
            case Operation.ReadyAfterDuel:return $"本回合已与人物战斗时，重置自身，本回合不能再攻击原本费用≤{e.Count} 的人物";
            case Operation.LimitHighCostPlays:return $"本回合不能再登场原本费用≥{e.Count} 的人物";
            case Operation.LockPaidPlay:return "本回合不能通过支付通常费用从手牌使用卡牌";
            case Operation.RivalDonCost:return "可将对方 1 张横置咚附着于对方 1 名人物继续";
            case Operation.GiveRivalDonFromField:return $"可将对方至多 {e.Count} 张"+(e.RestedEntry==true?"横置":"费用区")+"咚附着于对方 1 名人物";
            case Operation.GiveEitherDon:return "可将任一方 1 张"+(e.RestedEntry==true?"横置":"费用区")+"咚附着于其持有者的领袖或人物";
            case Operation.WeakenByGiven:return "对方每名人物本回合每获附 1 张咚，该人物本回合力量 -1000";
            case Operation.FreezeAny:return $"对方至多 {e.Count} 张横置卡下次刷新不重置";
            case Operation.EndFreeze:return "本回合结束时对方至多 1 名人物"+filter+"下次刷新不重置";
            case Operation.SwapLeaderCombat:return "本次战斗选择己方 1 名人物，与己方领袖互换基础力量";
            case Operation.FreezeUnitOrStage:return "对方至多 1 张横置的人物或舞台下次刷新不重置";
            case Operation.TakeAllLifeCost:return "可将全部生命加入手牌继续";
            case Operation.ReadyPermanent:return "重置己方至多 1 张"+filter+"领袖、人物或舞台";
            case Operation.EndReadyDon:return $"本回合结束时重置至多 {e.Count} 张咚";
            case Operation.EndHeal:return "本回合结束时将牌库顶 1 张加入生命区最上方";
            case Operation.FreezeOne:return "指定对方至多 1 张横置人物或横置咚，下次刷新不重置";
            case Operation.SetFieldBase:return $"本回合符合条件的己方人物基础力量改为 {e.Value}"+filter;
            case Operation.LeaderCombatBoost:return $"本次战斗领袖 +{e.Value}";
            case Operation.LeaderTurnBoost:return e.PerFriendly!=null?$"己方每有 1 名人物，领袖本回合 +{e.Value}": $"本回合领袖 +{e.Value}";
            case Operation.TurnBoost:return $"本回合己方至多 {e.Count} 张卡力量 +{e.Value}"+filter;
            case Operation.RestCost when e.ReturnWithRest!=null:return "可横置己方 1 张"+filter+"并收回 1 名己方人物"+Condition(e.ReturnWithRest)+"继续";
            case Operation.RestCost:return e.LeaderAttribute==null?(e.Pay!=null?$"支付 {e.Pay} 咚并":"")+$"可横置己方 {e.Count} 张牌"+filter+"继续":"可横置 1 张咚或斩属性领袖继续";
            case Operation.StageKO:return "击倒对方至多 1 张舞台"+filter;
            case Operation.AttachRested:return (e.SourceOnly==true?"给本卡":"给己方目标")+$"贴至多 {e.Count} 张横置咚"+filter;
            case Operation.RestSelf:return (e.Pay!=null?$"支付 {e.Pay} 咚并":"")+(e.Mandatory==true?"横置本卡":"可横置本卡继续");
            case Operation.RestDon:return "横置至多 1 张对方的咚";
            case Operation.AddDon:return "从咚卡组添加"+(e.Mandatory==true?"":"至多")+$" {e.Count} 张"+(e.RestedEntry==true?"横置":"活动")+"咚";
            case Operation.ReorderTop when e.RushOnMatch!=null:return "公开牌顶，放回牌顶或牌底；若为"+Condition(e.RushOnMatch)+"，自身本回合获得速攻";
            case Operation.ReorderTop:return $"看牌顶 {e.Count} 张，自选顺序全部放回牌顶"+(e.TopOnly==true?"":"或牌底");
            case Operation.DeployTop:return "公开牌顶 1 张，可"+(e.RestedEntry==true?"横置":"")+"登场"+filter+(e.GrantRushOnEntry==true?"，登场时本回合获得速攻":"")+(e.TopOnly==true?"，未登场则留在牌顶":e.BottomOnly==true?"，未登场则放底":"，未登场则放顶或放底");
            case Operation.HandTop:return e.EitherDeckEnd==true?"将 1 张手牌放回牌顶或牌底":e.Mandatory==true?"将手牌 1 张放回牌顶":"可将手牌 1 张放回牌顶继续";
            case Operation.ReturnSelf:return "将本卡收回手牌";
            case Operation.TrashLifeCost:return e.TopOnly==true?"可弃置最上方 1 张生命继续":"可弃置最上方或最下方 1 张生命继续";
            case Operation.FlipLifeDownCost:return e.TopOnly==true?"可将最上方正面生命翻回背面继续":"可将任意 1 张正面生命翻回背面继续";
            case Operation.FlipEdgeDown:return "可将最上或最下 1 张正面生命翻回背面继续";
            case Operation.FlipEdgeUp:return "可翻开最上或最下 1 张背面生命继续";
            case Operation.ChangeTarget:return e.Aim==Aim.Ally?"将攻击目标改为己方人物"+filter:e.Aim==Aim.Self?"将攻击目标改为本卡":"将攻击目标改为己方领袖或人物"+filter;
            case Operation.ZeroCost:return "可将 1 名对方人物"+filter+"本回合的费用变为 0";
            case Operation.ZeroBasePower:return "可将 1 名对方人物本回合的基础力量改为 0";
            case Operation.ReducePower when e.PerFriendly!=null:return $"己方场上每有 1 张{Condition(e.PerFriendly)}，可使同 1 名对方人物本回合力量 -{e.Value}";
            case Operation.TrashTopLife:return "弃置最上方的生命牌";
            case Operation.SearchDeck:return "从牌库公开至多 1 张"+filter+"加入手牌，再洗牌";
            case Operation.DeployFromLook:return $"查看牌库顶 {e.Count} 张，{(e.RestedEntry==true?"横置":"")}登场至多"+(e.Where?.Kind==CardKind.Stage?" 1 张舞台":e.SearchLimit==2?" 2 名人物":" 1 名人物")+filter+(e.TrashRemaining==true?"，其余弃置":"，其余自选顺序放到牌底");
            case Operation.RevealEnemyHand:return $"从对方手牌背面同时选出 {e.Count} 张并公开"+(e.Where==null?"":"，符合"+filter+"时继续");
            case Operation.Bounce when e.SecondMaxCost!=null:return $"返回至多 1 名费用≤{e.Where!.MaxCost} 和另外至多 1 名费用≤{e.SecondMaxCost} 的任一方人物";
            case Operation.SendBottom when e.Aim==Aim.BothCharacters && e.SecondMaxCost!=null:return $"任选双方合计至多 1 名费用≤{e.Where!.MaxCost} 和另外至多 1 名费用≤{e.SecondMaxCost} 的人物，按持有者自选顺序放回牌底";
            case Operation.NoAttack when e.SecondMaxPower!=null:return $"直至下个对方回合结束，使对方至多 1 名基础力量≤{e.Where!.MaxBasePower} 和另外至多 1 名基础力量≤{e.SecondMaxPower} 的人物无法攻击";
            case Operation.KnockOut when e.SecondMaxPower!=null && e.Where?.MaxOriginalPower!=null:return $"同时击倒至多 1 名原本力量≤{e.Where.MaxOriginalPower} 和另外至多 1 名原本力量≤{e.SecondMaxPower} 的对方人物";
            case Operation.SendBottom when e.SecondMaxCost!=null:return $"同时将对方至多 1 名费用≤{e.Where!.MaxCost} 和另外至多 1 名费用≤{e.SecondMaxCost} 的人物送回牌底";
            case Operation.KnockOut when e.SecondMaxPower!=null:return $"同时击倒至多 1 名力量≤{e.Where!.MaxPower} 和另外至多 1 名力量≤{e.SecondMaxPower} 的对方人物";
            case Operation.KnockOut when e.SecondMaxCost!=null:return $"同时击倒至多 1 名费用≤{e.Where!.MaxCost} 和另外至多 1 名费用≤{e.SecondMaxCost} 的对方人物";
            case Operation.KnockOut when e.MaxTotalCost!=null:return $"击倒费用合计≤{e.MaxTotalCost} 的至多 {e.Count} 名对方人物";
            case Operation.KnockOut when e.MaxTotalPower!=null:return $"击倒力量合计≤{e.MaxTotalPower} 的至多 {e.Count} 名对方人物";

            case Operation.DeployFromDeck:return e.IncludeTrash==true?$"从牌库或废弃区登场至多 {e.Count} 名不同名人物"+filter+"，然后洗牌":"从牌库登场至多 1 名人物"+filter+"，然后洗牌";
            case Operation.ProtectInBattle:return "本次战斗中己方至多 1 名人物不会被击倒"+filter;
            case Operation.ProtectBoardFromEffects:return (e.ThroughOpponent==true?"直到下个对方回合结束":"直到己方下个回合开始")+"，己方当前人物"+filter+"不会被"+(e.RivalEffectsOnly==true?"对方":"")+"效果击倒";
            case Operation.TrashAllyCost:return (e.NotSelf==false?"可弃置己方 1 名人物":"可弃置己方其他 1 名人物")+filter+(e.RestSource==true?"并横置自身":"")+"继续";
            case Operation.ProtectBoardKO:return "本回合己方人物不会被击倒";
            case Operation.GrantBanish:return e.Aim==Aim.Self?"本卡本回合获得放逐":"本回合赋予己方领袖或人物放逐"+filter;
            case Operation.GrantDoubleAttack:return "本回合赋予己方领袖或人物双重攻击"+filter;
            case Operation.ReturnDonCost when e.Where!=null:return $"可放回 {e.Count} 咚并将 1 名己方人物"+filter+"放回牌底继续";
            case Operation.ReturnDonCost:return e.ReturnAnyExtra==true?$"可放回至少 {e.Count} 张场上的咚继续":$"可将场上 {e.Count} 张咚放回咚卡组"+(e.ReturnThenTrashSelf==true?"并弃置自身":"")+(e.RestSource==true?"并横置自身":"")+"继续";
            case Operation.DetachDonCost:return $"可将己方已附着的 {e.Count} 张咚以横置状态放回费用区继续";
            case Operation.OppLifeBottom:return "可将对方最上方 1 张生命放到其牌库底";
            case Operation.OppTrashLife:return (e.OptionalTarget==true?"可":"")+"弃置对方最上方生命";
            case Operation.SelfDoubleAttack:return "本卡本回合获得双重攻击";
            case Operation.RestrictBlock:return e.Where==new Filter()?"本次战斗对方不能发动阻挡":"本次战斗对方人物"+filter+"不能发动阻挡";
            case Operation.PlaySelf:return "此卡从生命区登场";
            case Operation.DeployPermanent:return "从手牌登场至多 1 张人物或舞台"+filter;
            case Operation.FromTrash when e.Where?.Kind==CardKind.Stage:return "从废弃区登场至多 1 张舞台"+filter;
            case Operation.FromTrash when e.GrantRushOnEntry==true:return Describe(e with {GrantRushOnEntry=null})+"，该人物本回合获得速攻";
            case Operation.FromTrash:return e.Mandatory==true?"从废弃区登场 1 名人物"+filter:"从废弃区"+(e.RestedEntry==true?"横置":"")+"登场至多 1 名人物"+filter;
            case Operation.FromEither:return "从手牌或废弃区登场至多 1 张"+filter;
            case Operation.Recover:return "废弃区至多 1 张加入手牌"+filter;
            case Operation.SearchTrash:return $"查看牌顶 {e.Count} 张，公开取至多 1 张"+filter+"，其余弃置";
            case Operation.Mill when e.Where!=null:return "弃置牌顶 1 张，若该卡符合"+filter+"则继续";
            case Operation.Mill:return e.OptionalTarget==true?$"可弃置牌顶 {e.Count} 张":$"将牌顶 {e.Count} 张送入废弃区";
            case Operation.RushVsCharacter:return "本回合可速攻人物";
            case Operation.AttackTax:return $"对方当前场上人物攻击须弃 {e.Count} 张手牌，至对方下回合结束";
            case Operation.TakeLifeCost when e.TrashSource==true:return "可将最上方生命加入手牌并弃置本卡继续";
            case Operation.TakeLifeCost:return e.Mandatory==true && e.TopOnly!=true?"最上方或最下方 1 张生命加入手牌":e.Mandatory==true?"最上方 1 张生命加入手牌":
                e.TopOnly==true?"可取最上 1 张生命入手继续":"可取最上或最下 1 张生命入手继续";
            case Operation.LifeTopCost:return "可将己方 1 名人物正面置于生命顶"+filter;
            case Operation.FlipLifeCost:return e.Pay>0?$"可支付 {e.Pay} 咚并翻开最上方生命继续":e.Count==1?"可翻开最上方生命继续":$"可翻开最上方 {e.Count} 张生命继续";
            case Operation.TransferDon:return $"将至多 {e.Count} 张已附着的咚转给己方 1 名人物"+filter;
            case Operation.ReadySelfOrDon:return "重置本卡，或重置至多 1 张己方咚";
            case Operation.FreezeDon:return "对方至多 1 张横置咚下次刷新不重置";
            case Operation.LockBlockers:return "对方本回合不能发动阻挡";
            case Operation.GiveRivalDon:return "将对方费用区至多 1 张"+(e.RestedEntry==true?"横置":"")+"咚贴给对方 1 名人物";
            case Operation.RecoverSelf:return (e.Mandatory==true?"":"可")+"从废弃区将本卡收回手牌";
            case Operation.BreakStageCost:return "可击倒己方舞台"+filter+"继续";
            case Operation.DiscardHand:return "弃置自己的全部手牌";
            case Operation.PlayTopLife:return "公开最上方生命，符合条件时可以登场"+filter;
            case Operation.LifePower:return $"可展示最上方生命，本回合自身力量增加其费用 × {e.Value}";
            case Operation.OppTakeLife:return $"对方生命≥{e.MinOppLife??1} 时，"+(e.Mandatory==true?"":"可")+"令其最上方 1 张生命加入手牌";
            case Operation.CombatBoost:return $"至多 1 名己方领袖或人物本次战斗 +{e.Value}"+filter+
                (e.DoubleAtOppLife!=null?$"，对方生命≤{e.DoubleAtOppLife} 时加成翻倍":"")+
                (e.DoubleAtLife!=null?$"，生命≤{e.DoubleAtLife} 时加成翻倍":"")+
                (e.DoubleAtRested!=null?$"，横置卡至少 {e.DoubleAtRested} 张时加成翻倍":"");
            case Operation.SetBase when e.Aim==Aim.OwnField:return $"本回合己方至多 1 名领袖或人物基础力量为 {e.Value}";
            case Operation.SetBase:return e.ThisTurn==true?$"本回合己方领袖基础力量为 {e.Value}":
                e.Aim==Aim.Leader?$"己方领袖基础力量至对方下个回合结束为 {e.Value}":$"本回合己方领袖与自身基础力量为 {e.Value}";
            case Operation.LeaderBonus:return (e.MinRestedEnemies!=null?$"对方横置人物至少 {e.MinRestedEnemies} 名时，":"")+$"领袖{Duration(e)} +{e.Value}";
        }
        var op=e.Op switch{
            Operation.RestFreeze=>"横置并跳过下次刷新重置",Operation.NoRest=>"直到对方下个回合结束不能横置",
            Operation.ZeroCurrentPower=>"本回合当前力量归零",Operation.NoAttack=>e.ThisTurn==true?"本回合不能攻击":Duration(e,"直到")+"不能攻击",Operation.GrantBlocker=>"本回合赋予阻挡",
            Operation.ReducePower=>$"本回合力量 -{e.Value}",
            Operation.ThroughDebuff=> (e.ExcludePrior==true?"选择另一名人物，":"")+$"至对方下个回合结束力量 -{e.Value}",
            Operation.CombatPenalty=>$"本次战斗 -{e.Value}", Operation.FieldCostBoost=>$"本回合费用 +{e.Value}",
            Operation.ThroughCostBoost=>$"至对方下个回合结束费用 +{e.Value}",
            Operation.GrantCharacterRush=>"本回合获得速攻（仅限攻击人物）"+(e.ExtraAttribute==null?"":"和属性 "+e.ExtraAttribute),
            Operation.Unblockable=>"本回合攻击不可阻挡", Operation.Silence=>"本回合效果无效",
            Operation.OwnEndBoost=>$"至己方下个回合结束力量 +{e.Value}",
            Operation.Bounce=>"返回手牌",Operation.SendBottom=>"放到牌库底",Operation.ThroughBuff=>$"{Duration(e)}力量 +{e.Value}",
            Operation.ReadyDon=>e.Mandatory==true?"重置己方费用区内全部横置咚":$"重置至多 {e.Count} 咚", Operation.Draw=>(e.OptionalTarget==true && e.Count>1?"可抽至多 ":e.OptionalTarget==true?"可抽 ":"抽 ")+$"{e.Count} 张",
            Operation.PayDon=>$"可另付 {e.Count} 咚继续", Operation.Freeze=>"下次刷新不重置",
            Operation.Rest=>"横置",Operation.Ready=>"重置",Operation.GrantRush=>"本回合赋予速攻",Operation.ReduceCost=>$"本回合费用 -{e.Value}",
            Operation.KnockOut=>"击倒",_=>throw new InvalidOperationException()};
        return e.Aim==Aim.None?op:op+" "+(e.Aim==Aim.Leader && (e.All || e.Mandatory==true)?"":e.All?"全部":e.Mandatory==true?$"{e.Count} 名":$"至多 {e.Count} 名")+
            (e.Aim is Aim.Ally or Aim.Leader or Aim.OwnField?"己方":e.Aim==Aim.BothCharacters?"双方":"对方")+
            (e.Aim is Aim.EnemyField or Aim.OwnField?"领袖或人物":e.Aim==Aim.Leader?"领袖":"人物")+filter;
    }
}
