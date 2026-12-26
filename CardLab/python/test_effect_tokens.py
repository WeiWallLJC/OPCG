"""Printed rules remain observable before the first action is simulated."""
from copy import deepcopy
import unittest
from unittest.mock import patch

import numpy as np

from cardlab import Client
from deckstore import DeckStore, PRESETS
from learner import effect_tokens as rules
from learner.effect_tokens import effect_data, effect_tokens, rule_key, tag


def definition(*steps, **gate):
    plan = dict(steps=list(steps), **gate)
    return dict(id="example", abilities=[dict(when="played", op="sequence", plan=plan)])


class RuleTokens(unittest.TestCase):
    def test_same_card_edited_in_place_changes_numbers_and_keeps_semantic_tags(self):
        card = definition(dict(op="sendBottom", aim="enemyUnit"),
                          dict(op="sendBottom", aim="self", maxMatchingBoard=4,
                               boardFilter=dict(minCost=5)))
        before, ids, nums = effect_data(card)
        self.assertIs(effect_tokens(card)[0], ids)
        step = card["abilities"][0]["plan"]["steps"][1]
        step["maxMatchingBoard"] = 3
        after, changed_ids, changed = effect_data(card)
        self.assertNotEqual(before, after)
        np.testing.assert_array_equal(changed_ids, ids)
        rows = np.flatnonzero(ids[:, 1] == tag("field", "maxMatchingBoard"))
        self.assertEqual(len(rows), 1)
        row = rows.item()
        np.testing.assert_allclose(nums[row], [4,.4,1,0,1,2,0,1])
        np.testing.assert_allclose(changed[row], [3,.3,1,0,1,2,0,1])
        self.assertEqual(ids[row, 4], tag("aim", "self"))
        self.assertTrue(any(ids[:, 4] == tag("aim", "enemyUnit")))
        np.testing.assert_array_equal(nums[ids[:,1] == tag("field", "minCost"),0], [5])
        # A caller cannot poison the cache or mutate another observation.
        for table in (ids, nums):
            with self.assertRaises(ValueError):
                table.flags.writeable = True

    def test_both_abilities_filters_and_late_steps(self):
        card = definition(dict(op="draw",count=2),
                          dict(op="deploy",where=dict(kind="character",maxCost=8,
                                                      anyTraits=["Crew","Fleet"])),
                          dict(op="lockHandDeploy"))
        card["abilities"].append(dict(when="attack",op="silence",aim="enemyUnit"))
        ids, nums = effect_tokens(card)
        at = np.flatnonzero(ids[:,1] == tag("field","maxCost")).item()
        self.assertEqual(nums[at,0],8)
        self.assertEqual(list(nums[at,4:6]),[1,2])
        self.assertEqual(ids[at,3],tag("op","deploy"))
        self.assertEqual(ids[-1,2],tag("when","attack"))
        self.assertEqual(nums[-1,4],2)
        self.assertEqual(nums[ids[:,3]==tag("op","lockHandDeploy"),5].item(),3)
        traits = ids[:,1]==tag("field","anyTraits")
        np.testing.assert_array_equal(ids[traits,5],[tag("label","Crew"),tag("label","Fleet")])
        np.testing.assert_array_equal(nums[traits,6],[1,2])
        steps = card["abilities"][0]["plan"]["steps"]
        steps[1]["where"]["maxCost"] = 7
        self.assertEqual(effect_tokens(card)[1][at,0],7)
        steps[1],steps[2] = steps[2],steps[1]
        tags, values = effect_tokens(card)
        self.assertEqual(values[tags[:,3]==tag("op","lockHandDeploy"),5].item(),2)

    def test_plan_gate_and_alternative_are_distinct_from_step_conditions(self):
        step = dict(op="discardCost",count=1,pay=5,minDon=2)
        card = definition(step, minDon=7, alternative=[dict(step,minDon=4)])
        ids, nums = effect_tokens(card)
        condition = ids[:,1]==tag("field","minDon")
        self.assertEqual(len(set(ids[condition,0])),3)
        self.assertEqual(list(nums[condition,0]),[7,2,4])
        self.assertEqual(list(nums[condition,5]),[0,1,1])
        self.assertTrue(nums[condition,7].all())
        np.testing.assert_array_equal(nums[ids[:,1]==tag("field","pay"),0],[5,5])

    def test_identity_is_excluded_but_names_in_filters_are_explicit(self):
        card = definition(dict(op="revive",where=dict(names=["Unit A"])))
        baseline = rule_key(card)
        clone = dict(card,id="alternate",name="New",aliases=["Another"],description="unseen")
        self.assertEqual(rule_key(clone),baseline)
        self.assertEqual(rule_key(dict(reversed(list(card.items())))),baseline)
        changed = deepcopy(card)
        changed["abilities"][0]["plan"]["steps"][0]["where"]["names"][0] = "Unit B"
        self.assertNotEqual(rule_key(changed),baseline)

    def test_continuous_passive_keyword_and_open_vocabulary(self):
        v = dict(modifiers=dict(blockWin=True, whileRested=False),
                 passive=dict(absentOnOwnField=dict(names=["Unit A"]),delta=-4000),
                 keywords="rush, blocker", maxDeckCost=6)
        ids, nums = effect_tokens(v)
        np.testing.assert_allclose(nums[ids[:,1]==tag("field","delta"),:2],[[-4000,-.4]])
        self.assertEqual(nums[ids[:,1]==tag("field","whileRested"),3].item(),1)
        self.assertTrue(all(nums[:,4]==0))
        self.assertEqual(list(ids[ids[:,1]==tag("field","keywords"),5]),
                         [tag("label","rush"), tag("label","blocker")])
        changed = deepcopy(v)
        del changed["modifiers"]["whileRested"]
        self.assertNotEqual(rule_key(changed),rule_key(v))
        cards = definition(dict(op="futureOperation",futureCondition={"limit":4}))
        self.assertTrue(any(effect_tokens(cards)[0][:,1]==tag("field","limit")))
        self.assertEqual(effect_tokens(dict(keywords="none"))[0].shape,(0,rules.TOKEN_FIELDS))

    def test_market_cards_full_definitions_and_tags(self):
        decks = list(PRESETS)
        store, cards = DeckStore(), {}
        with Client(timeout=60) as client:
            for i in range(0,len(decks),2):
                setup = store.setup(client,decks[i],decks[(i+1)%len(decks)])
                cards.update((c["id"],c) for c in setup["cards"])
        seen = {}

        def record(domain, value):
            k = tag(domain,value)
            key = domain,value
            self.assertEqual(seen.setdefault(k,key),key)
            return k

        with patch.object(rules,"tag",record), patch.object(rules,"_cache",{}):
            for card in cards.values():
                ids, nums = effect_tokens(card)
                self.assertEqual(ids.shape,(len(nums),rules.TOKEN_FIELDS))
                self.assertEqual(nums.shape,(len(ids),rules.NUM_FIELDS))
                self.assertEqual((ids.dtype,nums.dtype),(np.int32,np.float32))
                self.assertTrue(np.isfinite(nums).all())
                self.assertTrue(((ids>=0)&(ids<rules.VOCAB)).all())
                for i,ab in enumerate(card.get("abilities",()),1):
                    rows = nums[:,4]==i
                    self.assertTrue(rows.any())
                    self.assertTrue((ids[rows,2]==tag("when",ab["when"])).all())
                    for branch in ("steps","alternative"):
                        for j,step in enumerate((ab.get("plan") or {}).get(branch,()),1):
                            matches = rows & (nums[:,5]==j) & (ids[:,3]==tag("op",step["op"]))
                            self.assertTrue(matches.any(), (card["id"],i,j,step))
