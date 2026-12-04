using Godot;

namespace Hanul.Client;

public partial class BattleRelief
{
    private const int CoverCellPixels = 64;
    private const float CoverMargin = 48f;
    private bool[] _coverCells = [];
    private int _coverStride;

    private void ResetTroopCover(int tiles)
    {
        _coverStride = (tiles * BattleScene.PixelsPerTile + CoverCellPixels - 1) / CoverCellPixels;
        _coverCells = new bool[_coverStride * _coverStride];
    }

    private void RegisterTroopCover(Vector2 feet, float radius)
    {
        // A nearby sprite can overlap tall scenery even when its feet fall beyond the footprint.
        float outer = radius + CoverMargin;
        Vector2 lo = (feet - Vector2.One * outer) / CoverCellPixels;
        Vector2 hi = (feet + Vector2.One * outer) / CoverCellPixels;
        int left = Mathf.Clamp(Mathf.FloorToInt(lo.X), 0, _coverStride - 1);
        int right = Mathf.Clamp(Mathf.FloorToInt(hi.X), 0, _coverStride - 1);
        int top = Mathf.Clamp(Mathf.FloorToInt(lo.Y), 0, _coverStride - 1);
        int bottom = Mathf.Clamp(Mathf.FloorToInt(hi.Y), 0, _coverStride - 1);
        for (int row = top; row <= bottom; row++)
        {
            _coverCells.AsSpan(row * _coverStride + left, right - left + 1).Fill(true);
        }
    }

    internal bool NearTroopCover(Vector2 point)
    {
        int x = Mathf.FloorToInt(point.X / CoverCellPixels);
        int y = Mathf.FloorToInt(point.Y / CoverCellPixels);
        return (uint)x < (uint)_coverStride && (uint)y < (uint)_coverStride && _coverCells[y * _coverStride + x];
    }
}
