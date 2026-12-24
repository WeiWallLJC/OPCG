"""HTTP boundary tests. All sockets bind to the loopback interface only."""
from __future__ import annotations

import http.client
import json
import tempfile
import threading
import unittest
from pathlib import Path
from unittest.mock import patch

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

    def send(self, body=None, *, headers=None, method="POST", path="/api"):
        connection = http.client.HTTPConnection(self.server.host, timeout=10)
        try:
            fields = {"Content-Type": "application/json", "Origin": self.server.origin,
                      "X-CardLab": self.server.token, **(headers or {})}
            connection.request(method, path, json.dumps(body) if body else None, fields)
            reply = connection.getresponse()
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

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_real_table(self):
        host = Client()
        self.addCleanup(host.close)
        self.bind(host)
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
        audited = self.ok("import", replay=partial)
        self.assertEqual(audited["replay"], partial)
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
        self.assertEqual(record["source"], "demo")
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
