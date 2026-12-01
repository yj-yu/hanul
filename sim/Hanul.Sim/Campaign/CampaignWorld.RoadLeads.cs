using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public enum RoadLeadKind { Mission, Rumour, Site, Pilgrim }
public enum RoadIntent { KeepPromises, HelpPeople, Explore }

/// <summary>A lead available to the traveller, with travel estimated from the map they know.</summary>
public readonly record struct RoadLead(RoadLeadKind Kind, int Id, int Region, int? TravelHours, int NextRegion, int? DueDay);

public sealed partial class CampaignWorld
{
    public const int RoadLeadLimit = 6;

    /// <summary>Local offers, promises already made, talk heard here, and sites on the traveller's map.</summary>
    public IReadOnlyList<RoadLead> RoadLeads(Character hero, RoadIntent intent)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int here = LocationOf(hero);
        if (!IsHero(hero.Id) || ExplorerOf(hero.Id) is not { } explorer || LifeStateObstacle(hero) is not (null or "busy")
            || ArmyById(hero.Army) is { State: ArmyState.InBattle })
        {
            return Array.Empty<RoadLead>();
        }

        (int[] ticks, int[] first) = KnownRoads(hero, here, explorer);
        int localCourt = _regions[here].Owner;
        var candidates = new List<(RoadLead Lead, int Priority)>();

        void Add(RoadLeadKind kind, int id, int region, int? due, int priority, int actionHours = 0, bool active = false)
        {
            if ((uint)region >= (uint)_regions.Length)
            {
                return;
            }

            int? hours = ticks[region] == int.MaxValue ? null : (ticks[region] + TicksPerHour - 1) / TicksPerHour;
            if (!active && due is { } day && ticks[region] < int.MaxValue
                && ticks[region] + (long)actionHours * TicksPerHour >= ((long)day + 1) * TicksPerDay - Tick)
            {
                return;
            }

            if (kind != RoadLeadKind.Mission && !hours.HasValue)
            {
                return;
            }

            candidates.Add((new RoadLead(kind, id, region, hours, first[region], due), priority));
        }

        foreach (Mission mission in _missions)
        {
            bool active = mission.State == MissionState.Taken && mission.Assignee == hero.Id;
            bool offer = mission.State == MissionState.Open && (mission.OfferedTo == hero.Id || mission.Faction == localCourt)
                && TakeObstacle(hero, mission) is null;
            if ((!active && !offer) || Day > mission.DueDay)
            {
                continue;
            }

            // Do not expose an introduction target's movements. Once they join, the destination is the receiving capital.
            if (mission.Kind == MissionKind.Introduce && CharacterById(mission.TargetCharacter)?.Follows != hero.Id)
            {
                continue;
            }

            int priority = active ? 100 : mission.OfferedTo == hero.Id ? 85 : 36;
            if (mission.Kind == MissionKind.DeliverRelief && intent == RoadIntent.HelpPeople)
            {
                priority += 50;
            }
            else if (intent == RoadIntent.KeepPromises)
            {
                priority += 20;
            }

            int destination = mission.Kind == MissionKind.Introduce ? CapitalOf(mission.Faction) : mission.Region;
            Add(RoadLeadKind.Mission, mission.Id, destination, mission.DueDay, priority, active: active);
        }

        foreach (Rumour rumour in RumoursHeardAt(here, 40))
        {
            if (RumourTone(rumour.Kind) >= 0 || rumour.Planter == hero.Id || RumourReportOf(hero.Id, rumour.Id).HasValue
                || hero.Silver < RumourInquiryFee
                || (here == rumour.Region && RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate) is not (null or "busy")))
            {
                continue;
            }

            int priority = intent == RoadIntent.HelpPeople ? 63 : 22;
            Add(RoadLeadKind.Rumour, rumour.Id, rumour.Region, rumour.Day + RumourDays, priority, RumourInquiryHours);
        }

        foreach (Character pilgrim in _people)
        {
            if (pilgrim.Region == here && pilgrim.Post == CharacterPost.Drifter && SupportPilgrimObstacle(hero, pilgrim) is null)
            {
                Add(RoadLeadKind.Pilgrim, pilgrim.Id, here, null, intent == RoadIntent.HelpPeople ? 80 : 34);
            }
        }

        foreach (Site site in _sites)
        {
            if (explorer.Sites[site.Id] is SiteKnowledge.Rumoured or SiteKnowledge.Found)
            {
                Add(RoadLeadKind.Site, site.Id, site.Region, null, intent == RoadIntent.Explore ? 70 : 26);
            }
        }

        return candidates.OrderByDescending(c => c.Priority - Math.Min(24, (c.Lead.TravelHours ?? 96) / 4))
            .ThenBy(c => c.Lead.DueDay ?? int.MaxValue)
            .ThenBy(c => c.Lead.Kind).ThenBy(c => c.Lead.Id)
            .Take(RoadLeadLimit).Select(c => c.Lead).ToArray();
    }

    private (int[] Ticks, int[] First) KnownRoads(Character hero, int here, Explorer explorer)
    {
        int[] ticks = new int[_regions.Length];
        int[] first = new int[_regions.Length];
        Array.Fill(ticks, int.MaxValue);
        Array.Fill(first, -1);
        ticks[here] = 0;
        if (!MayTravel(hero))
        {
            return (ticks, first);
        }

        var frontier = new PriorityQueue<int, (int Ticks, int Region)>();
        frontier.Enqueue(here, (0, here));
        while (frontier.TryDequeue(out int from, out var priority))
        {
            if (priority.Ticks != ticks[from])
            {
                continue;
            }

            foreach (int next in _links[from])
            {
                if (explorer.Regions[next] == RegionKnowledge.Unknown)
                {
                    continue;
                }

                int cost = ticks[from] + HeroRideTicks(hero, from, next);
                if (cost < ticks[next])
                {
                    ticks[next] = cost;
                    first[next] = from == here ? next : first[from];
                    frontier.Enqueue(next, (cost, next));
                }
            }
        }

        return (ticks, first);
    }
}
