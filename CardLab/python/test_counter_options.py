"""Check the ordinary counter facts independently of learned policy scores."""
from itertools import combinations
from random import Random
import unittest

from types import SimpleNamespace

from learner.counter_options import options, Payment
from learner.consequences import derive
from learner.search import policy_moves
from learner.selection import copy_groups, preferred, ordered


def position(gap, *amounts):
    hand = [f"counter-{i}" for i in amounts]
    cards = {cid: dict(kind="character",counter=n) for cid,n in zip(hand,amounts)}
    cards["leader"] = dict(kind="leader")
    me = dict(leader=dict(id="leader",uid=2),board=[],hand=hand,handCounters=list(amounts),
              handCosts=[2]*len(hand),activeDon=0)
    moves = [dict(kind="resolve")]
    moves.extend(dict(kind="counter",hand=i,amount=n,target=2) for i,n in enumerate(amounts))
    return dict(phase="counter",me=me,other={},actions=moves,cards=cards,
                battle=dict(target=2,attackPower=5000+gap,defensePower=5000))


class CounterOptions(unittest.TestCase):
    def test_rested_unit_cost_checks_the_actual_attacker_and_block_window(self):
        def unit(uid):
            return dict(id=str(uid),uid=uid,power=5000,rested=False)
        def side(uid):
            return dict(leader=unit(uid),board=[unit(uid+1)],handCount=0,life=2,activeDon=0)
        moves = [dict(kind="end"),dict(kind="attack",source=2,target=4,amount=3000)]
        cards = {str(i):{} for i in range(1,6)}
        cards["5"] = dict(abilities=[dict(when="attack")])
        v = dict(me=side(1),other=side(3),cards=cards,actions=moves,phase="main")
        v["me"]["board"].append(unit(5))
        self.assertEqual(derive(v).resources[1,2],-1)
        moves[1]["source"] = 5
        self.assertEqual(derive(v).resources[1,2],0)
        moves[1]["source"] = 2
        cards["2"] = dict(modifiers={"battleAttributePower":2000})
        self.assertEqual(derive(v).resources[1,2],0)
        v.update(phase="block",battle=dict(attackPower=3000,defensePower=5000),
                 actions=[dict(kind="pass"),dict(kind="block",source=2)])
        self.assertIsNone(derive(v))
        cards["2"] = {}
        self.assertEqual(derive(v).resources[:,2].tolist(),[0,-1])
        cards["2"] = dict(abilities=[dict(when="blocked")])
        self.assertIsNone(derive(v))
        cards["2"] = {}
        v["battle"]["attackPower"]=5000
        self.assertIsNone(derive(v))

    def test_identical_copies_do_not_split_the_vote_for_playing_a_card(self):
        view = dict(me=dict(hand=["a","a","b"]),actions=[
            dict(kind="end",key="end"),
            dict(kind="play",hand=0,cost=2,target=7,donIds=[11,12]),
            dict(kind="play",hand=1,cost=2,target=7,donIds=[12,11]),
            dict(kind="play",hand=2,cost=2,target=7,donIds=[12,11])])
        p = SimpleNamespace(copy_groups=copy_groups(view))
        self.assertEqual(p.copy_groups,((1,2),))
        self.assertEqual(preferred([.4,.25,.21,.14],p),1)
        self.assertEqual(preferred([.4,.25,.21,.14],p,{1}),0)
        for change in (dict(target=8),dict(donIds=[12,13]),dict(cost=1),dict(kind="discard")):
            changed = [*view["actions"]]
            changed[1] = dict(changed[1],**change)
            self.assertFalse(copy_groups(dict(view,actions=changed)))

    def test_already_paid_boost_only_prefers_confirmed_cover(self):
        v = dict(phase="effect", me={}, other={}, cards={},
                 actions=[dict(key=k,source=1) for k in ("a","b")],
                 choiceFacts={"a":{"guardNow":False},"b":{"guardNow":True}})
        p = SimpleNamespace(facts=derive(v))
        self.assertEqual(preferred([.9,.1],p),1)
        self.assertEqual(preferred([1.,0.],p),0)
        v["actions"][0]["source"]=2
        self.assertIsNone(derive(v))

    def test_compare_guard_as_one_outcome_without_changing_sampling(self):
        v = position(2000,1000,2000)
        p = SimpleNamespace(facts=derive(v))
        scores = [.41,.35,.24]
        self.assertEqual(preferred(scores,p),1)
        self.assertEqual(ordered(SimpleNamespace(position=p),scores),[1,0,2])
        self.assertEqual(scores,[.41,.35,.24])
        self.assertEqual(preferred([.51,.29,.20],p),0)  # saving a hand card may be worth a hit
        self.assertEqual(preferred([1.,0.,0.],p),0)
        self.assertEqual(preferred(scores,p,{1}),0)  # do not count excluded alternatives
        for gap in (-1,3000):
            self.assertEqual(preferred(scores,SimpleNamespace(facts=derive(position(gap,1000,2000)))),0)
        v["actions"].append(dict(kind="counterEvent"))
        self.assertEqual(preferred([.39,.35,.24,.02],SimpleNamespace(facts=derive(v))),0)

    def test_terminal_filter_preserves_multi_card_lines_and_hopeless_settlement(self):
        def offer(gap, *values):
            v = position(gap,*values)
            v.update(actor=0,turn=5,revision=2,other={},
                     choiceFacts={"0":{"terminalOutcome":-1,"terminalReason":"damage"}})
            for i,m in enumerate(v["actions"]):
                m["key"] = str(i)
            return v
        v = offer(2000,1000,2000)
        moves, indices = policy_moves(v)
        self.assertEqual(indices,(1,2))
        self.assertEqual(options(dict(v,actions=moves)),[(True,2,3000)]*2)
        line = Payment.start(SimpleNamespace(view=v,moves=moves),0,v["cards"])
        following = offer(1000,2000)
        following["battle"].update(attackPower=7000,defensePower=6000)
        self.assertEqual(line.choose(following,policy_moves(following)[0],[1.]),0)
        hopeless = offer(3000,1000,2000)
        catalog = hopeless.pop("cards")
        self.assertEqual(policy_moves(hopeless,catalog),(hopeless["actions"],None))
        for m in hopeless["actions"][1:]:
            hopeless["choiceFacts"][m["key"]] = {"forcedOutcome":-1,"forcedReason":"damage"}
        self.assertEqual(policy_moves(hopeless,catalog),(hopeless["actions"],None))
        v["choiceFacts"] = {"1":{"forcedOutcome":-1}}
        self.assertEqual(policy_moves(v)[1],(0,2))

    def test_exact_tie_fails_even_with_all_cards(self):
        self.assertEqual(options(position(4000,1000,2000,1000)),
                         [(False,0,0),(False,1,1000),(False,1,2000),(False,1,1000)])
        self.assertEqual(options(position(3000,1000,2000,1000)),
                         [(False,0,0), *[(True,3,4000)]*3])

    def test_safe_overpayment_and_different_completions(self):
        self.assertEqual(options(position(-1,2000,1000)),[(True,0,0),(True,1,2000),(True,1,1000)])
        self.assertEqual(options(position(0,2000,1000)),[(False,0,0),(True,1,2000),(True,1,1000)])
        self.assertEqual(options(position(1000,1000,1000,2000)),[
            (False,0,0),(True,2,2000),(True,2,2000),(True,1,2000)])

    def test_exhaustive_subsets_with_repeated_values_and_ordering(self):
        rng = Random(29)
        for _ in range(100):
            amounts = [rng.choice((500,1000,2000,3000)) for _ in range(rng.randrange(1,9))]
            gap = rng.randrange(-1000,sum(amounts)+1001,500)
            view = position(gap,*amounts)
            rng.shuffle(view["actions"])
            expected = []
            for move in view["actions"]:
                if move["kind"] == "resolve":
                    expected.append((gap<0,0,0))
                    continue
                first = move["amount"]
                remaining = amounts.copy()
                remaining.pop(move["hand"])
                choices = [(1+n,first+sum(rest)) for n in range(len(remaining)+1)
                           for rest in combinations(remaining,n) if first+sum(rest)>gap]
                expected.append((True,*min(choices)) if choices else (False,1,first))
            self.assertEqual(options(view),expected)

    def test_ineligible_windows_and_inconsistent_slots(self):
        self.assertIsNone(options(dict(phase="main")))
        view = position(2000,1000,1000)
        view["actions"].pop()
        self.assertIsNone(options(view))
        view["actions"].append(dict(view["actions"][1]))
        self.assertIsNone(options(view))
        view = position(2000,1000)
        del view["cards"]
        self.assertIsNone(options(view))

    def test_affordable_or_dynamic_event_is_not_ordinary(self):
        view = position(3000,2000,1000,1000)
        view["cards"]["event"] = dict(kind="event",abilities=[dict(when="counter",maxHand=3)])
        me = view["me"]
        me["hand"].append("event")
        me["handCosts"].append(1)
        me["handCounters"].append(0)
        self.assertEqual(options(view)[1],(True,3,4000))
        me["activeDon"] = 1
        self.assertIsNone(options(view))  # affordable, currently gated by hand size
        me["activeDon"] = 0
        view["cards"]["event"]["modifiers"] = dict(discount=dict(requiredTrash=1))
        self.assertIsNone(options(view))
        view = position(2000,1000)
        view["actions"].append(dict(kind="counterEvent",amount=0))
        self.assertIsNone(options(view))

    def test_variable_hand_and_trash_auras(self):
        for mod in (dict(maxHand=1), dict(powerPerTrashGroup={}), dict(trashLeaderAt=10)):
            view = position(3000,1000,2000)
            view["cards"]["leader"]["modifiers"] = mod
            self.assertIsNone(options(view))


if __name__ == "__main__":
    unittest.main()
