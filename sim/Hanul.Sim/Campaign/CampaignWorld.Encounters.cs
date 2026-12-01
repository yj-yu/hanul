using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Encounters: branching scenes from content that open after an activity at their venue or on arrival in a region.
/// The hero answers scene by scene; an answer may need something, cost silver, roll a check and lead to another scene.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Draws an encounter of the venue that fits the person and the place, by weight, and opens it.</summary>
    internal void DrawEncounter(Character person, string venue, int where)
    {
        IReadOnlyList<EncounterDef> defs = EncounterList;
        int total = 0;
        var fits = new List<int>();
        for (int i = 0; i < defs.Count; i++)
        {
            EncounterDef def = defs[i];
            if (def.Chained || !def.Venues.Contains(venue) || !TideAllows(def.Tide, Tick)
                || RequireObstacle(person, def.Requires) is not null)
            {
                continue;
            }

            if (def.Other == "drifter" && EncounterOther(person, where) < 0)
            {
                continue;
            }

            fits.Add(i);
            total += def.Weight;
        }

        if (total <= 0)
        {
            return;
        }

        int roll = Random.NextInt(total);
        int pick = fits[^1];
        for (int i = 0; i < fits.Count; i++)
        {
            if (roll < defs[fits[i]].Weight)
            {
                pick = fits[i];
                break;
            }

            roll -= defs[fits[i]].Weight;
        }

        int other = defs[pick].Other == "drifter" ? EncounterOther(person, where) : -1;
        OpenEncounter(person, pick, where, other);
    }

    /// <summary>A grown drifter (not a companion) standing where the person stands to play the other part: the one they know least, ties to the lower id.</summary>
    private int EncounterOther(Character person, int where)
    {
        int pick = -1;
        int known = int.MaxValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character p = _people[i];
            if (p.Id == person.Id || !p.IsAlive || p.Post != CharacterPost.Drifter || p.Region != where || !p.IsAdultAt(Day, DaysPerYear) || IsHero(p.Id))
            {
                continue;
            }

            int score = Math.Abs(person.RelationWith(p.Id));
            if (score < known)
            {
                known = score;
                pick = p.Id;
            }
        }

        return pick;
    }

    /// <summary>Opens the encounter at its first scene for the person, or turns the scene they are in over to it.</summary>
    internal void OpenEncounter(Character person, int def, int where, int other)
    {
        if (def < 0 || def >= EncounterList.Count)
        {
            return;
        }

        ActiveEncounter? active = EncounterOf(person.Id);
        if (active is null)
        {
            active = new ActiveEncounter(_nextEncounterId++, person.Id, def, other, where, Day + EncounterDays);
            _activeEncounters.Add(active);
        }
        else
        {
            active.Def = def;
            active.Scene = 0;
            active.Other = other >= 0 ? other : active.Other;
            active.ExpiresDay = Day + EncounterDays;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.EncounterOpened, where, -1, -1, person.Faction, person.Id, active.Other, Value: def));
    }

    /// <summary>The scene the encounter shows now.</summary>
    public EncounterScene SceneOf(ActiveEncounter active)
    {
        ArgumentNullException.ThrowIfNull(active);
        EncounterDef def = EncounterList[active.Def];
        return def.Scenes[Math.Clamp(active.Scene, 0, def.Scenes.Count - 1)];
    }

    /// <summary>Why the person cannot take the answer, or null when they can.</summary>
    public string? AnswerObstacle(Character person, EncounterOption option)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(option);
        if (option.Requires is { } requires && RequireObstacle(person, requires) is { } why)
        {
            return why;
        }

        if (option.Tide is { } tide)
        {
            if (EncounterOf(person.Id) is { } active && LocationOf(person) != active.Region)
            {
                return "encounter-away";
            }

            if (!TideAllows(tide, Tick))
            {
                return "encounter-tide";
            }
        }

        return person.Silver < option.Cost ? "silver" : null;
    }

    private void AnswerEncounter(AnswerEncounterCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !hero.IsAlive)
        {
            return;
        }

        Answer(hero, command.Option);
    }

    /// <summary>The person answers the scene they are in (tests call it directly); a closed answer does nothing.</summary>
    internal void Answer(Character person, int option)
    {
        ActiveEncounter? active = EncounterOf(person.Id);
        if (active is null)
        {
            return;
        }

        EncounterDef def = EncounterList[active.Def];
        EncounterScene scene = SceneOf(active);
        if (option < 0 || option >= scene.Options.Count || AnswerObstacle(person, scene.Options[option]) is not null)
        {
            return;
        }

        EncounterOption chosen = scene.Options[option];
        int defIndex = active.Def;
        int sceneIndex = active.Scene;
        person.Silver -= chosen.Cost;
        bool success = Roll(person, chosen.Check);
        Character? other = CharacterById(active.Other);
        LifeRecord record = Life(person);
        var tally = new LifeTally(person, record.Heat);
        ApplyLife(person, other, active.Region, success ? chosen.Effects : chosen.FailEffects, ref tally);
        if (chosen.Check?.Skill is { } skill)
        {
            Practise(person, SkillIndex(skill), 1);
        }

        tally.Detail = sceneIndex;
        tally.Other = active.Other;
        Note(tally.Close(Tick, LifeNoteKind.Encounter, defIndex, success, active.Region, option, record.Heat));

        // An effect may have handed the scene over to another encounter; then it carries on from its first scene.
        if (!_activeEncounters.Contains(active) || active.Def != defIndex || active.Scene != sceneIndex)
        {
            return;
        }

        string? next = success ? chosen.Next : chosen.FailNext;
        int nextScene = next is null ? -1 : IndexOfScene(def, next);
        if (nextScene < 0 || !person.IsAlive || person.HeldBy >= 0)
        {
            _activeEncounters.Remove(active);
            return;
        }

        active.Scene = nextScene;
        active.ExpiresDay = Day + EncounterDays;
    }

    private static int IndexOfScene(EncounterDef def, string id)
    {
        for (int i = 0; i < def.Scenes.Count; i++)
        {
            if (def.Scenes[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }
}
