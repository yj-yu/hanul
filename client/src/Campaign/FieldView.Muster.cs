using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal Army? GateCompany => !OnWay && GateArmy() is { State: ArmyState.Idle } guard ? guard : null;

    // Entering from the map or finishing the march with the same company.
    private Army? _sortieCompany;
    private bool ChoosingSortie => _sortieCompany != null && _sortieCompany == GateCompany
        && _run is { Autoplay: false, AwaitingBattle: null, AutoResolvingBattle: null } run
        && run.Commands(_sortieCompany);

    private void MarchFromGate(Army army, int destination)
    {
        if (!ChoosingSortie || army != _sortieCompany || _run!.PendingArmyManeuver(army.Id) != null) return;
        // Use the same clock and order as walking to the roadside milestone.
        // ProcessWay picks up the actual first leg once the command is consumed.
        _run.March(army.Id, _run.World.RegionData(destination).Id);
        StepPausedField(_run);
        CancelFieldWalk();
        GameAudio.UiConfirm();
    }

    // A homecoming is a view of the current army, never a saved copy of its strength.
    private Army? GateArmy()
    {
        if (Peek || !_hasTown || _sea || _run?.Hero is not { IsAlive: true, Army: >= 0 } hero
            || _run.World.ArmyById(hero.Army) is not { State: ArmyState.Idle or ArmyState.InBattle, AtSea: false, IsAlive: true } army
            || army.General != hero.Id || army.Node != _region) return null;
        return army;
    }

    // Keep a fight at the gate in the landscape only when our commander
    // is standing there and personally involved in that exact encounter.
    private Army? GateContact
    {
        get
        {
            if (OnWay || _run == null || (_run.AutoResolvingBattle ?? _run.AwaitingBattle) is not { } fight
                || fight.Region != _region || InteractionOpen || _hero.DistanceSquaredTo(_gate) > 100f * 100f
                || GateArmy() is not { State: ArmyState.InBattle } own) return null;
            int enemy = fight.ArmyA == own.Id ? fight.ArmyB : fight.ArmyB == own.Id ? fight.ArmyA : -1;
            return enemy >= 0 ? _run.World.ArmyById(enemy) : null;
        }
    }

    internal const int GatePlaces = 12;
    private readonly List<Vector2> _musterFeet = new(GatePlaces);
    private MeshInstance3D? _rankLines;
    private int _lineCount;
    private (Army Army, Vector2 Feet, float Side)? _musterFlag;
    private readonly List<Vector2> _siegeFeet = new(OpposingLimit);
    private bool _siegePlaced;
    private (Army Army, int Tick, Army? Contact, Army? Enemy)? _gateSample;
    private (int Branch, Vector2[] Lane)? _gateLane;
    private const float GateMarchScale = 58f;
    private (CampaignRun? Run, int Region, Vector2[]? Road, FieldRelief? Relief, bool Sortie) _musterLayout;

    private int PlaceMuster(int count)
    {
        // Roads are regenerated on each entry. Test the shoulders once per layout,
        // even if the player circles the stationary files with the camera.
        var layout = (_run, _region, _roads.Count == 0 ? null : _roads[0], _mountainRelief, FromBarracks);
        if (_musterLayout != layout)
        {
            _musterLayout = layout;
            _musterFeet.Clear();
            _lineCount = 0;
            _gateFileSample = null;
            _siegePlaced = false;
            _gateSample = null;
            _gateLane = null;
            if (FromBarracks) LaySortieRanks();
            if (_musterFeet.Count == 0) LayHomeRanks();
        }
        return Math.Min(count, _musterFeet.Count);
    }

    private void LayHomeRanks()
    {
        // Fit two contiguous ranks on one shoulder, away from the
        // fish rack and traffic. Even a small courtyard should read as
        // one formation, not scattered posts among the trees.
        int firstSide = _rackFeet is { } rack && rack.X > _gate.X ? -1 : 1;
        for (int pass = 0; pass < 2; pass++)
        {
            int side = pass == 0 ? firstSide : -firstSide;
            for (int row = 0; row < 2; row++)
            for (int file = 0; file < 6 && _musterFeet.Count < GatePlaces; file++)
            {
                Vector2 at = _gate + new Vector2(side * (40 + file * 16 - row * 8), 14 + row * 18);
                if (ClearMusterFoot(at)) _musterFeet.Add(at);
            }
            if (_musterFeet.Count >= 9) break;
        }
    }

    private bool ClearMusterFoot(Vector2 at) => Walkable(at) && !IsWater(at) && !NearRoad(at, 12f)
        && !_solid.Exists(rect => rect.Grow(8f).HasPoint(at))
        && !_sites.Exists(site => site.Feet.DistanceSquaredTo(at) < 32 * 32)
        && !_townLights.Exists(light => light.Feet.DistanceSquaredTo(at) < 16 * 16)
        && !_decor.Exists(piece => piece.Feet.DistanceSquaredTo(at) < 14 * 14)
        && !(_rackFeet is { } rack && rack.DistanceSquaredTo(at) < 24 * 24);

    // Read the actual final stretch of the road. A diversion, turn or
    // withdrawal on the next tick must take the standard away with it.
    private Army? GateOpposition(Army own)
    {
        var world = _run!.World;
        // The HUD can pick up a pending fight one frame after the tick that
        // stopped both armies. Recheck it even while the clock is held.
        Army? contact = GateContact;
        if (_gateSample is { } last && last.Army == own && last.Tick == world.Tick && last.Contact == contact)
            return last.Enemy;
        Army? rival = contact ?? Besieger(own, world);
        if (rival is { Node: < 0 }) PlaceIncoming(rival, world);
        else if (rival != null) PlaceBesieger();
        _gateSample = (own, world.Tick, contact, rival);
        return rival;
    }

    private Army? Besieger(Army own, CampaignWorld world)
    {
        if (world.SideOf(own) != world.Regions[_region].Owner) return null;
        Army? strongest = null;
        Army? incoming = null;
        float distance = 4f;
        for (int i = 0; i < world.Armies.Count; i++)
        {
            Army other = world.Armies[i];
            if (other.Node < 0 && other.EdgeTo == _region && other.State == ArmyState.Marching
                && other.IsAlive && !other.AtSea && world.Hostile(own, other))
            {
                float left = (float)(world.LinkLength(other.EdgeFrom, _region) - other.Progress).ToDouble();
                if (left < distance) { incoming = other; distance = left; }
            }
            if (other.Node != _region || !other.IsAlive || other.AtSea || other.Raiding
                || other.State != ArmyState.Idle || world.SideOf(other) < 0
                || other.Strength < CampaignWorld.MinCaptureStrength || !world.Hostile(own, other)) continue;
            if (strongest == null || other.Strength > strongest.Strength) strongest = other;
        }
        return strongest ?? incoming;
    }

    private void PlaceIncoming(Army other, CampaignWorld world)
    {
        _siegePlaced = false;
        _siegeFeet.Clear();
        if (other.EdgeTo != _region) return;
        int index = _exits.FindIndex(e => e.Region == other.EdgeFrom);
        if (index < 0 || index >= _roads.Count) return;
        if (_gateLane == null || _gateLane.Value.Branch != index) _gateLane = (index, BranchLane(index));
        Vector2[] lane = _gateLane.Value.Lane;
        float remaining = (float)(world.LinkLength(other.EdgeFrom, _region) - other.Progress).ToDouble();
        // Leave room on the approach for the two home ranks. Keep
        // measuring along the incoming road through the bend.
        float next = 139f + Mathf.Max(0, remaining - 1f) * GateMarchScale;
        for (int i = 1; i < lane.Length && _siegeFeet.Count < OpposingLimit; i++)
        {
            Vector2 step = lane[i] - lane[i - 1];
            float length = step.Length();
            if (length < .01f) continue;
            for (; next <= length && _siegeFeet.Count < OpposingLimit; next += FileSpacing)
            {
                Vector2 at = lane[i - 1] + step * (next / length);
                if (Walkable(at) && at.DistanceSquaredTo(_gate) > 52f * 52f) _siegeFeet.Add(at);
            }
            next -= length;
        }
    }

    private void PlaceBesieger()
    {
        if (_siegePlaced) return;
        // Form a second line beyond the original gate watch, on the far
        // shoulder. Keep every slot of the returning company intact.
        _siegePlaced = true;
        _siegeFeet.Clear();
        for (int row = 0; row < 4 && _siegeFeet.Count < OpposingLimit; row++)
        for (int file = 0; file < 6 && _siegeFeet.Count < OpposingLimit; file++)
        for (int side = -1; side <= 1 && _siegeFeet.Count < OpposingLimit; side += 2)
        {
            Vector2 at = _gate + new Vector2(side * (30 + file * 18 + row % 2 * 4), 112 + row * 20);
            if (ClearMusterFoot(at) && !_musterFeet.Exists(p => p.DistanceSquaredTo(at) < 17 * 17)) _siegeFeet.Add(at);
        }
    }
}
