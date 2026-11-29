using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How a people regards a faction, read off the standing value.</summary>
public enum StandingBand
{
    /// <summary>-100..-41: no bands for sale; villages may rise.</summary>
    Hostile,

    /// <summary>-40..-1: bands cost double.</summary>
    Cold,

    /// <summary>0..39: bands at the usual price.</summary>
    Neutral,

    /// <summary>40..79: bands at half price; the people's own join the court.</summary>
    Friendly,

    /// <summary>80..100: bands at a quarter of the price; the people fight as the faction's own.</summary>
    Sworn,
}

/// <summary>
/// The 맥겨레 on the campaign map: each faction's standing with every people, the mercenary bands for hire where a
/// people has a village, and the ways standing moves (hiring, dismissing, raiding their homes, a band dying to the last).
/// </summary>
public sealed partial class CampaignWorld
{
    public const int MinStanding = -100;
    public const int MaxStanding = 100;
    public const int HireStandingGain = 3;
    public const int DismissStandingLoss = 3;
    public const int FallenBandStandingGain = 2;
    public const int RaidStandingLoss = 2;

    /// <summary>Mercenary blocks one army carries at most.</summary>
    public const int MaxBandsPerArmy = 2;

    private ContentId[] _peopleIds = Array.Empty<ContentId>();
    private Folk[] _peopleData = Array.Empty<Folk>();
    private int[][] _regionPeoples = Array.Empty<int[]>();
    private int[] _standing = Array.Empty<int>();

    /// <summary>Peoples known to the content, in sorted id order; indices are stable for a world.</summary>
    public int PeopleCount => _peopleIds.Length;

    public IReadOnlyList<ContentId> PeopleIds => _peopleIds;

    public Folk FolkOf(int people) => _peopleData[people];

    public int PeopleIndex(ContentId id) => Array.IndexOf(_peopleIds, id);

    /// <summary>A faction's standing with a people, -100..100; unknown pairs read as zero.</summary>
    public int Standing(int faction, int people) =>
        ValidFaction(faction) && people >= 0 && people < _peopleIds.Length ? _standing[faction * _peopleIds.Length + people] : 0;

    public static StandingBand BandOf(int standing) => standing switch
    {
        < -40 => StandingBand.Hostile,
        < 0 => StandingBand.Cold,
        < 40 => StandingBand.Neutral,
        < 80 => StandingBand.Friendly,
        _ => StandingBand.Sworn,
    };

    /// <summary>The peoples with a village in a region, as indices.</summary>
    public IReadOnlyList<int> RegionPeoples(int region) =>
        region >= 0 && region < _regionPeoples.Length ? _regionPeoples[region] : Array.Empty<int>();

    /// <summary>
    /// Silver a faction pays for one of a people's bands: the base price, doubled while the people are cold, halved when
    /// friendly, quartered when sworn; -1 while they are hostile and will not sell.
    /// </summary>
    public int BandPrice(int faction, int people, int band)
    {
        if (people < 0 || people >= _peopleData.Length || band < 0 || band >= _peopleData[people].Bands.Count)
        {
            return -1;
        }

        MercenaryBand offer = _peopleData[people].Bands[band];
        int price = BaseBandPrice(_content.GetUnit(offer.Unit));
        return BandOf(Standing(faction, people)) switch
        {
            StandingBand.Hostile => -1,
            StandingBand.Cold => price * 2,
            StandingBand.Neutral => price,
            StandingBand.Friendly => Math.Max(10, price / 2),
            _ => Math.Max(10, price / 4),
        };
    }

    /// <summary>What a neutral people asks for a band of a unit: twice the unit's raising cost, never under ten silver.</summary>
    public static int BaseBandPrice(UnitType unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return Math.Max(10, unit.Stats.Cost * 2);
    }

    /// <summary>Mercenary blocks an army carries.</summary>
    public static int BandsIn(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        int bands = 0;
        for (int s = 0; s < army.Squads.Count; s++)
        {
            if (army.Squads[s].Mercenary)
            {
                bands++;
            }
        }

        return bands;
    }

    /// <summary>
    /// Why a faction cannot hire a band into an army right now: "army" (not theirs or not resting in a region), "village"
    /// (the people do not live there), "hostile", "silver" or "full"; null when the hire would go through.
    /// </summary>
    public string? HireObstacle(int faction, Army? army, int people, int band)
    {
        if (!ValidFaction(faction) || army is null || !army.IsAlive || army.Faction != faction || army.Node < 0 || army.Raiding || army.Militia)
        {
            return "army";
        }

        if (!RegionPeoples(army.Node).Contains(people))
        {
            return "village";
        }

        int price = BandPrice(faction, people, band);
        if (price < 0)
        {
            return "hostile";
        }

        if (_factions[faction].Silver < price)
        {
            return "silver";
        }

        return BandsIn(army) >= MaxBandsPerArmy ? "full" : null;
    }

    internal void SeedStanding()
    {
        _peopleData = _content.Peoples.ToArray();
        _peopleIds = _peopleData.Select(p => p.Id).ToArray();
        _standing = new int[_factions.Length * _peopleIds.Length];
        for (int f = 0; f < _factions.Length; f++)
        {
            string culture = _factions[f].Culture.Value;
            for (int p = 0; p < _peopleData.Length; p++)
            {
                _standing[f * _peopleIds.Length + p] = _peopleData[p].Standing.TryGetValue(culture, out int seed) ? Math.Clamp(seed, MinStanding, MaxStanding) : 0;
            }
        }

        _regionPeoples = new int[_regionData.Length][];
        for (int r = 0; r < _regionData.Length; r++)
        {
            var here = new List<int>();
            foreach (ContentId id in _regionData[r].Peoples)
            {
                int index = PeopleIndex(id);
                if (index >= 0 && !here.Contains(index))
                {
                    here.Add(index);
                }
            }

            here.Sort();
            _regionPeoples[r] = here.ToArray();
        }
    }

    /// <summary>Test hook: sets a standing outright.</summary>
    internal void SetStanding(int faction, int people, int value)
    {
        _standing[faction * _peopleIds.Length + people] = Math.Clamp(value, MinStanding, MaxStanding);
    }

    private void ChangeStanding(int faction, int people, int delta)
    {
        if (!ValidFaction(faction) || people < 0 || people >= _peopleIds.Length)
        {
            return;
        }

        int index = faction * _peopleIds.Length + people;
        _standing[index] = Math.Clamp(_standing[index] + delta, MinStanding, MaxStanding);
    }

    private void HireBand(HireBandCommand command)
    {
        int f = command.PlayerId;
        Army? army = ArmyById(command.ArmyId);
        int people = PeopleIndex(command.People);
        if (people < 0 || HireObstacle(f, army, people, command.Band) is not null)
        {
            return;
        }

        MercenaryBand offer = _peopleData[people].Bands[command.Band];
        int price = BandPrice(f, people, command.Band);
        _factions[f].Silver -= price;
        army!.Squads.Add(new ArmySquad(offer.Unit, offer.Size, offer.Size, people));
        ChangeStanding(f, people, HireStandingGain);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BandHired, army.Node, army.Id, -1, f, People: people));
    }

    private void DismissBand(DismissBandCommand command)
    {
        int f = command.PlayerId;
        Army? army = ArmyById(command.ArmyId);
        if (!ValidFaction(f) || army is null || !army.IsAlive || army.Faction != f || command.Squad < 0 || command.Squad >= army.Squads.Count)
        {
            return;
        }

        ArmySquad squad = army.Squads[command.Squad];
        if (!squad.Mercenary || army.Squads.Count == 1)
        {
            return;
        }

        army.Squads.RemoveAt(command.Squad);
        ChangeStanding(f, squad.People, -DismissStandingLoss);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BandDismissed, RegionOf(army), army.Id, -1, f, People: squad.People));
    }

    /// <summary>A band that died to the last man becomes a tale among its people, told in the faction's favour.</summary>
    private void BandFell(Army army, ArmySquad squad)
    {
        ChangeStanding(army.Faction, squad.People, FallenBandStandingGain);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BandFell, RegionOf(army), army.Id, -1, army.Faction, People: squad.People));
    }

    /// <summary>Every day an army raids a region, the peoples living there think less of its faction.</summary>
    internal void RaidStanding()
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || !army.Raiding || army.Node < 0)
            {
                continue;
            }

            IReadOnlyList<int> here = RegionPeoples(army.Node);
            for (int p = 0; p < here.Count; p++)
            {
                ChangeStanding(army.Faction, here[p], -RaidStandingLoss);
            }
        }
    }

    private void WriteStandingHash(StateHasher hasher)
    {
        hasher.Add(_standing.Length);
        for (int i = 0; i < _standing.Length; i++)
        {
            hasher.Add(_standing[i]);
        }
    }

    private void SaveStanding(SimWriter writer)
    {
        writer.WriteInt32(_standing.Length);
        for (int i = 0; i < _standing.Length; i++)
        {
            writer.WriteInt32(_standing[i]);
        }
    }

    private void LoadStanding(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _standing.Length)
        {
            throw new InvalidDataException($"Saved standing table has {count} entries but the world has {_standing.Length}.");
        }

        for (int i = 0; i < count; i++)
        {
            _standing[i] = reader.ReadInt32();
        }
    }
}
