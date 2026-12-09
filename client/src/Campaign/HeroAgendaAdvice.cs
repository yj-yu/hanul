using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Routine advice shared by the hero's planning screen and the campaign aide.</summary>
internal static class HeroAgendaAdvice
{
    private static readonly string[] TrainIds = { "core:activity/drill_arms", "core:activity/study", "core:activity/study_formations", "core:activity/clerk_work", "core:activity/tea_ceremony" };

    private static readonly string[] WorkIds =
    {
        "core:activity/clerk_work", "core:activity/copy_scrolls", "core:activity/tutor", "core:activity/guard_duty", "core:activity/tavern_chores",
        "core:activity/haul_sacks", "core:activity/peddle", "core:activity/soup_stall", "core:activity/dock_work", "core:activity/hunt",
        "core:activity/woodcut", "core:activity/busk",
    };

    public static AgendaSlot[] Recommend(CampaignWorld world, Character hero)
    {
        // A monthly plan should fit the place, without treating temporary fatigue or the current hour as permanent.
        int where = world.LocationOf(hero);
        bool canAttendCourt = hero.Faction >= 0 && hero.Post != CharacterPost.Ruler
            && where >= 0 && world.Regions[where].Owner == hero.Faction;
        AgendaSlot train = SignaturePractice(world, hero)
            ?? BestOf(world, hero, TrainIds.Skip(Math.Min((int)hero.BestAbility(), TrainIds.Length - 1)).Take(1).Concat(TrainIds))
            ?? new AgendaSlot(AgendaKind.Rest);
        AgendaSlot work = BestOf(world, hero, WorkIds, maxHours: 8) ?? new AgendaSlot(AgendaKind.Rest);
        var visit = new AgendaSlot(AgendaKind.Visit);
        return new[]
        {
            canAttendCourt ? new AgendaSlot(AgendaKind.Serve) : train,
            canAttendCourt ? train : work,
            world.AgendaObstacle(hero, visit) is null ? visit : new AgendaSlot(AgendaKind.Rest),
        };
    }

    private static AgendaSlot? SignaturePractice(CampaignWorld world, Character hero)
    {
        if (hero.Army >= 0 || world.GeneralTrainingOf(hero) is not { NextPracticeLevel: > 0 } training)
        {
            return null;
        }

        ActivityDef? lesson = world.ActivityList
            .Where(def => !def.Story && !def.Crime && def.Hours <= 8
                && hero.Silver >= def.Cost + def.Requires.MinSilver
                && def.PracticeGain(training.PracticeSkill.Id).Max > 0
                && world.ActivityOffered(hero, def))
            .OrderBy(def => def.Cost)
            .ThenByDescending(def => def.PracticeGain(training.PracticeSkill.Id).Min)
            .ThenBy(def => def.Hours)
            .FirstOrDefault();
        return lesson is null ? null : new AgendaSlot(AgendaKind.Activity, lesson.Id);
    }

    /// <summary>The first activity of the list the hero can do here, best chance first among those open.</summary>
    private static AgendaSlot? BestOf(CampaignWorld world, Character hero, IEnumerable<string> ids, int maxHours = 8)
    {
        AgendaSlot? best = null;
        int bestChance = -1;
        int order = 0;
        foreach (string raw in ids)
        {
            var id = ContentId.Parse(raw);
            if (!world.ActivityList.Any(d => d.Id == id))
            {
                continue;
            }

            ActivityDef def = world.ActivityList.First(d => d.Id == id);
            if (def.Hours > maxHours || hero.Silver < def.Cost + def.Requires.MinSilver || !world.ActivityOffered(hero, def))
            {
                continue;
            }

            // The first id asked for wins a tie: it is the hero's own best gift.
            int chance = (def.Check is null ? 100 : world.CheckChance(hero, def.Check)) - order++;
            if (chance > bestChance)
            {
                bestChance = chance;
                best = new AgendaSlot(AgendaKind.Activity, id);
            }
        }

        return best;
    }
}
