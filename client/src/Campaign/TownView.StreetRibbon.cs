using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // WalkStep consumes the front of the planned path. Keep its original distances
    // so passing a tile never shifts the next wing to a different paving stone.
    private Vector2[]? _streetWalk;
    private float[]? _streetDistances;

    private void ClearStreetWalk()
    {
        _streetWalk = null;
        _streetDistances = null;
    }

    private void LightStreetWalk()
    {
        if (_walkPath.Count == 0) return;
        SetStreetWalk([_hero, .. _walkPath]);
    }

    private void SetStreetWalk(Vector2[] lane)
    {
        _streetWalk = lane;
        _streetDistances = new float[_streetWalk.Length];
        for (int i = 1; i < _streetWalk.Length; i++)
            _streetDistances[i] = _streetDistances[i - 1] + _streetWalk[i - 1].DistanceTo(_streetWalk[i]);
    }

    private float StreetProgress()
    {
        if (_streetWalk == null || _streetDistances == null || Building || InnOpen)
            return -1f;
        if (HasDetour) return CanOpenTownGuide ? 0f : -1f;
        if (_walkPath.Count == 0) return -1f;
        int next = _streetWalk.Length - _walkPath.Count;
        if (next <= 0 || _streetWalk[next] != _walkPath[0]) return -1f;
        return Mathf.Max(0f, _streetDistances[next] - _hero.DistanceTo(_walkPath[0]));
    }

    private void DrawFlatStreetWalk(Node2D canvas)
    {
        float passed = StreetProgress();
        if (passed < 0f || _streetWalk == null || _streetDistances == null) return;
        const float step = 37f * TownSpatialView.StreetRibbonScale;
        float mark = step * 0.5f;
        for (int i = 1; i < _streetWalk.Length; i++)
        {
            Vector2 a = _streetWalk[i - 1];
            Vector2 heading = a.DirectionTo(_streetWalk[i]);
            Vector2 wing = heading.Orthogonal() * 4f;
            for (; mark < _streetDistances[i]; mark += step)
            {
                if (mark < passed + 10f || mark > _streetDistances[^1] - 1f) continue;
                Vector2 tip = a + heading * (mark - _streetDistances[i - 1]);
                Vector2 tail = tip - heading * 3f;
                canvas.DrawLine(tail - wing, tip, UiPalette.Void, 2.6f);
                canvas.DrawLine(tail + wing, tip, UiPalette.Void, 2.6f);
                canvas.DrawLine(tail - wing, tip, UiPalette.GoldHi, 1.4f);
                canvas.DrawLine(tail + wing, tip, UiPalette.GoldHi, 1.4f);
            }
        }
    }
}
