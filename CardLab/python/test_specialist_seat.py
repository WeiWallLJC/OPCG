"""A fixed rival has real choices, but never supplies specialist labels."""
import unittest
from unittest.mock import patch

import numpy as np

from cardlab import Client
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.search import Point
from learner.sequences import edges


class SpecialistSeat(unittest.TestCase):
    def test_shared_model_keeps_both_seats_at_fixed_pairing(self):
        def predict(positions):
            return [(np.full(len(a), 1 / len(a)), 0.) for _, _, a, _ in positions]

        with Client() as client, patch("learner.continuations.compare") as compare:
            setup = DeckStore().setup(client, "meta-op09-042", "meta-op17-039")
            game, = play(client, setup, [Episode(42, 1)], predict, budget=Budget(matched=True))

        probes, = compare.call_args.args[4]
        self.assertEqual(len(probes), len(game.samples))
        self.assertEqual(len(probes), game.counts["decisions"])
        for seat, leader in enumerate(("OP09-042", "OP17-039")):
            mine = [q for q in probes if q.point.view["actor"] == seat]
            self.assertGreater(len(mine), 0)
            self.assertEqual(len(mine), game.counts[f"samples_seat_{seat}"])
            for q in mine:
                self.assertEqual(q.point.view["me"]["leader"]["id"], leader)
                self.assertEqual(game.samples[q.index][2], 1 if game.final["winner"] == seat else -1)

    def test_requires_frozen_reference(self):
        with self.assertRaises(ValueError):
            play(None, {}, [Episode(42, 0)], None,
                 budget=Budget(matched=True, learner_seat=0))

    def test_only_the_left_seat_teaches_and_rival_choices_break_sequences(self):
        choices = []
        make = Point.make

        def record(*args, **kwargs):
            p = make(*args, **kwargs)
            if len(p.moves) > 1:
                choices.append(p)
            return p

        # Fixed policies independent of local checkpoint files. Verify routing
        # against the referee's actual decision maker on every inference.
        def controller(seat):
            def predict(positions):
                self.assertEqual(choices[-1].view["actor"], seat)
                self.assertIs(choices[-1].position, positions[0])
                return [(np.full(len(moves), 1 / len(moves)), .25 if seat == 0 else -.25)
                        for _, _, moves, _ in positions]
            return predict

        learner, reference = controller(0), controller(1)
        with Client() as client, patch.object(Point, "make", side_effect=record), \
                patch("learner.continuations.compare") as compare:
            setup = DeckStore().setup(client, "meta-op09-042", "meta-op17-039")
            game, = play(client, setup, [Episode(42, 0)], learner,
                         reference=reference, budget=Budget(matched=True, learner_seat=0),
                         save_first=True)

        compare.assert_called_once()
        self.assertEqual(compare.call_args.args[2], (learner, reference))
        probes, = compare.call_args.args[4]
        # This seed includes a cancelled activation by the learner. It remains
        # in the replay but must not be a sample or count as a rival decision.
        retained = {id(q.point) for q in probes}
        skipped = [p for p in choices if p.view["actor"] == 0 and id(p) not in retained]
        self.assertEqual(len(skipped), game.counts["cancelled_samples"])
        self.assertEqual([game.log["steps"][p.view["revision"]]["key"].split(":")[0]
                          for p in skipped], ["activate", "decline"])
        choices = [p for p in choices if p.view["actor"] != 0 or id(p) in retained]
        mine = [p for p in choices if p.view["actor"] == 0]
        order = {id(p): i for i, p in enumerate(choices)}
        self.assertTrue(0 < len(mine) < len(choices))
        self.assertEqual({q.point.view["actor"] for q in probes}, {0})
        self.assertEqual(len(probes), len(mine))
        self.assertEqual(len(game.samples), len(mine))
        for i, (p, probe, sample) in enumerate(zip(mine, probes, game.samples, strict=True)):
            self.assertIs(probe.point, p)
            self.assertEqual(probe.index, i)
            self.assertEqual(probe.segment, order[id(p)] - i)
            self.assertIs(sample[0], p.position)
            self.assertEqual(sample[2], 1 if game.final["winner"] == 0 else -1)

        links = edges(probes, set())
        self.assertTrue(links)
        interrupted = 0
        for i, (a, b) in enumerate(zip(probes, probes[1:])):
            if order[id(b.point)] > order[id(a.point)] + 1:
                self.assertNotEqual(a.segment, b.segment)
                self.assertNotIn(i, links)
                if a.point.view["turn"] == b.point.view["turn"]:
                    interrupted += 1
        self.assertGreater(interrupted, 0, "The test must exercise a mid-turn rival choice")


if __name__ == "__main__":
    unittest.main()
