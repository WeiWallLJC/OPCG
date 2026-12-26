"""Zero-life attack checks are paired policy diagnostics, never play rules."""
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np

from learner import regression as reg
from learner.revisit import verdict
from learner.summary import _quality


def scene():
    view = dict(phase="main", other=dict(life=0, leader=dict(uid=7, power=5000)))
    def attack(source, target=7, power=5000):
        return dict(kind="attack", source=source, target=target, amount=power)
    return SimpleNamespace(view=view, moves=[
        dict(kind="end"), attack(1), attack(1), attack(2, power=4000),
        attack(3, target=8), attack(4, power=10000), dict(kind="play")])


def item(seed, **flags):
    return None, None, {"seed":seed}, 0, 1, flags


class PressureRegression(unittest.TestCase):
    def test_visible_attackers_only_even_if_policy_prefers_setup(self):
        p = scene()
        before = np.array([.02, .08, .08, .01, .01, .18, .62])
        after = np.array([.12, .08, .08, .01, .01, .02, .68])
        flags = reg._pressure_flags(p, before, after, 6, 6)
        self.assertEqual(flags["multiPass"], (False, False))
        np.testing.assert_allclose(flags["multiShare"], (.10, .60))
        # No measurable ratio when all mass belongs to other options.
        other = np.array([0.,0.,0.,0.,0.,0.,1.])
        self.assertNotIn("multiShare", reg._pressure_flags(p, other, after, 6, 6))
        p.view["other"]["life"] = 1
        self.assertEqual(reg._pressure_flags(p, before, after, 6, 6), {})
        p.view["other"]["life"] = 0
        p.view["choiceFacts"] = {"end":{"terminalOutcome":1}}
        self.assertEqual(reg._pressure_flags(p, before, after, 6, 6), {})
        p.view.pop("choiceFacts")
        # Duplicate payments, low power and an attack on a character cannot
        # turn a single source into several independent attacks on the leader.
        p.moves[5]["source"] = 1
        self.assertEqual(reg._pressure_flags(p, before, after, 6, 0),
                         {"singlePass":(False, True)})
        self.assertIsNone(reg._attack_offer(p.view, p.moves[1:]))
        self.assertIsNone(reg._attack_offer(p.view, [p.moves[i] for i in (0,3,4,6)]))

    def test_late_misses_count_once_per_deal_and_order_is_irrelevant(self):
        first = item(1, multiPass=(False, False), multiShare=(.04, .03))
        late = item(1, multiPass=(False, True), multiShare=(.03, .7))
        early = item(2, multiPass=(True, False), multiShare=(.8, .1))
        items = [first, late, late, early]
        check = reg._summarize(items, 2, True)
        self.assertEqual(check, reg._summarize(reversed(items), 2, True))
        self.assertTrue(check["passed"])
        direct = check["groups"]["multiPass"]
        self.assertEqual((direct["n"], direct["parent"], direct["candidate"]), (2, 1, 1))
        share = check["groups"]["multiShare"]
        self.assertAlmostEqual(share["parent"], .42)
        self.assertAlmostEqual(share["candidate"], .4)

    def test_release_requires_both_size_and_paired_evidence(self):
        def check(pairs):
            return reg._summarize([item(i, multiShare=pair) for i,pair in enumerate(pairs)],
                                  len(pairs), True)
        self.assertTrue(check([(.01,.90)]*4)["passed"])
        self.assertTrue(check([(.01,.02)]*20)["passed"])
        self.assertTrue(check([(.01,.9)]*10+[(.2,.1)]*10)["passed"])
        self.assertTrue(check([(.9,.01)]*20)["passed"])
        self.assertTrue(check([(.1,.1)]*20)["passed"])
        failed = check([(.02,.1)]*20)
        self.assertFalse(failed["checks"]["multiShare"])
        self.assertFalse(verdict(dict(promote=True), failed)["promote"])
        for key in ("singlePass", "multiPass"):
            bad = reg._summarize([item(i, **{key:(False,True)}) for i in range(8)], 8, True)
            self.assertFalse(bad["checks"][key])

    def test_extra_windows_cannot_reuse_hidden_or_scored_inputs(self):
        cfg = SimpleNamespace(seed=1)
        plan = reg._plan(cfg.seed, 1, 1, True)
        spec = plan[0][1]
        p = scene()
        p.view.update(actor=0, seat=0, revision=0, actions=p.moves)
        valid = dict(seed=spec["seed"], first=spec["first"], revision=0,
                     view=p.view, history=[], task="lethal")
        setup = dict(cards=[])
        fake = SimpleNamespace(unfiltered=lambda _: SimpleNamespace(position=()))
        with patch.object(reg, "materialize", return_value=(plan, ["path"])) as cache, \
             patch.object(reg.Point, "make", return_value=fake), \
             patch.object(reg, "fingerprint", return_value=b"\x01"), \
             patch.object(reg, "read_windows", side_effect=[
                 [{**valid,"task":"main"}], [valid], [], [{**valid,"score":{}}],
                 [], [{**valid,"history":[{"audience":1}]}]]):
            def read():
                return list(reg._points(".", cfg, [setup], 1, True))
            self.assertEqual(len(read()), 1)
            self.assertEqual([c.kwargs["op"] for c in cache.call_args_list],
                             ["basicsWindows", "drillWindows"])
            self.assertNotEqual(cache.call_args_list[0].args[1], cache.call_args_list[1].args[1])
            self.assertFalse(spec["score"])
            for _ in range(2):
                with self.assertRaisesRegex(ValueError, "分区"):
                    read()

    def test_historical_summary_does_not_invent_a_pass(self):
        check = reg._summarize([item(i, multiShare=(.02,.1)) for i in range(20)], 20, True)
        data = dict(counts={}, config=dict(recheck_worlds=6), regression=check)
        text = "\n".join(_quality(data))
        self.assertIn("2.0% | 10.0% | 退步", text)
        self.assertIn("20 副更倾向收手", text)
        for key in reg.PRESSURE:
            del check["groups"][key]
        historical = "\n".join(_quality(data))
        self.assertIn("没有单独统计", historical)
        self.assertNotIn("20 副更倾向收手", historical)


if __name__ == "__main__":
    unittest.main()
