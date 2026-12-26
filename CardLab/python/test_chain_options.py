"""Known hand hypotheses, deferred fees, and fresh identities on each prompt."""
import unittest

from learner.turnpaths import Cursor, Route, chain_options, openings
from test_ability_paths import catalog, probe, unit
from test_turnpaths import prompt


def scene(hand=("bridge","other","event","ally")):
    cards = catalog()
    cards["bridge"] = unit("character",4,[dict(op="draw", count=2),
                                         dict(op="deploy", where=dict(maxCost=2))],
                           traits=["Fleet"])
    return probe(hand=hand).point, cards


def chain(payment=None):
    return Route(1, 1, "bridge", follow="other", payment=payment)


def next_effect(p, source=9, name="bridge", seat=0):
    p.view["pending"] = [dict(id=name, source=source, seat=seat)]
    p.view["me"]["board"] = [dict(id=name, uid=source)]
    prompt(p, ["other","event","ally"], "effect", [-1], source=source)


class Chains(unittest.TestCase):
    def test_double_routes_first_then_payment_variants_and_original_unchanged(self):
        p, cards = scene()
        options = openings(p,2,cards)
        original = options.copy()
        added = chain_options(p, options, cards)
        self.assertEqual(options, original)
        self.assertIn(Route(1,1,"bridge"), options)
        self.assertEqual(added[:3], [chain(), chain("event"), chain("ally")])
        self.assertIn(Route(1,1,"bridge",payment="other"), added)
        self.assertEqual(chain_options(p, options + added, cards), [])
        self.assertEqual(len(added), len(set(added)))

    def test_payment_uses_distinct_known_slots_and_cost_filters(self):
        for hand in (("bridge", "other"), ("bridge", "event"), ("other", "event")):
            p, cards = scene(hand)
            self.assertFalse(any(r.follow for r in chain_options(p,openings(p,2,cards),cards)))
        p, cards = scene(("other","bridge","bridge","other","event"))
        fees = cards["leader"]["abilities"][0]["plan"]["steps"][0]
        fees.update(count=2, where=dict(kind="character"))
        options = chain_options(p,openings(p,2,cards),cards)
        self.assertCountEqual([r for r in options if r.follow],
                              [chain(),chain("other"),chain("bridge")])
        p, cards = scene(("bridge","other","event"))
        cards["bridge"]["abilities"][0]["plan"]["steps"][-1]["where"] = {"maxCost":4}
        self.assertFalse(any(r.follow=="bridge" for r in chain_options(p,openings(p,2,cards),cards)))
        self.assertFalse(Cursor(chain("bridge"),p.view).valid)

    def test_root_play_cannot_reappear_as_second_deployment(self):
        p, cards = scene(("starter","bridge","other"))
        cards["starter"] = unit("character", 1, [dict(op="deploy",where=dict(anyTraits=["Fleet"]))])
        p.moves[1] = dict(kind="play", hand=0, cost=1)
        built = chain_options(p, openings(p,2,cards), cards)
        self.assertEqual(built, [Route(1,-1,"bridge","starter",follow="other")])
        cards["starter"]["abilities"][0]["plan"]["steps"].append(dict(op="lockHandDeploy"))
        self.assertEqual(chain_options(p, openings(p,2,cards), cards), [])

    def test_hand_cost_on_main_activation_keeps_the_existing_source(self):
        p,cards = scene()
        p.moves[1]["hand"] = 2
        opts = openings(p,2,cards)
        self.assertIn(Route(1,1,"bridge"), opts)
        variants = chain_options(p,opts,cards)
        self.assertIn(chain("ally"), variants)
        self.assertNotIn(chain("event"), variants)

    def test_remap_after_payment_then_draw_and_another_discard(self):
        p,_ = scene()
        plan = Cursor(chain("event"),p.view)
        prompt(p, ["bridge","ally","other","event"], "discardCost", [0,1,2,3])
        self.assertEqual(plan.choose(p.view,p.moves,[.1,.8,.1,0]),3)
        prompt(p, ["other","bridge","ally"], "deploy", [-1,0,1,2])
        self.assertEqual(plan.choose(p.view,p.moves,[.5,.25,0,.25]),2)
        self.assertFalse(plan.done)
        next_effect(p)
        self.assertIsNone(plan.choose(p.view,p.moves,[1.]))
        prompt(p, ["ally","other","new"],"discard",[0,1,2],source=9)
        self.assertEqual(plan.choose(p.view,p.moves,[.05,.90,.05]),0)
        prompt(p, ["new","other"],"deploy",[-1,0,1],source=9)
        self.assertEqual(plan.choose(p.view,p.moves,[.9,.1,0]),2)
        self.assertTrue(plan.valid and plan.done)

    def test_repeated_copy_and_multiple_payments_protect_both(self):
        p,_ = scene(("bridge","bridge","event","ally"))
        plan = Cursor(Route(1,1,"bridge",follow="bridge",payment="event"),p.view)
        prompt(p, p.view["me"]["hand"], "discardCost", [-1,-1])
        p.moves[0]["targets"] = [0,2]
        p.moves[1]["targets"] = [2,3]
        self.assertEqual(plan.choose(p.view,p.moves,[1.,0.]),1)
        prompt(p, ["bridge"], "deploy", [0])
        self.assertIsNone(plan.choose(p.view,p.moves,[1.]))
        self.assertFalse(plan.valid)

    def test_wrong_source_old_copy_or_changed_target_veto_the_plan(self):
        for change in ("different", "old", "other seat", "missing", "rebind", "gone"):
            p,_ = scene()
            p.view["me"]["board"] = [dict(id="bridge", uid=8)]
            plan = Cursor(chain(),p.view)
            prompt(p,["bridge","other","ally"],"deploy",[0])
            self.assertEqual(plan.choose(p.view,p.moves,[1.]),0)
            next_effect(p,8 if change=="old" else 9, "ally" if change=="different" else "bridge",
                        1 if change=="other seat" else 0)
            if change=="missing":
                p.view.pop("pending")
            if change in ("rebind","gone"):
                plan.choose(p.view,p.moves,[1.])
                source = 10 if change=="rebind" else 9
                next_effect(p,source)
                prompt(p, ["other" if change=="rebind" else "new"],"deploy",[0],source)
            self.assertIsNone(plan.choose(p.view,p.moves,[1.]))
            self.assertTrue(plan.done and not plan.valid)

    def test_payment_required_and_open_route_releases_draw_choice(self):
        p,_ = scene()
        for before_deploy in (False, True):
            plan = Cursor(chain("event"),p.view)
            prompt(p,["bridge","other","ally","event"],
                   "discardCost" if before_deploy else "deploy",[0,1,2])
            self.assertIsNone(plan.choose(p.view,p.moves,[.8,.1,.1]))
            self.assertFalse(plan.valid)
        plan = Cursor(Route(1,1,"bridge"),p.view)
        prompt(p, ["bridge","other"], "deploy", [0])
        self.assertEqual(plan.choose(p.view,p.moves,[1.]),0)
        self.assertTrue(plan.done and plan.valid)
        next_effect(p)
        prompt(p, ["other","new"], "deploy", [0,1], source=9)
        self.assertIsNone(plan.choose(p.view,p.moves,[.1,.9]))


if __name__ == "__main__":
    unittest.main()
