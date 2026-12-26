import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from learner import metabuilds as builds


def card(key, **extra):
    return dict(dict(id=key, name=key, traits=["Group"], colors=["Blue"], kind="character",
                     cost=3, power=5000, counter=1000, keywords="none", description=""), **extra)


class Fixture:
    def __init__(self):
        self.catalog = {c["id"]: c for c in [
            card("captain", kind="leader"), card("mate"), card("vanilla", cost=7),
            card("unblockable", description="攻击不可阻挡"),
            card("defender", keywords="blocker"), card("rush", keywords="rush"),
            card("invalid", counter=2000), card("offcolor", colors=["Red"], counter=2000),
            card("condition", description="主阶段 · 本回合攻击不可阻挡 全部己方领袖或人物 [领袖，(Charlotte Linlin)]"),
            card("trigger", description="反击 · 本次战斗 +3000，触发 · 击倒 至多 1 名对方人物 [费用≤6]"),
            card("locked", description="登场 · 领袖 [(Other 或 AnotherGroup)] 时，击倒 至多 1 名对方人物 [费用≤4]"),
        ]}
        self.checked = []

    def request(self, op):
        assert op == "cardCatalog"
        return {"cards": self.catalog}

    def batch(self, requests):
        for r in requests:
            assert r["op"] == "deckCheck"
            self.checked.append(r["deck"])
        return [{"valid": "invalid" not in r["deck"]["cards"]} for r in requests]


class BuildTests(unittest.TestCase):
    def setUp(self):
        self.decks = {
            "a": dict(name="快攻", leader="captain", copies={"mate": 50}),
            "b": dict(name="大费", leader="captain", copies={"vanilla": 50})}

    def test_profiles_and_legal_swaps(self):
        client = Fixture()
        result = builds.prepare(client, self.decks, {"a": 1, "b": 0})
        self.assertEqual([c["id"] for c in result["a"]["alternatives"]], ["defender"])
        self.assertEqual([c["id"] for c in result["a"]["opponents"]["b"]], ["rush"])
        self.assertEqual(result["a"]["alternatives"][0]["cut"], "mate")
        self.assertTrue(all(len(d["cards"]) == 50 for d in client.checked))
        self.assertEqual(self.decks["a"]["copies"], {"mate": 50})
        changed = builds.prepare(client, self.decks, {"a": 0, "b": 1})
        self.assertEqual(changed["a"]["alternatives"][0]["id"], "rush")
        self.assertTrue(changed["a"]["alternatives"][0]["hold"])

    def test_restricted_effects_and_trigger(self):
        catalog = Fixture().catalog
        leader = catalog["captain"]
        for key in ("condition", "locked"):
            text = catalog[key]["description"]
            self.assertFalse(builds._matches_text(text, leader, {"mate": 4}, catalog, "mate"))
        self.assertTrue(builds._matches_text(catalog["condition"]["description"],
                        card("Charlotte Linlin"), {"mate": 4}, catalog, "mate"))
        self.assertEqual(list(builds._roles(catalog["trigger"])), [])
        self.assertEqual(list(builds._roles(card("test", description="主阶段 · 击倒 至多 1 名对方人物 [费用≤4]")))[0][1], 4)
        self.assertFalse(builds._matches_text("登场 · 给至多 1 名己方人物 [(mate)]", leader,
                                               {"mate": 1}, catalog, "mate"))
        self.assertFalse(builds._matches_text("二选一（然后领袖 [(mate)] 时，击倒 至多 1 名对方人物 [费用≤8] / 抽卡）",
                                              leader, {"mate": 4}, catalog, "mate"))

    def test_observed_exposure_uses_opposing_seat(self):
        weights = {"a": .4, "b": .6}
        prepared = builds.prepare(Fixture(), self.decks, weights)
        lane = {"decks": [dict(id="a", vs={}),
                          dict(id="b", vs={"a": dict(cards=[dict(id="vanilla", played=7, games=5)])})]}
        products = builds.observations(prepared, lane, weights)
        rec = products["a"]["opponents"]["b"][0]
        self.assertIn("共 7 次", rec["against"])
        self.assertNotIn("targets", rec)
        self.assertEqual(products, builds.observations(prepared, lane, weights))
        self.assertIn("1.40 次", products["a"]["alternatives"][0]["against"])

    def test_leader_weights_share_mass_across_builds(self):
        with TemporaryDirectory() as tmp:
            file = Path(tmp) / "weights.json"
            decks = dict(self.decks, c=dict(leader="x"))
            self.assertEqual(builds.read_weights(file, decks), {"a": .25, "b": .25, "c": .5})
            for value in ({"captain": -1}, {"unknown": 1}, {"captain": 0}, {"captain": True}):
                file.write_text(json.dumps(value))
                with self.assertRaises(ValueError):
                    builds.read_weights(file, decks)
            file.write_text(json.dumps({"x": 1}))
            self.assertEqual(builds.read_weights(file, decks), {"a": 0., "b": 0., "c": 1.})

    def test_usage_is_weighted_by_opponent_instead_of_training_volume(self):
        def match(n, used):
            return dict(cards=[dict(id="one", available=n, used=used)])
        stat = dict(id="one", note="")
        lane = {"decks": [dict(id="a", name="A", cards=[stat], vs={"b": match(100, 0), "c": match(5, 5)}),
                           dict(id="b", name="B", cards=[], vs={}), dict(id="c", name="C", cards=[], vs={})]}
        builds.contextualize(lane, {"a": .5, "b": .1, "c": .4})
        self.assertEqual(stat["weighted_usage"], 80)
        self.assertEqual(stat["environment_coverage"], .5)
        self.assertIn("对C", stat["note"])
        self.assertIn("对B", stat["note"])


if __name__ == "__main__":
    unittest.main()
