namespace CardLab;

internal sealed partial class Referee
{
    internal static object Describe(Card c)
    {
        List<string> info=[];
        if(c.CopyLimit==50)info.Add("此卡可放入任意张数");
        if(c.DeckTrait!=null)info.Add("主牌只可包含具有 "+c.DeckTrait+" 特征的卡");
        if(c.MaxDeckCost!=null)info.Add($"主牌原本费用上限为 {c.MaxDeckCost}");
        if(c.MaxDeckEventCost!=null)info.Add($"主牌事件的原本费用上限为 {c.MaxDeckEventCost}");
        if(c.DonDeckSize!=null)info.Add($"咚卡组由 {c.DonDeckSize} 张咚构成");
        if(c.Aliases!=null)info.Add("也视为 "+string.Join("、",c.Aliases));
        foreach(var (flag,text) in new[]{(Keyword.Blocker,"阻挡"),(Keyword.Rush,"速攻"),(Keyword.DoubleAttack,"双重攻击"),(Keyword.Banish,"放逐"),(Keyword.RushCharacter,"速攻人物")})
            if(c.Keywords.HasFlag(flag))info.Add(text);
        if(c.Passive is {} p)info.Add($"己方无符合条件的人物{Effects.Condition(p.AbsentOnOwnField)}时，力量 {p.Delta}");
        if(c.Modifiers is {} m){
            if(m.OpponentOnly==true)info.Add("仅对方回合");
            if(m.TrashInsteadOfDamage==true)info.Add("可弃置本卡代替本次受到的伤害");
            if(m.RivalCharacterPresent!=null)info.Add("对方有人物符合"+Effects.Condition(m.RivalCharacterPresent)+"时");
            if(m.SaveByLifeGroup!=null)info.Add((m.RepeatLifeSave==true?"":"每回合一次，")+"符合"+Effects.Condition(m.SaveByLifeGroup)+"的己方人物"+(m.LifeSaveAnyKO==true?"被击倒或":"")+"因对方效果离场时，可改为拿取最上方生命");
            if(m.NoAllyMatch!=null)info.Add("己方没有人物符合"+Effects.Condition(m.NoAllyMatch)+"时");
            if(m.TrashSelfBase!=null)info.Add($"废弃区≥{m.MinTrash} 时本卡基础力量变为 {m.TrashSelfBase}");
            if(m.TrashPowerAt!=null)info.Add($"废弃区≥{m.TrashPowerAt} 时才获得力量加成");
            if(m.RequiresPoweredAlly!=null)info.Add($"己方有力量≥{m.AllyPowerFloor} 的 {m.RequiresPoweredAlly}，且没有其他同名人物时才获得力量加成");
            if(m.LeaderBaseAura!=null)info.Add((m.TrashLeaderAt!=null?$"废弃区≥{m.TrashLeaderAt} 时，":"")+$"对方回合己方符合条件的领袖基础力量变为 {m.LeaderBaseAura}");
            if(m.RestAndReturnForKO is {} koGuard)info.Add("己方人物"+Effects.Condition(koGuard)+"将被击倒时可改为横置本卡并放回 1 张咚");
            if(m.ReturnDonOnKO==true)info.Add((m.OnceDonKO==true?"每回合一次，":"")+"可放回 1 张咚代替本卡被击倒");
            if(m.AlwaysBlockerDon is int minimum)info.Add($"附着至少 {minimum} 张咚时获得阻挡");
            if(m.ShieldRivalRemoval!=null)info.Add("己方人物"+Effects.Condition(m.ShieldRivalRemoval)+"不会因对方效果离场");
            if(m.MinEitherBase!=null)info.Add($"场上没有基础力量≥{m.MinEitherBase} 的人物时不能攻击");
            if(m.EnemyCount!=null)info.Add($"对方至少有 {m.EnemyCount} 名人物时");
            if(m.LeaderColorCount!=null)info.Add($"己方领袖至少 {m.LeaderColorCount} 色时");
            if(m.MatchLeaderBase==true)info.Add("本卡的基础力量与己方领袖的基础力量相同");
            if(m.RushAtTrash is int rushTrash)info.Add($"废弃区至少 {rushTrash} 张时获得速攻，独立于力量条件");
            if(m.AllyBaseThreshold!=null)info.Add($"己方有人物基础力量≥{m.AllyBaseThreshold} 时，本卡力量 {m.ConditionalSelfPower:+#;-#;0}");
            if(m.TrashPerCost!=null)info.Add($"己方废弃区每 {m.TrashPerCost} 张，本卡在场上费用 +1");
            if(m.LeaderName!=null)info.Add("己方领袖为 "+m.LeaderName+" 时");
            if(m.MaxLife!=null)info.Add($"己方生命≤{m.MaxLife} 时");
            if(m.AllyCostThreshold!=null)info.Add((m.MinAttached!=null?$"本卡贴咚≥{m.MinAttached} 且":"")+$"己方人物费用≥{m.AllyCostThreshold} 时");
            if(m.FriendlyCost!=null)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时，":"")+
                "己方人物"+Effects.Condition(m.FriendlyCostFilter)+$"费用 {m.FriendlyCost:+#;-#;0}");
            if(m.MinLife!=null)info.Add($"己方生命≥{m.MinLife} 时");
            if(m.EitherCharacterCost!=null)info.Add("任一方有人物费用"+(m.OrZeroCost==true?"为 0 或":"")+$"≥{m.EitherCharacterCost} 时");
            if(m.MinRestedCards!=null)info.Add($"己方横置≥{m.MinRestedCards} 张时");
            if(m.LeaderMatches!=null && m.SaveByPower==null)info.Add("己方领袖"+Effects.Condition(m.LeaderMatches));
            if(m.FieldMatches!=null)info.Add($"己方场上至少 {m.MinFieldCount??1} 张"+Effects.Condition(m.FieldMatches));
            if(m.MaxHand!=null)info.Add($"手牌≤{m.MaxHand} 张");
            if(m.MinTrash!=null)info.Add($"废弃区≥{m.MinTrash} 张");
            if(m.MinTrashEvents!=null)info.Add($"废弃区事件≥{m.MinTrashEvents} 张");
            if(m.MinDon!=null)info.Add($"场上咚≥{m.MinDon}");
            if(m.MaxDon!=null)info.Add($"场上咚≤{m.MaxDon}");
            if(m.WhileRested==true && m.FriendlyPower==null)info.Add("本卡横置时");
            if(m.OnlyAttackCharacterNamed!=null)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时，":"")+
                "对方只能攻击名为 "+m.OnlyAttackCharacterNamed+" 的人物");
            if(m.Blocker==true)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} ":"")+
                (m.MinTotalAttached!=null?$"己方共附着至少 {m.MinTotalAttached} 咚时":"")+"获得阻挡");
            if(m.EffectKOImmune==true)info.Add("不会被效果击倒");
            if(m.OpponentEffectKOImmune==true)info.Add("不会被对方效果击倒");
            if(m.FaceUpLifeToBottom==true)info.Add("正面生命牌应加入手牌时改为放到牌库底，不能发动触发");
            if(m.SuppressOwnOnPlay==true)info.Add("己方的登场时效果无效");
            if(m.RivalCharacterPower is int delta)info.Add($"己方回合，对方所有人物力量 {delta:+#;-#;0}");
            if(m.ProtectBattleAllies!=null)info.Add("己方人物"+Effects.Condition(m.ProtectBattleAllies)+"不会被战斗击倒");
            if(m.ProtectEffectAllies!=null)info.Add("己方人物"+Effects.Condition(m.ProtectEffectAllies)+"不会被效果击倒");
            if(m.SaveGroupByPower!=null)info.Add($"贴咚≥{m.MinAttached}，每回合一次，己方人物"+Effects.Condition(m.SaveGroupByPower)+"被击倒时可改为本回合力量 -1000");
            if(m.RestForSurvival!=null)info.Add("每回合一次，可横置一名己方人物"+Effects.Condition(m.RestForSurvival)+"代替本卡被击倒");
            if(m.RestToPreventRivalRemoval!=null)info.Add("每回合一次，将因对方效果离场时，可横置一名己方人物"+Effects.Condition(m.RestToPreventRivalRemoval)+"代替");
            if(m.SaveByLifeUnless!=null)info.Add($"场上没有人物 {m.SaveByLifeUnless} 时，每回合一次可弃置最上方生命代替本卡离场");
            if(m.SaveEffectKOByRestDon is int fee)info.Add($"每回合一次，将被对方效果击倒时，可改为横置 {fee} 张活动咚");
            if(m.RivalRestImmune==true)info.Add("不会因对方效果而横置");
            if(m.RivalRemovalImmune==true)info.Add("不会因对方效果离场");
            if(m.IgnoreFirstRivalKO==true)info.Add("每回合一次免于对方的效果击倒");
            if(m.SaveAllyToLife!=null)info.Add("每回合一次，己方人物"+Effects.Condition(m.SaveAllyToLife)+"因对方效果离场时，可改为正面加入生命区顶部");
            if(m.DisableAuraWithOther!=null)info.Add("没有其他己方"+Effects.Condition(m.DisableAuraWithOther)+"时才提供力量加成");
            if(m.FriendlyBase is int baseValue)info.Add((m.BaseAtTrash>0?$"己方回合且废弃区≥{m.BaseAtTrash} 张时，":"己方回合，")+$"己方人物{Effects.Condition(m.SetBaseFor)}基础力量变为 {baseValue}");
            if(m.SaveByRestingNamedLeader!=null)info.Add("代替击倒时横置的领袖须为 "+m.SaveByRestingNamedLeader);
            if(m.SaveByBottom is {} payment)info.Add("每回合一次，可将己方 1 名其他人物"+Effects.Condition(payment)+"放回牌底，代替本卡因对方效果离场");
            if(m.FreezeRefresh!=null)info.Add("双方人物"+Effects.Condition(m.FreezeRefresh)+"在刷新阶段不会重置");
            var attachedCondition=m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时":"";
            if(m.HandDiscount is {} cut)info.Add(attachedCondition+"己方手牌"+Effects.Condition(cut.Where)+$"费用 -{cut.Amount}");
            if(m.OwnDoubleAtHand is int hand)info.Add($"己方回合手牌≥{hand} 张时获得双重攻击");
            if(m.OwnPowerPerHand is int per)info.Add($"己方回合{attachedCondition}每有 1 张手牌，力量 {per:+#;-#;0}");
            if(m.OwnPowerPerTrashGroup is {} g)info.Add($"己方回合{attachedCondition}废弃区每有 {g.Size} 张"+Effects.Condition(g.Where)+$"，力量 {g.Power:+#;-#;0}");
            if(m.SaveByTopLifeEffect==true)info.Add("每回合一次，可弃置最上方 1 张生命代替本卡被效果击倒");
            if(m.SaveByPower is int minus)info.Add($"每回合一次，对方效果使本卡离场时，可改为本回合力量 -{minus}");
            if(m.UnconditionalEnemyPower is int fixedBoost)info.Add($"对方回合无条件力量 {fixedBoost:+#;-#;0}");
            if(m.SaveFromStage is {} stageFilter)info.Add("己方人物"+Effects.Condition(stageFilter)+"被击倒时，可改为弃置本舞台");
            if(m.SaveByTakingLife==true)info.Add("每回合一次，战斗中本卡被击倒时可改为将最上方生命加入手牌");
            if(m.SaveAllyByLife is {} saveLaw)info.Add("每回合一次，己方人物"+Effects.Condition(saveLaw)+"被击倒时可改为将最上方生命加入手牌");
            if(m.SaveByDonReturn is int savedDon)info.Add((m.SaveGroupByDon is {} groupDon?(m.RepeatDonSave==true?"":"每回合一次，")+"己方人物"+Effects.Condition(groupDon):"")+$"因对方效果离场时，可改为将己方 {savedDon} 张咚放回咚卡组");
            if(m.SaveGroupByBottom is {} payBottom)info.Add("己方人物"+Effects.Condition(payBottom)+"因对方效果离场时可改为将己方 1 名人物放回牌底");
            if(m.Partner is {} bond)info.Add("本卡及己方 "+bond.Name+(bond.CharactersOnly?" 人物":"")+"获得"+(bond.DoubleAttack?"双重攻击":"不可阻挡")+$"，对方回合基础力量为 {bond.EnemyBase}");
            if(m.CannotRemoveRivals==true)info.Add("对方所有人物不会因己方效果离场");
            if(m.SilenceAlliesExcept is {} exception)info.Add("己方领袖及不符合"+Effects.Condition(exception)+"的己方人物效果无效");
            if(m.CounterForZero is {} counterFilter)info.Add("己方无反击值的人物"+Effects.Condition(counterFilter)+"获得反击 +1000");
            if(m.CounterIfAllZero is int selfCounter)info.Add($"己方场上只有无反击值的人物时，手牌中的本卡获得反击 +{selfCounter}");
            if(m.SaveByDiscard is {} save)info.Add((save.RivalTurnOnly?"对方回合，":"")+(save.Once?"每回合一次，":"")+(c.Kind==CardKind.Leader?"":save.AnyKO?"被击倒或对方效果使":save.IncludeOwnEffect?"效果使":"对方效果使")+
                (save.Allies==null?"本卡":"己方人物"+Effects.Condition(save.Allies))+(save.OnlyKO?"被击倒":"离场")+
                "时，可改为"+(save.RestSource?"横置本卡并":"")+$"弃置 {save.Count} 张手牌"+Effects.Condition(save.Payment));
            if(m.SaveByLife==true)info.Add("每回合一次，可弃置最上或最下 1 张生命代替本卡被击倒");
            if(m.ImmuneVsLeader==true)info.Add("不会在与领袖的战斗中被击倒");
            if(m.CharactersEnterRested==true)info.Add("己方人物以横置状态登场");
            if(m.PaidHandPlayOnly==true)info.Add("手牌中的本卡不能因效果登场");
            if(m.AttachOnDonPhase==true)info.Add("咚阶段开始时若己方场上已有咚，新增 1 张咚直接附着于领袖");
            if(m.LosePowerAtLife is int lifeThreshold)info.Add($"生命≥{lifeThreshold} 时自身力量 -1000");
            if(m.PowerAuraAllyCost is int threshold)info.Add($"己方有费用≥{threshold} 的人物时启用全场力量加成");
            if(m.SaveAllBySelfPower is {} saveGroup)info.Add((m.RepeatPowerSave==true?"":"每回合一次，")+"己方人物"+Effects.Condition(saveGroup)+"因对方效果离场时可令"+(m.ChargeLeaderForSave==true?"己方领袖":"本卡")+"本回合力量 -2000 代替");
            if(m.AttackActive==true)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时":"")+"也能攻击活动人物");
            if(m.ImmuneVsCharacterAttribute is string attr)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时":"")+
                $"不会在与 {attr} 属性人物的战斗中被击倒");
            if(m.RivalCharacterCost is int cost)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时，":"")+$"己方回合，对方所有人物费用 {cost:+#;-#;0}");
            if(m.OnlyFriendlyCharacters is {} only)info.Add("限己方人物全部满足"+Effects.Condition(only));
            if(m.RushAtPower!=null)info.Add($"力量≥{m.RushAtPower} 时获得速攻");
            if(m.UnblockableAtPower!=null)info.Add($"力量≥{m.UnblockableAtPower} 时不可阻挡");
            if(m.OpponentBlocker==true)info.Add("对方回合获得阻挡");
            if(m.StageCounter!=null)info.Add($"己方手牌中的每张舞台卡拥有 +{m.StageCounter} 反击");
            if(m.BanishAtPower!=null)info.Add($"力量≥{m.BanishAtPower} 时获得放逐");
            if(m.RushIfOtherPower!=null)info.Add($"己方有其他力量≥{m.RushIfOtherPower} 的人物时获得速攻");
            if(m.EnemyBaseForBattleImmunity!=null)info.Add($"对方有基础力量≥{m.EnemyBaseForBattleImmunity} 的领袖或人物时，不会被战斗击倒");
            if(m.BattleAttributeImmunity!=null)info.Add($"贴咚≥{m.MinAttached} 时，不会被 {m.BattleAttributeImmunity} 属性卡战斗击倒");
            if(m.VulnerableCharacterAttribute!=null)info.Add($"贴咚≥{m.MinAttached} 时，不会被没有 {m.VulnerableCharacterAttribute} 属性的人物战斗击倒");
            if(m.PowerPerTrashGroup is {} pg)info.Add($"废弃区每有 {pg.Size} 张"+Effects.Condition(pg.Where)+$"，力量 +{pg.Power}");
            if(m.OwnPowerPerRestedDonGroup is int rd)info.Add($"己方回合贴咚≥{m.MinAttached} 时，每 {rd} 张横置咚力量 +1000");
            if(m.DeckOutWin==true)info.Add("牌库耗尽时改为获胜");
            if(m.DelayDeckOut==true)info.Add("牌库耗尽后延至该回合结束时判负");
            if(m.PerDifferentName is int perName)info.Add($"附着 {m.MinAttached??0} 咚时，己方回合每种不同名人物使本卡力量 +{perName}");
            if(m.IgnoreUnitRest==true)info.Add("不受对方领袖或人物效果横置");
            if(m.SaveGroupByRestDon!=null)info.Add("每回合一次，可横置 1 张咚，防止己方人物"+Effects.Condition(m.SaveGroupByRestDon)+"因对方效果离场");
            if(m.LockAttacks!=null)info.Add($"领袖为 {m.LockWithLeader} 时，双方人物"+Effects.Condition(m.LockAttacks)+"不能攻击");
            if(m.RedirectRest==true)info.Add("对方回合中，本卡将因对方效果横置时，可改为横置另 1 名己方人物");
            if(m.CantAttack==true)info.Add("不能攻击");
            if(m.CantAttackLeaderOnEntry==true)info.Add("登场回合不能攻击领袖");
            if(m.MaxDeck!=null)info.Add($"牌库≤{m.MaxDeck} 张时");
            if(m.RemovalImmuneWhenDonRested==true)info.Add("己方所有咚均处于横置状态时，不会因对方效果离场");
            if(m.RemovalImmuneAtEitherDon!=null)info.Add($"任一方场上咚≥{m.RemovalImmuneAtEitherDon} 时，不会因对方效果离场");
            if(m.ImmuneKOByCharacterBase!=null)info.Add($"不会被对方基础力量≤{m.ImmuneKOByCharacterBase} 的人物效果击倒");
            if(m.RequiredEnemies!=null)info.Add($"对方有至少 {m.RequiredEnemies} 名基础力量≥{m.RequireEnemyBaseToAttack} 的人物时才可攻击");
            if(m.AttackBlockedAtHand!=null)info.Add($"己方手牌≥{m.AttackBlockedAtHand} 时不能攻击");
            if(m.AlwaysImmuneRivalKO==true)info.Add("无条件不会被对方效果击倒");
            if(m.PowerIfAllAlliesCost!=null)info.Add($"己方所有人物费用≥{m.PowerIfAllAlliesCost} 时");
            if(m.RivalMinLife!=null)info.Add($"对方生命≥{m.RivalMinLife} 时");
            if(m.VulnerableEffectAttribute!=null)info.Add($"贴咚≥{m.MinAttached} 时，不会被没有 {m.VulnerableEffectAttribute} 属性的人物效果击倒");
            if(m.RushIfLeaderPower!=null)info.Add($"贴咚≥{m.MinAttached} 且领袖力量≥{m.RushIfLeaderPower} 时获得速攻");
            if(m.Discount?.RivalLostLife==true)info.Add("本回合对方有卡离开生命区时");
            if(m.MinRivalDon!=null)info.Add($"对方场上咚≥{m.MinRivalDon} 时");
            if(m.MinRestedDon!=null)info.Add($"己方横置咚≥{m.MinRestedDon} 时");
            if(m.WhileActive==true)info.Add("本卡为活动状态时");
            if(m.Discount?.RequiredDeficit!=null)info.Add($"己方咚比对方少至少 {m.Discount.RequiredDeficit} 张时");
            if(m.DonDeficit!=null)info.Add(m.DonDeficit==0?"己方咚不多于对方时":$"己方咚比对方少至少 {m.DonDeficit} 张时");
            if(m.ProtectFromEnemyKO is {} protection)info.Add((m.MinCharacters==null?"":$"己方人物≥{m.MinCharacters} 时，")+"己方人物"+Effects.Condition(protection)+"不会被对方效果击倒");
            if(m.EnemyCharacterAura is int aura)info.Add($"对方所有人物力量 {aura:+#;-#;0}");
            if(m.RivalZeroCost==true)info.Add("对方有零费人物时");
            if(m.SaveByRestingEnemy==true)info.Add("每回合一次，因对方效果将离场时，可改为横置 1 名活动的对方人物");
            if(m.SaveByLeaderOrStage is string stageName)info.Add("将被击倒时，可改为横置领袖或 "+stageName);
            if(m.GrantRushOthers is {} fast)info.Add("己方其他人物"+Effects.Condition(fast)+"获得速攻");
            if(m.GrantRushVsCharacter is {} rushGroup)info.Add("己方人物"+Effects.Condition(rushGroup)+"登场回合也能攻击人物");
            if(m.SaveByRecycling is {} savedGroup)info.Add(m.RepeatRecycleGroup==true?"己方人物因对方效果离场时，可将废弃区 3 张牌按自选顺序放到牌底，保护此次同时离场的全部人物":m.SelfRecycleOnly==true?"对方回合每回合一次，本卡被击倒时，可改为将废弃区 3 张牌自选顺序放回牌底":"每回合一次，己方人物"+Effects.Condition(savedGroup)+"因对方效果离场时，可改为将废弃区 3 张牌自选顺序放回牌底");
            if(m.EnemyLifeLimit is int enemyLife)info.Add($"对方生命≤{enemyLife} 时");
            if(m.EffectImmuneAttached is int thresholdDon)info.Add($"贴咚≥{thresholdDon} 时不会被效果击倒");
            if(m.FewerLifeThanRival==true)info.Add("己方生命少于对方时");
            if(m.BanishAttached is int nBanish)info.Add($"贴咚≥{nBanish} 时获得放逐");
            if(m.DoubleIfAnother!=null)info.Add("任一方有其他人物"+Effects.Condition(m.DoubleIfAnother)+"时获得双重攻击");
            if(m.BanishAtZeroCost==true)info.Add("任一方有零费人物时获得放逐");
            if(m.DoubleAtZeroCost==true)info.Add($"贴咚≥{m.MinAttached??0} 且任一方有零费人物时获得双重攻击");
            if(m.DoubleAttached!=null)info.Add($"贴咚≥{m.DoubleAttached} 时获得双重攻击");
            if(m.BattleAttribute!=null)info.Add($"与 {m.BattleAttribute} 人物战斗时，本回合力量 +{m.BattleAttributePower}");
            if(m.TrashNames!=null)info.Add("己方废弃区同时有 "+string.Join(" 和 ",m.TrashNames)+" 时");
            if(m.BlockerIfOther!=null)info.Add("己方场上另有"+Effects.Condition(m.BlockerIfOther)+"时获得阻挡");
            if(m.GrantBlockerTo!=null)info.Add("己方人物"+Effects.Condition(m.GrantBlockerTo)+"获得阻挡");
            if(m.CountName!=null)info.Add($"己方回合，每有 1 名己方 {m.CountName}，本卡力量 {m.OwnPowerPerMatch:+#;-#;0}");
            if(m.RushCharacter==true)info.Add("获得速攻人物");
            if(m.Rush==true)info.Add((m.SaveByPower!=null?"己方领袖"+Effects.Condition(m.LeaderMatches)+"时":"")+(m.MinTotalAttached!=null?$"己方附着咚合计≥{m.MinTotalAttached} 时":"")+"获得速攻");
            if(m.Discount is {} d){

                var terms=new List<string>();
                if(d.AfterHandTrash==true)terms.Add("本回合有手牌因效果弃置");
                if(d.LeaderMatches!=null)terms.Add("己方领袖"+Effects.Condition(d.LeaderMatches));
                if(d.MaxLife!=null)terms.Add($"己方生命≤{d.MaxLife}");
                if(d.MinTrashEvents!=null)terms.Add($"废弃区事件≥{d.MinTrashEvents}");
                if(d.MinEnemyRested!=null)terms.Add($"对方横置的卡≥{d.MinEnemyRested}");
                if(d.MaxLeaderPower!=null)terms.Add($"领袖力量≤{d.MaxLeaderPower}");
                if(d.RequiredTrash!=null)terms.Add($"废弃区≥{d.RequiredTrash} 张");
                if(d.Friendly!=null)terms.Add("己方有人物"+Effects.Condition(d.Friendly));
                if(d.Enemy!=null)terms.Add("对方有人物"+Effects.Condition(d.Enemy));
                if(d.LeaderContains!=null)terms.Add("领袖名含 "+d.LeaderContains);
                if(d.MinDon!=null)terms.Add($"场上咚≥{d.MinDon}");
                info.Add(string.Join("且",terms)+$"时，手牌费用 -{d.Amount}");
            }
            if(m.Protect is {SelfOnly:true,AnyKO:true,Cost:ProtectBy.TrashSelfDraw})info.Add("本卡将被击倒或因对方效果离场时，可改为弃置本卡并抽 1 张");
            else if(m.Protect is {} protect)info.Add((protect.AnyCause==true?"":"对方效果使")+"己方人物"+Effects.Condition(protect.Where)+
                (protect.OnlyKO==true?"被击倒时，可改为":"离场时，可改为")+(protect.Cost switch{
                    ProtectBy.KnockOutSelf=>"击倒本卡",ProtectBy.FlipTopLife=>"翻开最上方 1 张生命",
                    ProtectBy.RestCharacterOnce=>"横置 1 名己方人物（每回合一次）",
                    ProtectBy.RestPair=>"横置己方 2 张卡",
                    ProtectBy.ReturnSelf=>"将本卡收回手牌，保护其中 1 名",ProtectBy.TrashSelf=>"弃置本卡",ProtectBy.TrashSelfDraw=>"弃置本卡并抽 1 张",ProtectBy.RestSelf=>"横置本卡",
                    _=>"横置己方 1 张牌"}));
            if(m.SetCounter!=null)info.Add($"手中 {m.CounterAtPower} 力量人物的反击值改为 +{m.SetCounter}");
            if(m.LeaderTurnPower!=null)info.Add($"己方回合领袖{m.BoostLeaderName}力量 +{m.LeaderTurnPower}");
            if(m.LeaderTurnKeyword!=null)info.Add("己方回合领袖获得"+(m.LeaderTurnKeyword==Keyword.DoubleAttack?"双重攻击":"放逐"));
            if(m.BlockWin==true)info.Add("任一方零生命时，对方发动阻挡则己方获胜");
            if(m.BlockerAtLife!=null)info.Add($"己方生命≤{m.BlockerAtLife} 时获得阻挡");
            if(m.EnemyLeaderAttribute!=null)info.Add($"对方领袖属性为 {m.EnemyLeaderAttribute} 时力量 +{m.AttributePower}");
            if(m.EnemyTurnPower is int enemy)info.Add("对方回合"+(m.MinAttached!=null?$"贴咚≥{m.MinAttached} 时":"")+
                (m.MinTotalAttached!=null?$"己方附着咚合计≥{m.MinTotalAttached} 时":"")+$"力量 {enemy:+#;-#;0}");
            if(m.BothTurnPower!=null)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} ":"")+
                (m.MinRestedEnemies!=null?$"对方横置人物≥{m.MinRestedEnemies} ":"")+
                (m.LifeAtMostRival==true?"己方生命数不高于对方":"")+
                (m.AllyCostForPower!=null?$"己方有人物费用≥{m.AllyCostForPower} ":"")+
                (m.MinTotalAttached!=null?$"己方附着咚合计≥{m.MinTotalAttached} ":"")+
                (m.MinCharacters!=null?$"己方人物≥{m.MinCharacters} ":"")+$"时，力量 +{m.BothTurnPower}");
            if(m.FriendlyPower!=null)info.Add((m.FriendlyWindow switch {AuraWindow.Opponent=>"对方回合",AuraWindow.Both=>"双方回合",_=>"己方回合"})+
                (m.MinAttached!=null?$"贴咚≥{m.MinAttached}":"")+(m.WhileRested==true?"且本卡横置":"")+
                (m.OtherAlliesOnly==true?"（自身除外）":"")+
                (m.FriendlyFilter?.Kind switch {CardKind.Character=>"，己方人物",CardKind.Leader=>"，己方领袖",_=>"，己方领袖与人物"})+
                Effects.Condition(m.FriendlyFilter)+$"力量 {m.FriendlyPower:+#;-#;0}");
            if(m.BattleImmuneAtDon!=null)info.Add((m.MinAttached!=null?$"贴咚≥{m.MinAttached} ":"")+
                (m.BattleImmuneAtDon>0?$"场上咚≥{m.BattleImmuneAtDon} 时":"")+"不会被战斗击倒");
            if(m.UnblockableAttached!=null)info.Add($"贴咚≥{m.UnblockableAttached} 时攻击不可阻挡");
            if(m.FieldCost!=null)info.Add((m.MinAttached is int required?$"贴咚≥{required} 时":"")+(m.MinHand!=null?$"手牌≥{m.MinHand} 时":"")+$"在场上费用 +{m.FieldCost}");
            if(m.Unblockable==true)info.Add("本卡攻击不可阻挡");
            if(m.RushAttached!=null)info.Add($"贴咚≥{m.RushAttached} 获得速攻");
            if(m.RushAtDon!=null)info.Add($"己方场上咚≥{m.RushAtDon} 获得速攻");
            if(m.TrashRushTrait!=null)info.Add($"从废弃区登场的 {m.TrashRushTrait} 人物本回合获得速攻");
            if(m.OwnTurnPower is int own)info.Add("己方回合"+(m.MinAttached!=null?$"贴咚≥{m.MinAttached} ":"")+
                (m.MinHand!=null?$"手牌≥{m.MinHand} ":"")+$"力量 {own:+#;-#;0}");
        }
        foreach(var a in c.Abilities??[]){
            string timing=a.When switch{
                Timing.MatchingAllyKO=>"己方人物被击倒时"+Effects.Condition(a.Plan?.OnLeave),Timing.EnemyBounced=>"因己方效果使对方人物回手时",Timing.OwnEffectRest=>"己方效果横置人物时",Timing.OwnEffectLeave=>"己方效果令任一方人物离场时",
                Timing.Played=>"登场",Timing.Rested=>a.Plan?.EnemyEffectOnly==true?"被对方效果横置时":a.Plan?.ByRivalCharacter==true?"被对方人物效果横置时":"横置时",Timing.Attack=>"攻击时",Timing.OpponentAttack=>"对方攻击时",Timing.End=>"己方回合结束",
                Timing.EnemyEventOrBlock=>"对方使用事件或发动阻挡时",
                Timing.EnemyBlock=>"对方发动阻挡时",
                Timing.BattleKO=>"本卡通过战斗击倒人物时",
                Timing.Blocked=>"本卡发动阻挡时",Timing.AfterCharacterBattle=>"与对方人物战斗后",
                Timing.ReturnedDon=>"己方咚被放回咚卡组时",Timing.EnemyEvent=>"对方使用事件时",
                Timing.AnyKO=>"任意人物被击倒时",
                Timing.RivalLostLife=>"对方有卡离开生命区时",
                Timing.LifeLeaves=>"己方有卡离开生命区时",
                Timing.EnemyEventOrTrigger=>"对方发动事件或触发时",
                Timing.OwnEntry=>(a.Plan?.EntryFromTrash==true?"人物从己方废弃区登场时":"己方人物登场时")+Effects.Condition(a.Plan?.OnEntry),Timing.OwnTrigger=>"己方发动触发时",
                Timing.EffectDraw=>"抽卡阶段外抽牌时",Timing.LifeToHand=>"己方生命牌加入手牌时",
                Timing.ZeroLife=>"己方生命变为 0 时",Timing.EitherTrigger=>"任一方发动触发时",
                Timing.Opening=>"游戏开始时",Timing.Start=>"己方回合开始时",
                Timing.LeaderBattle=>"己方领袖发动攻击或成为攻击对象时",
                Timing.HitLeader=>"本卡攻击对生命造成伤害时",Timing.AllyHitLeader=>"己方攻击对生命造成伤害时",
                Timing.Defending=>"阻挡结算后仍为攻击对象时",
                Timing.EnemyEntry=>"对方登场人物时",
                Timing.DonGiven=>"每贴 1 张咚时",Timing.FromHandPlayed=>"从手牌登场"+Effects.Condition(a.Plan?.OnHandEntry)+"时",
                Timing.EnemyKO=>"对方人物被击倒时",Timing.OwnEvent=>"己方事件结算后",
                Timing.DamageOrKO=>$"受到伤害或原本力量≥{a.Plan?.KOOriginalMinPower} 的己方人物被击倒时",
                Timing.OwnDiscard=>"每因己方卡"+Effects.Condition(a.Plan?.DiscardSource)+"弃置 1 张手牌时",
                Timing.AllyLeaves=>(c.Kind==CardKind.Stage && a.Plan?.EnemyEffectOnly==false?"己方人物因效果离场时":c.Kind==CardKind.Stage?"己方人物因对方效果离场时":a.Plan?.EnemyEffectOnly==true?"己方人物被击倒或因对方效果离场时":"己方人物离场时")+Effects.Condition(a.Plan?.OnLeave),
                Timing.Counter=>"反击",Timing.Trigger=>"触发",Timing.KnockedOut=>"被击倒",Timing.EffectKO=>a.Plan?.EnemyEffectOnly==true?"被对方效果击倒":"被效果击倒",_=>"主阶段"};
            string op=a.Op switch{
                Operation.Sequence=>string.Join("，然后",a.Plan!.Steps.Select((step,i)=>
                    i>0 && a.Plan.Steps[i-1].EitherDeckEnd==true && step is {Op:Operation.HandTop,Mandatory:true}
                        ?"将下一张手牌放在相同的一端":Effects.Describe(step))),
                Operation.Draw=>$"抽 {a.Amount} 张", Operation.CombatBoost=>$"本次战斗 +{a.Amount}"+Effects.Condition(a.CounterTarget),
                Operation.TurnBoost=>(a.Aim==Aim.Self?"自身":"己方领袖或人物")+$"本回合 +{a.Amount}", Operation.ReadyDon=>$"重置 {a.Amount} 咚",
                Operation.Rest=>"横置对方人物",Operation.KnockOut=>"击倒对方人物",_=>""};
            var cond=(a.MinAttached>0?$"贴咚≥{a.MinAttached} ":"")+(a.MaxHand<100?$"手牌≤{a.MaxHand} ":"")+
                (a.DonCost>0?$"支付 {a.DonCost} 咚 ":"")+(a.MaxCost<100?$"对象费用≤{a.MaxCost} ":"")+
                (a.Plan?.AllowDiscardInstead==true?"或弃 1 手牌 ":"")+
                (a.Plan?.RequiresLeaderTrait is {} tag?$"领袖须为 {tag} ":"")+
                (a.Plan?.LeaderNames is {} names?"领袖须为 "+string.Join(" / ",names)+" ":"")+
                (a.Plan?.MaxLeaderColors==1?"单色领袖 ":"")+
                (a.Plan?.OwnTurnOnly is bool ownOnly?ownOnly?"仅己方回合 ":"仅对方回合 ":"")+
                (a.Plan?.OwnReturnOnly==true?"因己方效果 ":"")+
                (a.Plan?.MinLeaderColors is int colors?$"领袖颜色≥{colors} 种 ":"")+
                (a.Plan?.OrLeaderName is string other?$"或领袖为 {other} ":"")+
                (a.Plan?.SourceMinPower is int strength?$"本卡力量≥{strength} ":"")+
                (a.Plan?.MinActiveDon is int ready?$"活动咚≥{ready} ":"")+
                (a.Plan?.MaxDeck is int deck?$"牌库≤{deck} 张时 ":"")+
                (a.Plan?.MaxBoard is int max?$"己方人物{Effects.Condition(a.Plan.BoardFilter)}≤{max} ":"")+
                (a.Plan?.MinEnemyAttached is int their?$"对方附着咚≥{their} ":"")+
                (a.Plan?.MinEnemyRestedCards is int rested?$"对方横置≥{rested} 张 ":"")+
                (a.Plan?.MinRestedCards is int ours?$"己方横置≥{ours} 张 ":"")+
                (a.Plan?.MinEnemyBoard is int enemyCount?$"对方至少有 {enemyCount} 名人物{Effects.Condition(a.Plan.EnemyBoardFilter)} ":"")+
                (a.Plan?.MinEnemyHand is int minHand?$"对方手牌≥{minHand} 张 ":"")+
                (a.Plan?.MaxEnemyHand is int maxHand?$"对方手牌≤{maxHand} 张 ":"")+
                (a.Plan?.AttackingLeader==true?"攻击对方领袖时 ":"")+
                (a.Plan?.EntryCostOrCharacterEffect is int high?$"对方登场原本费用≥{high} 的人物或通过人物效果登场人物时 ":"")+
                (a.Plan?.UsesOnPlay==true?"发动本卡的登场时效果 · ":"")+
                (a.Plan?.MinReturned is int minReturned?$"一次放回至少 {minReturned} 张咚 ":"")+
                (a.Plan?.EntryTurnOnly==true?"仅登场回合 ":"")+
                (a.Plan?.Once==true || a.Plan?.Once!=false && a.When==Timing.Main && c.Kind!=CardKind.Event && a.Plan?.Steps[0].Op is not (Operation.RestSelf or Operation.ReturnSelf)?"每回合一次 ":"")+
                (a.Plan?.MinDon is {} dons?(a.Plan.OrNoDon==true?"咚为 0 或":"")+$"咚≥{dons} ":"")+
                (a.Plan?.UniqueName==true?"场上无其他同名人物 ":"")+
                (a.Plan?.MaxActiveDon is {} free?$"可用咚≤{free} ":"")+
                (a.Plan?.EitherCharacterCost is {} need?$"任一方有人物费用≥{need} ":"")+
                (a.Plan?.OwnCharacterCost is {} own?$"己方有人物费用≥{own} ":"")+
                (a.Plan?.MinOwnTotalCost is {} sum?$"己方人物合计费用≥{sum} ":"")+
                (a.Plan?.MinOwnTurn is int start?$"己方第 {start} 个回合起 ":"")+
                (a.Plan?.MinEventPlayed is {} minEvent?$"本回合使用过原本费用≥{minEvent} 的事件 ":"")+
                (a.Plan?.MinRivalLeaderPower is {} minRivalPower?$"对方领袖力量≥{minRivalPower} ":"")+
                (a.Plan?.MinTrash is {} trash?$"废弃区≥{trash} 张 ":"")+
                (a.Plan?.SourceMinCost is {} cost?$"本卡费用≥{cost} ":"")+
                (a.Plan?.EnemyPower is {} power?$"对方有人物力量≥{power} ":"")+
                (a.Plan?.MaxLife is {} life?$"己方生命≤{life} ":"")+
                (a.Plan?.AnyFaceUp==true?"己方有正面生命牌 ":"")+
                (a.Plan?.FieldNames is {} field?"场上有 "+string.Join(" 或 ",field)+" ":"")+
                (a.Plan?.AnyZeroCost==true?"任一方有零费人物 ":"")+
                (a.Plan?.LeaderMatches is {} f?"领袖"+Effects.Condition(f)+" ":"")+
                (a.Plan?.MinBoard is {} n?$"己方至少 {n} 名人物{Effects.Condition(a.Plan.BoardFilter)} ":"");
            if(a.Plan?.Alternative is {} otherSteps)op="二选一（"+op+" / "+string.Join("，然后",otherSteps.Select(Effects.Describe))+"）";
            info.Add($"{timing} · {cond}{(a.Optional?"可选 ":"")}{op}");
        }
        return new{c.Id,c.Kind,c.Power,c.Counter,c.Cost,c.Colors,c.Keywords,c.Life,c.Abilities,c.Passive,c.Traits,c.Name,c.Aliases,c.Attribute,c.Modifiers,c.DeckTrait,c.MaxDeckCost,c.MaxDeckEventCost,c.DonDeckSize,description=string.Join("，",info)};
    }
    public object Project(int seat,int revision,bool judge,Choice[] legal,bool includeCards=true,bool includeStartingDeck=true)
    {
        int mine=seat==1?1:0;
        HashSet<string>? ids=includeCards?new(StringComparer.Ordinal):null;
        object SideView(int who){
            var p=s.Sides[who];
            object UnitView(Piece u){
                ids?.Add(u.Id);
                return new{u.Uid,u.Id,power=Power(u,who),basePower=BasePower(u),keywords=Keywords(u,who),
                    cost=FieldCost(u),u.TurnCost,u.ThroughCost,u.AttackTax,u.CharacterRush,u.ExtraAttribute,u.Silenced,u.SilenceThrough,u.TimedKeywords,u.PreventedRivalKO,u.DamagedOnce,
                    unblockable=Unblockable(u),canAttackActive=CanAttackActive(u),u.BattledCharacter,u.BlockAttackThroughCost,u.CombatBase,u.GivenThisTurn,KOShield=u.KOShield||s.Fight?.Shielded?.Contains(u.Uid)==true,effectShield=u.EffectShieldThrough>0||u.AllEffectsShieldEnd>0,rivalEffectShield=u.RivalEffectsShieldEnd>0,u.DiscardShield,u.SavedOnce,battleShield=u.BattleShieldThrough>0||u.GroupBattleShield>0,
                    u.BottomAfterBattle,u.BattleBlocker,u.CombatDouble,u.NoBlock,noRest=u.NoRestThrough>0,noAttack=u.NoAttackThrough>0,u.TurnBase,u.ThroughBase,u.ThroughPower,u.PowerUntilStart,u.BaseUntilStart,u.NoAttackUntilRivalStart,u.NoAttackUntilEnd,u.BattleShieldUntilStart,u.BlockerThrough,u.NoRestThrough,u.UntilOwnEnd,u.Blocker,u.Reacted,
                    u.Rested,u.Attached,u.Used,u.Frozen,u.Rush,fresh=u.Born==s.Turn && u!=p.Leader};
            }
            bool show=judge||seat==who;
            var startingDeck=includeStartingDeck && !judge && seat==who?p.StartingDeck:null;
            if(startingDeck!=null)ids?.UnionWith(startingDeck.Keys);
            ids?.UnionWith(p.Trash);
            if(show)ids?.UnionWith(p.Hand);
            bool deckSearch=(s.Look?.Step.Op is Operation.DeployFromDeck or Operation.SearchDeck) && s.Look.Effect.Owner==who;
            var search=show && s.Look is {} top && top.Effect.Owner==who?
                (deckSearch?p.Draw.Order(StringComparer.Ordinal).ToArray():Top(who,top.Count)):null;
            var knownTop=show && p.KnownTop>0?Top(who,p.KnownTop):p.RivalTop && seat==1-who?Top(who,1):null;
            var shownHand=judge || seat==1-who?p.SeenByRival:p.ShownHand;
            string? publicTop=p.PublicTop?p.Draw[^1]:null;
            if(publicTop!=null)ids?.Add(publicTop);
            if(knownTop!=null)ids?.UnionWith(knownTop);
            var knownBottom=show && p.KnownBottom>0?p.Draw.Take(p.KnownBottom).Reverse().ToArray():null;
            if(search!=null)ids?.UnionWith(search);
            if(knownBottom!=null)ids?.UnionWith(knownBottom);
            if(shownHand!=null)ids?.UnionWith(shownHand);
            var knownLife=Enumerable.Range(0,p.Life.Count).Reverse()
                .Where(i=>KnownLifeAt(p,i,who,seat,s.LifeLook) || judge && (p.KnownToSelf?.Contains(i)==true||p.KnownToRival?.Contains(i)==true))
                .Select(i=>new{position=p.Life.Count-i,id=p.Life[i],faceUp=FaceUp(p,i),isPublic=PublicLife(p,i)}).ToArray();
            var inspectedLife=show && s.LifeLook is {} looking && looking.Viewer==who?
                new{seat=looking.Seat,id=s.Sides[looking.Seat].Life[^1]}:null;
            if(inspectedLife!=null)ids?.Add(inspectedLife.id);
            ids?.UnionWith(knownLife.Select(l=>l.id));
            string? viewed=(show||s.RevealedPublic) && s.DamagedSeat==who?s.RevealedToOwner:null;
            if(viewed!=null)ids?.Add(viewed);
            return new{seat=who,don=p.Don?.Cards,leader=UnitView(p.Leader),board=p.Board.Select(UnitView).ToArray(),stage=p.Stage==null?null:UnitView(p.Stage),
                deckCount=p.Draw.Count,startingDeck,handCount=p.Hand.Count,hand=show?p.Hand.ToArray():null,life=p.Life.Count,viewed,
                search,knownTop,publicTop,deckSearch,knownBottom,knownLife,inspectedLife,viewedPublic=s.RevealedPublic&&s.DamagedSeat==who,shownHand,p.HandDeployLocked,p.CharacterReadyDonLocked,p.BlockPlayFromCost,p.PaidPlayLocked,p.HighestEvent,p.RestAtMain,p.TurnsTaken,p.DeckOutPending,p.NoOwnLifeToHand,p.LeaderTargetLocked,p.HandTrashed,p.LostLife,p.CharacterKO,p.OwnEffectDrawLocked,p.BlockersLocked,p.NextPlayDiscount,
                p.OnPlayLocked,onPlaySuppressed=OnPlaySuppressed(p),
                atEnd=s.AtEnd?.Where(q=>q.Owner==who).Select(q=>new{q.Id,q.Uid,description=Effects.Describe(q.Ability.Plan!.Steps[0])}).ToArray(),
                handCosts=show?p.Hand.Select(id=>HandCost(pool[id],who)).ToArray():null,
                handCounters=show?p.Hand.Select(id=>HandCounter(pool[id],who)).ToArray():null,
                activeDon=p.Active,restedDon=p.Rested,totalDon=p.Total,trash=p.Trash.ToArray()};
        }
        var me=SideView(mine);var other=SideView(1-mine);
        var events=s.Events.Where(e=>e.Audience<0||judge||e.Audience==seat).ToArray();
        foreach(var e in events)if(e.Card!=null)ids?.Add(e.Card);
        var f=s.Fight;
        return new{revision,seat,s.Turn,s.ExtraTurns,s.Actor,s.Winner,s.Reason,s.Phase,turnOwner=s.Owner,me,other,events,
            actions=judge||seat==s.Actor&&seat>=0?legal:[],pending=VisibleQueue(),
            choiceFacts=judge||seat==s.Actor&&seat>=0?ChoiceFacts(legal):null,
            ruleFacts=judge||seat==s.Actor&&seat>=0?RuleFacts(legal):null,
            battle=f==null?null:new{attacker=f.From,target=f.To,attackPower=Power(Unit(f.From),s.Owner),defensePower=Power(Unit(f.To),1-s.Owner)},
            cards=ids?.Order(StringComparer.Ordinal).ToDictionary(id=>id,id=>Describe(pool[id]))};
    }
}
