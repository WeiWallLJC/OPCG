"""Actor visibility, action order and routing for the turn planning module."""
from copy import deepcopy
import unittest

import numpy as np
import torch

from cardlab import Client
from learner.features import encode
from learner.model import Network, _batch, infer
from learner.turn_head import compact


class TurnHeadTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        threads = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)
        with Client() as client:
            game = client.new("turn", 121, sample="st01")
            cls.base = client.observe("turn", game["actor"])

    def setUp(self):
        torch.manual_seed(772)
        self.network = Network(width=16, layers=1)
        self.network.enable_tactics()
        self.offense, self.guard = deepcopy(self.base), deepcopy(self.base)
        for v in (self.offense, self.guard):
            me, other = v["me"], v["other"]
            me.update(life=1, activeDon=0)
            other.update(life=2, activeDon=3)
            for seat, side in enumerate((me, other)):
                side["board"] = [dict(side["leader"], uid=seat+3, id="ST01-003", power=6000)]
            if v is self.offense:
                v.update(phase="main", turnOwner=me["seat"], actions=[
                    dict(kind="attack", source=u["uid"], amount=u["power"], target=other["leader"]["uid"])
                    for u in (me["leader"], *me["board"])] + [dict(kind="end")])
            else:
                other["leader"]["rested"] = True
                v.update(phase="counter", turnOwner=other["seat"],
                         battle=dict(attacker=other["leader"]["uid"], target=me["leader"]["uid"],
                                     attackPower=5000, defensePower=5000),
                         actions=[dict(kind="resolve"),
                                  dict(kind="counter", hand=1, amount=1000, target=me["leader"]["uid"])])

    def _enable(self):
        head = self.network.enable_turn()
        with torch.no_grad():
            head.delta[-1].weight.normal_()
        return head

    def _changes(self, *positions):
        data, sizes = _batch(positions, torch.device("cpu"))
        si, sf, ai, af, _, owner, *_ = data
        return self.network.turn_head(si, sf, ai, af, owner).split(sizes)

    def test_exact_parent_and_reload(self):
        positions = [encode(self.offense), encode(self.guard), encode(self.base)]
        parent = self.network.state_dict()
        before = infer(self.network, positions)
        self.network.enable_turn()
        for (p, value), (q, other) in zip(before, infer(self.network, positions)):
            np.testing.assert_array_equal(p, q)
            self.assertEqual(value, other)
        head = self._enable()
        for scores in self._changes(*positions[:2]):
            self.assertGreater(scores.std().item(), 0.)
        loaded = Network(width=16, layers=1)
        loaded.load_state_dict(self.network.state_dict())
        self.assertIsNotNone(loaded.tactics)
        self.assertTrue(torch.equal(loaded.turn_head.delta[-1].weight, head.delta[-1].weight))
        for (p, value), (q, other) in zip(infer(self.network, positions), infer(loaded, positions)):
            np.testing.assert_array_equal(p, q)
            self.assertEqual(value, other)
        loaded.load_state_dict(parent)
        self.assertIsNone(loaded.turn_head)
        self.assertIsNotNone(loaded.tactics)

    def test_compaction_and_permutation(self):
        self._enable()
        for view in (self.offense, self.guard):
            full = encode(view)
            short = compact(full)
            self.assertLess(len(short[0]), len(full[0]))
            flipped = (*short[:2], short[2][::-1], short[3][::-1])
            a, b, c = self._changes(full, short, flipped)
            torch.testing.assert_close(a, b)
            torch.testing.assert_close(b, c.flip(0))
            torch.testing.assert_close(a, self._changes(short)[0])

    def test_restricted_windows(self):
        self._enable()
        active, inactive = [self.offense, self.guard], [self.base]
        for view, side in ((self.offense, "other"), (self.guard, "me")):
            zero = deepcopy(view)
            zero[side]["life"] = 0
            inactive.append(zero)
        only = deepcopy(self.offense)
        del only["actions"][1]
        inactive.extend((only, dict(only, actions=[*only["actions"], only["actions"][0]])))
        active.append(dict(only, me=dict(only["me"], activeDon=1)))
        no_leader = deepcopy(self.offense)
        for move in no_leader["actions"][:2]:
            move["target"] = no_leader["other"]["board"][0]["uid"]
        inactive.append(no_leader)
        for prop in ("rested", "noAttack", "noRest", "fresh"):
            v = deepcopy(self.guard)
            v["other"]["board"][0][prop] = True
            inactive.append(v)
        rush = deepcopy(v)
        rush["other"]["board"][0]["keywords"] = "rush"
        active.append(rush)
        block = deepcopy(self.guard)
        host = block["me"]["board"][0]
        host["keywords"] = "blocker"
        block.update(phase="block", actions=[dict(kind="pass"),
                                            dict(kind="block", source=host["uid"], target=host["uid"])])
        active.append(block)
        battle = self.guard["battle"]
        inactive.extend((dict(self.guard, battle=dict(battle, defensePower=6000)),
                         dict(self.guard, battle=dict(battle, target=host["uid"])),
                         dict(block, actions=block["actions"][:1])))
        for delta in self._changes(*map(encode, active)):
            self.assertGreater(delta.abs().sum().item(), 0.)
        for delta in self._changes(*map(encode, inactive)):
            self.assertTrue(torch.equal(delta, torch.zeros_like(delta)))

    def test_future_threat_and_private_inputs(self):
        self._enable()
        stronger = deepcopy(self.guard)
        stronger["other"]["board"][0]["power"] += 5000
        extra = deepcopy(self.guard)
        extra["other"]["activeDon"] += 5
        hand = deepcopy(self.guard)
        hand["me"]["handCounters"][0] += 1000
        rows = self._changes(*map(encode, (self.guard, stronger, extra, hand)))
        for alternative in rows[1:]:
            change = rows[0].softmax(0) - alternative.softmax(0)
            self.assertGreater(change.abs().max().item(), 1e-7)
        scored = dict(self.guard, seed=55, score={"wins":[0, 10]}, level=3)
        for x, y in zip(compact(encode(self.guard)), compact(encode(scored))):
            np.testing.assert_array_equal(x, y)
        with self.assertRaises(ValueError):
            encode(dict(self.guard, other=dict(self.guard["other"], hand=["ST01-003"])))

    def test_both_readouts_learn_from_frozen_observations(self):
        head = self.network.enable_turn()
        optimizer = torch.optim.AdamW(head.parameters(), lr=.005)
        # Identical legal responses, same current strike. Only the next
        # attacker's power differs. The targets are arbitrary for this test.
        stronger = deepcopy(self.guard)
        stronger["other"]["board"][0]["power"] += 5000
        views = [compact(encode(v)) for v in (self.offense, self.guard, stronger)]
        np.testing.assert_array_equal(views[1][3], views[2][3])
        for _ in range(64):
            a, b, c = self._changes(*views)
            loss = -a.log_softmax(0)[0] - b.log_softmax(0)[1] - c.log_softmax(0)[0]
            optimizer.zero_grad(set_to_none=True)
            loss.backward()
            optimizer.step()
        p, q, r = self._changes(*views)
        self.assertGreater(min(p.softmax(0)[0], q.softmax(0)[1], r.softmax(0)[0]).item(), .8)
        self.assertTrue(all(w.grad is None for w in self.network.tactics.parameters()))


if __name__ == "__main__":
    unittest.main()
