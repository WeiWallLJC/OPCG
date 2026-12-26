"""HTTP boundary tests. All sockets bind to the loopback interface only."""
from __future__ import annotations

import http.client
from collections import Counter
from hashlib import sha256
import json
import tempfile
import threading
import unittest
from pathlib import Path
from unittest.mock import patch

from card_art import read_art
from cardlab import Client, ROOT, EngineError
from web import LocalServer, Table, MARKER


class BrowserTest(unittest.TestCase):
    def bind(self, host):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory(dir=ROOT / "python")))
        self.server = LocalServer(Table(host, root=self.root))
        thread = threading.Thread(target=self.server.serve_forever, args=(0.02,), daemon=True)
        thread.start()
        self.addCleanup(self.server.server_close)
        self.addCleanup(self.server.shutdown)

    def send(self, body=None, *, headers=None, method="POST", path="/api", response_headers=None):
        connection = http.client.HTTPConnection(self.server.host, timeout=10)
        try:
            fields = {"Content-Type": "application/json", "Origin": self.server.origin,
                      "X-CardLab": self.server.token, **(headers or {})}
            connection.request(method, path, json.dumps(body) if body else None, fields)
            reply = connection.getresponse()
            if response_headers is not None:
                response_headers.update(reply.headers.items())
            data = reply.read()
            if reply.headers.get_content_type() == "application/json":
                data = json.loads(data)
            return reply.status, data
        finally:
            connection.close()

    def ok(self, op, **data):
        status, envelope = self.send(dict(op=op, **data))
        self.assertEqual(status, 200)
        self.assertTrue(envelope["ok"], envelope.get("error"))
        return envelope["result"]

    def bind_art(self):
        self.bind(None)
        # Both lookup roots stay inside the fixture, even on a machine with SIM installed.
        lab = self.root / "OPCG" / "CardLab"
        self.enterContext(patch("web.read_art", lambda url: read_art(url, root=lab)))
        return lab / "art", self.root / "OPTCGSim_Data" / "StreamingAssets"

    @staticmethod
    def art_file(path, payload):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(payload)

    def test_local_card_art_and_sim_fallback(self):
        local, sim = self.bind_art()
        # The endpoint identifies the format by signature even for mislabeled files.
        png, jpeg = b"\x89PNG\r\n\x1a\n", b"\xff\xd8\xff"
        self.art_file(sim / "Cards/OP01/OP01-001.png", png + b"fallback")
        fixtures = [
            (local, "Cards/OP01/OP01-001.png", "OP01-001", jpeg + b"full", "image/jpeg"),
            (local, "Cards/OP01/OP01-001_small.png", "OP01-001_small", png + b"small", "image/png"),
            (sim, "Cards/ST02/ST02-002.jpg", "ST02-002_small", jpeg + b"large", "image/jpeg"),
            (sim, "Cards/EB01/EB01-003_small.jpeg", "EB01-003", jpeg + b"tiny", "image/jpeg"),
            (local, "Cards/PRB01/PRB01-001.png", "PRB01-001", png + b"prb", "image/png"),
            (local, "Cards/P/P-001.png", "P-001", png + b"promo", "image/png"),
            (sim, "Cards/Don/Don.png", "Don", png + b"don", "image/png"),
            (sim, "CardBacks/CardBackRegular.png", "Back", png + b"back", "image/png"),
            (sim, "CardBacks/CardBackDon.png", "DonBack", png + b"don-back", "image/png"),
        ]
        for base, name, _, payload, _ in fixtures:
            self.art_file(base / name, payload)
        for _, _, face, payload, mime in fixtures:
            with self.subTest(face=face):
                headers = {}
                response = self.send(method="GET", path=f"/cards/{face}.png", response_headers=headers)
                self.assertEqual(response, (200, payload))
                self.assertEqual(headers["Content-Type"], mime)
                self.assertEqual(headers["Content-Length"], str(len(payload)))
                self.assertIn("private", headers["Cache-Control"])
                self.assertEqual(headers["X-Content-Type-Options"], "nosniff")
                self.assertEqual(headers["Cross-Origin-Resource-Policy"], "same-origin")

    def test_card_art_allowlist_and_size(self):
        local, sim = self.bind_art()
        png = b"\x89PNG\r\n\x1a\nfixture"
        self.art_file(local / "Cards/P/P-998.png", png)
        self.art_file(sim / "Cards/P/P-999_small.png", png)
        self.art_file(local / "Cards/OP01/OP01-001.png", png)
        self.art_file(local / "Cards/OP01/OP01-002.png", b"<html>not an image</html>")
        self.art_file(local / "private.png", png)
        with (local / "Cards/OP01/OP01-003.png").open("wb") as oversized:
            oversized.write(png)
            oversized.truncate(8 * 1024 * 1024 + 1)
        for name in ("P-998.png", "P-998_small.png", "P-999.png", "P-999_small.png",
                     "OP01-002.png", "OP01-003.png", "OP01-004.png", "OP01-001.jpg",
                     "OP01-001.png?file=private", "../private.png", "%2e%2e%2fprivate.png",
                     r"..\private.png", "OP01/OP01-001.png", "OP01-001.png/../OP01-001.png"):
            with self.subTest(name=name):
                status, data = self.send(method="GET", path="/cards/" + name)
                self.assertEqual(status, 404)
                self.assertEqual(data["error"]["code"], "notFound")
        url = "/cards/OP01-001.png"
        for headers in ({"Origin": "null"}, {"Host": "other"}):
            self.assertEqual(self.send(method="GET", path=url, headers=headers)[0], 403)
        # Simulate a redirected file without requiring Windows symlink privileges.
        with patch.object(Path, "resolve", return_value=local / "private.png"):
            self.assertEqual(self.send(method="GET", path=url)[0], 404)

    def test_reload_layout_preserves_session(self):
        self.bind(None)
        source = self.root / "index.html"
        initial = self.send(method="GET", path="/")[1]
        self.assertIn(b'bottomResources', initial)
        key = self.server.token.encode()
        with patch("web.UI_PATH", source):
            source.write_bytes(b"<html>" + MARKER + b" reloaded</html>")
            self.assertEqual(self.send(method="GET", path="/")[1], b"<html>" + key + b" reloaded</html>")
            source.write_bytes(b"<html>")
            self.assertEqual(self.send(method="GET", path="/")[1], initial)

    def test_refresh_menu_only_lists_promoted_intact_learn_models(self):
        self.bind(None)
        folder = self.root / "runs" / "learn-001"
        folder.mkdir(parents=True)
        policy = folder / "policy.pt"
        policy.write_bytes(b"example")
        with patch.object(self.server.table.decks, "call", return_value={"decks": []}):
            self.assertEqual(self.ok("catalog")["models"], [])
            (folder / "complete.json").write_text(json.dumps({
                "promoted": True, "policySha256": sha256(policy.read_bytes()).hexdigest()
            }), encoding="utf-8")
            menu = self.ok("decks")
            self.assertEqual(menu["modelSelection"], "argmax")
            self.assertTrue(menu["models"][0]["verified"])
            self.assertEqual(menu["models"][0]["id"], "learn-001")
            policy.write_bytes(b"modified")
            self.assertEqual(self.ok("decks")["models"], [])
            error = self.send({"op": "start", "opponent": "learn-001", "seed": 3, "first": 0})
            self.assertEqual(error[1]["error"]["code"], "model")

    def test_auth_and_parsing(self):
        self.bind(None)
        status, html = self.send(method="GET", path="/")
        self.assertEqual(status, 200)
        self.assertIn(self.server.token.encode(), html)
        self.assertNotIn(MARKER, html)
        for h in [{"X-CardLab": "invalid"}, {"Host": "localhost"}, {"Origin": "null"}]:
            self.assertEqual(self.send({"op": "start"}, headers=h)[0], 403)
        self.assertEqual(self.send(method="GET", path="/", headers={"Host": "other"})[0], 403)
        self.assertEqual(self.send(headers={"Content-Type": "text/plain"})[0], 415)
        self.assertEqual(self.send(headers={"Content-Length": "9000000"})[0], 413)
        self.assertEqual(self.send(path="/bad")[0], 404)
        self.assertEqual(self.send(body=["not-an-object"])[0], 400)
        self.assertEqual(self.send({"op": "view"})[1]["error"]["code"], "gameNotFound")
        self.assertEqual(self.send({"op": "start", "seed": True, "first": 0})[1]["ok"], False)

    def test_match_defaults(self):
        self.bind(None)
        self.assertNotIn(b'id="sample"', self.send(method="GET", path="/")[1])
        saved = {"id": "saved", "preset": False, "valid": True}
        draft = {"id": "draft", "preset": True, "valid": False}
        first = {"id": "meta-op17-039", "preset": True, "valid": True}
        second = {"id": "meta-op01-001", "preset": True, "valid": True}
        with patch.object(self.server.table.decks, "list") as listing:
            listing.return_value = {"decks": [saved, draft, first, second]}
            self.assertEqual(self.ok("decks")["defaultDecks"], [first["id"], second["id"]])
            listing.return_value = {"decks": [saved, draft]}
            self.assertEqual(self.ok("decks")["defaultDecks"], ["saved", "saved"])
            listing.return_value = {"decks": [draft]}
            self.assertEqual(self.ok("decks")["defaultDecks"], [])
            start = {"op": "start", "first": 0, "seed": 14}
            self.assertEqual(self.send(start)[1]["error"]["code"], "deck")
            self.assertEqual(self.send(dict(start, sample="demo"))[1]["error"]["code"], "invalidRequest")

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_starting_deck_is_seat_private(self):
        host = self.enterContext(Client())
        self.bind(host)
        self.server.table.rng.seed(314)
        # No cards have yet been revealed. Use disjoint lists so either leak is observable.
        library = [d for d in self.ok("decks")["decks"] if d["preset"] and d["valid"]]
        left = library[0]
        right = next(d for d in library if set(left["cards"]).isdisjoint(d["cards"]))
        leaders = {left["leader"], right["leader"]}
        counts = [dict(Counter(d["cards"])) for d in (left, right)]
        live = self.ok("start", left=left["id"], right=right["id"], seed=241, first=1)
        self.assertEqual(live, self.ok("view"))
        self.assertEqual(live["me"]["startingDeck"], counts[0])
        self.assertNotIn("startingDeck", live["other"])
        self.assertEqual(set(live["cards"]), leaders.union(counts[0]))
        replay = host.replay("live")
        judge = self.ok("import", replay=replay)
        for audience, seat in (("public", -1), ("p0", 0), ("p1", 1)):
            with self.subTest(audience=audience):
                export = self.ok("import", replay=replay, audience=audience)
                self.assertEqual(export["audience"], audience)
                self.assertNotIn("replay", export)
                if seat != 1:
                    self.assertEqual(export, self.ok("journal", audience=audience))
                if seat == -1:
                    self.assertNotIn('"startingDeck"', json.dumps(export))
                for frame, full in zip(export["frames"], judge["frames"], strict=True):
                    view = frame["view"]
                    self.assertNotIn("startingDeck", view["other"])
                    self.assertNotIn("startingDeck", full["views"][audience]["other"])
                    if seat == -1:
                        self.assertEqual(view, full["views"]["public"])
                        self.assertEqual(set(view["cards"]), leaders)
                    else:
                        self.assertEqual(view["me"]["startingDeck"], counts[seat])
                        self.assertEqual(set(view["cards"]), leaders.union(counts[seat]))
        self.assertEqual(self.ok("view"), live)

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_single_step_is_private_and_cannot_be_repeated(self):
        host = Client()
        self.addCleanup(host.close)
        self.bind(host)
        self.server.table.rng.seed(1234)
        live = self.ok("start", first=1, seed=234, single=True)
        self.assertIs(live["stepwise"], True)
        session = live["sessionId"]
        for i in range(20):
            self.assertEqual(live["revision"], i)
            self.assertEqual(live["seat"], 0)
            self.assertNotIn("hand",live["other"])
            self.assertNotIn("startingDeck",live["other"])
            self.assertTrue(all(e["audience"] in (-1,0) for e in live["history"]))
            req = dict(op="aiStep", revision=i, sessionId=session)
            if live["actor"] == 1:
                self.assertFalse(live["actions"])
                self.assertEqual(self.send({**req,"sessionId":"old"})[1]["error"]["code"], "staleSession")
                live = self.ok(**req)
                self.assertEqual(self.send(req)[1]["error"]["code"], "staleRevision")
            else:
                self.assertEqual(self.send(req)[1]["error"]["code"], "wrongActor")
                action = next((m for m in live["actions"] if m["kind"] == "end"), live["actions"][0])
                live = self.ok("step", revision=i, sessionId=session, single=True, key=action["key"])
            self.assertEqual(self.ok("view"), live)
        expected = [e for frame in self.ok("journal", audience="p0")["frames"]
                    for e in frame["view"]["events"]]
        self.assertEqual(live["history"], expected)

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_real_table(self):
        host = Client()
        self.addCleanup(host.close)
        self.bind(host)
        self.server.table.rng.seed(1234)
        menu = self.ok("decks")
        pair = [d for d in menu["decks"] if d["preset"] and d["valid"]][:2]
        self.assertEqual(menu["defaultDecks"], [d["id"] for d in pair])
        live = self.ok("start", first=1, seed=234)
        self.assertEqual(live["actor"], 0)
        self.assertNotIn("archive", live)
        self.assertNotIn("hand", live["other"])
        for audience in ("judge", "p1"):
            error = self.send({"op": "journal", "audience": audience})[1]["error"]
            self.assertEqual(error["code"], "privateUntilEnd")
        self.assertFalse(self.send({"op": "replay"})[1]["ok"])
        self.assertFalse(self.send({"op": "step", "key": "bogus", "revision": 0})[1]["ok"])
        self.assertFalse(self.send({"op": "import", "replay": {"bad": 1}})[1]["ok"])
        self.assertEqual(self.ok("view"), live)
        public = self.ok("journal", audience="public")
        self.assertNotIn("replay", public)
        self.assertEqual(public["audience"], "public")
        expected = [event for frame in self.ok("journal", audience="p0")["frames"]
                    for event in frame["view"]["events"]]
        self.assertEqual(live["history"], expected)
        partial = host.replay("live")
        self.assertEqual(partial["setup"]["decks"], [
            {"leader": d["leader"], "cards": d["cards"]} for d in pair])
        audited = self.ok("import", replay=partial)
        self.assertEqual(audited["replay"], partial)
        legacy = json.loads((ROOT / "咚卡操作示例复盘.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(self.ok("import", replay=legacy)["replay"]["source"], legacy["source"])
        with self.assertRaises(EngineError):
            host.observe("import", 0)
        self.assertEqual(self.ok("view"), live)
        self.assertFalse((self.root / "logs").exists())
        live = self.ok("start", first=0, seed=235)
        self.assertEqual(live["actor"], 0)
        wrong = self.send({"op": "step", "sessionId": "expired",
                           "key": live["actions"][0]["key"], "revision": live["revision"]})
        self.assertEqual(wrong[1]["error"]["code"], "staleSession")
        live = self.complete(live)
        self.assertIn(live["winner"], (0, 1))
        self.assertTrue(live["archive"].startswith("logs/private/web-"))
        self.assertTrue(live["archive"].endswith(live["sessionId"] + ".json"))
        self.assertNotIn("archiveError", live)
        saved = self.root / live["archive"]
        record = json.loads(saved.read_text(encoding="utf-8"))
        self.assertEqual(record["first"], 0)
        self.assertEqual(record["seed"], 235)
        self.assertEqual(record["source"], "custom")
        self.assertEqual(record["setup"]["decks"], partial["setup"]["decks"])
        self.assertEqual(record["schema"], "cardlab.replay.v1")
        self.assertEqual(record["steps"][0]["analysis"]["policy"], "web-input-v1")
        self.assertEqual(self.send(method="GET", path="/" + live["archive"])[0], 404)
        audit = self.ok("journal", audience="judge")
        self.assertEqual(record, audit["replay"])
        self.assertEqual(self.ok("import", replay=record), audit)
        self.assertEqual(self.ok("view"), live)
        self.assertEqual(list(saved.parent.iterdir()), [saved])
        # Simulate a failed atomic rename. The earlier record and terminal view must survive.
        other = self.ok("start", first=1, seed=236)
        self.assertNotIn("archive", other)
        with patch.object(Path, "replace", side_effect=OSError("disk full")):
            other = self.complete(other)
        self.assertNotIn("archive", other)
        self.assertIn("手动导出", other["archiveError"])
        self.assertEqual(self.ok("view"), other)
        self.assertEqual(self.ok("journal", audience="judge")["replay"]["seed"], 236)
        self.assertEqual(list(saved.parent.iterdir()), [saved])
        self.assertEqual(json.loads(saved.read_text(encoding="utf-8")), record)

    def complete(self, live):
        # Keep selecting the last offered action, independent of its kind.
        while live["actor"] != -1:
            self.assertEqual(live["seat"], 0)
            live = self.ok("step", sessionId=live["sessionId"], key=live["actions"][-1]["key"],
                           revision=live["revision"])
        return live


if __name__ == "__main__":
    unittest.main()
