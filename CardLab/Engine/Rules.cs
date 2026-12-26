namespace CardLab;

public enum CardKind { Leader, Character, Event, Stage }
[Flags] public enum Keyword { None=0, Rush=1, Blocker=2, DoubleAttack=4, Banish=8, RushCharacter=16 }
public enum Timing { Played, Attack, End, Counter, Trigger, Main, KnockedOut, OpponentAttack, AllyLeaves, DamageOrKO, EnemyEventOrBlock, AfterCharacterBattle, Blocked, ReturnedDon, EnemyEvent, AnyKO, EnemyBlock, EffectKO, Rested, EnemyKO, OwnEvent, BattleKO, DonGiven, FromHandPlayed, OwnDiscard, HitLeader, AllyHitLeader, Defending, EffectDraw, ZeroLife, LifeToHand, EitherTrigger, EnemyEntry, OwnEffectRest, OwnEffectLeave, RivalLostLife, EnemyBounced, EnemyEventOrTrigger, Start, LifeLeaves, OwnEntry, OwnTrigger, Opening, MatchingAllyKO, LeaderBattle }
public enum Operation { Draw, CombatBoost, TurnBoost, Rest, KnockOut, ReadyDon, Sequence, Ready, GrantRush, Freeze, PayDon,
    Search, SearchHidden, Reveal, Discard, DiscardCost, RestCost, TrashSelf, Revive, AttachRested,
    StageKO, RestFreeze, NoRest, SetBase, LeaderBonus, ReducePower, Deploy, ReturnCost,
    GrantBlocker, NoAttack, SetFieldBase, LeaderTurnBoost, LeaderCombatBoost,
    PayAnyDon, CombatPerDon, LockHandDeploy, FreezeOne, EndReadyDon, MatchRivalLeader, MillEither, ShieldGroupBattle, CycleForBoard, AttachActiveCost, ZeroCurrentPower, InvokeTrashEvent, StageWithHand, BottomRevealed, TrimLife, SwapBase, EndHeal, BattleDiscardShield, ThroughDebuff,
    RestSelf,SearchTrash,FromTrash,Recover,FieldCostBoost,Unblockable,Mill,Silence,
    CombatPenalty,RushVsCharacter,AttackTax,Bounce,TakeLifeCost,
    LifeTopCost,ThroughBuff,FlipLifeCost,PlayTopLife,LifePower,FromEither,OppTakeLife,
    RestrictBlock,PlaySelf,DeployPermanent,RestDon,AddDon,ReturnDonCost,OppTrashLife,SelfDoubleAttack,SendBottom,
    DeployFromDeck,ReorderTop,ReduceCost,ProtectBoardKO,GrantBanish,GrantDoubleAttack,
    InspectLife,Heal,HandToLife,OpponentChoice,OpponentDiscard,CharacterToLife,TriggerToHand,TradeKO,PlayTrigger,
    RevealTop,RandomDiscard,OwnEndBoost,ThroughCostBoost,DeployTop,ReturnSelf,HandTop,
    TrashLifeCost,FlipLifeDownCost,TrashTopLife,OrderLife,SearchLife,AddFaceLife,TrashFaceLife,
    NoOwnLifeToHand,DiscardAny,CombatPerCard,TrashToBottomCost,TrashEnemy,OppDiscardOrLife,NoBlock,
    ChangeTarget,FlipEdgeDown,FlipEdgeUp,ZeroBasePower,DetachDonCost,ReturnRevealedTop,HandBottom,
    SearchDeck,DeployFromLook,RevealEnemyHand,
    EndDiscardTo,KnockOutCost,SuppressEnemyOnPlay,OppLifeBottom,AttackActive,BlindDiscard, ProtectInBattle, BottomAfterBattle, OpponentReturnDon, DrawTo, NextPlayDiscount, ZeroCost, CopyEnemyPower, BottomCost, OpponentRecycle, GrantCharacterRush, GiveRivalDon, RecoverSelf, BreakStageCost, LockBlockers, TransferDon, ReadySelfOrDon, FreezeDon, DiscardHand, CopyAttackerPower, BattleBlocker, ProtectBoardFromEffects, TrashAllyCost, EndTrashSelf, LeaveAfterMill, BattleBanish, EndStage, DiscardTo, RivalDiscardTo, ReturnToShuffle, CombatDouble, ChooseRemoval, LifeOrPenalty, ExtraTurn,
    LeaderPowerCost, EndBounceSelf, RevealBoostBottom, DrawOrHeal, BottomBattleRival, RedrawHand, DiscardBottomCost,
    EndTrashAlly, MirrorLeader, LockLeaderTarget, BattleGuard, OpponentHandBottom, OpponentReturnCharacter,
    BottomHandRedraw, OpponentBottomCharacter, RestNextMain, ResetOpponentHand, SilenceSelf, RestCardsOrDon, DirectDamage, HandFaceLife, RevealRivalAndDraw, RecycleRival, RecycleForPower, HideAllLife, RepayExcessDon, ChooseKeyword, ReturnPairCost, LockCharacterReadyDon, DeclareRivalCost, ReadyAtEnd, BothTrashLife, PeekRivalTop, LockEffectDraw, ReadyAfterDuel, LimitHighCostPlays, TrashAllies, InvokeHandEvent, OpponentAddDon, LockPaidPlay, EndAddDon, SwapLeaderCombat, FreezeUnitOrStage, RivalDonCost, GiveRivalDonFromField, GiveEitherDon, WeakenByGiven, FreezeAny, EndFreeze, BounceStage, ReturnActiveOrPenalty, TrashAllLifeCost, InvokeHandTrigger, ChooseTurnKeyword, TakeAllLifeCost, ReadyPermanent }
public enum Aim { None, Self, Defender, Ally, EnemyUnit, EnemyField, OwnField, Leader, SelfAndLeader, BothCharacters }
public sealed record Ability(Timing When, Operation Op, int Amount, Aim Aim=Aim.None,
    int MinAttached=0, int MaxHand=100, int DonCost=0, bool Optional=false, int MaxCost=100,
    EffectPlan? Plan=null, Filter? CounterTarget=null);
public sealed record Card(string Id, CardKind Kind, string[] Colors, int Cost=0, int Power=0,
    int Counter=0, int Life=0, Keyword Keywords=Keyword.None, Ability[]? Abilities=null,
    string[]? Traits=null, string? Name=null, PassivePower? Passive=null, Continuous? Modifiers=null, string? Attribute=null,
    int? CopyLimit=null,string[]? Aliases=null,string? DeckTrait=null,int? MaxDeckCost=null,int? MaxDeckEventCost=null,int? DonDeckSize=null)
{
    public bool Named(string value)=>Name==value || Aliases?.Contains(value)==true;
    public bool SameName(Card other)=>Id==other.Id || Name!=null && other.Named(Name) || Aliases?.Any(other.Named)==true;
}
public sealed record Deck(string Leader, string[] Cards);
public sealed record Setup(Card[] Cards, Deck[] Decks, string Format="standard");
public sealed class RuleException(string code,string message):Exception(message)
{
    public string Code {get;}=code;
}

public static class Rulebook
{
    public const string Legacy="lab-rules-1",Sequences="lab-rules-2",PhysicalDon="lab-rules-3",Version="lab-rules-4";
    static void Check(bool ok,string code,string message)
    {
        if(!ok) throw new RuleException(code,message);
    }
    public static void Validate(Setup setup)
    {
        if(setup is not {Format:"standard",Decks.Length:2,Cards.Length:>0 and <=4096})
            throw new RuleException("setup","需要两副构筑和完整卡片定义，当前仅支持 standard 训练格式");
        var index=ValidateCards(setup.Cards);
        foreach(var d in setup.Decks)
            foreach(var issue in DeckIssues(d,index))
                throw new RuleException(issue.Code,issue.Message);
    }

    internal static Dictionary<string,Card> ValidateCards(IEnumerable<Card> cards)
    {
        Dictionary<string,Card> index=new(StringComparer.Ordinal);
        foreach(var c in cards)
        {
            if(c is null || c.Id is not {Length:>0 and <=32} || !char.IsAsciiLetterUpper(c.Id[0]) ||
                c.Id.Any(ch=>!char.IsAsciiLetterUpper(ch)&&!char.IsAsciiDigit(ch)&&ch!='-') || !index.TryAdd(c.Id,c))
                throw new RuleException("card_id","卡号缺失、重复或格式不合法");
            Check(c.Colors is {Length:>0 and <=6} && c.Colors.Distinct().Count()==c.Colors.Length &&
                  c.Colors.All(v=>v is "Red" or "Blue" or "Green" or "Black" or "Purple" or "Yellow"),"color",c.Id);
            Check(c.Cost is >=0 and <=10 && c.Power is >=0 and <=100000 && c.Counter is >=0 and <=10000 &&
                Enum.IsDefined(c.Kind) && (c.Keywords&~(Keyword)31)==0,"stats",c.Id);
            Effects.CheckCard(c);
            Check(c.Kind==CardKind.Leader ? c.Life is >=1 and <=10 && c.Cost==0 && c.Counter==0 : c.Life==0,"life",c.Id);
            Check(c.CopyLimit==null || c.Kind!=CardKind.Leader && c.CopyLimit is >=1 and <=50,"copies",c.Id);
            if(c.Kind is CardKind.Stage or CardKind.Event)
                Check(c.Keywords==Keyword.None && c.Power==0 && c.Counter==0,"non_unit",c.Id);
            if(c.Kind==CardKind.Leader)
                Check((c.Keywords & (Keyword.Rush | Keyword.RushCharacter))==0,"leader_keyword",c.Id);
            var rules=c.Abilities??[];
            Check(rules.Length<=12 && rules.All(x=>x!=null),"abilities",c.Id);
            foreach(var a in rules)
            {
                Effects.Validate(c,a);
                bool ok=a.MinAttached is >=0 and <=10 && a.MaxHand is >=0 and <=100 &&
                    a.DonCost is >=0 and <=10 && a.MaxCost is >=0 and <=100 && a.Amount is >0 and <=100000;
                ok &= a.When switch{
                      Timing.Counter => c.Kind==CardKind.Event && (a.Op==Operation.CombatBoost && a.Aim==Aim.Defender ||
                          a.Op==Operation.Sequence),
                      Timing.AllyLeaves => c.Kind is CardKind.Leader or CardKind.Stage && a.Op==Operation.Sequence && a.Plan!.OnLeave!=null,
                      Timing.DamageOrKO => c.Kind==CardKind.Leader && a.Op==Operation.Sequence && a.Plan!.KOOriginalMinPower!=null,
                      Timing.EnemyEventOrBlock or Timing.EnemyBlock => c.Kind==CardKind.Character && a.Op==Operation.Sequence,
                      Timing.OwnEntry or Timing.OwnTrigger or Timing.EnemyEntry => c.Kind is CardKind.Character or CardKind.Leader && a.Op==Operation.Sequence,
                      Timing.LeaderBattle or Timing.AfterCharacterBattle or Timing.BattleKO => c.Kind==CardKind.Character && a.Op==Operation.Sequence,
                      Timing.Opening or Timing.Start or Timing.ZeroLife => c.Kind==CardKind.Leader && a.Op==Operation.Sequence,
                      Timing.LifeLeaves => c.Kind is CardKind.Character or CardKind.Leader && a.Op==Operation.Sequence,
                      Timing.EnemyEventOrTrigger or Timing.RivalLostLife or Timing.EffectDraw or Timing.LifeToHand or Timing.EitherTrigger or Timing.Blocked or Timing.Rested => c.Kind==CardKind.Character && a.Op==Operation.Sequence,
                      Timing.MatchingAllyKO or Timing.EnemyKO => c.Kind is CardKind.Leader or CardKind.Character && a.Op==Operation.Sequence,
                      Timing.Defending or Timing.DonGiven or Timing.FromHandPlayed => c.Kind==CardKind.Leader && a.Op==Operation.Sequence,
                      Timing.EnemyBounced or Timing.OwnEffectRest or Timing.OwnEffectLeave or Timing.OwnDiscard or Timing.OwnEvent or Timing.AnyKO or Timing.ReturnedDon or Timing.EnemyEvent => c.Kind is CardKind.Character or CardKind.Leader && a.Op==Operation.Sequence,
                    Timing.Played => c.Kind is CardKind.Character or CardKind.Stage,
                    Timing.KnockedOut or Timing.EffectKO => c.Kind==CardKind.Character && a.Aim!=Aim.Self && (a.MinAttached==0||a.Plan!=null),
                      Timing.OpponentAttack when c.Kind==CardKind.Stage => a.Op==Operation.Sequence,
                      Timing.HitLeader or Timing.AllyHitLeader or Timing.Attack or Timing.OpponentAttack => c.Kind is CardKind.Character or CardKind.Leader,
                    Timing.Trigger => c.Kind!=CardKind.Leader && a.Aim!=Aim.Self && a.Op!=Operation.KnockOut,
                    Timing.End or Timing.Main => true,
                    _=>false};
                ok &= a.Op switch{
                    Operation.Draw=>a.Aim==Aim.None && a.Amount<=10,
                    Operation.ReadyDon=>a.Aim==Aim.None && a.Amount<=10,
                    Operation.TurnBoost=>a.Aim==Aim.Ally || a.Aim==Aim.Self && c.Kind is CardKind.Leader or CardKind.Character,
                    Operation.CombatBoost=>a.When==Timing.Counter,
                    Operation.Rest or Operation.KnockOut=>a.Aim==Aim.EnemyUnit && a.Amount==1,
                    Operation.Sequence=>a.Plan!=null,
                    _=>false};
                if(c.Kind==CardKind.Event) ok &= a.When is Timing.Main or Timing.Counter or Timing.Trigger;
                if(a.When is Timing.Main or Timing.Trigger or Timing.Counter) ok &= !a.Optional;
                if(a.When==Timing.Trigger || c.Kind is CardKind.Stage or CardKind.Event) ok &= a.MinAttached==0;
                Check(ok,"unsupported_effect",$"{c.Id} 的效果超出当前引擎支持范围");
            }
            Check(rules.GroupBy(a=>a.When).All(g=>g.Count()==1),"ambiguous_effect",c.Id+" 暂不支持同卡同一时机多段效果");
            Check(c.Kind!=CardKind.Event || rules.Any(a=>a.When is Timing.Counter or Timing.Main),"empty_event",c.Id);
        }
        return index;
    }

    // Drafts need all diagnostics. Starting a game uses exactly the same rules.
    internal static IEnumerable<(string Code,string Message)> DeckIssues(Deck? d,IReadOnlyDictionary<string,Card> index)
    {
        if(d?.Cards==null || d.Leader==null || !index.TryGetValue(d.Leader,out var leader) || leader.Kind!=CardKind.Leader){
            yield return ("deck","请指定一张有效的领袖卡");
            yield break;
        }
        if(d.Cards.Length!=50)yield return ("deck",$"主牌需要 50 张，目前为 {d.Cards.Length} 张");
        foreach(var g in d.Cards.GroupBy(id=>id)){
            if(g.Key==null || !index.TryGetValue(g.Key,out var c) || c.Kind==CardKind.Leader){
                yield return ("unknown_card","无法加入主牌的卡号 "+g.Key);
                continue;
            }
            if(g.Count()>(c.CopyLimit??4))yield return ("copies",$"{c.Id} 最多可放 {c.CopyLimit??4} 张");
            if(!c.Colors.All(leader.Colors.Contains))yield return ("deck_color",c.Id+" 与领袖颜色不符");
            if(c.Cost>leader.MaxDeckCost)yield return ("deck_cost",c.Id+" 超出领袖的组牌费用上限");
            if(c.Kind==CardKind.Event && c.Cost>leader.MaxDeckEventCost)
                yield return ("deck_event_cost",c.Id+" 超出领袖的事件费用上限");
            if(leader.DeckTrait!=null && c.Traits?.Contains(leader.DeckTrait)!=true)
                yield return ("deck_trait",c.Id+" 不符合领袖要求的特征 "+leader.DeckTrait);
        }
    }
}
