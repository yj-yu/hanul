using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 출신 배경: a drifter comes from somewhere (a hunter's hills, a fallen house, a deserted camp). The background fits
/// the ability the person is best at, is fixed once given, and decides which ability grows with their victories as a
/// companion and how much they ask to join, to be paid and to be trusted. Choosing draws nothing from the world's
/// random stream: among the backgrounds that fit, the person's id and birth day pick one.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Gives the person a background if they have none and one fits; returns it.</summary>
    internal BackgroundDef? AssignBackground(Character person)
    {
        if (BackgroundOf(person) is { } known)
        {
            return known;
        }

        string best = AbilityKey(person.BestAbility());
        var fits = new List<BackgroundDef>();
        foreach (BackgroundDef def in _content.Backgrounds)
        {
            if (def.Growth == best)
            {
                fits.Add(def);
            }
        }

        if (fits.Count == 0)
        {
            return null;
        }

        int pick = (int)(((long)person.Id * 7 + person.BirthDay) % fits.Count);
        BackgroundDef chosen = fits[pick < 0 ? pick + fits.Count : pick];
        person.Background = chosen.Id;
        return chosen;
    }

    /// <summary>The person's background, or null.</summary>
    public BackgroundDef? BackgroundOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.Background is { } id && _content.TryGetBackground(id, out BackgroundDef? def) ? def : null;
    }

    /// <summary>The joining gift, shifted by where the person comes from; a spouse still asks nothing.</summary>
    public int HireFee(Character hero, Character person)
    {
        int fee = CompanionFee(hero, person);
        BackgroundDef? background = BackgroundOf(person);
        return fee == 0 || background is null ? fee : Math.Max(1, fee * (100 + background.FeePercent) / 100);
    }

    /// <summary>What this companion of the leader's company is paid a day: the company's wage shifted by background, never below one.</summary>
    public int WageOf(Character leader, Character companion) => WageFromRate(companion, WageOf(leader));

    private int WageFromRate(Character companion, int wage) =>
        BackgroundOf(companion) is { } background ? Math.Max(1, wage + background.Wage) : wage;

    /// <summary>The goodwill a new companion starts with.</summary>
    public int StartingLoyaltyOf(Character person) =>
        Math.Clamp(CompanionStartingLoyalty + (BackgroundOf(person)?.Loyalty ?? 0), 0, Character.MaxLoyalty);

    /// <summary>The ability that rises with a companion's victories: their background's, or valour for anyone without one.</summary>
    public Ability GrowthOf(Character person) => BackgroundOf(person)?.Growth switch
    {
        "wisdom" => Ability.Wisdom,
        "command" => Ability.Command,
        "governance" => Ability.Governance,
        "charm" => Ability.Charm,
        _ => Ability.Valour,
    };

    /// <summary>A person takes to a hero's company: their background is fixed, and their goodwill starts from it.</summary>
    private void JoinWithBackground(Character person)
    {
        AssignBackground(person);
        person.Loyalty = StartingLoyaltyOf(person);
    }

    private void AssignDrifterBackgrounds()
    {
        for (int i = 0; i < _people.Count; i++)
        {
            if (_people[i].Post == CharacterPost.Drifter)
            {
                AssignBackground(_people[i]);
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteBackgroundHash(StateHasher hasher)
    {
        hasher.Add(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            hasher.Add(_people[i].Background?.Value ?? string.Empty);
        }
    }

    private void SaveBackgrounds(SimWriter writer)
    {
        writer.WriteInt32(_people.Count);
        for (int i = 0; i < _people.Count; i++)
        {
            writer.WriteString(_people[i].Background?.Value ?? string.Empty);
        }
    }

    private void LoadBackgrounds(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _people.Count)
        {
            throw new InvalidDataException($"Snapshot has backgrounds for {count} people, the world has {_people.Count}.");
        }

        for (int i = 0; i < count; i++)
        {
            string id = reader.ReadString();
            _people[i].Background = id.Length == 0 ? null : ContentId.Parse(id);
        }
    }
}
