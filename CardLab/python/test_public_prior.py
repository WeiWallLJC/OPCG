"""Exercise the no-list prior against the standard card engine."""
from collections import Counter
import unittest
from unittest.mock import patch

from cardlab import Client
from deckstore import DeckStore, PRESETS
from learner.public_prior import fallback


def actor(leader="OP17-020", **zones):
    other = dict(seat=1, leader={"id": leader}, handCount=5, deckCount=41, life=4)
    other.update(zones)
    return dict(seat=0, actor=0, me=dict(seat=0), other=other, events=[])


class PublicPriorTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.client = Client()
        cls.addClassCleanup(cls.client.close)

    def test_legal_multicolor_restricted_and_no_aliasing(self):
        for leader in ("OP17-020", "OP01-002", "P-117", "OP12-001", "ST37-001"):
            with self.subTest(leader=leader):
                v = actor(leader)
                cards = fallback(self.client, v)
                self.assertEqual(len(cards), 50)
                self.assertEqual(cards, sorted(cards))
                result = self.client.request("deckCheck", deck=dict(leader=leader, cards=cards))
                self.assertTrue(result["valid"], result)
                cards.clear()
                self.assertEqual(len(fallback(self.client, v)), 50)

    def test_visible_copies_only_and_seat_memory(self):
        class Guard(dict):
            def __getitem__(self, key):
                if key in {"startingDeck", "hand", "search", "knownBottom", "viewed",
                           "cards", "setup", "seed", "privateState"}:
                    raise AssertionError("Private field " + key)
                return super().__getitem__(key)

            def get(self, key, default=None):
                return self[key] if key in self else default

        v = Guard(actor(trash=["EB01-012"], shownHand=["EB01-012"], viewedPublic=False))
        v["other"] = Guard(v["other"], hand=[], startingDeck={}, viewed="OP01-025")
        v.update(seed=7, cards={}, privateState={})
        known = Counter()
        history = [dict(type="show", seat=1, card="EB01-013", audience=-1),
                   dict(type="show", seat=1, card="OP01-025", audience=1)]
        result = fallback(self.client, v, history, known)
        self.assertEqual(known, {"EB01-012": 2, "EB01-013": 1})
        self.assertLessEqual(known, Counter(result))
        self.assertEqual(fallback(self.client, actor(), (), known), result)
        self.assertIsNone(fallback(self.client, actor("OP01-002"), (), known))
        self.assertNotIn("OP01-025", result)

    def test_abstain_and_never_read_user_decks(self):
        for v in (actor("OP14-001"), actor("OP00-000"), actor("OP01-025"),
                  actor(trash=["OP01-025"]), actor(trash=["unknown"]),
                  actor(trash=["EB01-012"] * 5), actor(trash=["EB01-012"] * 51),
                  dict(actor(), actor=1), dict(actor(), audience="judge")):
            self.assertIsNone(fallback(self.client, v))
        load = DeckStore.load
        def presets_only(store, key):
            self.assertIn(key, PRESETS)
            return load(store, key)
        # An independent wrapper ensures a cold cache. Allow public operations only.
        engine = self.client
        class Public:
            def request(self, op, **kwargs):
                if op not in ("cardCatalog", "deckCheck"):
                    raise AssertionError(op)
                return engine.request(op, **kwargs)
            def batch(self, rows):
                return [self.request(**row) for row in rows]
        with patch.object(DeckStore, "load", presets_only):
            self.assertEqual(len(fallback(Public(), actor())), 50)

    def test_real_sampled_fork_does_not_depend_on_hidden_list(self):
        c = self.client
        public = fallback(c, actor())
        left = DeckStore().load("meta-op14-001")
        changed = public.copy()
        changed[0] = "EB01-012"
        for cards in (public, changed):
            setup = c.request("deckSetup", left=dict(leader=left["leader"], cards=left["cards"]),
                              right=dict(leader="OP17-020", cards=cards))
            c.new("root", 912, 0, setup)
            view = c.request("decision", game="root", compact=True)
            hypothesis = fallback(c, view, (), Counter())
            self.assertEqual(hypothesis, public)
            c.request("sampledFork", game="root", to="world", seed=124, seat=view["actor"],
                      revision=view["revision"], rivalDeck=hypothesis)
            self.assertEqual(c.request("decision", game="world", compact=True), view)
            c.drop("world")
            c.drop("root")


if __name__ == "__main__":
    unittest.main()
