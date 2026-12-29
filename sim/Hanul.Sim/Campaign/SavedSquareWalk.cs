using Hanul.Sim.Campaign.People;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>An unfinished welcome. X and Y are the traveller's final street tile.
/// The host's meeting point is in sixteenths of a pixel, like the traveller's feet.</summary>
public sealed record SavedSquareWalk(int Host, int X, int Y, int MeetX16, int MeetY16)
{
    internal bool Fits(CampaignWorld world, SavedLocalStep step)
    {
        if (step is not { Scene: SavedLocalScene.Street, FromField: true, Waypost: null, Escort: null }
            || Host < 0 || Host == step.Hero || world.IsHero(Host)
            || world.CharacterById(Host) is not { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Follows: < 0, Army: < 0 } host
            || host.Region != step.Region || !host.IsAdultAt(world.Day, world.DaysPerYear)
            || host.Post is not (CharacterPost.Drifter or CharacterPost.Courtier or CharacterPost.Governor or CharacterPost.General)
            || world.IsOfficer(host) || world.IsJailed(host) || world.IsBusy(host) || world.IsAsleep(host)
            || world.IsWorkingMarketShift(host) || world.MissionOf(Host) != null)
            return false;

        var plan = world.TownPlanOf(step.Region);
        if (!plan.InBounds(X, Y) || Math.Abs(X - plan.CenterX) + Math.Abs(Y - plan.CenterY) > 3
            || MeetX16 < 0 || MeetY16 < 0 || !plan.InBounds(MeetX16 / 256, MeetY16 / 256))
            return false;

        // TownView.TileCentre stands four pixels below the geometric centre.
        // The street still has to check the current layout and both paths.
        long dx = MeetX16 - (X * 256L + 128), dy = MeetY16 - (Y * 256L + 192);
        const int reach = 22 * 16;
        return dx * dx + dy * dy <= reach * reach;
    }

    internal void Write(SimWriter writer)
    {
        writer.WriteInt32(Host);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteInt32(MeetX16);
        writer.WriteInt32(MeetY16);
    }

    internal static SavedSquareWalk Read(SimReader reader) =>
        new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
}
