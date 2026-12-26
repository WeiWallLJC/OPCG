import unittest

from learner.specialist_report import render


class SpecialistReportTests(unittest.TestCase):
    def setUp(self):
        self.report = dict(leader="OP09-042", parent="learn-007", run="specialist-op09-042-008",
                           status="training", games=16, target=50, wins=9, first=8, first_wins=4,
                           seconds=96, counts={}, by_rival={}, both_from=1)
        self.previous = "specialist-op09-042-007"
        self.continued = dict(self.report, start_model=self.previous, inherited_games=100,
                              inherited_updates=500, inherited_memory=1200,
                              inherited_bank=43, inherited_trials=343)

    @staticmethod
    def evaluation(wins, gained, lost):
        row = dict(pairs=20, before_wins=wins, after_wins=10, gained=gained, lost=lost)
        return dict(row, verdict="提升证据不足", by_rival={"OP17-039": row})

    def test_previous_ledger_only_does_not_claim_prior_weights(self):
        text = render(dict(self.report, ledger_source=self.previous,
                           evaluation=self.evaluation(9, 1, 0)), {})
        self.assertIn("从 `learn-007` 练到", text)
        self.assertIn(f"只沿用 `{self.previous}`", text)
        self.assertNotIn("累计专项训练", text)
        self.assertNotIn("本轮起点", text)

    def test_active_run_counts_old_games_only_in_lifetime_total(self):
        text = render(self.continued, {})
        self.assertIn("本轮 16/50 局", text)
        self.assertIn("累计专项训练 **116 局**", text)
        self.assertIn("1,200 个决策样本、43 条复验记录", text)
        self.assertIn("9/16", text)
        self.assertIn("独立检验尚未出结果", text)

    def test_gain_over_release_must_not_be_presented_as_gain_over_actual_start(self):
        text = render(dict(self.continued, status="complete", games=50,
                           evaluation=self.evaluation(5, 5, 0),
                           start_evaluation=self.evaluation(12, 1, 3)), {})
        self.assertIn(f"从 `{self.previous}` 练到", text)
        self.assertIn("本轮起点赢 12 局，训练后赢 10 局，净变化 -2 局", text)
        self.assertIn("正式版在同一批开局中赢 5 局", text)
        self.assertIn("| 对手 | 正式版 | 本轮起点 | 训练后 | 转胜 | 转负 |", text)
        values = "5/20（25.0%） | 12/20（60.0%） | 10/20（50.0%） | 1 | 3 |"
        self.assertIn(f"| 总计 | {values}", text)
        self.assertIn(f"| OP17-039 | {values}", text)
        self.assertNotIn("净变化 +5 局", text)
