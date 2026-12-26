"""Independent rollout comparisons use a frozen actor and paired hidden deals."""
from copy import deepcopy
import json
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

import torch

from cardlab import Client
from learner.model import Network
from learner.search import Point
from transfer_rollouts import _summary, run_pairs


class TransferRollouts(TestCase):
    def test_paired_votes_use_acting_seat_and_do_not_mix_timing_with_wins(self):
        now,later,loss = (1,121,9),(1,142,10),(0,122,9)
        results = [now,loss,loss,later]
        row = _summary(results,1,9)
        self.assertEqual(row["votes"],[1,1])
        self.assertEqual(row["immediate_votes"],[1,0])
        self.assertEqual((row["delta"],row["direction"],row["signal"]),(0,0,"none"))
        row = _summary(results+[loss,later],1,9)
        self.assertEqual((row["delta"],row["direction"],row["signal"]),(-1,-1,"terminal"))
        self.assertEqual(_summary(results+[loss,later],0,9)["direction"],1)
        row = _summary([now,later,loss,loss,now,now],1,9)
        self.assertEqual((row["direction"],row["signal"]),(1,"immediate"))
        self.assertEqual(row["wins"],[2,2])
        self.assertEqual(row["immediate"],[2,1])
        self.assertEqual(row["losses"],[1,1])
        self.assertEqual(json.loads(json.dumps(row,allow_nan=False)),row)

    def test_never_charge_an_unfinished_world_as_a_loss(self):
        win,loss,cut = (0,15,7),(1,20,8),(-1,16,7)
        row = _summary([win,loss,cut,loss,win,cut],0,7)
        self.assertEqual((row["worlds"],row["paired"],row["unfinished"]),(3,1,2))
        self.assertEqual((row["wins"],row["losses"]),([1,0],[0,1]))
        self.assertEqual(row["direction"],0)
        with self.assertRaises(ValueError):
            _summary([win],0,7)
        with self.assertRaises(ValueError):
            _summary([win,(3,16,7)],0,7)

    def test_only_distinct_legal_actions_seeds_and_uncalibrated_judge(self):
        point = Point("a",dict(seat=0,actor=0,turn=7,revision=14),([],[]),
                      [{},{},{}],SimpleNamespace(copy_groups=((0,2),)))
        with patch("transfer_rollouts._run") as simulate:
            for pair,seeds in [((0,2),[1]),((0,0),[1]),((0,-1),[1]),((0,3),[1]),
                               ((0,1),[]),((0,1),[1,1]),((0,1),[True]),((0,1),[2**31])]:
                with self.assertRaises(ValueError):
                    run_pairs(None,point,pair,seeds,{},object())
            with self.assertRaises(ValueError):
                run_pairs(None,point,(0,1),[1],{},SimpleNamespace(calibration=object()))
            simulate.assert_not_called()
            simulate.return_value = [(0,15,7)]
            with self.assertRaisesRegex(RuntimeError,"缺失"):
                run_pairs(None,point,(0,1),[1],{},object())

    def test_real_nested_fork_reversed_order_and_frozen_source(self):
        self.addCleanup(torch.set_num_threads,torch.get_num_threads())
        self.addCleanup(torch.set_rng_state,torch.get_rng_state())
        torch.set_num_threads(1)
        torch.manual_seed(54)
        net = Network(16,1)
        original = deepcopy(net.state_dict())
        with Client(timeout=60) as client:
            client.new("source",8,sample="st01")
            catalog = {c["id"]:c for c in client.replay("source")["setup"]["cards"]}
            client.request("sampledFork",game="source",to="variant",revision=0,
                           seat=0,seed=9831,assumeDecks="open")
            view = client.request("decision",game="variant",compact=True)
            point = Point.make("variant",view,([],[]),catalog)
            first = run_pairs(client,point,(0,1),[7,18],catalog,net)
            second = run_pairs(client,point,(1,0),[7,18],catalog,net)
            self.assertEqual(first["paired"],2)
            self.assertEqual(first["unfinished"],0)
            for name in ("wins","losses","immediate","votes","immediate_votes"):
                self.assertEqual(first[name],second[name][::-1])
            self.assertEqual(view,client.request("decision",game="variant",compact=True))
            self.assertTrue(net.training)
            torch.testing.assert_close(original,net.state_dict(),rtol=0,atol=0)
