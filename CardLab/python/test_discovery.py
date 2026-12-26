"""No game fixtures or model updates: exercise sampling and evidence in isolation."""
from collections import Counter, deque
from unittest import TestCase
from unittest.mock import patch

import numpy as np

from learner import continuations as cont, experience, summary
from learner.arena import Budget, Episode
from learner.features import ACTION_DIM, STATE_DIM, TOKEN_FIELDS, _tag
from learner.search import Point


def probe(index, phase="main", kinds=("play", "end"), prefer=.55, challenge=None):
    side = dict(activeDon=2, leader=dict(uid=1, id="A"), board=[], handCount=4, life=3)
    view = dict(phase=phase, actor=0, revision=index, turn=7, me=side, other=side)
    moves = [dict(kind=k, key=str(j), label=k) for j,k in enumerate(kinds)]
    point = Point("g", view, ([], []), moves, ())
    prior = np.full(len(moves), (1-prefer)/(len(moves)-1), np.float32)
    prior[0] = prefer
    return cont.Probe(point, prior, 0, index, challenge)


def sample(i, phase="main", alternative="attack", prefer=.6, delta=-.75):
    pos = (np.zeros((1, TOKEN_FIELDS), np.int32), np.zeros((1, STATE_DIM), np.float32),
           np.zeros((2, TOKEN_FIELDS), np.int32), np.zeros((2, ACTION_DIM), np.float32))
    pos[0][0,2] = _tag("phase", phase)
    pos[0][0,3] = i
    pos[2][:,0] = [_tag("action","pass"), _tag("action",alternative)]
    return (pos, np.array([prefer,1-prefer], np.float32), 1.), (0,1,delta)


def ids(bank):
    return [int(row[0][0][0,3]) for row,_ in bank]


class DiscoveryTests(TestCase):
    def test_draws_independent_of_cards_and_prior_zero_all_legal(self):
        moves = ("play", "newChoice", "newChoice", "newChoice", "pass")
        points = [probe(0, "future", moves, 1.)]
        stream = np.random.default_rng(90)
        selected = Counter()
        for _ in range(600):
            chosen, c = cont._explore(points, [0], 1, stream)
            self.assertEqual(sum(c.values()), 1)
            self.assertEqual(chosen[0][0], 0)
            selected[chosen[0][1]] += 1
        self.assertEqual(set(selected), {1,2,3,4})
        self.assertEqual(cont._explore(points, [], 0, stream), ({}, Counter()))

    def test_four_sources_share_a_single_budget_and_do_not_resample(self):
        points = [probe(i, "effect" if i%2 else "counter", prefer=1.,
                        challenge=2 if i==3 else None, kinds=("a","b","c")) for i in range(16)]
        def choose():
            return cont._explore(points, range(16), 8, np.random.default_rng(12))
        pairs, c = choose()
        self.assertEqual((pairs,c), choose())
        self.assertEqual(len(pairs), 8)
        self.assertEqual(c, dict(explore_followup=2, explore_random=2, explore_confident=2,
                                 explore_kind=2))
        if 3 in pairs:
            self.assertEqual(pairs[3], (0,2))
        pairs, c = cont._explore(points, range(16), 16, np.random.default_rng(12))
        self.assertEqual(len(pairs), 16)
        self.assertEqual(pairs[3], (0,2))
        self.assertEqual(sum(c.values()), 16)

    def test_compare_still_checks_planner_and_focus_once_no_signal_no_label(self):
        points = [probe(i, "trigger" if i==1 else "main", prefer=.99,
                        challenge=1 if i==0 else None) for i in range(20)]
        g = Episode(12, 0, focus="trigger:play", final=dict(revision=21))
        budget = Budget(matched=True, rate=.4, simulations=2, recheck_worlds=6)
        revisions = []
        def retest(client, chunk, *args):
            result = []
            for _, q, pair, seeds in chunk:
                self.assertEqual(len(seeds), 1)
                revisions.append(q.index)
                screen = [(1, 30, 9)]*2
                result.append((screen, [], cont.assess(screen, [], 0, 7)))
            return result
        with patch.object(cont, "_retest", side_effect=retest):
            cont.compare(None, {}, None, [g], [points], ["g"], budget)
        self.assertEqual(revisions, sorted(set(revisions), reverse=True))
        self.assertEqual(len(revisions), 8)
        self.assertEqual(g.counts["plan_checked"], 1)
        self.assertEqual(g.counts["focus_probes"], 1)
        self.assertEqual(g.counts["confident_tested"], 8)
        self.assertEqual(g.counts["followup_tested"], 1)
        self.assertEqual(g.counts["confident_overturned"], 0)
        self.assertEqual(g.preferences, [])

    def test_competing_focus_and_plan_do_not_crowd_out_all_discovery(self):
        points = [probe(i, "trigger" if i < 10 else "main", prefer=.99,
                        challenge=None if i < 10 else 1) for i in range(20)]
        g = Episode(12, 0, focus="trigger:play", final=dict(revision=21))
        budget = Budget(matched=True, rate=.4, simulations=2, recheck_worlds=6)
        screen = [(1,30,9)]*2
        rows = [(screen, [], cont.assess(screen, [], 0, 7))]*8
        with patch.object(cont, "_retest", return_value=rows):
            cont.compare(None, {}, None, [g], [points], ["g"], budget)
        self.assertEqual(g.counts["searched"], 8)
        self.assertEqual(g.counts["focus_probes"], 4)
        self.assertGreaterEqual(g.counts["plan_checked"], 2)
        self.assertEqual(sum(v for k,v in g.counts.items() if k.startswith("explore_")), 2)

    def test_reversal_requires_retest_and_survives_only_without_veto(self):
        g = Episode(12, 0)
        q = probe(0, "attackCost", ("discardCost","pay"), .99)
        screen = [(1,12,8),(0,12,8)]
        check = cont.assess(screen, screen*6, 0, 7)
        cont._record(g, q, (0,1), screen*7, check)
        self.assertEqual(g.counts["followup_overturned"], 1)
        self.assertEqual(g.counts["confident_overturned"], 1)
        self.assertEqual(len(g.preferences), 1)
        veto = dict(check, accepted=False, advantage=0, status="control_tie")
        cont._record(g, q, (0,1), screen*7, veto)
        self.assertEqual(g.counts["confident_accepted"], 1)
        self.assertEqual(len(g.preferences), 1)
        data = dict(config=dict(recheck_worlds=6), counts=g.counts)
        lines = "".join(summary._discovery(data))
        self.assertIn("| 2 | 0 | 1 | 1 |", lines)
        self.assertIn("不能当作赢面", lines)
        self.assertFalse(summary._discovery(dict(data, counts={})))
        self.assertFalse(summary._discovery(dict(data, config={})))

    def test_older_rare_and_overconfident_examples_survive_recent_flood_and_resume(self):
        bank = deque(maxlen=8)
        experience.remember(bank, [sample(0,"effect","discard",.95), sample(1, prefer=.99)])
        for i in range(2,20):
            experience.remember(bank, [sample(i)])
        self.assertEqual(ids(bank), [0,1,*range(14,20)])
        saved = experience.save_comparisons(bank)
        resumed = deque(experience.restore_comparisons(saved), maxlen=8)
        for pairs in (bank, resumed):
            experience.remember(pairs, [sample(20), sample(21)])
            self.assertEqual(ids(pairs), [0,1,*range(16,22)])
        self.assertEqual(len(bank), bank.maxlen)

    def test_review_diversifies_among_current_losses_only(self):
        items = [sample(i,delta=-.95) for i in range(8)]
        items += [sample(8,"effect",delta=-.1), sample(9,"counter",delta=.25)]
        with patch("learner.model.infer", return_value=[(np.array([.99,.01]),0.)]*10) as infer:
            focus = experience.priority_review(items, None, 4, diverse=True)
        self.assertEqual(ids(focus), [0,1,2,8])
        self.assertEqual(infer.call_count, 1)

    def test_alignment_counts_changes_on_retained_high_confidence_errors_only(self):
        bank = [sample(0,"effect",prefer=.99), sample(1,prefer=.95,delta=.5),
                sample(2,"effect",prefer=.6)]
        predicted = [(.01,.99), (.02,.98), (.8,.2)]
        with patch("learner.model.Network"), patch("learner.model.infer",
                return_value=[(np.asarray(scores), 0.) for scores in predicted]):
            results = experience.alignment_details(bank, {}, None)
        confident = results["confident_challenges"]
        self.assertEqual((confident["total"],confident["switched"]), (1,1))
        followup = results["followup_challenges"]
        self.assertEqual((followup["total"],followup["switched"],followup["stayed"]), (2,1,1))
        report = "".join(summary._quality(dict(config=dict(recheck_worlds=6), counts={},
                                               alignment=results)))
        self.assertIn("仍选原来那手 1 次", report)


class PlanReports(TestCase):
    def render(self, alternatives, **changes):
        counts = dict(plan_games=1, plan_compared=2, plan_changed=1,
                      tree_positions=1, tree_changes=1, tree_branches=5,
                      tree_diverged=3, tree_continuations=1)
        row = dict(original=7, preferred=3, turn=5, leader="A", vs="B", life=[2,1],
                   alternatives=alternatives)
        return "".join(summary._foresight(dict(counts=counts, games=1,
                                              plan_examples=[dict(row, **changes)])))

    def test_continuation_uses_action_indices_and_does_not_invent_outcomes(self):
        report = self.render([dict(index=3,label="交反击"),dict(index=7,label="结算")],
                             continuation=True, verified="unclear")
        self.assertIn("当前首选「结算」，按上一步的计划建议「交反击」", report)
        self.assertIn("这一步没有重新推演", report)
        self.assertNotIn("组暗牌下", report)

    def test_tree_uses_selected_branch_number_and_preserves_baseline(self):
        def branch(i, label, wins):
            return dict(index=i, label=label, wins=wins, losses=4-wins, unfinished=0)
        original = branch(7,"发动",1)
        target = branch(3,"登场",3)
        rows = [original, target, branch(7,"发动",4), branch(3,"登场",0)]
        for changes in ({"tree":dict(selected=1)}, {}):
            report = self.render(rows, worlds=4, **changes)
            self.assertIn("前者 1 胜 3 负", report)
            self.assertIn("后者 3 胜 1 负", report)
        report = self.render(rows, worlds=4, tree=dict(selected=2), preferred=7)
        self.assertIn("第一手都是「发动」", report)
        self.assertIn("后者 4 胜 0 负", report)
        self.assertIn("额外尝试了 5 组后续分支", report)
