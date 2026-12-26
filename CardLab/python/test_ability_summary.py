"""Player-facing training summaries, including partially upgraded checkpoints."""
import unittest

from learner.summary import markdown


def notes(counts, recheck=6):
    return markdown(dict(games=12, start=0, batch=12, target=12, seconds=1, config=dict(recheck_worlds=recheck),
                         pairings=[], counts=counts, examples=[], depth=0, parent="learn-001", pending=0))


class AbilitySummaryTests(unittest.TestCase):
    def test_legacy_counts_do_not_imply_coverage_or_acceptance(self):
        old = notes(dict(move_activate=9, compared_activate=5))
        self.assertIn("主动发动效果", old)
        self.assertNotIn("主阶段要不要先发动效果", old)
        self.assertIn("还没有主动效果对照", notes(dict(ability_reserved=0)))

    def test_first_move_not_win_rate_or_play_count(self):
        text = notes(dict(ability_compared=15, ability_accepted=5, ability_preferred=2,
                          ability_leader_compared=7, ability_leader_accepted=1,
                          ability_reserved=11, ability_extra=3, ability_repeats=6,
                          move_activate=59))
        self.assertIn("在 15 个局面中", text)
        self.assertIn("2 个支持先发动效果，3 个支持先做其他操作", text)
        self.assertIn("证据不足的有 10 个", text)
        self.assertIn("涉及领袖效果的 7 个局面中，采信了 1 个", text)
        self.assertIn("11 个局面来自优先抽查", text)
        self.assertIn("其中 3 个", text)
        self.assertIn("跳过了 6 次", text)
        self.assertIn("先做其他操作后仍可能发动效果", text)
        self.assertIn("独立换边对战", text)
        self.assertIn("| 主动发动效果 | 59 |", text)
        self.assertNotIn("胜率提高", text)

    def test_deployment_without_activated_ability(self):
        text = notes(dict(ability_reserved=0, deployment_reserved=3))
        self.assertIn("还没有主动效果对照", text)
        self.assertIn("3 个效果结算局面", text)
        self.assertNotIn("支持先发动", text)

    def test_incomplete_and_unverified_results_do_not_invent_a_direction(self):
        for counts, trials in ((dict(ability_compared=8), 6),
                               (dict(ability_compared=8, ability_accepted=0), 0)):
            text = notes(counts, trials)
            self.assertIn("没有可用的独立复测结果", text)
            self.assertNotIn("支持先发动", text)
        text = notes(dict(ability_compared=8, ability_accepted=0, ability_preferred=0))
        self.assertIn("证据不足的有 8 个", text)
        self.assertNotIn("支持先发动", text)


if __name__ == "__main__":
    unittest.main()
