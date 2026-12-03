namespace Hanul.Shared.Presentation;

/// <summary>Visual stride distance between two rendered battle snapshots, independent of movement intent.</summary>
public struct BattleWalkPhase
{
    private const float MovementEpsilon = 0.001f;
    private float _start;
    private float _step;

    public readonly bool IsMoving => _step > 0f;

    /// <param name="distance">Nonnegative distance in presentation pixels between snapshots.</param>
    public void Advance(float distance)
    {
        _start += _step;
        // Displacements that are treated as idle must not accumulate hidden gait progress.
        _step = distance > MovementEpsilon ? distance : 0f;
    }

    public readonly float DistanceAt(float alpha) => _start + _step * alpha;
}
