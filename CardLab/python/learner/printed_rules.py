"""Static, multi-label supervision from the printed rules of a single card.

A label means that the mechanism occurs somewhere in the definition. Optional
effects, alternatives and conditional effects all count. Nothing here predicts
legality, resolution, value, or which action a player should choose.
"""
import numpy as np


_TIMING = {
    "played": "登场时", "attack": "攻击时", "opponentAttack": "对方攻击时",
    "main": "主要阶段发动", "trigger": "触发", "counter": "反击效果",
    "knockedOut": "被击倒时",
}
_OPERATIONS = {
    "检索牌库": {"search", "searchDeck", "searchHidden", "searchTrash", "searchLife"},
    "从废弃区登场": {"fromTrash", "fromEither", "revive"},
    "归还咚作为代价": {"returnDonCost"},
    "增加咚": {"addDon", "endAddDon"},
    "附加横置咚": {"attachRested"},
    "从生命拿牌作为代价": {"takeLifeCost", "takeAllLifeCost"},
    "补充生命": {"heal", "endHeal", "drawOrHeal", "searchLife", "lifeTopCost",
             "handFaceLife", "handToLife", "addFaceLife"},
    "横置自身": {"restSelf"},
    "使目标横置": {"rest"},
    "使目标活跃": {"ready", "readyAtEnd", "readyAfterDuel", "readyPermanent", "readySelfOrDon"},
    "战斗中加攻": {"combatBoost", "leaderCombatBoost", "combatPerCard", "combatPerDon"},
    "回合内加攻": {"turnBoost", "leaderTurnBoost"},
    "降低力量": {"reducePower", "throughDebuff", "combatPenalty"},
    "降低费用": {"reduceCost", "zeroCost"},
    "限制后续登场": {"lockHandDeploy", "limitHighCostPlays"},
}
LABELS = (*_TIMING.values(), *_OPERATIONS, "抽牌", "弃己方手牌", "支付咚", "从手牌登场",
          "本卡回牌库底", "可使对方人物离场", "获得或赋予阻挡", "有发动或结算条件",
          "按费用筛选", "按特性筛选", "先抽后弃", "先付代价再抽牌", "先付代价再解场",
          "先付代价再从手牌登场")

_DRAW = {"draw", "drawTo", "drawOrHeal", "redrawHand", "bottomHandRedraw", "cycleForBoard"}
_DISCARD = {"discard", "discardCost", "discardBottomCost", "discardAny",
            "discardTo", "discardHand", "endDiscardTo", "blindDiscard", "cycleForBoard"}
_COST = {
    "attachActiveCost", "bottomCost", "breakStageCost", "detachDonCost", "discardBottomCost",
    "discardCost", "flipLifeCost", "flipLifeDownCost", "knockOutCost", "leaderPowerCost",
    "lifeTopCost", "restCost", "returnCost", "returnDonCost", "returnPairCost", "rivalDonCost",
    "takeAllLifeCost", "takeLifeCost", "trashAllLifeCost", "trashAllyCost", "trashLifeCost",
    "trashToBottomCost", "trashSelf", "restSelf", "returnSelf",
}
_BLOCKER = {"blocker", "blockerIfOther", "alwaysBlockerDon", "grantBlockerTo",
            "blockerAtLife", "opponentBlocker"}
_GATES = {
    "leaderMatches", "requiresLeaderTrait", "leaderNames", "fieldNames", "ownTurnOnly",
    "sourceMinPower", "sourceMinCost", "enemyEffectOnly", "ownReturnOnly", "entryTurnOnly",
    "anyFaceUp", "attackingLeader", "entryFromTrash", "byRivalCharacter", "onlyOnEntry",
    "atMostLife", "handDeficit", "boardDeficit", "fewerUnits", "donBehind", "behindDon",
    "differentNames", "emptyDeck", "whileSourceRested", "eitherPower", "onlyCharacters",
    "anyZeroCost", "trashAtLeast", "rivalTurnOnly", "requiresEnemyKO", "eitherDon",
    "eitherCharacterCost", "lessLife", "noMoreDon", "noMoreLife", "attackerMatches",
    "minActiveDon", "minAllyCost", "minAllyPower", "minBoard", "minCombinedLife", "minDon",
    "minEnemyAttached", "minEnemyBoard", "minEnemyHand", "minEnemyRestedCards", "minEventPlayed",
    "minEventTrash", "minLeaderColors", "minLife", "minOppDon", "minOppLife", "minOwnTotalCost",
    "minOwnTurn", "minRestedCards", "minRestedEnemies", "minReturned", "minRivalLeaderPower",
    "minStageCost", "minTotalAttached", "minTrash", "maxActiveDon", "maxBoard", "maxDeck",
    "maxDon", "maxEnemyHand", "maxHand", "maxLeaderColors", "maxLife", "maxMatchingBoard",
    "maxOppLife", "maxRivalBoard", "maxTotalLife", "requireBothNames", "entryCostOrCharacterEffect",
    "koOriginalMinPower", "ownCharacterCost", "enemyPower", "uniqueName",
}


def _requirements(node, labels):
    # A filter for selecting the affected character is distinct from a gate
    # on the effect itself. Zero is a meaningful threshold (e.g. maxLife).
    if any(k in _GATES and v is not None and (v is not False or k == "ownTurnOnly")
           for k, v in node.items()):
        labels.add("有发动或结算条件")
    if node.get("requiresLeaderTrait"):
        labels.add("按特性筛选")
    if any(node.get(k) is not None for k in ("maxCostByLife", "maxCostByOwnDon",
                                          "maxCostByEnemyDon", "maxTotalCost", "koAtCost")):
        labels.add("按费用筛选")
    for key in ("where", "boardFilter", "enemyBoardFilter", "leaderMatches", "attackerMatches",
                "onlyCharacters", "returnWithRest"):
        selector = node.get(key)
        if not isinstance(selector, dict):
            continue
        if any(selector.get(k) is not None for k in
               ("minCost", "maxCost", "minOriginalCost", "maxOriginalCost", "costEqualsAttached")):
            labels.add("按费用筛选")
        if selector.get("anyTraits") or selector.get("allTraits"):
            labels.add("按特性筛选")


def _removal(step):
    op = step.get("op")
    if op in ("knockOut", "bounce", "sendBottom"):
        return step.get("aim") in ("enemyUnit", "enemyField", "bothCharacters")
    if op == "characterToLife":
        return step.get("enemyLifeEdges") or step.get("bothLifeEdges")
    if op == "silence":
        return (step.get("koAfterSilence") or step.get("bounceAfterSilence")
                or step.get("koAtPower") is not None or step.get("koAtCost") is not None)
    if op == "trashAllies":
        return step.get("bothFields")
    return op in ("trashEnemy", "bottomBattleRival", "discardBottomCost", "chooseRemoval", "tradeKO")


def _has_blocker(keywords):
    if isinstance(keywords, str):
        keywords = [s.strip() for s in keywords.split(",")]
    return "blocker" in (keywords or ())


def _branch(steps, prepaid, labels, ops):
    # Order only has meaning inside one branch of one ability.
    paid, drew = prepaid, False
    for step in steps:
        op = step.get("op", "")
        ops.add(op)
        _requirements(step, labels)
        if step.get("pay") or op in ("payDon", "payAnyDon"):
            labels.add("支付咚")
            paid = True
        if op in _DRAW or step.get("drawOnMiss"):
            labels.add("抽牌")
            if paid:
                labels.add("先付代价再抽牌")
            drew = True
        if op in _DISCARD or step.get("orDiscard"):
            labels.add("弃己方手牌")
            if drew:
                labels.add("先抽后弃")
        if op == "battleDiscardShield":
            labels.add("弃己方手牌")
        if step.get("restSource"):
            labels.add("横置自身")
        if op == "characterToLife" and not step.get("enemyLifeEdges"):
            labels.add("补充生命")
        if _has_blocker(step.get("chooseOne")):
            labels.add("获得或赋予阻挡")
        if op in ("deployPermanent", "fromEither") or op == "deploy" and not step.get("revealedOnly"):
            labels.add("从手牌登场")
            if paid:
                labels.add("先付代价再从手牌登场")
        if op == "deployFromDeck" and step.get("includeTrash"):
            labels.add("从废弃区登场")
        if (op == "sendBottom" and step.get("aim") == "self"
                or op == "bottomCost" and step.get("sourceOnly") or op == "bottomAfterBattle"):
            labels.add("本卡回牌库底")
        if _removal(step):
            labels.add("可使对方人物离场")
            if paid:
                labels.add("先付代价再解场")
        if op in _COST or step.get("attachLeaderAsCost") or step.get("restSource"):
            paid = True


def printed_targets(card):
    """Return a 1-D float32 multi-hot vector in LABELS order, using no IDs."""
    labels, ops = set(), set()
    for ability in card.get("abilities") or ():
        when = ability.get("when")
        if when in _TIMING:
            labels.add(_TIMING[when])
        plan = ability.get("plan") or {}
        _requirements(plan, labels)
        if ability.get("minAttached") or ability.get("maxHand", 100) < 100:
            labels.add("有发动或结算条件")
        if ability.get("maxCost", 100) < 100:
            labels.add("按费用筛选")
        prepaid = bool(ability.get("donCost"))
        if prepaid:
            labels.add("支付咚")
        steps = plan.get("steps")
        if not steps:
            # Compact one-instruction abilities have default minAttached,
            # maxHand and maxCost fields, which are not explicit step gates.
            steps = [{k: v for k, v in ability.items()
                      if k not in ("minAttached", "maxHand", "maxCost")}]
        _branch(steps, prepaid, labels, ops)
        _branch(plan.get("alternative") or (), prepaid, labels, ops)
    labels.update(label for label, group in _OPERATIONS.items() if ops & group)
    mods = card.get("modifiers") or {}
    if (_has_blocker(card.get("keywords")) or ops & {"battleBlocker", "grantBlocker"}
            or any(mods.get(k) is not None and mods[k] is not False for k in _BLOCKER)):
        labels.add("获得或赋予阻挡")
    return np.asarray([label in labels for label in LABELS], dtype=np.float32)
