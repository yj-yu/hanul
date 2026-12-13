using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Talk;

/// <summary>
/// Picks what a person says back to the hero after an interaction, from the replies of the content: the ones that fit
/// the interaction, its outcome, the speaker's voice and temperament, the speaker's opinion of the hero and the
/// circumstances. A reply bound to the speaker's voice or the moment is preferred by its weight. The pick is stable for
/// the same speaker, interaction and day, and reads the world without touching it, so it is presentation only.
/// </summary>
public static class Replies
{
    /// <summary>Whether a circumstance holds for the speaker and the hero now.</summary>
    public static bool Holds(CampaignWorld world, ReplyWhen when, Character speaker, Character hero)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(speaker);
        ArgumentNullException.ThrowIfNull(hero);
        int age = speaker.AgeAt(world.Day, world.DaysPerYear);
        return when switch
        {
            ReplyWhen.AtWar => speaker.Faction >= 0 && world.AtWarWithAnyone(speaker.Faction),
            ReplyWhen.AtPeace => speaker.Faction < 0 || !world.AtWarWithAnyone(speaker.Faction),
            ReplyWhen.Spring => SeasonIs(world, "spring"),
            ReplyWhen.Summer => SeasonIs(world, "summer"),
            ReplyWhen.Autumn => SeasonIs(world, "autumn"),
            ReplyWhen.Winter => SeasonIs(world, "winter"),
            ReplyWhen.Stressed => speaker.Stress >= 50,
            ReplyWhen.Calm => speaker.Stress < 20,
            ReplyWhen.HeroRich => hero.Silver >= 300,
            ReplyWhen.HeroPoor => hero.Silver < 20,
            ReplyWhen.HeroFamous => hero.Fame >= 150,
            ReplyWhen.HeroUnknown => hero.Fame < 20,
            ReplyWhen.SameCulture => speaker.Culture == hero.Culture,
            ReplyWhen.Foreign => speaker.Culture != hero.Culture,
            ReplyWhen.Elder => age >= 55,
            ReplyWhen.Young => age < 25,
            ReplyWhen.Spouse => hero.Spouse == speaker.Id,
            ReplyWhen.Kin => Kin(speaker, hero),
            ReplyWhen.Ruler => speaker.Post == CharacterPost.Ruler,
            ReplyWhen.General => speaker.Post == CharacterPost.General,
            ReplyWhen.Wounded => speaker.Scars != 0,
            ReplyWhen.SameFaith => world.FaithOf(speaker) >= 0 && world.FaithOf(speaker) == world.FaithOf(hero),
            ReplyWhen.OtherFaith => world.FaithOf(speaker) >= 0 && world.FaithOf(hero) >= 0 && world.FaithOf(speaker) != world.FaithOf(hero),
            ReplyWhen.HostileFaith => world.HostilityOf(world.FaithOf(speaker), world.FaithOf(hero)) >= 2,
            ReplyWhen.Married => speaker.Spouse >= 0,
            ReplyWhen.Unmarried => speaker.Spouse < 0,
            ReplyWhen.Parent => speaker.Children > 0,
            ReplyWhen.Childless => speaker.Children == 0,
            ReplyWhen.HasAim => world.AimOf(speaker) is not null,
            ReplyWhen.NoAim => world.AimOf(speaker) is null,
            ReplyWhen.Serving => speaker.Faction >= 0 && speaker.Post != CharacterPost.Ruler,
            ReplyWhen.Masterless => speaker.Faction < 0,
            ReplyWhen.HouseWeddingInPeace => world.RememberedHouseWedding(speaker, hero) is { FeudDay: null },
            ReplyWhen.HouseWeddingInFeud => world.RememberedHouseWedding(speaker, hero) is { FeudDay: not null },
            ReplyWhen.HouseMatchReopened => world.ReopenedHouseMatch(speaker, hero),
            _ => false,
        };
    }

    /// <summary>Whether a reply fits this speaker answering this interaction of the hero's.</summary>
    public static bool Fits(CampaignWorld world, ReplyDef reply, string interaction, bool success, Character speaker, Character hero) =>
        Fits(world, reply, interaction, success, speaker, hero, strict: false);

    /// <summary>
    /// Whether a reply fits; when <paramref name="strict"/>, only a reply naming <paramref name="interaction"/> fits
    /// (free-talk topics take no reply meant for any interaction).
    /// </summary>
    public static bool Fits(CampaignWorld world, ReplyDef reply, string interaction, bool success, Character speaker, Character hero, bool strict)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(reply);
        if (strict && reply.On.Count == 0)
        {
            return false;
        }

        if (reply.Aims.Count > 0 && (world.AimOf(speaker) is not { } aim || !Contains(reply.Aims, aim.Id.Name)))
        {
            return false;
        }

        if ((reply.Outcome == ReplyOutcome.Success && !success) || (reply.Outcome == ReplyOutcome.Failure && success))
        {
            return false;
        }

        if (reply.On.Count > 0 && !Contains(reply.On, interaction))
        {
            return false;
        }

        if (reply.Cultures.Count > 0 && !reply.Cultures.Contains(speaker.Culture))
        {
            return false;
        }

        if (reply.Lifestyles.Count > 0 && !world.WalksOneOf(speaker, reply.Lifestyles))
        {
            return false;
        }

        Soul? soul = world.SoulOf(speaker.Id);
        if (reply.Voices.Count > 0)
        {
            if (soul is not { Voice: >= 0 } || soul.Voice >= world.VoiceList.Count || !Contains(reply.Voices, world.VoiceList[soul.Voice].Id.Name))
            {
                return false;
            }
        }

        foreach (FacetCondition facet in reply.Facets)
        {
            if (soul is null || !facet.Holds(soul.FacetOf(facet.Facet)))
            {
                return false;
            }
        }

        if (reply.MinRelation is not null || reply.MaxRelation is not null)
        {
            int opinion = world.OpinionOf(speaker, hero);
            if ((reply.MinRelation is { } min && opinion < min) || (reply.MaxRelation is { } max && opinion > max))
            {
                return false;
            }
        }

        if (reply.Recalls.Count > 0 && (soul is null || world.RecalledBy(soul, reply.Recalls, hero.Id) is null))
        {
            return false;
        }

        foreach (ReplyWhen when in reply.When)
        {
            if (!Holds(world, when, speaker, hero))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What the speaker says back, with the memory it calls up (for {them} and {where}), or null when nothing fits.</summary>
    public static ReplyPick? PickWithMemory(CampaignWorld world, string interaction, bool success, Character speaker, Character hero, int salt = 0) =>
        PickWithMemory(world, interaction, success, speaker, hero, salt, strict: false);

    /// <summary>What the speaker says back; when <paramref name="strict"/>, only from replies that name <paramref name="interaction"/>.</summary>
    public static ReplyPick? PickWithMemory(CampaignWorld world, string interaction, bool success, Character speaker, Character hero, int salt, bool strict)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(interaction);
        var fits = new List<ReplyDef>();
        int total = 0;
        int newest = int.MinValue;
        Soul? speakerSoul = strict ? world.SoulOf(speaker.Id) : null;
        foreach (ReplyDef reply in strict ? world.Content.RepliesOn(interaction) : world.Content.Replies)
        {
            if (!Fits(world, reply, interaction, success, speaker, hero, strict))
            {
                continue;
            }

            if (strict && reply.PreferRecentMemory && speakerSoul is not null
                && world.RecalledBy(speakerSoul, reply.Recalls, hero.Id) is { Day: var day })
            {
                if (day < newest)
                {
                    continue;
                }
                if (day > newest)
                {
                    newest = day;
                    fits.Clear();
                    total = 0;
                }
            }
            else if (newest != int.MinValue)
            {
                continue;
            }

            fits.Add(reply);
            total += reply.Weight * reply.Lines.Count;
        }

        if (total == 0)
        {
            return null;
        }

        uint roll = Mix((uint)world.Day, (uint)speaker.Id, (uint)hero.Id, Fnv(interaction) ^ (uint)salt) % (uint)total;
        ReplyDef chosen = fits[^1];
        LocalizedText line = chosen.Lines[^1];
        foreach (ReplyDef reply in fits)
        {
            uint span = (uint)(reply.Weight * reply.Lines.Count);
            if (roll < span)
            {
                chosen = reply;
                line = reply.Lines[(int)(roll / (uint)reply.Weight)];
                break;
            }

            roll -= span;
        }

        Memory? memory = chosen.Recalls.Count > 0 && world.SoulOf(speaker.Id) is { } soul ? world.RecalledBy(soul, chosen.Recalls, hero.Id) : null;
        return new ReplyPick(chosen, line, memory);
    }

    /// <summary>What the speaker says back, or null when nothing fits; <paramref name="salt"/> varies the pick (the hour, say).</summary>
    public static LocalizedText? Pick(CampaignWorld world, string interaction, bool success, Character speaker, Character hero, int salt = 0) =>
        PickWithMemory(world, interaction, success, speaker, hero, salt)?.Line;

    private static bool SeasonIs(CampaignWorld world, string id) => world.CurrentSeason is { } season && string.Equals(season.Id, id, StringComparison.Ordinal);

    private static bool Kin(Character a, Character b) =>
        a.Father == b.Id || a.Mother == b.Id || b.Father == a.Id || b.Mother == a.Id
        || (a.Father >= 0 && a.Father == b.Father) || (a.Mother >= 0 && a.Mother == b.Mother);

    private static bool Contains(IReadOnlyList<string> list, string value)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static uint Fnv(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text)
        {
            hash = (hash ^ c) * 16777619;
        }

        return hash;
    }

    private static uint Mix(uint a, uint b, uint c, uint d)
    {
        uint h = (a * 0x9E3779B1u) ^ (b * 0x85EBCA77u) ^ (c * 0xC2B2AE3Du) ^ (d * 0x27D4EB2Fu);
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        return h;
    }
}

/// <summary>A reply picked for a speaker: the reply, its line and the memory it calls up, if any.</summary>
public readonly record struct ReplyPick(ReplyDef Reply, LocalizedText Line, Memory? Memory);
