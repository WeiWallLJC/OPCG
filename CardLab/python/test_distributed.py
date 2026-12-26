"""Parallel review has to be the same experiment as one local simulator."""
from collections import deque
from concurrent.futures import Future, ProcessPoolExecutor
from functools import partial
import pickle
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

import numpy as np
import torch

from cardlab import Client
from learner.arena import Budget, Episode, play
from learner.continuations import Probe
from learner.distributed import independent_blocks, finish, dispatch
from learner.features import _card_id, _tag
from learner.metatrace import MetaTrace
from learner.model import Network, infer
from learner.workers import workers
from train import DEFAULT_DECKS, deck_identity, evaluate, retire_stale_offers, schedule


class Distributed(unittest.TestCase):
    def _simulate_pool(self, durations, reviews, *, native=False):
        # A two-worker FIFO with a deterministic clock. Review groups have
        # fixed service time and are named by their remaining step count.
        now = 0.
        available = [0., 0.]
        submitted = []

        def wait_one(pending, return_when):
            nonlocal now
            now = min(f.end for f in pending)
            done = {f for f in pending if f.end == now}
            return done, set(pending) - done

        def submit(run, kind, *args):
            future = Future()
            if kind == "deal":
                game = args[1]
                cost = durations[game.seed]
                game.final = dict(winner=0, revision=20)
                groups = []
                for length in reviews.get(game.seed, []):
                    probe = SimpleNamespace(point=SimpleNamespace(view={"revision": 20 - length}))
                    groups.append([[(probe, (0, 1), [3, 4], None, None)]])
                value = game, MetaTrace(), {}, game.seed, groups
            else:
                cost = 3
                _, seed, block, *_ = args
                probe, *_ = block[0][0]
                length = 20 - probe.point.view["revision"]
                submitted.append((now, length))
                value = Episode(seed, 0, final=dict(winner=0), estimates=[(length,)])
                value.revoked_estimates = set()
            slot = available.index(min(available))
            future.end = available[slot] = max(now, available[slot]) + cost
            future.set_result((cost, value))
            return future

        jobs = [(None, [Episode(i, 0) for i in range(len(durations))], {}, None, Budget(matched=True), False)]
        pool = Mock(spec=ProcessPoolExecutor) if native else SimpleNamespace()
        pool.submit = submit
        with patch("learner.distributed.wait", wait_one), patch("learner.distributed.perf_counter", lambda: now):
            games, stats = dispatch(pool, 2, None, jobs)
        self.assertEqual([g.seed for g in games], list(range(len(durations))))
        return games, stats, submitted

    def test_measures_empty_slots_before_and_after_last_game(self):
        # At t=2 the first game ends without reviews. At t=5 the second ends
        # with a single review, which finishes at t=8.
        _, stats, _ = self._simulate_pool([2, 5], {1: [12]})
        self.assertEqual(stats["seconds"], 8)
        self.assertEqual(stats["occupancy"], 10/16)
        self.assertEqual(stats["deal_worker_seconds"], 7)
        self.assertEqual(stats["review_worker_seconds"], 3)
        self.assertEqual(stats["longest_deal_seconds"], 5)
        self.assertEqual(stats["longest_review_seconds"], 3)
        self.assertEqual(stats["idle_before_last_deal_worker_seconds"], 3)
        self.assertEqual(stats["idle_after_last_deal_worker_seconds"], 3)
        self.assertEqual(stats["queue_and_ipc_task_seconds"], 0)

    def test_prefetch_only_stages_fixed_order_jobs(self):
        durations = [1, 1, 1, 1, 1, 3]
        reviews = {0: [5, 2, 1, 3, 4], 5: [6]}
        _, direct, _ = self._simulate_pool(durations, reviews)
        games, stats, sent = self._simulate_pool(durations, reviews, native=True)
        self.assertEqual(direct["prefetched_tasks"], 0)
        self.assertEqual(stats["peak_tasks_ahead"], 2)
        self.assertGreater(stats["prefetched_tasks"], 2)
        self.assertGreater(stats["queue_and_ipc_task_seconds"], 0)
        for key in ("seconds", "worker_seconds", "idle_before_last_deal_worker_seconds",
                    "idle_after_last_deal_worker_seconds"):
            self.assertEqual(direct[key], stats[key])
        # Until the late game finishes at t=5 only one slot is free. Its
        # heavy review must precede all remaining short reviews.
        self.assertEqual(sent[:2], [(3, 5), (5, 6)])
        self.assertEqual([length for _, length in sent], [5, 6, 4, 3, 2, 1])
        self.assertEqual(games[0].estimates, [(n,) for n in reviews[0]])

    def test_only_old_unpayable_offers_retire_in_all_buffers(self):
        def card(cid, kind, alternate=False):
            plan = dict(steps=[dict(op="payDon", count=3)])
            if alternate:
                plan["alternative"] = [dict(op="draw")]
            return dict(id=cid, kind=kind, abilities=[dict(when="main", plan=plan)])
        setup = {"cards":[card("OP01-001", "leader"), card("OP01-002", "character", True),
                          card("OP01-003", "event")]}
        def row(cid, ready, fee=0):
            state = np.zeros((1,64), np.float32)
            state[0,14] = ready/10
            actions = np.zeros((2,12), np.int32)
            actions[1,:2] = _tag("action","activate"), _card_id(cid)
            costs = np.zeros((2,64), np.float32)
            costs[1,0] = fee/10
            ids = np.array([[_tag("zone","context"),0,_tag("phase","main")]])
            return (ids,state,actions,costs), np.array([.1,.9]), -1.
        stale = [row("OP01-001", 2), row("OP01-001", 3, 1)]
        valid = [row("OP01-001", 3), row("OP01-002", 0), row("OP01-003", 0)]
        memory = deque(stale+valid)
        bank = deque((r,(0,1,.3)) for r in memory)
        trials = bank.copy()
        self.assertEqual(retire_stale_offers([setup],memory,bank,trials),
                         {"memory":2,"bank":2,"trials":2})
        self.assertEqual(list(map(id,memory)), list(map(id,valid)))
        self.assertEqual([id(r) for r,_ in bank],list(map(id,valid)))
        self.assertEqual(len(trials),3)
        self.assertFalse(any(retire_stale_offers([setup],memory,bank,trials).values()))

    def test_swap_pairs_share_one_queue(self):
        def complete(jobs):
            for _, games, *_ in jobs:
                for g in games:
                    g.final = {"winner":0}
                yield games
        args = SimpleNamespace(workers=2, parent="frozen", plan_per_seat=0)
        with patch("train.schedule", wraps=schedule) as submit:
            report = evaluate(complete, ["deck"]*7, {}, {}, 758, 0, 7, args)
        self.assertEqual(submit.call_count, 1)
        self.assertEqual(report["split"], 7)
        self.assertEqual([m["pair"] for m in report["matchups"]],list(range(7)))

    def test_linked_questions_stay_together_across_processes(self):
        a, b, c, d = [Probe(None, np.array([.3, .7]), 0, i) for i in range(4)]
        chunks = [[(None, p, (0, 1), [31, 32])] for p in [d, c, b, a]]
        blocks = list(independent_blocks(chunks, {id(c): b, id(b): a}, {}))
        self.assertEqual(list(map(len, blocks)), [1, 3])
        sent = pickle.loads(pickle.dumps(blocks[1]))
        self.assertIs(sent[0][0][3], sent[1][0][0])
        self.assertIs(sent[1][0][3], sent[2][0][0])
        with self.assertRaises(RuntimeError):
            list(independent_blocks(chunks[:2], {id(c): b}, {}))

    def test_merge_preserves_original_metadata_and_withdrawal(self):
        game = Episode(123, 0, final=dict(winner=0))
        game.foresight = [dict(revision=7, detail="original")]
        game.estimates = [(0, 8), (4, 6)]
        change = Episode(123, 0, final=dict(winner=0))
        change.revoked_estimates = {4}
        change.estimates = [(6, 9)]
        change.foresight = [dict(revision=7, verified="confirmed")]
        meta = MetaTrace()
        meta.changes[7] = 0
        result = finish(game, meta, [change])
        self.assertEqual(result.estimates, [(0, 8), (6, 9)])
        self.assertEqual(result.foresight[0], dict(revision=7, detail="original", verified="confirmed"))
        self.assertEqual(result.meta_sides[0]["plan_checked"], 1)

    def test_replay_matches_serial_and_preserves_order(self):
        self.addCleanup(torch.set_num_threads, torch.get_num_threads())
        torch.set_num_threads(1)
        with torch.random.fork_rng(devices=[]):
            torch.manual_seed(661)
            net = Network()
        budget = Budget(.03, 2, matched=True, recheck_worlds=3)
        with Client(timeout=90) as client:
            setups, _, _ = deck_identity(client, DEFAULT_DECKS.split(",")[0])
            expected, = play(client, setups[0], [Episode(521, 1)], partial(infer, net),
                             budget=budget, save_first=True)
        with workers(2) as execute:
            jobs = [(0, [Episode(521, 1), Episode(522, 0), Episode(523, 1)])]
            actual, other, staged = schedule(execute, setups, jobs, net.state_dict(), None, budget, True)
            self.assertGreaterEqual(execute.last_batch["blocks"], 2)
            self.assertGreater(execute.last_batch["prefetched_tasks"], 0)
            self.assertLessEqual(execute.last_batch["peak_tasks_ahead"], 2)
        self.assertEqual((actual.seed, other.seed, staged.seed), (521, 522, 523))
        self.assertIsNone(other.log)
        self.assertIsNone(staged.log)
        for attr in ("counts","preferences","recoveries","signals","estimates","meta_sides",
                     "meta_cards","depth","final","log","foresight"):
            self.assertEqual(getattr(expected, attr), getattr(actual, attr), attr)
        self.assertEqual([info for _, _, info in expected.examples],
                         [info for _, _, info in actual.examples])
        self.assertEqual(len(actual.samples), actual.counts["decisions"])


if __name__ == "__main__":
    unittest.main()
