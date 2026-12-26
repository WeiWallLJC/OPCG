"""Synthetic catalogs isolate generalization from memorized or leader-specific picks."""
from collections import Counter
from copy import deepcopy
import unittest

from learner.construction import Builder


def card(key, **changes):
    return dict(dict(id=key, kind="character", name=key, colors=["Blue"], traits=["Crew"],
                     cost=3, counter=1000, power=5000, keywords="none", description=""), **changes)


def pile(offset=0):
    return [f"u{i//4 + offset}" for i in range(50)]


def deck(leader="captain", offset=0):
    return dict(leader=leader, cards=pile(offset))


class Client:
    def __init__(self):
        self.cards = {f"u{i}": card(f"u{i}") for i in range(26)}
        for key in ("captain", "peer", "opponent"):
            self.cards[key] = card(key, kind="leader")
        self.rejected = set()
        self.checked = []

    def request(self, op):
        assert op == "cardCatalog"
        return {"cards": self.cards}

    def batch(self, requests):
        answers = []
        for item in requests:
            assert item["op"] == "deckCheck"
            trial = item["deck"]
            self.checked.append(Counter(trial["cards"]))
            answers.append(dict(valid=self.rejected.isdisjoint(trial["cards"]), issues=["试验禁卡"]))
        return answers


class ConstructionTests(unittest.TestCase):
    def setUp(self):
        self.client = Client()
        self.pool = {"self": deck(), "nearby": deck("peer", 13)}
        self.weights = {"nearby": 1}

    def test_hold_out_all_same_leader_lists_and_learn_from_neighbours(self):
        def build(pool):
            return Builder(self.client, pool, self.weights).build("captain")

        original = deepcopy(self.pool)
        first = build(self.pool)
        self.assertEqual(len(first["cards"]), 50)
        self.assertIn("排除同领袖", first["method"])
        self.assertTrue(set(first["cards"]) <= set(self.pool["nearby"]["cards"]))
        self.assertEqual(first, build(dict(self.pool, self=deck(offset=5), another=deck(offset=10))))
        changed = build(dict(self.pool, nearby=deck("peer")))
        self.assertNotEqual(first["cards"], changed["cards"])
        self.assertEqual(self.pool, original)
        self.assertEqual(Counter(first["cards"]), self.client.checked[0])

    def test_cold_start_restrictions_and_errors(self):
        self.client.cards["captain"].update(deckTrait="Crew", maxDeckCost=4, maxDeckEventCost=1)
        for key, changed in (("off", dict(colors=["Blue", "Yellow"])), ("trait", dict(traits=["Other"])),
                             ("event", dict(kind="event", cost=2)), ("cost", dict(cost=5))):
            self.client.cards[key] = card(key, **changed)
        self.client.cards["u0"]["copyLimit"] = 1
        self.client.cards["u1"]["copyLimit"] = 50
        b = Builder(self.client, {}, {})
        built = b.build("captain")
        self.assertIn("回退", built["method"])
        self.assertTrue(b.compatible(built))
        self.assertLessEqual(built["cards"].count("u0"), 1)
        self.assertLessEqual(max(Counter(built["cards"]).values()), 4)
        for key in ("off", "trait", "event", "cost", "captain"):
            self.assertFalse(b.compatible(dict(built, cards=built["cards"][:-1] + [key])))
        with self.assertRaisesRegex(ValueError, "领袖卡号"):
            b.build("u1")
        self.client.cards["captain"]["deckTrait"] = "Missing"
        with self.assertRaisesRegex(ValueError, "无法组成 50"):
            Builder(self.client, {}, {}).build("captain")

    def test_effect_gates_last_target_alias_and_leader_branch(self):
        c = self.client.cards
        c["captain"]["donDeckSize"] = 6
        c["u12"]["aliases"] = ["Partner"]
        c["u0"]["description"] = "登场 · 从手牌登场至多 1 名人物 [人物，(Partner 或 Another)]"
        c["lock"] = card("lock", description="登场 · 领袖 [(NotThisCaptain)] 时，抽 2 张")
        c["ally"] = card("ally", description="己方人物同时有 Partner 和 u1 时，抽 1 张")
        c["don"] = card("don", description="场上咚≥8 时，击倒 至多 1 名对方人物 [费用≤4]")
        c["enemy"] = card("enemy", description="对方场上咚≥8 时，抽 1 张")
        c["choice"] = card("choice", description="登场 · 二选一（然后领袖 [(OtherGroup)] 时，"
                           "击倒 至多 1 名对方人物 [费用≤8] / 抽 1 张）")
        b = Builder(self.client, self.pool, self.weights)
        self.assertTrue(b.compatible(deck()))
        self.assertFalse(b.compatible(dict(leader="captain", cards=pile()[:-2] + ["u13", "u14"])))
        for key in ("lock", "don"):
            self.assertFalse(b.compatible(dict(leader="captain", cards=pile()[:-1] + [key])))
        for key in ("ally", "enemy", "choice"):
            self.assertTrue(b.compatible(dict(leader="captain", cards=pile()[:-1] + [key])))
        choices = [p for p in b.candidates(deck(), 45) if p["add"] == "choice"]
        self.assertTrue(choices)
        self.assertNotIn("解场", choices[0]["reason"])

    def test_opponent_mix_changes_which_role_is_tested(self):
        for i in range(13, 26):
            self.client.cards[f"u{i}"]["cost"] = 8
        self.client.cards["guard"] = card("guard", keywords="blocker")
        self.client.cards["speed"] = card("speed", keywords="rush")
        pool = {"quick": deck("opponent"), "large": deck("peer", 13)}

        def priority(opponent):
            b = Builder(self.client, pool, {opponent: 1})
            return [p["add"] for p in b.candidates(deck(), 30) if p["add"] in ("speed", "guard")]

        self.assertEqual(priority("quick")[0], "guard")
        self.assertEqual(priority("large")[0], "speed")

    def test_all_swaps_checked_legal_diverse_and_non_mutating(self):
        self.client.rejected.add("u13")
        b = Builder(self.client, self.pool, self.weights)
        before = deck()
        options = b.candidates(before, limit=40)
        self.assertEqual(before, deck())
        self.assertEqual(len(options), 40)
        self.assertEqual(len({(p["add"], p["cut"]) for p in options}), len(options))
        self.assertGreater(len({p["cut"] for p in options}), 3)
        self.assertIn("u12", {p["add"] for p in options})
        self.assertNotIn("u13", {p["add"] for p in options})
        self.assertTrue(any("u13" in counts for counts in self.client.checked))
        for p in options:
            changed = before["cards"].copy()
            changed.remove(p["cut"])
            changed.append(p["add"])
            self.assertNotEqual(p["add"], p["cut"])
            self.assertIn(Counter(changed), self.client.checked)
            self.assertTrue(b.compatible(dict(before, cards=changed)))
            self.assertTrue(p["reason"])
        self.assertEqual(b.candidates(before, 0), [])

    def test_rejected_base_deck_and_invalid_weights_are_not_silenced(self):
        self.client.rejected = set(self.client.cards)
        with self.assertRaisesRegex(ValueError, "试验禁卡"):
            Builder(self.client, self.pool, self.weights).build("captain")
        for bad in ({"self": 0}, {"missing": 1}, {"self": float("nan")}, {"self": -1}):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                Builder(self.client, self.pool, bad)


if __name__ == "__main__":
    unittest.main()
