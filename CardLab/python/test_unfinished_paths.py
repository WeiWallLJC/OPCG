"""Regressions for selecting a continuation when the step budget runs out."""
from itertools import product
from types import SimpleNamespace
import unittest

from learner.turnpaths import compare, pair_bounds, paired


def results(pattern):
    return [SimpleNamespace(won=int(x == "W"), lost=int(x == "L"), cursor=None)
            for x in pattern]


class UnfinishedPaths(unittest.TestCase):
    def test_two_resolved_wins_cannot_hide_six_possible_losses(self):
        base, trial = results("LWWWLWWW"), results("W???W???")
        self.assertEqual(paired(trial,base), (2,0))
        self.assertEqual(pair_bounds(trial,base), (2,0,6))
        self.assertEqual(compare([base,trial]), 0)

    def test_each_deal_can_reverse_at_most_once(self):
        self.assertEqual(pair_bounds(results("??L?W"),results("?W?L?")), (0,0,3))
        self.assertEqual(pair_bounds(results("WWLL"),results("LWLW")), (1,1,0))
        with self.assertRaises(ValueError):
            compare([results("WWLL"),results("WWW")])

    def test_risk_on_one_half_and_pooled_ratio_both_matter(self):
        self.assertEqual(compare([results("LLLWLLLL"),results("WLL?WWWW")]), 0)
        self.assertEqual(compare([results("LLL??"*2),results("WWWLL"*2)]), 0)
        # A cutoff against an already losing baseline cannot undo a gain.
        self.assertEqual(compare([results("LLLL"*2),results("W???"*2)]), 1)
        # Even an adverse completion leaves a 2-to-1 gain in both halves.
        self.assertEqual(compare([results("LLW"*2),results("WW?"*2)]), 1)

    def test_rank_by_guaranteed_advantage(self):
        rows = [results(s) for s in ("LLLWLLLW", "WWW?WWL?", "WWLWWWLW")]
        self.assertEqual(compare(rows), 2)
        rows[0][0].cursor = SimpleNamespace(done=False,valid=True)
        self.assertEqual(compare(rows), 0)

    def test_four_deal_decisions_agree_with_all_terminal_completions(self):
        # For two deals per half a successful completed half must have
        # at least one gain and no loss. Check both unknown seats jointly.
        def success(pattern):
            base, trial = pattern[:4], pattern[4:]
            return all(sum(trial[i:i+2]) > sum(base[i:i+2]) for i in (0,2))

        variants = {"?": (0,1), "W": (1,), "L": (0,)}
        rows = {s:results(s) for s in product(variants, repeat=4)}
        for base, trial in product(rows, repeat=2):
            completions = product(*(variants[x] for x in base+trial))
            self.assertEqual(compare([rows[base],rows[trial]]),
                             int(all(map(success,completions))), (base,trial))


if __name__ == "__main__":
    unittest.main()
