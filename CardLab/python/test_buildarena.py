"""Pairing, shuffle alignment and isolation of the builder's frozen-policy games."""
from copy import deepcopy
from random import Random
import unittest

from cardlab import Client, ROOT
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.buildarena import BuildArena, _align, _controller, _deck
from learner.opponent import latest_verified


def change(deck, *edits):
    variant = deepcopy(deck)
    for slot, cid in edits:
        variant["cards"][slot] = cid
    return variant


def decks():
    store = DeckStore()
    base = store.load("meta-op14-001")
    trial = change(base, (base["cards"].index("OP09-118"), "OP14-010"))
    return base, trial, {"rival": store.load("meta-op09-081")}


class BuildTests(unittest.TestCase):
    def test_partial_and_regrouped_replacements_preserve_maximum_shared_slots(self):
        rng = Random(189)
        base = ("L", tuple(str(i // 4) for i in range(50)))
        for count in range(1, 5):
            for _ in range(40):
                cards = list(base[1])
                for i in rng.sample(range(50), count):
                    cards[i] = "new"
                self.assertEqual(_align(base, ("L", cards)), ("L", tuple(cards)))
                rng.shuffle(cards)
                aligned = _align(base, ("L", cards))
                self.assertCountEqual(aligned[1], cards)
                self.assertEqual(sum(a != b for a, b in zip(base[1], aligned[1])), count)
        self.assertEqual(_align(base, ("L", base[1][::-1])), base)

    def test_screen_runs_one_control_per_row_and_restores_order_across_batches(self):
        base = dict(leader="L", cards=["a"] * 50, name="extra", private="ignored")
        trials = [change(base, (3, "b")), change(base, (2, "c"), (6, "c"))]
        opponents = {key: {**base, "leader": key} for key in ("x", "y")}
        plan = [("x" if i % 3 else "y", 31-i, i % 2) for i in range(15)]
        before = deepcopy((base, trials, opponents, plan))
        games = []

        def execute(jobs):
            for pack in jobs:
                self.assertLessEqual(len(pack), 32)
                games.extend(pack)
                yield [(left[1][3] == "b", seed + left[1].count("c"))
                       for left, right, seed, first in pack]

        arena = BuildArena("learn-005", workers=1)
        arena._execute = execute
        one, two = arena.screen(base, trials, opponents, plan)
        self.assertEqual((base, trials, opponents, plan), before)
        self.assertEqual(len(games), 3 * len(plan))
        for i, (key, seed, first) in enumerate(plan):
            self.assertEqual(games[3*i:3*i+3],
                             [(_deck(d), _deck(opponents[key]), seed, first) for d in [base, *trials]])
            self.assertEqual(one[i], dict(base=False, trial=True, base_turns=seed, trial_turns=seed))
            self.assertEqual(two[i], dict(base=False, trial=False, base_turns=seed, trial_turns=seed+2))
        self.assertEqual(arena.compare(base, trials[0], opponents, plan), one)
        self.assertEqual(arena.screen(base, trials, opponents, []), [[], []])
        self.assertEqual(arena.screen(base, [], opponents, plan), [])

    def test_rejects_unverified_models_and_invalid_plans(self):
        base, trial, opponents = decks()
        with self.assertRaises(ValueError):
            with BuildArena("turn-000-preview", workers=1):
                self.fail("preview accepted")
        arena = BuildArena("learn-005", workers=1)
        with self.assertRaises(RuntimeError):
            arena.compare(base, trial, opponents, [])
        arena._execute = lambda _: self.fail("invalid game launched")
        for plan in [[("missing", 12, 0)], [("rival", -1, 1)], [("rival", 77, 2)]]:
            with self.assertRaises(ValueError):
                arena.compare(base, trial, opponents, plan)
        for invalid in [{**trial, "leader": "other"}, {**trial, "cards": trial["cards"][:-1]}]:
            with self.assertRaises(ValueError):
                arena.compare(base, invalid, opponents, [("rival", 1, 0)])

    def test_same_seed_swaps_only_one_card_in_the_real_opening(self):
        base, trial, opponents = decks()
        rival = _deck(opponents["rival"])
        hands = []
        with Client() as client:
            for name, deck in (("before", _deck(base)), ("after", _align(_deck(base), _deck(trial)))):
                setup = client.request("deckSetup", left=dict(leader=deck[0], cards=deck[1]),
                                      right=dict(leader=rival[0], cards=rival[1]))
                client.new(name, 14, 0, setup)
                hands.append([client.observe(name, i)["me"]["hand"] for i in (0, 1)])
        self.assertEqual(hands[0][1], hands[1][1])
        self.assertEqual([(a, b) for a, b in zip(hands[0][0], hands[1][0]) if a != b],
                         [("OP09-118", "OP14-010")])

    def test_frozen_controller_matches_existing_greedy_evaluation(self):
        name = latest_verified(ROOT)
        if not name:
            self.skipTest("No verified local policy")
        import torch
        base, trial, opponents = decks()
        before = torch.get_rng_state()
        threads = torch.get_num_threads()
        with BuildArena(name, workers=1) as arena:
            same, edited = arena.screen(base, [base, trial], opponents, [("rival", 14, 0)])
        self.assertEqual(threads, torch.get_num_threads())
        self.assertTrue(torch.equal(before, torch.get_rng_state()))
        self.assertEqual(same[0]["base"], same[0]["trial"])
        self.assertEqual(same[0]["base_turns"], same[0]["trial_turns"])
        self.assertEqual(edited[0]["base"], same[0]["base"])
        with Client() as client, torch.random.fork_rng(devices=[]):
            self.addCleanup(torch.set_num_threads, threads)
            torch.set_num_threads(1)
            predict = _controller(name)
            setup = DeckStore().setup(client, "meta-op14-001", "meta-op09-081")
            game = Episode(14, 0, candidate=0)
            play(client, setup, [game], predict, reference=predict, budget=Budget(greedy=True))
        self.assertEqual(edited[0]["base"], game.final["winner"] == 0)
        self.assertEqual(edited[0]["base_turns"], game.final["turn"])
