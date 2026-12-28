using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // Only a mutually recorded shift has a reliable time and place to
    // meet afterwards. A generic "busy" deadline is not an invitation.
    internal int MarketRelease(int person, int region)
    {
        if (World.CharacterById(person) is not { } porter
            || World.RecentMarketDelivery(porter, region) is not { Working: true } shift
            || shift.Until / CampaignWorld.TicksPerDay != World.Day) return -1;
        return shift.Until;
    }

    internal SavedSharedBreak? WorkMeeting(int region)
    {
        for (int i = SharedBreaks.Count - 1; i >= 0; --i)
        {
            var meal = SharedBreaks[i];
            if (meal.Contact >= 0 && meal.Region == region && meal.Hero == HeroId
                && meal.MeetingTick / CampaignWorld.TicksPerDay == World.Day) return meal;
        }
        return null;
    }

    internal void ArrangeMeeting(SavedSharedBreak meal, int person, int tick)
    {
        SharedBreaks = SavedSharedBreak.Arrange(SharedBreaks, meal, person, tick);
    }

    // Reloading retains the promise but never automatically unpauses time.
    internal SavedSharedBreak? WaitingForPorter { get; private set; }

    internal bool WaitForPorter(SavedSharedBreak meal)
    {
        if (WaitingForPorter != null || meal != WorkMeeting(meal.Region) || meal.MeetingTick <= World.Tick
            || !CanPaceTownWalk(meal.Region) || !CanWaitAtSettlement(meal.Region)
            || MarketRelease(meal.Contact, meal.Region) != meal.MeetingTick) return false;
        WaitingForPorter = meal;
        Time.Resume();
        return true;
    }

    internal void StopPorterWait()
    {
        if (WaitingForPorter == null) return;
        WaitingForPorter = null;
        Time.Pause();
    }

    private void CheckPorterWait()
    {
        if (WaitingForPorter is { } meeting && (World.Tick >= meeting.MeetingTick || HeroId != meeting.Hero
            || Sleeping || Autoplay || !CanWaitAtSettlement(meeting.Region)
            || World.CharacterById(meeting.Contact) is not { IsAlive: true, TravelTo: < 0 } person
            || person.Region != meeting.Region || World.LifeOf(meeting.Contact)?.BusyUntil != meeting.MeetingTick))
            StopPorterWait();
    }
}
