using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The townsfolk live their own town lives: every so often a grown drifter who is nobody's hero takes up the calling
/// that suits them best, works at it, sits its tests and climbs its ranks, and once they have put silver by opens a
/// business of their craft. What they do is told in each town's news, so a town has changed when the hero comes back.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between two turns of the same townsperson's life (staggered by their id).</summary>
    public const int FolkLifeDays = 12;

    /// <summary>News kept per town, newest last.</summary>
    public const int MaxTownNews = 16;

    /// <summary>Silver a townsperson keeps back beyond the cost before opening a business.</summary>
    public const int FolkVentureReserve = 60;

    // Presentation only, like the town-life log: never hashed, saved or read by the simulation.
    private readonly SortedDictionary<int, List<LifeNote>> _townNews = new();

    /// <summary>What the townsfolk of the region did lately (callings taken up, ranks won, businesses opened), oldest first.</summary>
    public IReadOnlyList<LifeNote> TownNewsOf(int region) =>
        _townNews.TryGetValue(region, out List<LifeNote>? news) ? news : Array.Empty<LifeNote>();

    private void TellTown(LifeNote note)
    {
        if (note.Region < 0)
        {
            return;
        }

        if (!_townNews.TryGetValue(note.Region, out List<LifeNote>? news))
        {
            news = new List<LifeNote>();
            _townNews.Add(note.Region, news);
        }

        news.Add(note);
        if (news.Count > MaxTownNews)
        {
            news.RemoveAt(0);
        }
    }

    /// <summary>Every day, the townsfolk whose turn it is take one step of their town life.</summary>
    private void TownFolkDaily()
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if ((person.Id + Day) % FolkLifeDays != 0 || !person.IsAlive || person.Post != CharacterPost.Drifter || person.Army >= 0
                || IsHero(person.Id) || LifeStateObstacle(person) is not null)
            {
                continue;
            }

            FolkStep(person);
        }
    }

    /// <summary>One step of a townsperson's life: find a calling, else work and test at it, else open a business of its craft.</summary>
    internal void FolkStep(Character person)
    {
        (int calling, _) = CallingOf(person.Id);
        if (calling < 0)
        {
            if (Random.NextInt(2) == 0 && SuitedCalling(person) is { } suited)
            {
                TakeUpCalling(person, suited);
            }

            return;
        }

        CallingDef def = CallingList[calling];
        Practise(person, SkillIndex(def.Skill), 2 + Random.NextInt(3));
        if (ExamObstacle(person) is null && Random.NextInt(3) == 0)
        {
            SitExam(person);
            return;
        }

        if (VenturesOf(person.Id).Count == 0 && CraftVenture(person, def.Skill) is { } venture)
        {
            Found(person, venture);
        }
    }

    /// <summary>The calling the person may take up whose ability they are strongest in, ties to the first in content order; null when none.</summary>
    private CallingDef? SuitedCalling(Character person)
    {
        CallingDef? best = null;
        int strongest = int.MinValue;
        for (int i = 0; i < CallingList.Count; i++)
        {
            CallingDef def = CallingList[i];
            int strength = person.Get(AbilityOf(def.Ability));
            if (strength > strongest && TakeCallingObstacle(person, def) is null)
            {
                best = def;
                strongest = strength;
            }
        }

        return best;
    }

    /// <summary>The first kind of business of the skill the person can open where they stand with silver to spare; null when none.</summary>
    private VentureDef? CraftVenture(Character person, ContentId skill)
    {
        for (int i = 0; i < VentureList.Count; i++)
        {
            VentureDef def = VentureList[i];
            if (def.Skill == skill && person.Silver >= def.Cost + FolkVentureReserve && FoundObstacle(person, def) is null)
            {
                return def;
            }
        }

        return null;
    }
}
