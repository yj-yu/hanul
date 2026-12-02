namespace Hanul.Shared.Presentation;

/// <summary>Visual stride distance between two rendered battle snapshots, independent of movement intent.</summary>
public struct BattleWalkPhase
{
    private float _start;
    private float _step;

    public readonly bool IsMoving => _step > 0.001f;

    /// <param name="distance">Nonnegative distance in presentation pixels between snapshots.</param>
    public void Advance(float distance)
    {
        _start += _step;
        _step = distance;
    }

    public readonly float DistanceAt(float alpha) => _start + _step * alpha;
}
