"""Regression coverage for the shipped peaceful travel atlas contract."""
import json
import tempfile
import unittest
from pathlib import Path

from PIL import Image

from tools.ci.check_hd2d_roster import verify


class TravelRosterTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        sprites = self.root / "client/assets/sprites"
        self.directional = sprites / "directional40"
        self.directional.mkdir(parents=True)
        cultures = self.root / "content/core/cultures"
        cultures.mkdir(parents=True)
        (cultures / "test.json").write_text(json.dumps({"id": "core:culture/test"}), encoding="utf-8")
        (sprites / "atlas.json").write_text(json.dumps({
            "frameSize": 40, "sheets": {"core:culture/test#general": "general_test.png"}
        }), encoding="utf-8")
        for heading in ("front", "rear"):
            self.sheet(f"general_test_{heading}", 800, 160)
            for body, gender in (("f", "female"), ("m", "male")):
                self.sheet(f"general_test_{body}_{heading}", 800, 160)
                self.sheet(f"folk_test_commoner_{gender}_{heading}", 800, 160)
                self.sheet(f"story_test_{body}_{heading}", 360, 40)

    def sheet(self, stem, width, height):
        path = self.directional / f"{stem}.png"
        Image.new("RGBA", (width, height), (90, 120, 150, 255)).save(path)
        path.with_suffix(".png.import").write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")

    def test_matching_single_and_four_row_pairs_are_accepted(self):
        self.sheet("story_test_m_front", 360, 160)
        self.sheet("story_test_m_rear", 360, 160)
        self.assertEqual(verify(self.root), (14, []))

    def test_mismatched_valid_rows_are_rejected_in_either_heading(self):
        for heading in ("front", "rear"):
            with self.subTest(heading=heading):
                self.sheet("story_test_f_front", 360, 40)
                self.sheet("story_test_f_rear", 360, 40)
                self.sheet(f"story_test_f_{heading}", 360, 160)
                _, errors = verify(self.root)
                self.assertEqual(len(errors), 1)
                self.assertIn("story_test_f_front.png / story_test_f_rear.png", errors[0])
                self.assertIn("matching palette rows", errors[0])

    def test_missing_or_invalid_heading_keeps_specific_error(self):
        rear = self.directional / "story_test_f_rear.png"
        rear.unlink()
        self.assertEqual(verify(self.root)[1], ["story_test_f_rear.png: missing native PNG"])
        self.sheet("story_test_f_rear", 360, 80)
        errors = verify(self.root)[1]
        self.assertEqual(len(errors), 1)
        self.assertIn("360x80, expected", errors[0])


if __name__ == "__main__":
    unittest.main()
