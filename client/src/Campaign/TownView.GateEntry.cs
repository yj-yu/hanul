using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private float _distanceFromLanding;
    private GateFrame? _incomingGate;
    internal GateFrame? IncomingGate
    {
        private get => _incomingGate;
        set
        {
            _incomingGate = value;
            if (value is { Surveyed: true, Party: { } party }) MeetPartyAtGate(party);
            // The field supplies its frame after Enter has placed residents
            // and planned the walk, before either scene can take another step.
            if (value is not { StoneInset: > 0f } frame || _streetSurvey is not { } gate
                || Inside || _hero != gate.Landing || _run is not { WalkToVenue: null, ReturnToPost: null }
                || _walkPath.Count > 0 && _walkPath[0] != TileCentre(gate.Arch)) return;
            var stone = gate.Landing + (Vector2)gate.Inward * frame.StoneInset;
            if (!ClearGateStone(gate, stone)) return;
            _hero = stone;
            _distanceFromLanding = frame.StoneInset;
        }
    }

    // Only the first straight stride belongs to both scenes. Stay on the
    // original landing tile, even if the last stride reached the arch.
    private float LastGateStep(GateSurvey gate, Vector2 foot)
    {
        Vector2 offset = foot - gate.Landing;
        if (_distanceFromLanding > Tile || Mathf.Abs(offset.Cross(gate.Inward)) > .5f) return 0f;
        float advance = offset.Dot(gate.Inward);
        float inset = Mathf.Min(advance, Tile * .5f - .5f);
        if (inset <= 0f) return 0f;
        Vector2 stone = gate.Landing + (Vector2)gate.Inward * inset;
        return ClearGateStone(gate, stone) ? inset : 0f;
    }

    private bool ClearGateStone(GateSurvey gate, Vector2 stone) =>
        TileOf(stone) == TileOf(gate.Landing) && ClearPost(stone) && ClearOfResidents(stone)
        && !gate.NearGatePost(stone, 10f)
        && !gate.GateStands.Any(stand => (stand.Feet + Vector2.Up * 9f).DistanceSquaredTo(stone) < 12f * 12f);
}
