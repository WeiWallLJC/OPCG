"""A public deck prior, including deviations and multi-zone copies."""
from collections import Counter
from copy import deepcopy
import unittest

from cardlab import Client
from deckstore import DeckStore, PRESETS
from learner.belief import observe, rival_deck


def actor_view(leader="OP14-001", **zones):
    rival = dict(seat=1, leader={"id":leader}, life=4, handCount=5,
                 deckCount=41, board=[], trash=[], knownLife=[])
    rival.update(zones)
    return dict(seat=0, actor=0, me=dict(seat=0), other=rival, events=[])


class BeliefTests(unittest.TestCase):
    def test_all_popular_priors_and_no_shared_mutable_cards(self):
        store = DeckStore()
        for key in PRESETS:
            deck = store.load(key)
            v = actor_view(deck["leader"])
            first = rival_deck(v)
            self.assertEqual(first, sorted(deck["cards"]))
            first.clear()
            self.assertEqual(len(rival_deck(v)), 50)
            # This includes the lists with more than four copies of a card.
            v["other"].update(handCount=0, deckCount=0, life=0, trash=deck["cards"])
            self.assertEqual(rival_deck(v), sorted(deck["cards"]))

    def test_independent_of_actual_hidden_list(self):
        with Client() as c:
            def spec(key):
                row = DeckStore().load(key)
                return {"leader":row["leader"], "cards":row["cards"]}
            left, right = spec("meta-op09-081"), spec("meta-op14-001")
            results = []
            for i in range(2):
                if i:
                    right["cards"][right["cards"].index("OP14-019")] = "OP01-025"
                setup = c.request("deckSetup", left=left, right=right)
                c.new("t", 101, first=0, setup=setup)
                v = c.request("decision", game="t", compact=True)
                c.drop("t")
                results.append((v, rival_deck(v)))
            self.assertEqual(results[0], results[1])
            v, cards = results[1]
            self.assertNotIn("OP01-025", cards)
            v["other"]["shownHand"] = ["OP01-025"]
            guess = rival_deck(v)
            self.assertEqual(guess.count("OP01-025"), 1)
            self.assertTrue(c.request("deckCheck", deck=dict(leader="OP14-001", cards=guess))["valid"])

    def test_no_private_input_or_non_actor(self):
        class Guard(dict):
            def __getitem__(self, key):
                if key in ("startingDeck","cards","hand","knownBottom","search",
                           "deck","seed","privateState","viewed"):
                    raise AssertionError("Read hidden field: " + key)
                return super().__getitem__(key)
            def get(self, key, default=None):
                return self[key] if key in self else default

        v = Guard(actor_view(viewedPublic=False))
        v["other"] = Guard(v["other"], hand=[], startingDeck={}, knownBottom=[],
                           search=[], deck=[], viewed="OP01-025")
        v.update(seed=55, cards={}, privateState={})
        rival_only = [dict(type="show", seat=1, card="OP01-025", audience=-1)]
        my_events = [dict(type="show", seat=1, card="OP01-025", audience=1),
                     dict(type="show", seat=0, card="OP01-025", audience=-1),
                     dict(type="privateDraw", seat=1, card="OP01-025")]
        self.assertEqual(rival_deck(v,(my_events,rival_only)),rival_deck(actor_view()))
        for change in ({"seat":-1}, {"actor":1}, {"audience":"judge"}, {"audience":"public"}):
            self.assertIsNone(rival_deck({**v, **change}))
        self.assertIsNone(rival_deck(actor_view("OP00-000")))

    def test_lower_bound_across_zones_and_repeated_events(self):
        # Distinct positions are additive; references to the same position are not.
        a,b,c = "OP01-025", "ST01-011", "OP09-118"
        v = actor_view(board=[{"id":a}], shownHand=[a], trash=[a],
                       knownTop=[a], publicTop=a, stage={"id":b},
                       knownLife=[dict(position=1,id=b),dict(position=2,id=b)],
                       viewedPublic=True, viewed=b, deckCount=35)
        v["me"]["inspectedLife"] = dict(seat=1,id=b)
        v["pending"] = [dict(seat=1,id=b),dict(seat=1,id="OP14-001")]
        v["events"] = [dict(type="enter", seat=1, card=a),dict(type="showLife", seat=1, card=b)]
        old = deepcopy(v)
        prior = rival_deck(actor_view())
        seen = Counter(rival_deck(v, v["events"]))
        self.assertEqual(v, old)
        self.assertEqual((seen[a], seen[b],seen.total()), (4,4,50))
        self.assertEqual(sum((seen - Counter(prior)).values()), 8)
        v = actor_view(trash=[c,c])
        self.assertEqual(rival_deck(v).count(c), 2)
        events = [dict(type=x,seat=1,card=a,audience=-1) for x in
                  ("show", "enter", "returned", "show", "discard")]
        self.assertEqual(rival_deck(actor_view(),events).count(a), 1)
        self.assertEqual(rival_deck(actor_view(trash=[a]),events).count(a), 1)
        self.assertEqual(rival_deck(actor_view(),(events,[])),rival_deck(actor_view(),events))

    def test_inconsistent_views_abstain(self):
        a,b = "OP01-025", "ST01-011"
        for v in (actor_view(knownTop=[a],publicTop=b), actor_view(trash=[a]*51),
                  actor_view(knownLife=[dict(position=1,id=a),dict(position=1,id=b)]),
                  actor_view(life=0,knownLife=[dict(position=1,id=b)]),
                  actor_view(shownHand=[a]*2,handCount=1)):
            self.assertIsNone(rival_deck(v))

    def test_memory_retains_evidence_after_reshuffle_and_rejects_other_seat(self):
        known = Counter()
        a,b = "OP01-025", "ST01-011"
        v = actor_view(shownHand=[a,a])
        # Observer sees a public event during the opponent's turn.
        v["actor"] = 1
        self.assertTrue(observe(v,known=known))
        self.assertTrue(observe(actor_view(board=[{"id":a}],trash=[a]),known=known))
        self.assertTrue(observe(actor_view(trash=[a,a,a]),known=known))
        self.assertEqual(known, {a:3})
        fresh = actor_view()
        self.assertEqual(rival_deck(fresh,known=known).count(a),3)
        self.assertNotIn(a,rival_deck(fresh))
        # Same leader on both sides still cannot mix observer knowledge.
        other = actor_view(shownHand=[b])
        other.update(seat=1, actor=1)
        other["me"]["seat"],other["other"]["seat"] = 1,0
        self.assertFalse(observe(other,known=known))
        self.assertIsNone(rival_deck(other,known=known))
        self.assertFalse(observe(actor_view(trash=[b]*50),known=known))
        self.assertFalse(observe(actor_view("OP09-081"),known=known))
        self.assertEqual(known,{a:3})
        self.assertEqual(rival_deck(other,known=Counter()).count(b),1)


if __name__=="__main__":
    unittest.main()
