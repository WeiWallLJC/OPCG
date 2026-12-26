"""Card comprehension and gameplay learning have separate inputs and labels."""
from copy import deepcopy
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np
import torch

from learner import rule_course as course
from learner.consequences import Position
from learner.effect_tokens import rule_key
from learner.features import _tag, STATE_DIM, ACTION_DIM, TOKEN_FIELDS
from learner.model import Network, infer, update
from learner.printed_rules import LABELS
from learner.rule_features import FIELDS, visible_rules
from learner.rule_model import RuleReader


def observation(n=4,cost=8):
    # Two actions with identical base inputs. All differences are confined
    # to the new rule channel. No outcome or preference is supplied here.
    steps = [dict(op="draw",count=2),dict(op="deploy",where=dict(maxCost=cost)),
             dict(op="sendBottom",aim="self",maxMatchingBoard=n)]
    card = dict(id="P-111",abilities=[dict(when="played",op="sequence",plan=dict(steps=steps))])
    other = dict(id="P-112",abilities=[dict(when="played",op="draw")])
    enc = SimpleNamespace(cards={card["id"]:card,other["id"]:other,"opponent-secret":{}},
        s_ids=[0,0],moves=[dict(key="a"),dict(key="b")],
        rule_entities=[(0,card["id"],"hand",None),(1,other["id"],"board",42)],
        rule_roles=[(card["id"],None,None),(other["id"],None,None)])
    obs = dict(ruleFacts={"a":dict(selfBottom=False,targets=1,eligibleTargets=[42],
                                   deployable=1,eligibleHand=[0])})
    return obs,enc


def position(n=4,cost=8):
    si = np.zeros((2,TOKEN_FIELDS),np.int32)
    si[:,0] = [_tag("zone","hand"),_tag("zone","board")]
    s = np.zeros((2,STATE_DIM),np.float32)
    s[:,0] = [1,-1]
    p = Position((si,s,np.zeros_like(si),np.zeros((2,ACTION_DIM),np.float32)))
    p.rules = visible_rules(*observation(n,cost))
    return p


class RuleReaderTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(119)

    def test_late_numeric_threshold_and_target_ceiling_reach_the_network(self):
        a,b,c = position(),position(n=3),position(cost=7)
        model = RuleReader()
        lesson = course._lesson([a,b,c])
        _,_,_,role = model(*lesson[:2])
        for i,p in enumerate([b,c],1):
            np.testing.assert_array_equal(a.rules.cards[0][0],p.rules.cards[0][0])
            self.assertFalse(torch.equal(role[0],role[2*i]))
        self.assertEqual(a.rules.printed[0,LABELS.index("本卡回牌库底")],1)
        self.assertEqual(a.rules.printed[0,LABELS.index("从手牌登场")],1)

    def test_no_answer_or_card_id_reaches_blind_predictions(self):
        p = position()
        q = deepcopy(p)
        q.rules.facts.fill(1)
        q.rules.printed.fill(0)
        q.rules = q.rules._replace(links=q.rules.links[:0])
        q[0][:,1:] = 123
        q[2][:,1:] = 321
        model = RuleReader()
        a,b = course._lesson([p]),course._lesson([q])
        self.assertFalse(a[1].printed.any() or a[1].facts.any() or len(a[1].links))
        self.assertEqual(int(a[-1].sum()),2)
        self.assertFalse(torch.equal(a[2],b[2]))
        for x,y in zip(course._predictions(model,a),course._predictions(model,b)):
            torch.testing.assert_close(x,y,rtol=0,atol=0)

    def test_false_is_known_and_view_cannot_link_invisible_cards(self):
        obs,enc = observation()
        r = visible_rules(obs,enc)
        self.assertEqual(len(r.cards),2)
        j = FIELDS.index("selfBottom")
        self.assertEqual(r.facts[:,j].tolist(),[0.,0.])
        self.assertEqual(r.facts[:,j+len(FIELDS)].tolist(),[1.,0.])
        self.assertEqual(r.subset([1,0]).links.tolist(),[[1,0,0],[1,1,1]])
        for key in ("eligibleHand","eligibleTargets"):
            invalid = deepcopy(obs)
            invalid["ruleFacts"]["a"][key] = [123]
            with self.assertRaises(ValueError):
                visible_rules(invalid,enc)

    def test_initial_actions_neutral_then_learn_only_from_training(self):
        model = Network(16,1)
        p = position()
        base = tuple(p)
        initial = infer(model,[p])[0]
        model.requires_grad_(False)
        adapter = model.enable_rules()
        before = deepcopy(adapter.reader.state_dict())
        new = infer(model,[p])[0]
        np.testing.assert_array_equal(initial[0],new[0])
        self.assertEqual(initial[1],new[1])
        start = deepcopy(adapter.state_dict())
        # From identical weights, either synthetic preference is learnable.
        for choice in (0,1):
            adapter.load_state_dict(start)
            opt = torch.optim.AdamW([x for x in adapter.parameters() if x.requires_grad],lr=.01)
            for _ in range(20):
                update(model,opt,[(p,[1-choice,choice],.2)])
            self.assertGreater(infer(model,[p])[0][0][choice],.65)
        for name,weight in adapter.reader.state_dict().items():
            self.assertTrue(torch.equal(weight,before[name]))
        old,latest = infer(model,[base,p])
        np.testing.assert_allclose(old[0],initial[0],atol=1e-6)
        restored = Network(16,1)
        restored.load_state_dict(model.state_dict(),strict=True)
        np.testing.assert_allclose(infer(restored,[p])[0][0],latest[0],atol=1e-6)

    def test_reprinted_definitions_cannot_cross_blind_split(self):
        _,enc = observation()
        a,b = list(enc.cards.values())[:2]
        cards = dict(a=a,b=b,c={**a,"id":"copy"},d={**b,"id":"copy2"})
        train,test = course._split(cards,[dict(cards=[a])],[dict(cards=[b])])
        self.assertEqual({rule_key(x) for x in train},{rule_key(a)})
        self.assertEqual({rule_key(x) for x in test},{rule_key(b)})
        data,_ = course._printed([{},a,{}])
        vectors = RuleReader().cards(data)[data.refs]
        self.assertFalse(vectors[[0,2]].any())
        self.assertTrue(vectors[1].any())

    def test_corrupt_cache_and_incomplete_reader_rebuild(self):
        fake = dict(report=dict(identity="current",schema=course.SCHEMA),reader={})
        with TemporaryDirectory() as folder, patch.object(course,"_identity",return_value="current"), \
                patch.object(course,"describe",return_value="ok"),patch.object(course,"_fit",return_value=fake) as fit:
            cache = Path(folder)/"reader.pt"
            cache.write_bytes(b"interrupted")
            course.prepare(folder)
            course.prepare(folder)
            self.assertEqual(fit.call_count,2)
