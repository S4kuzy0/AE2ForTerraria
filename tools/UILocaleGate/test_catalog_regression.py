"""Tiny synthetic HJSON/C# fixtures; no game files or player data needed."""
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
from pathlib import Path
import json
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from checkkeys import check


class CatalogFixtures(unittest.TestCase):
    def check_fixture(self, english, chinese):
        with tempfile.TemporaryDirectory() as temp, redirect_stdout(StringIO()), redirect_stderr(StringIO()) as err:
            root = Path(temp)
            directory = root / "Localization"
            directory.mkdir()
            for culture, values in (("en-US",english),("zh-Hans",chinese)):
                (directory / f"{culture}_Mods.AE2ForTerraria.hjson").write_text(json.dumps({"UI":values}), encoding="utf-8")
            (root / "Panel.cs").write_text('class Panel { string Label() => ModText.Format("Jobs","任务 {0}",1); }', encoding="utf-8")
            return check(root), err.getvalue()

    def test_good(self):
        self.assertEqual(self.check_fixture({"Jobs":"Jobs: {0}"},{"Jobs":"任务：{0}"}), (True,""))

    def test_missing_english_key(self):
        ok, text = self.check_fixture({}, {"Jobs":"任务：{0}"})
        self.assertFalse(ok)
        self.assertIn("en-US: code references missing UI.Jobs",text)

    def test_wrong_english_placeholder(self):
        ok, text = self.check_fixture({"Jobs":"Jobs: {1}"},{"Jobs":"任务：{0}"})
        self.assertFalse(ok)
        self.assertIn("format indices differ",text)

    def test_both_catalogues_diverge_from_csharp(self):
        ok, text = self.check_fixture({"Jobs":"Jobs: {1}"},{"Jobs":"任务：{1}"})
        self.assertFalse(ok)
        self.assertIn("differ from the C# fallback",text)

if __name__ == "__main__":
    unittest.main()
