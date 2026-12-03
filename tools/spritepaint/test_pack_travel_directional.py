import tempfile
import unittest
from pathlib import Path

from PIL import Image

from pack_travel_directional import pack_travel


class PackTravelTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.output = Path(self.temp.name)
        self.atlas = Image.new('RGBA', (320, 160))
        for row in range(2):
            for col in range(8):
                self.atlas.paste((200, 90, 40, 255), (col * 40 + 12 + col, row * 40 + 10,
                                                     col * 40 + 16 + col, row * 40 + 30))

    def pack(self):
        pack_travel(self.atlas, self.output, 'test_f')

    def test_valid_pair_keeps_frame_contract_and_idle_fallback(self):
        self.pack()
        for direction in ('front', 'rear'):
            path = self.output / f'story_test_f_{direction}.png'
            with Image.open(path) as sheet:
                self.assertEqual(sheet.size, (360, 40))
                self.assertEqual(sheet.crop((0, 0, 40, 40)).tobytes(),
                                 sheet.crop((40, 0, 80, 40)).tobytes())
                self.assertEqual(sheet.getchannel('A').getbbox()[3], 40)
            self.assertTrue(path.with_suffix('.png.import').is_file())

    def test_bad_rear_preserves_both_existing_sheets(self):
        self.pack()
        before = {p.name: p.read_bytes() for p in self.output.iterdir()}
        self.atlas.paste((0, 0, 0, 0), (0, 40, 40, 80))
        with self.assertRaisesRegex(ValueError, 'rear: incomplete walk cycle'):
            self.pack()
        self.assertEqual(before, {p.name: p.read_bytes() for p in self.output.iterdir()})

    def test_hidden_rgb_does_not_count_as_motion(self):
        for col in range(8):
            self.atlas.paste((col, 0, 0, 0), (col * 40, 40, (col + 1) * 40, 80))
            self.atlas.paste((200, 90, 40, 255), (col * 40 + 12, 50, col * 40 + 16, 70))
        with self.assertRaisesRegex(ValueError, 'rear: incomplete walk cycle after floor alignment'):
            self.pack()
        self.assertEqual(list(self.output.iterdir()), [])

    def test_vertical_jitter_alone_does_not_count_as_motion(self):
        self.atlas.paste((0, 0, 0, 0), (0, 40, 320, 80))
        for col in range(8):
            self.atlas.paste((200, 90, 40, 255), (col * 40 + 12, 50 + col, col * 40 + 16, 70 + col))
        with self.assertRaisesRegex(ValueError, 'rear: incomplete walk cycle after floor alignment'):
            self.pack()


if __name__ == '__main__':
    unittest.main()
