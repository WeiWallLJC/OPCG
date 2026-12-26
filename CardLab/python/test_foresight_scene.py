"""Counter windows reached by legal play, independent of AI weights."""
import unittest

from cardlab import Client
from deckstore import DeckStore
from learner.search import Point, advance_history, alternatives


def _stage(client, name, left, right, seed, first, actions):
    setup = DeckStore().setup(client, left, right)
    client.new(name, seed, first=first, setup=setup)
    v = client.request("decision", game=name, compact=True)
    history = ([], [])
    for action in actions:
        kind, card = action if isinstance(action, tuple) else (action, None)
        move = next(m for m in alternatives(v) if m["kind"] == kind and
                    (card is None or v["me"]["hand"][m["hand"]] == card) and
                    (kind != "attack" or (m["source"] == v["me"]["leader"]["uid"]
                                          and m["target"] == v["other"]["leader"]["uid"])))
        history = advance_history(history, v)
        v = client.request("act", game=name, revision=v["revision"], seat=v["actor"],
                           key=move["key"], compact=True, donIds=move.get("donIds"))
    root = client.observe(name, 1)
    # Pass only the acting seat's known events and their public subset.
    public = [e for e in history[1] if e.get("audience", -1) < 0]
    return Point.make(name, root, (public, history[1]), root["cards"])


def lethal_defense(client, name="foresight"):
    """Return a live Point for seat 1. The caller owns the game handle.

    This is a deliberately staged test, not a claim about natural self-play.
    Blackbeard has attacked Law five times, and attacks the leader once more.
    """
    actions = (["keep", "keep", "end", "end"] +
               ["attack", "pass", "resolve", "take", "end", "end"] * 5 +
               ["attack", "pass"])
    return _stage(client, name, "meta-op09-081", "meta-op14-001", 1, 0, actions)


def two_attacks(client, name="twohits"):
    """Return a live Point where neither initial action ends the game.

    Teach has one Life, no active DON, and faces Law's 5000 leader swing.
    Roger can attack for 13000 next. The caller owns the game handle.
    """
    actions = (["keep", "keep", "end", "end", "end"] +
               ["attack", "pass", "resolve", "take", "end", "end"] * 3 +
               ["attack", "pass", "resolve", "take", "end",
                "activate", ("discardCost", "OP11-083"), "effect"] +
               ["attach"] * 10 + ["end", ("play", "OP09-118"), "attack", "pass"])
    return _stage(client, name, "meta-op14-001", "meta-op09-081", 27, 1, actions)


class ForesightSceneTests(unittest.TestCase):
    def test_resolving_loses_but_one_counter_saves_the_leader(self):
        with Client() as c:
            p = lethal_defense(c)
            v = p.view
            self.assertEqual((v["actor"], v["phase"], v["me"]["life"]), (1, "counter", 0))
            self.assertEqual(v["battle"]["target"], v["me"]["leader"]["uid"])
            self.assertEqual((v["battle"]["attackPower"], v["battle"]["defensePower"]),
                             (5000, 5000))
            self.assertIsNotNone(p.policy_indices)
            self.assertEqual({m["kind"] for m in p.moves}, {"counter"})
            self.assertEqual([v["actions"][i] for i in p.policy_indices], p.moves)
            p = p.unfiltered(v["cards"])
            self.assertEqual({m["kind"] for m in p.moves}, {"resolve", "counter"})
            self.assertFalse(v["other"].get("hand"))
            self.assertFalse(v["other"].get("startingDeck"))
            self.assertTrue(all(e.get("audience", -1) < 0 for e in p.history[0]))
            lose = next(i for i, m in enumerate(p.moves) if m["kind"] == "resolve")
            save = next(i for i, m in enumerate(p.moves)
                        if m["kind"] == "counter" and m["amount"] == 1000)

            # Judge-only ground truth for this fixture. Nothing from these
            # forks, including the actual deal, is provided to the player.
            c.fork(p.game, "lose")
            c.fork(p.game, "save")
            lost, guarded = c.batch([p.step(lose, "lose"), p.step(save, "save")])
            self.assertEqual((lost["winner"], lost["reason"]), (0, "damage"))
            self.assertEqual(guarded["battle"]["defensePower"], 6000)
            settle = next(m for m in guarded["actions"] if m["kind"] == "resolve")
            survived = c.request("act", game="save", seat=1, revision=guarded["revision"],
                                 key=settle["key"], compact=True)
            self.assertEqual((survived["winner"], survived["phase"]), (-1, "main"))
            self.assertEqual(survived["other"]["life"], 0)
            self.assertEqual(c.observe(p.game, 1), v)

    def test_one_life_eating_the_small_hit_can_lose_to_the_next_attacker(self):
        with Client() as c:
            p = two_attacks(c)
            v = p.view
            me = v["me"]
            self.assertEqual((v["actor"], v["phase"], me["life"], me["activeDon"]),
                             (1, "counter", 1, 0))
            self.assertEqual(sum(me["handCounters"]), 6000)
            self.assertEqual(v["battle"]["attackPower"], 5000)
            self.assertIsNone(p.policy_indices)

            # Identical follow-up attack on two judge-only copies. In both
            # cases, Teach survives the current battle. Only the second hit
            # distinguishes the lines, and only if Law actually attacks.
            for guard_first in (True, False):
                name = "guard" if guard_first else "take"
                c.fork(p.game, name)
                current = v

                def act(kind, amount=None):
                    nonlocal current
                    m = next(m for m in current["actions"] if m["kind"] == kind
                             and (amount is None or m["amount"] == amount))
                    current = c.request("act", game=name, seat=current["actor"], compact=True,
                                        revision=current["revision"], key=m["key"])

                if guard_first:
                    act("counter", 1000)
                act("resolve")
                if not guard_first:
                    act("take")
                self.assertEqual((current["winner"], current["phase"]), (-1, "main"))
                act("attack", 13000)
                act("pass")
                if guard_first:
                    act("resolve")
                    act("take")
                    self.assertEqual((current["winner"], current["other"]["life"]), (-1, 0))
                else:
                    self.assertEqual(current["me"]["life"], 0)
                    while any(m["kind"] == "counter" for m in current["actions"]):
                        act("counter")
                    self.assertEqual(current["battle"]["defensePower"], 12000)
                    self.assertEqual([m["kind"] for m in current["actions"]], ["resolve"])
                    act("resolve")
                    self.assertEqual((current["winner"], current["reason"]), (0, "damage"))
            self.assertEqual(c.observe(p.game, 1), v)


if __name__ == "__main__":
    unittest.main()
