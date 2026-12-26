"""Guard the fast actor encoding path against stale or rounded inputs."""
from copy import deepcopy
import unittest
from unittest.mock import patch

import numpy as np

from learner import deck_odds, features


def observation():
    me = dict(seat=0, startingDeck={"B": 3, "C": 2, "A": 3}, hand=["A"], handCount=1,
              deckCount=5, life=1, board=[{"id": "B"}], trash=[], knownLife=[])
    return dict(me=me, seat=0, cards={cid: {"power": 5000} for cid in "ABC"})


class FastFeatures(unittest.TestCase):
    def test_matrix_matches_numpy_and_owns_fresh_storage(self):
        for layout, dtype, width, sample in (
                (features._IDS, np.int32, features.TOKEN_FIELDS, [0, 1, 16383]),
                (features._STATE, np.float32, features.STATE_DIM, [True, 1 / 7, -0., -1, .7]),
                (features._ACTION, np.float32, features.ACTION_DIM, [False, 1001 / 5000, -.2])):
            rows = [tuple((sample * width)[:width]), [0] * width]
            expected = np.asarray(rows, dtype=dtype)
            a = features._matrix(rows, layout, dtype)
            b = features._matrix(rows, layout, dtype)
            self.assertEqual(a.dtype, expected.dtype)
            self.assertEqual(a.shape, expected.shape)
            self.assertTrue(a.flags.c_contiguous)
            self.assertEqual(a.tobytes(), expected.tobytes())
            a[0, 0] = 9
            self.assertEqual(b.tobytes(), expected.tobytes())

    def setUp(self):
        features._stock_cache.clear()
        self.addCleanup(features._stock_cache.clear)

    def assert_stock(self, obs):
        expected = deck_odds.deck_odds(obs)
        _, numbers = features._visible_deck(obs)
        stock = numbers[:, features.STOCK]
        self.assertFalse(numbers.flags.writeable)
        if not expected:
            self.assertFalse(stock.any())
            return
        rows = []
        for cid in sorted(expected):
            d = expected[cid]
            rows.append([1, d.unknown/4, d.draw, d.top5, d.held/4, d.pool_size/50,
                         d.top/4, d.bottom/4, d.life/4, d.board/4, d.trash/4, d.viewed/4])
        self.assertEqual(stock.tobytes(), np.asarray(rows, np.float32).tobytes())

    def test_only_unchanged_draw_information_is_reused(self):
        obs = observation()
        with patch.object(deck_odds, "deck_odds", wraps=deck_odds.deck_odds) as odds:
            before = features._visible_deck(obs)[1]
            obs["me"]["activeDon"] = 7
            obs["me"]["board"][0]["rested"] = True
            obs["cards"]["A"]["power"] = 4000
            after = features._visible_deck(obs)[1]
            self.assertEqual(odds.call_count, 1)
            self.assertEqual(before[:, features.STOCK].tobytes(), after[:, features.STOCK].tobytes())
            self.assertNotEqual(before[0, 5], after[0, 5])
            obs["me"]["hand"][0] = "C"
            features._visible_deck(obs)
            self.assertEqual(odds.call_count, 2)
        self.assert_stock(obs)

    def test_zones_and_invalid_observations_cannot_borrow_valid_odds(self):
        original = observation()
        self.assert_stock(original)
        for fields in [
                dict(hand=["C"]), dict(handCount=2), dict(board=[{"id": "C"}]),
                dict(board=[], stage={"id": "C"}), dict(board=[], trash=["B"]),
                dict(board=[], viewed="B"), dict(knownTop=["C"]), dict(publicTop="B"),
                dict(knownBottom=["A"]), dict(search=["C", "A"]),
                dict(search=list("AABBC"), deckSearch=True),
                dict(knownLife=[{"position": 1, "id": "A"}]),
                dict(knownLife=[{"position": True, "id": "A"}]),
                dict(inspectedLife={"seat": 0, "id": "B"}),
                dict(inspectedLife={"seat": 1, "id": "B"}),
                dict(startingDeck={"A": 4, "B": 2, "C": 2}),
                dict(deckCount=5.), dict(life=True), dict(stage={"id": None}),
                dict(seat=1)]:
            with self.subTest(fields=fields):
                obs = deepcopy(original)
                obs["me"].update(fields)
                self.assert_stock(obs)
        self.assert_stock(dict(original, audience="judge"))
        self.assert_stock(dict(original, audience="public"))
        self.assert_stock(dict(original, seat=1))
        self.assert_stock(original)


if __name__ == "__main__":
    unittest.main()
