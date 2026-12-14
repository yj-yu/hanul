using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Presentation;

/// <summary>An active errand bound to its displayed assignee, issuer, destination and deadline, not a mutable Mission reference.</summary>
public readonly record struct NextUpActiveMission(int Hero, int MissionId, int Issuer, MissionKind Kind, int Region, int DueDay)
{
    public static NextUpActiveMission? Resolve(int hero, Mission? mission, int day,
        bool battlePending, bool autoResolving, bool innOpen)
    {
        if (hero < 0 || mission is null || mission.State != MissionState.Taken || mission.Assignee != hero
            || mission.Id < 0 || mission.Faction < 0 || mission.Region < 0 || day > mission.DueDay
            || battlePending || autoResolving || innOpen)
        {
            return null;
        }

        return new NextUpActiveMission(hero, mission.Id, mission.Faction, mission.Kind, mission.Region, mission.DueDay);
    }

    public bool Matches(NextUpActiveMission? current) => current == this;

    public string Identity => $"active-mission:{Hero}:{MissionId}:{Issuer}:{(int)Kind}:{Region}:{DueDay}";
}
