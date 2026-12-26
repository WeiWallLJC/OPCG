"""Launcher routes must not start real training or modify installed decks during tests."""
from __future__ import annotations

import json
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock, patch

from cardlab import ROOT
from launcher import ACTIONS, HOME, TOOLS, Home, launch


class LauncherTests(unittest.TestCase):
    def test_four_common_actions_and_all_existing_scripts(self):
        self.assertEqual(HOME, (1, 8, 4, 7))
        self.assertEqual(set(TOOLS), {2, 3, 5, 6})
        self.assertEqual(sorted(HOME + TOOLS), list(range(1, 9)))
        for key in HOME + TOOLS:
            script = ACTIONS[key][0]
            self.assertTrue(script.startswith(f"{key:02d} "))
            self.assertTrue((ROOT / script).is_file())
        self.assertTrue((ROOT.parent / "启动 CardLab.cmd").is_file())

    @unittest.skipUnless(os.name == "nt", "Windows cmd integration")
    def test_cmd_paths_use_literal_existing_scripts(self):
        with TemporaryDirectory(prefix="CardLab 中文 & 空格 ") as tmp, patch.object(
                subprocess, "CREATE_NEW_CONSOLE", subprocess.CREATE_NO_WINDOW):
            folder = Path(tmp)
            with self.assertRaises(FileNotFoundError):
                launch(4, folder)
            for key, (script, *_) in ACTIONS.items():
                (folder/script).write_bytes(f"@echo off\r\necho {key} >ran.txt\r\nexit /b 0\r\n".encode())
                self.assertEqual(launch(key, folder).wait(timeout=8), 0)
                self.assertEqual((folder/"ran.txt").read_text().strip(), str(key))

    def test_ready_builder_uses_windowed_python(self):
        with TemporaryDirectory() as tmp, patch("launcher.subprocess.Popen") as spawn:
            folder = Path(tmp)
            for name in (ACTIONS[8][0], ".venv/Scripts/pythonw.exe", "python/build_ui.py",
                         "bin/Release/net8.0/CardLab.dll"):
                (folder/name).parent.mkdir(exist_ok=True, parents=True)
                (folder/name).touch()
            launch(8, folder)
            args = spawn.call_args.args[0]
            self.assertEqual(args[-1], "python/build_ui.py")
            self.assertEqual(Path(args[0]), folder/".venv/Scripts/pythonw.exe")
            self.assertEqual(spawn.call_args.kwargs["cwd"], folder)

    def test_same_window_cannot_launch_a_second_training_process(self):
        home = Home.__new__(Home)
        home.jobs = {}
        home.note = Mock()
        with patch("launcher.launch") as spawn:
            spawn.return_value.poll.return_value = None
            home.open(4)
            home.open(4)
            spawn.assert_called_once_with(4)
            home.open(7)
            self.assertEqual(spawn.call_count, 2)
            home.jobs[4].poll.return_value = 0
            home.open(4)
            self.assertEqual(spawn.call_count, 3)

    def test_table_reuses_verified_version_and_waits_for_startup(self):
        import web
        home = Home.__new__(Home)
        home.jobs, home.note = {}, Mock()
        runtime = Path(self.enterContext(TemporaryDirectory()))
        self.enterContext(patch.object(web, "RUNTIME", runtime))
        self.addCleanup(home._release_table)
        marker = Mock()
        marker.read_text.return_value = json.dumps(dict(port=12345, instance="old"))
        with patch.object(web, "INSTANCE", marker), patch.object(
                web.http.client, "HTTPConnection") as connect, patch(
                "launcher.webbrowser.open") as browser, patch("launcher.launch") as spawn:
            response = connect.return_value.getresponse.return_value
            response.status = 200
            response.read.return_value = json.dumps(dict(
                app="CardLab", instance="old", web=web.WEB_VERSION-1)).encode()
            spawn.return_value.poll.return_value = None
            home.open(1)
            home.open(1)
            second = Home.__new__(Home)
            second.jobs, second.note = {}, Mock()
            self.addCleanup(second._release_table)
            second.open(1)
            spawn.assert_called_once_with(1)
            browser.assert_not_called()
            marker.read_text.return_value = json.dumps(dict(port=12346, instance="current"))
            response.read.return_value = json.dumps(dict(
                app="CardLab", instance="current", web=web.WEB_VERSION)).encode()
            home.open(1)
            browser.assert_called_once_with("http://127.0.0.1:12346/")
            # A newly opened launcher can also reuse a server it did not spawn.
            browser.return_value = False
            second.open(1)
            self.assertIn("http://127.0.0.1:12346/", second.note.configure.call_args.kwargs["text"])
            spawn.assert_called_once_with(1)

    def test_live_launcher_can_upgrade_without_stopping_old_match(self):
        import web
        home = Home.__new__(Home)
        runtime = Path(self.enterContext(TemporaryDirectory()))
        self.enterContext(patch.object(web, "RUNTIME", runtime))
        self.addCleanup(home._release_table)
        previous = Mock()
        previous.poll.return_value = None
        home.jobs, home.note = {1: previous}, Mock()
        home._web_stamp = -1
        home._table_version = web.WEB_VERSION-1
        with patch("launcher.importlib.reload") as refresh, patch.object(
                web, "existing_url", return_value=None), patch("launcher.launch") as spawn:
            spawn.return_value.poll.return_value = None
            home.open(1)
            home.open(1)
            refresh.assert_called_once_with(web)
            spawn.assert_called_once_with(1)
            previous.terminate.assert_not_called()
            previous.kill.assert_not_called()
            self.assertIs(home.jobs[1], spawn.return_value)


if __name__ == "__main__":
    unittest.main()
