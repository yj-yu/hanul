using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>Where a companion's story stands.</summary>
public enum StoryStatus : byte
{
    /// <summary>Told and waiting for the hero's answer.</summary>
    Told,

    /// <summary>The hero helped and saw it through.</summary>
    Kept,

    /// <summary>The hero helped and fell short.</summary>
    Failed,

    /// <summary>The hero turned away, or let the days run out.</summary>
    Spurned,
}

/// <summary>A story one companion told one hero, and how it ended; a person tells one chapter at a time.</summary>
public sealed class CompanionStory
{
    public int Person { get; init; }

    public int Hero { get; init; }

    public ContentId Story { get; init; }

    public int ToldDay { get; init; }

    public StoryStatus Status { get; set; }
}

/// <summary>
/// 동료의 사연: a companion who has come to trust the hero (goodwill at <see cref="StoryTrust"/> or more) tells, on a day
/// of their own, of the past they carry, chosen from the stories their background fits. The hero answers within
/// <see cref="StoryWait"/> days: helping pays the cost and tests the hero's ability, half the companion's and a fixed
/// luck of the day; seeing it through wins goodwill, sharpens the companion's growing ability and earns renown, falling
/// short wins half the goodwill and costs the hero calm. A story seen through may have a next chapter
/// (<see cref="StoryDef.Follows"/>), which the companion tells <see cref="StoryChapterGap"/> or more days later. Turning away (or saying nothing) costs goodwill, and a
/// companion left with none walks away. Nothing here draws from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Goodwill a companion needs before telling their story.</summary>
    public const int StoryTrust = 65;

    /// <summary>Days the hero has to answer before silence counts as turning away.</summary>
    public const int StoryWait = 8;

    /// <summary>A companion considers telling their story every this many days, on a day of their own.</summary>
    public const int StoryEvery = 12;

    /// <summary>Days after a chapter was told before the next one may be.</summary>
    public const int StoryChapterGap = 24;

    /// <summary>Highest bonus the day's luck adds to the test.</summary>
    public const int StoryLuck = 30;

    private readonly List<CompanionStory> _stories = new();
    private StoryDef[]? _storyDefs;

    /// <summary>The stories of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<StoryDef> StoryDefs => _storyDefs ??= Content.Stories.ToArray();

    /// <summary>Every story told so far, in the order told.</summary>
    public IReadOnlyList<CompanionStory> Stories => _stories;

    /// <summary>The story waiting for the hero's answer, or null.</summary>
    public CompanionStory? OpenStoryOf(int hero)
    {
        for (int i = 0; i < _stories.Count; i++)
        {
            if (_stories[i].Hero == hero && _stories[i].Status == StoryStatus.Told)
            {
                return _stories[i];
            }
        }

        return null;
    }

    /// <summary>The latest chapter the person has told, or null.</summary>
    public CompanionStory? StoryOf(int person)
    {
        for (int i = _stories.Count - 1; i >= 0; i--)
        {
            if (_stories[i].Person == person)
            {
                return _stories[i];
            }
        }

        return null;
    }

    /// <summary>The definition of a told story.</summary>
    public StoryDef StoryDefOf(CompanionStory story)
    {
        ArgumentNullException.ThrowIfNull(story);
        return StoryDefs[StoryIndexOf(story.Story)];
    }

    /// <summary>Index of a story id in <see cref="StoryDefs"/>, or -1.</summary>
    public int StoryIndexOf(ContentId id)
    {
        for (int i = 0; i < StoryDefs.Count; i++)
        {
            if (StoryDefs[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The test's score on the day: the hero's ability, half the companion's, and a fixed luck of who they are and the day.</summary>
    public int StoryScore(Character hero, Character companion, StoryDef def, int day)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(companion);
        ArgumentNullException.ThrowIfNull(def);
        Ability ability = AbilityOf(def.Ability);
        return EffectiveAbility(hero, ability) + EffectiveAbility(companion, ability) / 2
            + (((hero.Id * 7) + (companion.Id * 3) + (day * 13)) % (StoryLuck + 1)) + OmenStory(hero.Id);
    }

    /// <summary>Why the hero cannot help with the open story ("none", "silver"), or null when they can.</summary>
    public string? StoryObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        CompanionStory? open = OpenStoryOf(hero.Id);
        if (open is null)
        {
            return "none";
        }

        return hero.Silver < StoryDefOf(open).Cost ? "silver" : null;
    }

    /// <summary>The first chapter this person would tell: one their background fits, picked by who they are; -1 for none.</summary>
    public int StoryFor(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var fits = new List<int>();
        for (int i = 0; i < StoryDefs.Count; i++)
        {
            IReadOnlyList<ContentId> backgrounds = StoryDefs[i].Backgrounds;
            if (StoryDefs[i].Follows is not null)
            {
                continue;
            }

            if (backgrounds.Count == 0 || (person.Background is { } own && backgrounds.Contains(own)))
            {
                fits.Add(i);
            }
        }

        if (fits.Count == 0)
        {
            return -1;
        }

        int pick = (int)((((long)person.Id * 7) + person.BirthDay) % fits.Count);
        return fits[pick < 0 ? pick + fits.Count : pick];
    }

    /// <summary>
    /// The chapter this person would tell the hero next: their first one when they have told none, else the chapter
    /// after the last one once it was seen through with this hero and <see cref="StoryChapterGap"/> days have passed;
    /// -1 for none.
    /// </summary>
    public int NextStoryFor(Character person, int hero)
    {
        ArgumentNullException.ThrowIfNull(person);
        CompanionStory? last = StoryOf(person.Id);
        if (last is null)
        {
            return StoryFor(person);
        }

        if (last.Status != StoryStatus.Kept || last.Hero != hero || Day - last.ToldDay < StoryChapterGap)
        {
            return -1;
        }

        for (int i = 0; i < StoryDefs.Count; i++)
        {
            if (StoryDefs[i].Follows == last.Story && StoryOf(person.Id, StoryDefs[i].Id) is null)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The chapter the person told with this id, or null.</summary>
    public CompanionStory? StoryOf(int person, ContentId story)
    {
        for (int i = 0; i < _stories.Count; i++)
        {
            if (_stories[i].Person == person && _stories[i].Story == story)
            {
                return _stories[i];
            }
        }

        return null;
    }

    /// <summary>How many chapters lead up to this story (1 for a first chapter).</summary>
    public int ChapterOf(StoryDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        int chapter = 1;
        ContentId? before = def.Follows;
        while (before is { } id && chapter < 16)
        {
            int index = StoryIndexOf(id);
            if (index < 0)
            {
                break;
            }

            chapter++;
            before = StoryDefs[index].Follows;
        }

        return chapter;
    }

    /// <summary>The companion tells their next chapter to the hero now (the daily turn and tests use it); null when none is due.</summary>
    internal CompanionStory? TellStory(Character companion, Character hero)
    {
        int index = NextStoryFor(companion, hero.Id);
        if (index < 0 || OpenStoryOf(hero.Id) is not null)
        {
            return null;
        }

        var story = new CompanionStory { Person = companion.Id, Hero = hero.Id, Story = StoryDefs[index].Id, ToldDay = Day, Status = StoryStatus.Told };
        _stories.Add(story);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StoryTold, LocationOf(hero), -1, -1, hero.Faction, companion.Id, hero.Id, Value: index));
        return story;
    }

    private void StoriesDaily()
    {
        if (StoryDefs.Count == 0)
        {
            return;
        }

        // Silence past the days of waiting counts as turning away.
        for (int i = 0; i < _stories.Count; i++)
        {
            CompanionStory story = _stories[i];
            if (story.Status == StoryStatus.Told && Day - story.ToldDay >= StoryWait)
            {
                SpurnStory(story);
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Companion || person.Loyalty < StoryTrust
                || (Day + (person.Id * 3)) % StoryEvery != 0)
            {
                continue;
            }

            Character? hero = CharacterById(person.Follows);
            if (hero is { IsAlive: true } && IsHero(hero.Id))
            {
                TellStory(person, hero);
            }
        }
    }

    private void AnswerStory(AnswerStoryCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !hero.IsAlive || OpenStoryOf(hero.Id) is not { } story)
        {
            return;
        }

        if (!command.Help)
        {
            SpurnStory(story);
            return;
        }

        if (StoryObstacle(hero) is null)
        {
            HelpWithStory(hero, story);
        }
    }

    /// <summary>The hero helps: pays the cost and takes the test; true when the story is seen through.</summary>
    internal bool HelpWithStory(Character hero, CompanionStory story)
    {
        StoryDef def = StoryDefOf(story);
        int index = StoryIndexOf(story.Story);
        Character? companion = CharacterById(story.Person);
        if (companion is null || !companion.IsAlive || companion.Follows != hero.Id)
        {
            story.Status = StoryStatus.Failed;
            return false;
        }

        hero.Silver -= def.Cost;
        if (StoryScore(hero, companion, def, Day) >= def.Difficulty)
        {
            story.Status = StoryStatus.Kept;
            companion.Loyalty = Math.Min(Character.MaxLoyalty, companion.Loyalty + def.Loyalty);
            companion.Raise(GrowthOf(companion), def.Growth);
            companion.ChangeRelation(hero.Id, 15);
            hero.ChangeRelation(companion.Id, 10);
            hero.Fame += def.Fame;
            AddStress(hero, -4);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.StoryKept, LocationOf(hero), -1, -1, hero.Faction, companion.Id, hero.Id, Value: index, Amount: def.Cost));
            return true;
        }

        story.Status = StoryStatus.Failed;
        companion.Loyalty = Math.Min(Character.MaxLoyalty, companion.Loyalty + def.Loyalty / 2);
        companion.ChangeRelation(hero.Id, 5);
        AddStress(hero, def.FailStress);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StoryFailed, LocationOf(hero), -1, -1, hero.Faction, companion.Id, hero.Id, Value: index, Amount: def.Cost));
        return false;
    }

    private void SpurnStory(CompanionStory story)
    {
        story.Status = StoryStatus.Spurned;
        StoryDef def = StoryDefOf(story);
        Character? companion = CharacterById(story.Person);
        Character? hero = CharacterById(story.Hero);
        if (companion is null || !companion.IsAlive || hero is null || companion.Post != CharacterPost.Companion || companion.Follows != hero.Id)
        {
            return;
        }

        companion.Loyalty = Math.Max(0, companion.Loyalty - def.Refusal);
        companion.ChangeRelation(hero.Id, -10);
        bool leaves = companion.Loyalty == 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.StorySpurned, LocationOf(hero), -1, -1, hero.Faction, companion.Id, hero.Id, Value: StoryIndexOf(story.Story), Amount: leaves ? 1 : 0));
        if (leaves)
        {
            PartWays(companion, hero, CompanionParting.Spurned, LocationOf(hero));
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteCompanionStoryHash(StateHasher hasher)
    {
        hasher.Add(_stories.Count);
        for (int i = 0; i < _stories.Count; i++)
        {
            CompanionStory story = _stories[i];
            hasher.Add(story.Person);
            hasher.Add(story.Hero);
            hasher.Add(story.Story.Value);
            hasher.Add(story.ToldDay);
            hasher.Add((int)story.Status);
        }
    }

    private void SaveCompanionStories(SimWriter writer)
    {
        writer.WriteInt32(_stories.Count);
        for (int i = 0; i < _stories.Count; i++)
        {
            CompanionStory story = _stories[i];
            writer.WriteInt32(story.Person);
            writer.WriteInt32(story.Hero);
            writer.WriteString(story.Story.Value);
            writer.WriteInt32(story.ToldDay);
            writer.WriteInt32((int)story.Status);
        }
    }

    private void LoadCompanionStories(SimReader reader)
    {
        _stories.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int person = reader.ReadInt32();
            int hero = reader.ReadInt32();
            var id = ContentId.Parse(reader.ReadString());
            int day = reader.ReadInt32();
            var status = (StoryStatus)reader.ReadInt32();
            _stories.Add(new CompanionStory { Person = person, Hero = hero, Story = id, ToldDay = day, Status = status });
        }
    }
}
