using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Client-side surface shared by the terrain, road, actors and pointer.</summary>
internal sealed class FieldRelief
{
    private readonly Vector2[] _trail;
    private readonly Terrain _terrain;
    private readonly Func<Vector2, bool>? _levelGround;
    private float[]? _levels;
    private Vector2 _origin;
    private Vector2 _spacing;
    private int _columns;
    private int _rows;
    internal float ValleySide { get; }
    internal bool MountainPass => _trail.Length != 0;

    internal FieldRelief(Terrain terrain, Vector2[] trail, float valleySide, Func<Vector2, bool>? levelGround = null)
    {
        _terrain = terrain;
        _trail = trail;
        ValleySide = valleySide;
        _levelGround = levelGround;
    }

    internal float TrailY(float x)
    {
        float t = Mathf.Clamp((x - _trail[0].X) / (_trail[^1].X - _trail[0].X), 0f, 1f) * (_trail.Length - 1);
        int i = Math.Min((int)t, _trail.Length - 2);
        return Mathf.Lerp(_trail[i].Y, _trail[i + 1].Y, t - i);
    }

    internal bool OnLedge(Vector2 at)
    {
        float across = (at.Y - TrailY(at.X)) * ValleySide;
        return across >= -51f && across <= 48f;
    }

    internal void Cache(Vector2 origin, Vector2 end, int columns, int rows)
    {
        if (MountainPass)
        {
            return;
        }

        _origin = origin;
        _spacing = (end - origin) / new Vector2(columns - 1, rows - 1);
        _columns = columns;
        _rows = rows;
        var levels = new float[columns * rows];
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                levels[y * columns + x] = Sample(origin + new Vector2(x, y) * _spacing);
            }
        }
        _levels = levels;
    }

    internal float Height(Vector2 at)
    {
        if (_levels is not { } levels)
        {
            return Sample(at);
        }

        Vector2 cell = ((at - _origin) / _spacing).Clamp(Vector2.Zero, new Vector2(_columns - 1, _rows - 1));
        int x = Math.Min((int)cell.X, _columns - 2);
        int y = Math.Min((int)cell.Y, _rows - 2);
        int index = y * _columns + x;
        float near = Mathf.Lerp(levels[index], levels[index + 1], cell.X - x);
        float far = Mathf.Lerp(levels[index + _columns], levels[index + _columns + 1], cell.X - x);
        return Mathf.Lerp(near, far, cell.Y - y);
    }

    private float Sample(Vector2 at)
    {
        if (MountainPass)
        {
            float d = (at.Y - TrailY(at.X)) * ValleySide;
            float ridge = Mathf.Sin(at.X * 0.0105f) * 25f + Mathf.Sin(at.X * 0.022f) * 11f;
            float plateau = Mathf.Sin(at.X * 0.0035f - 0.5f) * 39f + Mathf.Sin(at.X * 0.008f) * 12f;
            float lip = 39f + Mathf.Sin(at.X * 0.031f) * 5f;
            float fracture = Mathf.Sin(at.X * 0.057f + d * 0.045f) * 7f + Mathf.Sin(at.X * 0.109f - d * 0.14f) * 3f;
            float gorge = (-125f + fracture) * Mathf.SmoothStep(lip, lip + 63f, d);
            float back = (92f + ridge + fracture * 1.3f) * Mathf.SmoothStep(45f, 146f, -d);
            float far = (101f + ridge * 2.3f) * Mathf.SmoothStep(181f, 330f, d);
            return plateau + gorge + back + far;
        }

        float amplitude = _terrain switch
        {
            Terrain.Mountain => 42f,
            Terrain.Hills => 32f,
            Terrain.Desert => 24f,
            Terrain.Forest or Terrain.Jungle => 22f,
            Terrain.Coast => 16f,
            Terrain.River => 12f,
            _ => 15f,
        };
        if (_levelGround?.Invoke(at) is true)
        {
            return 0f;
        }

        float hills = _terrain switch
        {
            Terrain.Desert => Mathf.Sin(at.Y * 0.036f + at.X * 0.012f + 0.9f * Mathf.Sin(at.X * 0.026f)),
            Terrain.Coast => Mathf.Sin(at.X * 0.013f + at.Y * 0.026f) * Mathf.Cos(at.X * 0.008f),
            Terrain.Steppe => 0.62f * Mathf.Sin(at.X * 0.016f + at.Y * 0.011f),
            Terrain.River => Mathf.Sin(at.X * 0.022f) * Mathf.Sin(at.Y * 0.029f),
            _ => Mathf.Sin(at.X * 0.014f + Mathf.Sin(at.Y * 0.024f)) * Mathf.Cos(at.Y * 0.015f - at.X * 0.005f),
        };
        return amplitude * (0.36f + 0.64f * hills) * 0.7f;
    }
}
