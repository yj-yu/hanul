using System.Linq;
using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly record struct GroundStamp(TownPlan Plan, ulong Signature, bool Walled, int CenterX, int CenterY,
        TownSheets? Sheets, GroundArt? Art, string Terrain, ulong Seed, bool SoftStreets, string? Season);

    private GroundStamp? _groundStamp;
    private TownTile[] _groundTiles = [];
    private int[] _groundOccupancy = [];

    // Reuse only the last floor. The town plan can change in place while the hero is away.
    private void RefreshGround(TownPlan plan, string terrain, ulong seed, bool softStreets)
    {
        var stamp = new GroundStamp(plan, _signature, plan.Walled, plan.CenterX, plan.CenterY,
            _sheets, _groundArt, terrain, seed, softStreets, SeasonOverride ?? _run?.World.CurrentSeason?.Id);
        if (_groundStamp == stamp && _ground is not null && GodotObject.IsInstanceValid(_ground)
            && _groundTiles.SequenceEqual(plan.Tiles) && _groundOccupancy.SequenceEqual(_occupancy))
        {
            return;
        }

        _ground = Autumnal(TownGround.Compose(plan, _sheets, _groundArt, terrain, seed, _occupancy, softStreets), seed);
        _groundStamp = stamp;
        _groundTiles = (TownTile[])plan.Tiles.Clone();
        _groundOccupancy = (int[])_occupancy.Clone();
    }
}
