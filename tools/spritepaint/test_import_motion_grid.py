"""Regression checks for the direction-aware motion import review report."""
import unittest

from PIL import Image, ImageDraw

from import_motion_grid import normalize_group


def pose(left):
    tile = Image.new('RGBA', (40, 40))
    draw = ImageDraw.Draw(tile)
    draw.rectangle((14, 6, 25, 25), fill='#a37857')
    draw.rectangle((14 if left else 20, 26, 19 if left else 25, 33), fill='#42334d')
    return tile


class MotionGridTests(unittest.TestCase):
    def review(self, rows, rear_walk):
        frames = []
        for row, poses in enumerate(rows):
            for col, left in enumerate(poses):
                tile = pose(left)
                frames.append((row, col, tile, tile.getbbox(), None))
        output = Image.new('RGBA', (80, 40 * len(rows)))
        counts = {'ready': 0, 'needs_review': 0}
        warnings = []
        normalize_group(frames, 0, 40, 40, output, counts, warnings, rear_walk=rear_walk)
        return counts, warnings

    def test_repeated_rear_walk_is_flagged(self):
        counts, warnings = self.review([[True, False], [True, True], [True, True], [False, False]], True)
        self.assertEqual({'ready': 7, 'needs_review': 1}, counts)
        self.assertEqual([{'row': 2, 'column': 2, 'issue': 'repeated_walk_silhouette',
                           'matches_column': 1}], warnings)

    def test_each_direction_has_its_own_pose_history(self):
        counts, warnings = self.review([[True, False], [True, False], [True, True], [False, False]], True)
        self.assertEqual({'ready': 8, 'needs_review': 0}, counts)
        self.assertEqual([], warnings)

    def test_legacy_three_row_action_is_not_a_rear_walk(self):
        counts, warnings = self.review([[True, True], [True, True], [False, False]], False)
        self.assertEqual({'ready': 5, 'needs_review': 1}, counts)
        self.assertEqual([{'row': 1, 'column': 2, 'issue': 'repeated_walk_silhouette',
                           'matches_column': 1}], warnings)


if __name__ == '__main__':
    unittest.main()
