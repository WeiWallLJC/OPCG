"""Check the persisted run's opponent split and the deterministic restart boundary."""
import unittest
from collections import Counter
from types import SimpleNamespace

from train_specialist import groups, matchups


class SpecialistSchedule(unittest.TestCase):
    def test_five_hundred(self):
        practice, exam = matchups("OP09-042")
        left, training = zip(*(pair.split(":") for pair in practice.split(",")))
        check_left, testing = zip(*(pair.split(":") for pair in exam.split(",")))
        self.assertEqual(set(left + check_left), {"meta-op09-042"})
        self.assertEqual((len(training), len(testing), len(set(training + testing))), (20, 5, 25))
        config = SimpleNamespace(seed=261226042, until=500)

        def stream(start, end):
            return [(rival, g.first, g.seed) for rival, items in groups(start, end, len(training), config)
                    for g in items]

        rows = stream(0, 500)
        self.assertEqual(rows, stream(0, 16) + stream(16, 479) + stream(479, 500))
        self.assertEqual(Counter(r for r, _, _ in rows), Counter({r:25 for r in range(20)}))
        self.assertEqual(sum(f == 0 for _, f, _ in rows), 250)
        self.assertEqual(set(Counter((r, f) for r, f, _ in rows).values()), {12, 13})
        self.assertEqual(len({seed for _, _, seed in rows}), 500)


if __name__ == "__main__":
    unittest.main()
