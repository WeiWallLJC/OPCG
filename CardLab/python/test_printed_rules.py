"""Supervision follows the printed program, without a match or card identity."""
import unittest

import numpy as np

from learner.printed_rules import LABELS, printed_targets


def ability(*steps, when="played", **gate):
    return dict(when=when, op="sequence", plan=dict(steps=list(steps), **gate))


def present(*abilities, **card):
    targets = printed_targets(dict(card, abilities=list(abilities)))
    return {key for key, active in zip(LABELS, targets) if active}


class PrintedRules(unittest.TestCase):
    def test_contract_and_identity(self):
        self.assertEqual(len(LABELS), len(set(LABELS)))
        card = dict(id="OP09-051", name="Buggy", cost=10, counter=2000, keywords="none")
        y = printed_targets(card)
        self.assertEqual(y.shape, (len(LABELS),))
        self.assertEqual(y.dtype, np.float32)
        self.assertFalse(y.any())
        card["abilities"] = [ability(dict(op="draw"), when="attack")]
        y = printed_targets(card)
        np.testing.assert_array_equal(y, printed_targets(dict(card, id="x", name="y")))
        self.assertTrue(np.isin(y, [0, 1]).all())
        self.assertEqual(present(*card["abilities"]), {"抽牌", "攻击时"})

    def test_aim_and_gate(self):
        enemy = dict(op="sendBottom", aim="enemyUnit")
        self_return = dict(op="sendBottom", aim="self", maxMatchingBoard=4, boardFilter=dict(minCost=5))
        self.assertEqual(present(ability(enemy)), {"登场时", "可使对方人物离场"})
        self.assertEqual(present(ability(self_return)),
                         {"登场时", "本卡回牌库底", "有发动或结算条件", "按费用筛选"})
        self.assertIn("本卡回牌库底", present(ability(enemy, self_return)))
        self.assertFalse("可使对方人物离场" in present(ability(dict(op="knockOut", aim="ally"))))
        self.assertIn("可使对方人物离场", present(ability(dict(op="bounce", aim="bothCharacters"))))

    def test_hand_deployment_and_filters_are_distinct_from_gates(self):
        cost = dict(op="discardCost", pay=5)
        deploy = dict(op="deploy", where=dict(maxCost=8, anyTraits=["Crew"]))
        lock = dict(op="lockHandDeploy")
        self.assertEqual(present(ability(cost, deploy, lock, when="main")),
                         {"主要阶段发动", "支付咚", "弃己方手牌", "从手牌登场", "限制后续登场",
                          "按费用筛选", "按特性筛选", "先付代价再从手牌登场"})
        self.assertNotIn("从手牌登场", present(ability(dict(deploy, revealedOnly=True))))
        self.assertNotIn("从手牌登场", present(ability(dict(op="playSelf"), dict(op="fromTrash"))))
        self.assertIn("有发动或结算条件", present(ability(deploy, ownTurnOnly=False)))
        self.assertIn("有发动或结算条件", present(ability(deploy, maxLife=0)))

    def test_order_is_local_to_a_single_branch(self):
        draw, discard = dict(op="draw"), dict(op="discardCost")
        self.assertIn("先抽后弃", present(ability(draw, discard)))
        self.assertIn("先付代价再抽牌", present(ability(discard, draw)))
        for labels in (present(ability(draw), ability(discard)),
                       present(ability(draw, alternative=[discard]))):
            self.assertEqual(labels, {"登场时", "抽牌", "弃己方手牌"})
        self.assertIn("先付代价再抽牌", present(ability(draw, alternative=[discard, draw])))
        removal = dict(op="knockOut", aim="enemyUnit")
        self.assertIn("先付代价再解场", present(ability(dict(op="returnDonCost"), removal)))
        self.assertNotIn("先付代价再解场", present(ability(dict(op="reduceCost"), removal)))

    def test_direct_abilities_defaults_and_rival(self):
        ab = dict(when="played", op="draw", maxHand=100, minAttached=0, maxCost=100)
        self.assertEqual(present(ab), {"登场时", "抽牌"})
        self.assertIn("先付代价再抽牌", present(dict(ab, donCost=2)))
        self.assertIn("有发动或结算条件", present(dict(ab, maxHand=0)))
        self.assertEqual(present(ability(dict(op="opponentDiscard"), dict(op="revealRivalAndDraw"))),
                         {"登场时"})

    def test_blocker_is_not_reward_for_rival_blocking(self):
        for card in (dict(keywords="rush, blocker"), dict(keywords=["blocker"]),
                     dict(modifiers=dict(blockerAtLife=0)), dict(modifiers=dict(blocker=True))):
            self.assertEqual(present(**card), {"获得或赋予阻挡"})
        self.assertFalse(present(keywords="unblockable", modifiers=dict(blockWin=True)))
        self.assertIn("获得或赋予阻挡", present(ability(dict(op="grantBlocker"))))


if __name__ == "__main__":
    unittest.main()
