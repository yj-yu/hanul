using System.Linq;
using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly record struct GroundStamp(TownPlan Plan, ulong Signature, bool Walled, int CenterX, int CenterY,
        TownSheets? Sheets, GroundArt? Art, string Terrain, ulong Seed, bool SoftStreets, string? Season);

    private sealed record GroundPreparation(GroundStamp Stamp, TownTile[] Tiles, int[] Occupancy,
        CancellationTokenSource Stop, Task<TownGround.PaintedGround> Paint);

    private GroundPreparation? _preparingGround;
    private GroundStamp? _groundStamp;
    private TownTile[] _groundTiles = [];
    private int[] _groundOccupancy = [];

    // A quick load creates a new plan object even at the same doorstep.
    // Lend only the painted floor, never the old camera, lamps or occupants.
    private sealed record Paving(GroundStamp Stamp, TownTile[] Tiles, int[] Occupancy, ImageTexture Texture);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CampaignRun, Paving> PavingLoans = new();

    internal void OfferPaving(CampaignRun next)
    {
        if (_groundStamp is not { } stamp || _ground is not { } texture || _run == null
            || _run.World.Seed != next.World.Seed || !next.RestoresStreet(_region, stamp.Signature)) return;
        PavingLoans.Add(next, new Paving(stamp, _groundTiles, _groundOccupancy, texture));
    }

    private void TakePaving(CampaignRun run, GroundStamp stamp, int[] occupancy)
    {
        if (!PavingLoans.TryGetValue(run, out var loan)) return;
        PavingLoans.Remove(run);
        if (loan.Stamp.Plan.Width != stamp.Plan.Width || loan.Stamp.Plan.Height != stamp.Plan.Height
            || (loan.Stamp with { Plan = stamp.Plan }) != stamp || !GodotObject.IsInstanceValid(loan.Texture)
            || !loan.Tiles.SequenceEqual(stamp.Plan.Tiles) || !loan.Occupancy.SequenceEqual(occupancy)) return;
        _ground = loan.Texture;
        _groundStamp = stamp;
        _groundTiles = loan.Tiles;
        _groundOccupancy = loan.Occupancy;
    }

    // Called once on approach. TownPlanOf also serves the gate's venue lookup and only caches a drawn plan.
    internal bool PrepareGround(CampaignRun run, int region)
    {
        CampaignWorld world = run.World;
        if (Active || (uint)region >= (uint)world.RegionCount || world.IsSea(region)) return true;
        if (_preparingGround is { Paint.IsCompleted: false }) return false;

        TownPlan plan = world.TownPlanOf(region);
        var data = world.RegionData(region);
        TownSheets? sheets = TownSheets.For(data.Culture.Name) ?? TownSheets.For("cheonwon");
        string terrain = data.Terrain.ToString().ToLowerInvariant();
        ulong seed = world.Seed * 31 + (ulong)region;
        bool softStreets = TownGround.HasSoftStreets(world.Content.TownStyleOf(data.Culture)?.Street);
        var stamp = new GroundStamp(plan, Signature(plan), plan.Walled, plan.CenterX, plan.CenterY,
            sheets, GroundAtlas, terrain, seed, softStreets, SeasonOverride ?? world.CurrentSeason?.Id);
        int[] occupancy = plan.Occupancy(world.StructureList);
        if (_groundStamp == null) TakePaving(run, stamp, occupancy);
        // Skipping an opening plate can leave a finished floor waiting for
        // this same gate. Do not throw it away on the first approach.
        if (_preparingGround is { Paint.IsCompletedSuccessfully: true, Stop.IsCancellationRequested: false } ready
            && ready.Stamp == stamp && ready.Tiles.SequenceEqual(plan.Tiles)
            && ready.Occupancy.SequenceEqual(occupancy)) return true;

        if (_firstStreet == (run, region) && (_slicingFirstStreet || _streetLayout != null) && GroundCurrent(stamp, occupancy))
            return true;

        CancelGroundPreparation();
        if (GroundCurrent(stamp, occupancy)) return true;

        TownPlan snapshot = plan.Clone();
        var stop = new CancellationTokenSource();
        var paint = TownGround.Prepare(snapshot, sheets, GroundAtlas, terrain, seed, softStreets, stop.Token);
        _preparingGround = new GroundPreparation(stamp, snapshot.Tiles, occupancy, stop, paint);
        return true;
    }

    internal void CancelGroundPreparation()
    {
        _openingResidents = null;
        CancelFirstStreet();
        ReleaseGroundPreparation();
    }

    private void ReleaseGroundPreparation()
    {
        if (_preparingGround is not { } pending) return;
        if (!pending.Paint.IsCompleted)
        {
            // Keep the slot occupied until this row finishes, even on a rapid change of destination.
            pending.Stop.Cancel();
            return;
        }
        if (pending.Paint.Exception is { } failure)
        {
            GD.PushWarning($"Town ground preparation failed: {failure.GetBaseException().Message}");
        }
        pending.Stop.Dispose();
        _preparingGround = null;
    }

    private bool GroundCurrent(GroundStamp stamp, int[] occupancy) =>
        _groundStamp == stamp && _ground is not null && GodotObject.IsInstanceValid(_ground)
        && _groundTiles.SequenceEqual(stamp.Plan.Tiles) && _groundOccupancy.SequenceEqual(occupancy);

    // Reuse only the last floor. The town plan can change in place while the hero is away.
    private void RefreshGround(TownPlan plan, string terrain, ulong seed, bool softStreets)
    {
        var stamp = new GroundStamp(plan, _signature, plan.Walled, plan.CenterX, plan.CenterY,
            _sheets, GroundAtlas, terrain, seed, softStreets, SeasonOverride ?? _run?.World.CurrentSeason?.Id);
        if (_groundStamp == null && _run != null) TakePaving(_run, stamp, _occupancy);
        RefreshGround(stamp, _occupancy);
    }

    private void RefreshGround(GroundStamp stamp, int[] occupancy)
    {
        var plan = stamp.Plan;
        var pending = _preparingGround;
        ReleaseGroundPreparation();
        if (GroundCurrent(stamp, occupancy))
        {
            return;
        }

        // A direct visit, early arrival or changed plan uses the normal compose path without waiting.
        ImageTexture texture = pending is { Paint.IsCompletedSuccessfully: true, Stop.IsCancellationRequested: false }
            && pending.Stamp == stamp && pending.Tiles.SequenceEqual(plan.Tiles) && pending.Occupancy.SequenceEqual(occupancy)
            ? TownGround.Finish(plan, stamp.Sheets, stamp.Seed, occupancy, pending.Paint.Result)
            : TownGround.Compose(plan, stamp.Sheets, stamp.Art, stamp.Terrain, stamp.Seed, occupancy, stamp.SoftStreets);
        _ground = Autumnal(texture, stamp.Seed, stamp.Season);
        _streetReady = false;
        _groundStamp = stamp;
        _groundTiles = (TownTile[])plan.Tiles.Clone();
        _groundOccupancy = (int[])occupancy.Clone();
    }
}
