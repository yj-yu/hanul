using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town's hidden spots: a dead-end lane, steps down to the water, a corner under the wall. A faint glint shows
/// when the hero walks near one that holds something; E (or a click) searches it, and the find opens as an encounter.
/// </summary>
public sealed partial class TownView
{
    private const float SpotSeen = 72f;
    private const float SpotReach = 11f;

    private IReadOnlyList<TownSpot> _spots = Array.Empty<TownSpot>();
    private TownSpot? _atSpot;
    private TownSpot? _pendingSpot;
    private float _spotPuff = -1f;
    private Vector2 _spotPuffAt;

    private void PlaceSpots()
    {
        _spots = _run is { } run ? run.World.TownSpotsOf(_region) : Array.Empty<TownSpot>();
        _atSpot = null;
        _pendingSpot = null;
    }

    private bool SpotFresh(TownSpot spot) => _run!.World.TownSpotFresh(_region, spot.X, spot.Y);

    private static Vector2 SpotPoint(TownSpot spot) => TileCentre(new Vector2I(spot.X, spot.Y));

    /// <summary>The fresh spot within reach of the hero, if any.</summary>
    private TownSpot? SpotNear()
    {
        TownSpot? best = null;
        float bestDistance = SpotReach;
        foreach (TownSpot spot in _spots)
        {
            float d = SpotPoint(spot).DistanceTo(_hero);
            if (d < bestDistance && SpotFresh(spot))
            {
                best = spot;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>The fresh spot under a clicked point, if the hero is close enough to have seen its glint.</summary>
    private TownSpot? SpotAt(Vector2 at)
    {
        foreach (TownSpot spot in _spots)
        {
            Vector2 point = SpotPoint(spot);
            if (point.DistanceTo(at) < 9f && point.DistanceTo(_hero) < SpotSeen && SpotFresh(spot))
            {
                return spot;
            }
        }

        return null;
    }

    private static string SpotPrompt(TownSpot spot) => spot.Kind switch
    {
        "water" => Loc.T("E 물가 계단 밑을 살펴본다"),
        "wall" => Loc.T("E 성벽 모퉁이를 살펴본다"),
        _ => Loc.T("E 막다른 골목 끝을 살펴본다"),
    };

    private void SearchSpot(TownSpot spot)
    {
        if (_run!.Hero is not { } hero || _run.World.TownSpotObstacle(hero, _region, spot.X, spot.Y) is { } why)
        {
            GameAudio.Play("error_004", -12f, 100);
            return;
        }

        ClearWalk();
        GameAudio.Play("cloth2", -8f, 100);
        _spotPuff = 0f;
        _spotPuffAt = SpotPoint(spot);
        _run.SearchTownSpot(_region, spot.X, spot.Y);
    }

    /// <summary>For screenshots (--town-spot): sets the hero beside the nearest fresh spot and looks at it.</summary>
    public void SpotForScreenshot()
    {
        TownSpot? pick = null;
        foreach (TownSpot spot in _spots)
        {
            if (SpotFresh(spot) && (pick is null || SpotPoint(spot).DistanceSquaredTo(_hero) < SpotPoint(pick.Value).DistanceSquaredTo(_hero)))
            {
                pick = spot;
            }
        }

        if (pick is { } at)
        {
            _hero = SpotPoint(at) + new Vector2(6, 2);
            _camera = _hero - new Vector2(Width / _zoom / 2f, Height / _zoom / 2f);
            ClampCamera();
        }
    }

    private void UpdateSpots(float delta)
    {
        if (_spotPuff >= 0f)
        {
            _spotPuff += delta;
            if (_spotPuff > 0.8f)
            {
                _spotPuff = -1f;
            }
        }
    }

    /// <summary>Glints over the fresh spots the hero is near, and a puff of dust where one was just searched.</summary>
    private void PaintSpots(Node2D canvas)
    {
        if (_run is null)
        {
            return;
        }

        foreach (TownSpot spot in _spots)
        {
            Vector2 at = SpotPoint(spot);
            float d = at.DistanceTo(_hero);
            if (d > SpotSeen || !SpotFresh(spot))
            {
                continue;
            }

            float near = 1f - d / SpotSeen;
            float phase = _time * 2.2f + spot.X * 1.3f + spot.Y * 0.7f;
            float twinkle = Mathf.Max(0f, Mathf.Sin(phase));
            float alpha = near * (0.35f + 0.65f * twinkle * twinkle);
            Vector2 c = at + new Vector2(0, -3 - 2f * Mathf.Sin(phase * 0.5f));
            var gold = new Color(UiPalette.GoldHi, alpha);
            float arm = 1f + 2f * twinkle;
            canvas.DrawRect(new Rect2(c.X - arm, c.Y, arm * 2 + 1, 1), gold);
            canvas.DrawRect(new Rect2(c.X, c.Y - arm, 1, arm * 2 + 1), gold);
            canvas.DrawRect(new Rect2(c.X, c.Y, 1, 1), new Color(1, 1, 1, alpha));
            if (_atSpot is { } here && here == spot)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
                canvas.DrawArc(at + new Vector2(0, 1), 6f + pulse, 0, Mathf.Tau, 16, new Color(UiPalette.GoldHi, 0.35f + 0.3f * pulse), 1f);
            }
        }

        if (_spotPuff >= 0f)
        {
            float t = _spotPuff / 0.8f;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.Tau / 6f + 0.4f;
                Vector2 p = _spotPuffAt + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f) * (3f + 9f * t) - new Vector2(0, 4f * t);
                float size = 2f + 2f * (1f - t);
                canvas.DrawRect(new Rect2(p - new Vector2(size / 2, size / 2), new Vector2(size, size)), new Color(0.82f, 0.74f, 0.6f, 0.6f * (1f - t)));
            }
        }
    }
}
