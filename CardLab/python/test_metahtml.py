"""Offline report safety: arbitrary names and notes must stay data."""
import json
import unittest
from html.parser import HTMLParser

from learner.metahtml import render


class _Elements(HTMLParser):
    def __init__(self):
        super().__init__()
        self.tags = []
        self.references = []
        self.in_data = False
        self.json = ""

    def handle_starttag(self, tag, attrs):
        self.tags.append(tag)
        attrs = dict(attrs)
        self.references.extend(attrs[key] for key in ("href", "src") if key in attrs)
        if tag == "script" and attrs.get("id") == "data":
            self.in_data = True

    def handle_endtag(self, tag):
        if tag == "script":
            self.in_data = False

    def handle_data(self, data):
        if self.in_data:
            self.json += data


class TestMetaHtml(unittest.TestCase):
    def test_inert_payload(self):
        bad = '</ScRiPt><img src=x onerror=alert(1)><script>"&<\u2028__DATA__'
        analysis = dict(
            cards=[dict(id=bad, name=bad, note=bad, usage=0., low=0., high=7.3),
                   dict(id="OP16-003", usage=None)],
            alternatives=[dict(id=bad, name=bad, reason=bad, description=bad, hold=bad, against=bad)],
            environment_note=bad,
        )
        deck = dict(name=bad, notes=[bad], vs={"other": analysis}, **analysis)
        payload = dict(run=bad, scopes=[dict(label="本轮", note=bad, lanes=[
            dict(label="常规", insights=[bad], decks=[deck])
        ])])
        page = render(payload)
        doc = _Elements()
        doc.feed(page)
        self.assertEqual(json.loads(doc.json), payload)
        self.assertEqual(doc.tags.count("script"), 2)
        self.assertNotIn("img", doc.tags)
        self.assertEqual(doc.references, [])
        self.assertIn("default-src 'none'", page)

    def test_empty_and_invalid_statistics(self):
        self.assertIn("暂无自我对弈记录", render(dict(scopes=[])))
        with self.assertRaises(ValueError):
            render(dict(rating=float("nan")))
