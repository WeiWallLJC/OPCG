"""A planner can prefer the raw network winner over a combined group."""
import unittest
from dataclasses import replace
from unittest.mock import patch

import numpy as np

from cardlab import BatchError, Client, EngineError
from learner import continuations as cont
from learner.arena import Episode, Budget
from learner.search import Point, advance_history
from learner.selection import preferred


class RetestIdentity(unittest.TestCase):
    def setUp(self):
        client = self.enterContext(Client())
        leaders = [dict(kind="leader", id=k, life=4, power=5000, colors=["Red"])
                   for k in ("AA", "BB")]
        unit = dict(kind="character", id="UNIT", cost=1, power=2000, counter=1000,
                    copyLimit=50, colors=["Red"])
        client.new("root", 5, setup=dict(cards=[*leaders, unit], decks=[
            dict(leader=l["id"], cards=["UNIT"]*50) for l in leaders]))
        catalog = {x["id"]:x for x in client.replay("root")["setup"]["cards"]}
        history = ([], [])
        probes = []
        for n in range(5):
            v = client.request("decision", game="root", compact=True)
            p = Point.make("root", v, history, catalog)
            if n < 2:
                i = 0
            else:
                i = next(j for j,m in enumerate(p.moves) if m["kind"]=="end")
                copies = p.position.copy_groups[0]
                prior = np.zeros(len(p.moves))
                prior[i] = .41
                prior[list(copies)] = .59 / len(copies)
                self.assertEqual(prior.argmax(), i)
                self.assertIn(preferred(prior, p.position), copies)
                # Earliest root is tested third, after rewinding two other
                # revisions of the same game. The planner proposes 'end'.
                probes.append(cont.Probe(p, prior, i, n-2, challenge=i if n==2 else copies[0]))
            history = advance_history(history, v)
            client.batch([p.step(i)])
        self.client, self.catalog, self.probes = client, catalog, probes
        self.ep = Episode(15, 0, final=client.status("root"))

    def compare(self):
        budget = Budget(rate=1., matched=True, simulations=4, recheck_worlds=6)
        with patch.object(cont, "finish", side_effect=lambda c,games,*a,**kw:
                          dict.fromkeys(games, (0,30,8))):
            cont.compare(self.client, self.catalog, None, [self.ep], [self.probes], ["root"], budget)

    def test_three_revisions_one_pin_per_probe(self):
        with patch.object(self.client, "batch", wraps=self.client.batch) as batches:
            self.compare()
        screen = batches.call_args_list[0].args[0]
        pins = [r["to"] for r in screen if r["op"] == "fork"]
        self.assertEqual(len(pins), 3)
        self.assertEqual(len(set(pins)), 3)
        actions = [r["key"].split(":")[0] for r in screen if r["op"] == "act"]
        self.assertEqual(actions[-4:], ["end", "play"] * 2)
        self.assertTrue(all(a != b for a,b in zip(actions[::2], actions[1::2])))
        self.assertGreaterEqual(self.ep.counts["plan_checked"], 1)
        self.assertEqual(self.ep.preferences, [])

    def test_reversed_proposal_keeps_learning_and_report_directions_separate(self):
        original = self.probes[0]
        for field in ("challenge", "question"):
            probe = cont.Probe(original.point, original.prior, original.played, 0,
                               **{field:original.played})
            probe = replace(probe, point=replace(probe.point, game="pin"))
            pair = (probe.played, getattr(probe, field))
            self.assertEqual(pair[1], preferred(probe.prior, probe.point.position))
            self.assertNotEqual(*pair)
            seat = probe.point.view["actor"]
            ep = Episode(1, 0)
            ep.foresight.append({"revision":probe.point.view["revision"]})
            wins = [(seat,30,8),(1-seat,30,8)]
            for first in (True,False):
                results = (wins if first else wins[::-1])*8
                check = cont.assess(results[:4],results[4:],seat,1)
                cont._record(ep,probe,pair,results,check)
                self.assertEqual(ep.preferences[-1], (0,*pair,1. if first else -1.))
                if field == "challenge":
                    detail = ep.foresight[0]
                    self.assertEqual(detail["verified"], "confirmed" if first else "reversed")
                    self.assertEqual(detail["testedWins"], [0,8] if first else [8,0])
                else:
                    self.assertEqual(ep.counts["tree_question_supported"],1)
                    self.assertEqual(ep.counts["tree_question_rejected"],int(not first))
            ep.estimates = [(0,*pair,.5,"paired"), (1,*pair,.5,"paired")]
            ep.revoked_estimates = set()
            check = cont.assess(wins*2,wins[::-1]*6,seat,1)
            cont._record(ep,probe,pair,wins*2 + wins[::-1]*6,check)
            self.assertEqual(ep.revoked_estimates, {0})
            self.assertEqual([item[0] for item in ep.estimates], [1])

    def test_no_disagreement_and_malformed_arms_cannot_rewind_a_game(self):
        q = self.probes[0]
        prior = np.zeros_like(q.prior)
        prior[q.played] = 1.
        same = cont.Probe(q.point, prior, q.played, 0, q.played, q.played)
        self.assertIsNone(same.challenge)
        self.assertIsNone(same.question)
        chunk = [(self.ep,self.probes[1],(0,1),[11]), (self.ep,same,(0,0),[19])]
        cursors = {"root":5}
        with self.assertRaisesRegex(ValueError,"同一操作"):
            cont._run(self.client,chunk,self.catalog,None,cursors)
        self.assertEqual(cursors,{"root":5})
        self.assertEqual(self.client.status("root")["revision"],5)

    def test_partial_batch_failure_releases_all_pins_and_lines(self):
        run = self.client.batch
        handles = []
        def reject(requests):
            if not handles:
                handles.extend(r["to"] for r in requests if "to" in r)
                next(r for r in requests if r["op"]=="act")["key"] = "invalid"
            return run(requests)
        with patch.object(self.client, "batch", side_effect=reject):
            with self.assertRaises(BatchError):
                self.compare()
        self.assertEqual(len(handles), 15)
        for name in handles:
            with self.assertRaises(EngineError) as caught:
                self.client.status(name)
            self.assertEqual(caught.exception.code, "gameNotFound")
        self.assertEqual(self.client.status("root")["revision"], 2)
