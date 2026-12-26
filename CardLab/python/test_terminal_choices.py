"""Public, final action outcomes and the historical red Law / Teach example."""
import unittest
from copy import deepcopy
from unittest.mock import Mock

import numpy as np
import torch

from cardlab import Client
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.basics_replay import run_review
from learner.continuations import finish
from learner.model import Network
from learner.opponent import Opponent
from learner.search import Point, Tree, alternatives, policy_moves
from learner.selection import Selector


def roger_example(client, name):
    """Deliberately take five hits. These lead-in decisions are NOT self-play."""
    setup = DeckStore().setup(client, "meta-op14-001", "meta-op09-081")
    client.new(name, 18, first=1, setup=setup)

    def perform(kind, card=None):
        v = client.request("decision", game=name, compact=True)
        move = next(a for a in v["actions"] if a["kind"] == kind and
                    (card is None or v["me"]["hand"][a["hand"]] == card)
                    and (kind != "attack" or (a["source"] == v["me"]["leader"]["uid"]
                         and a["target"] == v["other"]["leader"]["uid"])))
        client.step(name, v["actor"], v["revision"], move["key"])

    for action in ("keep", "keep", "end", "end"):
        perform(action)
    for hit in range(5):
        for action in ("attack", "pass", "resolve", "take"):
            perform(action)
        if hit < 4:
            perform("end")
            perform("end")
    perform("play", "OP09-093")
    perform("end")
    perform("play", "OP09-118")
    perform("attack")
    return client.observe(name, 1)


class TerminalChoiceTests(unittest.TestCase):
    def test_general_priority_no_card_lookup(self):
        moves = [{"key": k} for k in "ABCDE"]
        view = {"me": {}, "other": {}, "actions": moves}
        self.assertEqual(policy_moves(view), (moves, None))
        view["choiceFacts"] = {k: {"terminalOutcome": -1} for k in "AC"}
        self.assertEqual(policy_moves(view)[1], (1, 3, 4))
        view["choiceFacts"].update({k: {"terminalOutcome": 1} for k in "DE"})
        self.assertEqual(policy_moves(view)[1], (3, 4))
        view["choiceFacts"] = {k: {"terminalOutcome": -1} for k in "ABCDE"}
        self.assertEqual(policy_moves(view), (moves, None))
        view["choiceFacts"]["A"]["terminalOutcome"] = True
        with self.assertRaises(ValueError):
            policy_moves(view)

    def test_legal_history_and_live_ai_at_the_same_decision(self):
        self.addCleanup(torch.set_num_threads, torch.get_num_threads())
        torch.set_num_threads(1)
        with Client() as c:
            view = roger_example(c, "law")
            before = deepcopy(view)
            self.assertEqual((view["turn"], view["me"]["life"], view["other"]["life"]), (12,5,0))
            self.assertEqual((view["battle"]["attackPower"], view["battle"]["defensePower"]), (5000,5000))
            moves = alternatives(view)
            self.assertEqual([m["kind"] for m in moves], ["pass","block"])
            self.assertEqual(view["choiceFacts"][moves[1]["key"]],
                             {"terminalOutcome": -1, "terminalReason": "blockWin"})
            p = Point.make("law", view, ([],[]), view["cards"])
            self.assertEqual(p.policy_indices, (0,))
            self.assertEqual([m["kind"] for m in p.moves], ["pass"])
            self.assertEqual(len(p.position[2]), 1)
            rng = np.random.default_rng(77)
            tree = Tree.start(p, np.ones(1), 0., rng)
            for _ in range(16):
                self.assertEqual(p.moves[tree.root.select(rng, True)]["kind"], "pass")
            model = Network(width=16, layers=1)
            ai = Opponent.__new__(Opponent)
            ai.model_id, ai.net, ai.games = "testing", model, 0
            ai._selector, ai._history = Selector(), []
            move, info = ai.choose(view)
            self.assertEqual((move["kind"],info["selection"]), ("pass","terminal-rule"))
            self.assertEqual(before, view)
            c.fork("law", "manual")
            c.step("manual", 1, view["revision"], moves[1]["key"])
            self.assertEqual(c.status("manual")["reason"], "blockWin")
            # Humans may still block. Replaying a previously recorded mistake
            # must keep the original action index, even when today's AI never picks it.
            row = run_review(c, c.replay("manual"), {"now":model})[-1]
            self.assertEqual((row["chosen"],row["kinds"]), (1, ["pass","block"]))
            self.assertEqual(row["probabilities"]["now"], [1.,0.])
            c.step("law", 1, view["revision"], move["key"])
            for kind in ("resolve","take"):
                v = c.observe("law", 1)
                action = next(a for a in v["actions"] if a["kind"] == kind)
                c.step("law", 1, v["revision"], action["key"])
            live = c.observe("law", 1)
            self.assertEqual((live["me"]["life"], live["other"]["life"], live["winner"]), (4,0,-1))

    def test_sampling_and_paired_models_cannot_restore_the_block(self):
        # Isolate one decision: the mock terminal reply only ends the test.
        # Both counterfactual outcomes are settled by the engine in the test above.
        with Client() as c:
            v = roger_example(c, "audit")
        setup = {"cards": list(v["cards"].values())}
        final = dict(actor=-1, winner=1, reason="damage", revision=v["revision"]+1,
                     phase="finished", turn=v["turn"])
        predict = Mock(side_effect=AssertionError("forced choice must not query the model"))
        for seat in (None, 0, 1):
            client = Mock()
            client.batch.side_effect = [[{}], [v], [final], [{}]]
            client.observe.return_value = {**v, **final}
            g = Episode(18,1,candidate=seat)
            g.rng = Mock()
            play(client,setup,[g],predict,reference=None if seat is None else predict,
                 budget=Budget(rate=0,matched=True,greedy=seat is not None))
            step, = client.batch.call_args_list[2].args[0]
            self.assertEqual(step["key"], v["actions"][0]["key"])
            self.assertEqual(g.counts["terminal_forced"], 1)
            self.assertFalse(g.samples or g.preferences)
            g.rng.choice.assert_not_called()
        # The policy continuing a sampled branch only receives the surviving move.
        client = Mock()
        client.batch.return_value = [final]
        finish(client, {"fork": (v, ([], []))}, v["cards"], predict)
        predict.assert_not_called()
        self.assertEqual(client.batch.call_args.args[0][0]["key"], v["actions"][0]["key"])


if __name__ == "__main__":
    unittest.main()
