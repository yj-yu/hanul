using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The town-plan commands of a campaign run: putting a structure down, moving or turning it, pulling it down, laying a lane.</summary>
public sealed partial class CampaignRun
{
    public void BuildInTown(int region, ContentId structure, int x, int y, Facing facing) =>
        _simulation.Submit(new BuildInTownCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Structure = structure, X = x, Y = y, Facing = facing });

    public void MoveInTown(int region, int lot, int x, int y, Facing facing) =>
        _simulation.Submit(new MoveInTownCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Lot = lot, X = x, Y = y, Facing = facing });

    public void ClearInTown(int region, int lot) =>
        _simulation.Submit(new ClearInTownCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, Lot = lot });

    public void PaveInTown(int region, int x, int y, bool lay) =>
        _simulation.Submit(new PaveInTownCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region, X = x, Y = y, Lay = lay });
}
