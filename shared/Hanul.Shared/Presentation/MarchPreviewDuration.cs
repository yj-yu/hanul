using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>Rounded-up march duration for the map preview, with normalized day and hour components.</summary>
public static class MarchPreviewDuration
{
    public static (int Days, int Hours) FromTicks(int ticks)
    {
        long totalHours = (Math.Max(0, ticks) + (long)CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        int hoursPerDay = CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        return ((int)(totalHours / hoursPerDay), (int)(totalHours % hoursPerDay));
    }
}
