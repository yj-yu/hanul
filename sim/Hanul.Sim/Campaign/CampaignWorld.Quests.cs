using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Quests: errands of the road a court posts from content, open to anyone who passes its board, sworn to it or not. A
/// courier rides to one of the court's regions, an escort brings a party there at the head of enough men, and an
/// introduction brings a named drifter to the court's seat as a companion, whom the court then takes in as its own.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Odds in one that a court with room on its board posts a quest on a given day.</summary>
    public const int QuestOdds = 5;

    /// <summary>Quests a court keeps on its public board at once, open or taken (personal follow-ups and story quests aside).</summary>
    public const int MaxOpenQuests = 2;

    private IReadOnlyList<QuestDef>? _questDefs;

    /// <summary>The quests of the loaded content, in id order.</summary>
    public IReadOnlyList<QuestDef> QuestDefs => _questDefs ??= _content.Quests.ToList();

    /// <summary>The mission kind a quest of the kind is posted as.</summary>
    public static MissionKind KindOf(QuestKind kind) => kind switch
    {
        QuestKind.Courier => MissionKind.Courier,
        QuestKind.Escort => MissionKind.Escort,
        _ => MissionKind.Introduce,
    };

    /// <summary>Whether the errand needs the taker at the head of a living army: the court's own errands always, a quest only when it asks for men.</summary>
    public static bool NeedsArmy(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return mission.Kind is MissionKind.HuntOutlaws or MissionKind.DriveOut or MissionKind.TakeRegion || mission.Needs > 0;
    }

    /// <summary>The quest a mission was posted from, or null for a court's own errand.</summary>
    public QuestDef? QuestOf(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return mission.Quest is { } id && _content.TryGetQuest(id, out QuestDef? def) ? def : null;
    }

    private static Ability? AbilityNamed(string? name) => name switch
    {
        "valour" => Ability.Valour,
        "wisdom" => Ability.Wisdom,
        "command" => Ability.Command,
        "governance" => Ability.Governance,
        "charm" => Ability.Charm,
        _ => null,
    };

    private int QuestsOnBoard(int f)
    {
        int count = 0;
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Faction == f && mission.Quest is not null && mission.OfferedTo < 0 && QuestOf(mission) is { Story: false })
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The person has gone a way no court can follow (an outlaw chief): every introduction after them is called off at once.</summary>
    private void WithdrawIntroductionsOf(int characterId)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Kind == MissionKind.Introduce && mission.TargetCharacter == characterId)
            {
                WithdrawMission(mission);
            }
        }
    }

    /// <summary>Whether an open or taken introduction is already after the person, from any court.</summary>
    private bool Sought(int characterId)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Kind == MissionKind.Introduce && mission.TargetCharacter == characterId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A region of the court other than its seat with no such quest posted for it yet; -1 when there is none.</summary>
    private int QuestDestination(int f, MissionKind kind)
    {
        int seat = CapitalOf(f);
        var candidates = new List<int>();
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == f && r != seat && !_sea[r] && !Posted(f, kind, r))
            {
                candidates.Add(r);
            }
        }

        return candidates.Count == 0 ? -1 : candidates[Random.NextInt(candidates.Count)];
    }

    /// <summary>Unclaimed adult drifters who meet this quest's requirements, in the order used for the draw.</summary>
    private List<int> IntroductionCandidates(QuestDef def)
    {
        Ability? wanted = AbilityNamed(def.Ability);
        var candidates = new List<int>();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Drifter || person.Faction >= 0 || person.Region < 0 || IsHero(person.Id)
                || !person.IsAdultAt(Day, DaysPerYear) || Sought(person.Id))
            {
                continue;
            }

            int ability = wanted is { } a ? EffectiveAbility(person, a) : EffectiveAbility(person, person.BestAbility());
            if (ability >= def.MinAbility)
            {
                candidates.Add(person.Id);
            }
        }

        return candidates;
    }

    /// <summary>
    /// Once a day per court, after its own errands: when the board has room and the dice say so, one quest of the content
    /// the court can post today (a destination of its own, or a person worth seeking), picked by weight.
    /// </summary>
    private void PostQuests(int f, List<int>?[] introductions)
    {
        IReadOnlyList<QuestDef> defs = QuestDefs;
        if (RulerOf(f) is null || defs.Count == 0 || QuestsOnBoard(f) >= MaxOpenQuests || Random.NextInt(QuestOdds) != 0)
        {
            return;
        }

        var fits = new List<(QuestDef Def, int Region, int Target)>();
        int total = 0;
        for (int i = 0; i < defs.Count; i++)
        {
            QuestDef def = defs[i];
            if (def.SequelOnly || def.Story || !CourtMayPost(f, def))
            {
                continue;
            }

            // The same definition sees the same people in every court.
            // Each court still draws its own target before rolling the weights.
            List<int>? candidates = def.Kind == QuestKind.Introduce
                ? (introductions[i] ??= IntroductionCandidates(def)) : null;
            if (TryFitQuest(f, def, out int region, out int target, candidates))
            {
                fits.Add((def, region, target));
                total += Math.Max(1, def.Weight);
            }
        }

        if (fits.Count == 0)
        {
            return;
        }

        int roll = Random.NextInt(total);
        for (int i = 0; i < fits.Count; i++)
        {
            (QuestDef def, int region, int target) = fits[i];
            roll -= Math.Max(1, def.Weight);
            if (roll < 0)
            {
                Post(def, f, region, target);
                if (target >= 0)
                {
                    // Only the winning introduction reserves a person. Remove
                    // them from every list without changing the remaining order.
                    foreach (var candidates in introductions) candidates?.Remove(target);
                }
                return;
            }
        }
    }

    /// <summary>Finds what the quest needs to be posted by the court today: a destination of the court's, or a person worth seeking (and where they are).</summary>
    private bool TryFitQuest(int f, QuestDef def, out int region, out int target, List<int>? candidates = null)
    {
        target = -1;
        if (def.Kind == QuestKind.Introduce)
        {
            candidates ??= IntroductionCandidates(def);
            target = candidates.Count == 0 ? -1 : candidates[Random.NextInt(candidates.Count)];
            region = target < 0 ? -1 : LocationOf(_people[target]);
        }
        else
        {
            region = QuestDestination(f, KindOf(def.Kind));
        }

        return region >= 0;
    }

    private void Post(QuestDef def, int f, int region, int target, int offeredTo = -1) =>
        Post(new Mission(_nextMissionId++, KindOf(def.Kind), f, region, -1, Day, Day + def.Days, def.RewardSilver, def.RewardFame, def.Merit,
            def.Id, target, def.NeedsMen, isPublic: true, offeredTo));

    /// <summary>
    /// A finished quest may lead on: each follow-up its definition names is rolled in order and, when the dice and the
    /// court's lands allow, posted on the same board offered to the one who carried the first, for them alone to take.
    /// </summary>
    private void OfferFollowUps(Mission done, Character person)
    {
        QuestDef? def = QuestOf(done);
        if (def is null || def.FollowUps.Count == 0 || !person.IsAlive)
        {
            return;
        }

        for (int i = 0; i < def.FollowUps.Count; i++)
        {
            QuestFollowUp next = def.FollowUps[i];
            bool rolled = Random.NextInt(100) < next.Odds;
            if (rolled && _content.TryGetQuest(next.Quest, out QuestDef? sequel) && sequel is not null && TryFitQuest(done.Faction, sequel, out int region, out int target))
            {
                Post(sequel, done.Faction, region, target, person.Id);
            }
        }
    }

    /// <summary>Posts the quest for the court now, if it can be fitted (a destination or a person found); the mission, or null. For tests and tools.</summary>
    public Mission? PostQuest(int f, QuestDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (!ValidFaction(f) || !TryFitQuest(f, def, out int region, out int target))
        {
            return null;
        }

        Post(def, f, region, target);
        return _missions[^1];
    }

    /// <summary>The companion the hero presents is taken into the court as a courtier: a seat, a warm word from the ruler, and the hero remembered kindly.</summary>
    private void IntroduceToCourt(Character person, Character hero, int f)
    {
        int seat = CapitalOf(f);
        Character? ruler = RulerOf(f);
        person.Follows = -1;
        person.Post = CharacterPost.Courtier;
        person.Faction = f;
        person.Region = seat >= 0 ? seat : LocationOf(hero);
        person.Loyalty = CompanionStartingLoyalty;
        person.ChangeRelation(hero.Id, 5);
        hero.ChangeRelation(person.Id, 5);
        if (ruler is not null)
        {
            person.ChangeRelation(ruler.Id, 10);
            ruler.ChangeRelation(person.Id, 5);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CompanionLeft, person.Region, -1, -1, f, person.Id, hero.Id, Value: (int)CompanionParting.Introduced));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterRecruited, person.Region, -1, -1, f, person.Id, ruler?.Id ?? -1));
        Record(person, DeedKind.PartedWays, hero.Id);
        Record(person, DeedKind.Recruited, f);
    }
}
