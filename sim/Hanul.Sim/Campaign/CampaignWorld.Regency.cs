using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public enum RegencyRule : byte
{
    None,
    Family,
    Temple,
    Council,
}

/// <summary>A minor's claim and the adult temporarily exercising the court's powers.</summary>
public readonly record struct Regency(int Heir, int Regent, int Predecessor, RegencyRule Rule);

public sealed partial class CampaignWorld
{
    private const uint RegencyTag = 0x59434752; // RGCY
    private readonly SortedDictionary<int, Regency> _regencies = new();

    public Regency? RegencyOf(int faction) => _regencies.TryGetValue(faction, out Regency regency) ? regency : null;

    private void StartOpeningRegency(CampaignSetup setup)
    {
        if (setup.OpeningRegency is not { } opening)
        {
            return;
        }

        int year = setup.SagaEra is { } era && _content.TryGetSagaEra(era, out SagaEraDef? definition)
            ? definition!.Year : FirstStrifeYear;
        int faction = Array.FindIndex(_factions, court => !court.Minor && court.Culture == opening.Culture);
        if (year != opening.Year || faction < 0)
        {
            return;
        }

        int home = CapitalOf(faction);
        if (home < 0 || _regions[home].Owner != faction)
        {
            return;
        }

        if (RulerOf(faction) is { } former)
        {
            former.Post = CharacterPost.Courtier;
        }

        Culture culture = _content.GetCulture(opening.Culture);
        Character heir = NewPerson(culture, faction, opening.Heir.Age, CharacterPost.Child, home, named: opening.Heir);
        heir.Loyalty = 70;
        Character regent = NewPerson(culture, faction, opening.Regent.Age, CharacterPost.Ruler, home,
            bias: new[] { Ability.Governance, Ability.Wisdom }, named: opening.Regent);
        regent.Fame = 55;
        regent.Loyalty = Character.MaxLoyalty;
        _factions[faction].Ruler = regent.Id;
        _regencies[faction] = new Regency(heir.Id, regent.Id, -1, opening.Rule);
        House dynasty = HouseOf(heir)!;
        dynasty.Seat = home;
        dynasty.Prestige = House.NotablePrestige + OwnedRegions(faction) * 10;
    }

    private RegencyRule RegencyRuleOf(int faction)
    {
        if (_factions[faction].Minor)
        {
            return RegencyRule.None;
        }

        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            if (entry.Court != faction)
            {
                continue;
            }

            int option = SagaChosen(i);
            var options = _beatDefs[entry.Beat].Options;
            if ((uint)option < (uint)options.Count && options[option].CourtRegency is { } rule)
            {
                return rule;
            }
        }

        return RegencyRule.None;
    }

    private bool TryRegencyOnSuccession(int faction, Character? outgoing)
    {
        if (!ValidFaction(faction))
        {
            return false;
        }

        if (RegencyOf(faction) is { } existing)
        {
            if (RegencyHeir(faction, existing) is { } ward)
            {
                if (ward.IsAdultAt(Day, DaysPerYear) && ward.Post != CharacterPost.Prisoner && ward.HeldBy < 0)
                {
                    EndRegency(faction, existing, ward);
                }
                else
                {
                    InstallRegent(faction, existing, ward);
                }

                return true;
            }

            _regencies.Remove(faction);
            return false;
        }

        if (outgoing is not { IsAlive: false } || OwnedRegions(faction) == 0)
        {
            return false;
        }

        RegencyRule rule = RegencyRuleOf(faction);
        if (rule == RegencyRule.None)
        {
            return false;
        }

        Character? heir = ReservedMinorHeir(faction, outgoing);
        if (heir is null)
        {
            return false;
        }

        InstallRegent(faction, new Regency(heir.Id, -1, outgoing.Id, rule), heir);
        return true;
    }

    private Character? ReservedMinorHeir(int faction, Character outgoing)
    {
        Character? named = CharacterById(HouseOf(outgoing)?.Heir ?? -1);
        if (named is { Post: CharacterPost.Child } && named.IsAlive && named.Faction == faction
            && !named.IsAdultAt(Day, DaysPerYear))
        {
            return named;
        }

        Character? eldest = Eldest(_people.Where(person => person.IsAlive && person.Faction == faction
            && (person.Father == outgoing.Id || person.Mother == outgoing.Id) && person.Post != CharacterPost.Prisoner).ToList());
        return eldest is { Post: CharacterPost.Child } && !eldest.IsAdultAt(Day, DaysPerYear) ? eldest : null;
    }

    private Character? RegencyHeir(int faction, Regency regency) =>
        CharacterById(regency.Heir) is { IsAlive: true } heir && heir.Faction == faction && OwnedRegions(faction) > 0 ? heir : null;

    private void InstallRegent(int faction, Regency regency, Character heir)
    {
        List<Character> candidates = CourtOf(faction);
        candidates.RemoveAll(person => person.Id == heir.Id || !person.IsAdultAt(Day, DaysPerYear) || person.HeldBy >= 0);
        Character? regent = regency.Rule switch
        {
            RegencyRule.Family => candidates.FirstOrDefault(person => person.Id == heir.Father || person.Id == heir.Mother),
            RegencyRule.Temple => Best(candidates.FindAll(person => FaithOf(person) == FaithOfFaction(faction)),
                person => PietyOf(person) * 2 + person.Wisdom + person.Governance),
            _ => null,
        };
        regent ??= Best(candidates, person => person.Governance + person.Loyalty
            + (regency.Rule == RegencyRule.Family && person.House == heir.House ? 70 : 0));

        _factions[faction].Ruler = regent?.Id ?? -1;
        _regencies[faction] = regency with { Regent = _factions[faction].Ruler };
        if (regent is not null)
        {
            regent.Post = CharacterPost.Ruler;
            regent.Governs = -1;
            DropMissions(regent, blame: false);
            if (regent.Id != regency.Regent)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegencyStarted, CapitalOf(faction), -1, -1, faction, regent.Id, heir.Id));
            }
        }
    }

    private void RegencyDaily()
    {
        if (_regencies.Count == 0)
        {
            return;
        }

        for (int faction = 0; faction < _factions.Length; faction++)
        {
            if (RegencyOf(faction) is not { } regency)
            {
                continue;
            }

            Character? heir = RegencyHeir(faction, regency);
            if (heir is null)
            {
                _regencies.Remove(faction);
                Character? regent = RulerOf(faction);
                if (regent is { IsAlive: true, Post: CharacterPost.Ruler } && OwnedRegions(faction) > 0)
                {
                    Character? predecessor = CharacterById(regency.Predecessor);
                    Enthrone(faction, regent, predecessor, predecessor is null ? null : HouseOf(predecessor));
                }
            }
            else if (heir.IsAdultAt(Day, DaysPerYear) && heir.Post != CharacterPost.Prisoner && heir.HeldBy < 0)
            {
                EndRegency(faction, regency, heir);
            }
        }
    }

    private void EndRegency(int faction, Regency regency, Character heir)
    {
        if (CharacterById(regency.Regent) is { IsAlive: true, Post: CharacterPost.Ruler } regent)
        {
            regent.Post = ArmyById(regent.Army) is { IsAlive: true } army && army.General == regent.Id
                ? CharacterPost.General : CharacterPost.Courtier;
        }

        Character? predecessor = CharacterById(regency.Predecessor);
        Enthrone(faction, heir, predecessor, predecessor is null ? null : HouseOf(predecessor));
        Record(heir, DeedKind.CrownedAfterRegency, faction);
    }

    private bool RulerCrownedAfterRegency(int faction, int days)
    {
        if (RegencyOf(faction) is not null || RulerOf(faction) is not { IsAlive: true } ruler)
        {
            return false;
        }

        bool handedOver = false;
        for (int i = ruler.Deeds.Count - 1; i >= 0; i--)
        {
            Deed deed = ruler.Deeds[i];
            if (deed.Subject != faction)
            {
                continue;
            }

            if (deed.Kind == DeedKind.CrownedAfterRegency)
            {
                handedOver = true;
            }
            else if (deed.Kind == DeedKind.Crowned)
            {
                return handedOver && Day - deed.Day >= days;
            }
        }

        return false;
    }

    private void HashRegencies(StateHasher hasher)
    {
        if (_regencies.Count == 0)
        {
            return;
        }

        hasher.Add(RegencyTag);
        hasher.Add(_regencies.Count);
        foreach ((int faction, Regency regency) in _regencies)
        {
            hasher.Add(faction);
            hasher.Add(regency.Heir);
            hasher.Add(regency.Regent);
            hasher.Add(regency.Predecessor);
            hasher.Add((byte)regency.Rule);
        }
    }

    private void SaveRegencies(SimWriter writer)
    {
        if (_regencies.Count == 0)
        {
            return;
        }

        writer.WriteUInt32(RegencyTag);
        writer.WriteInt32(_regencies.Count);
        foreach ((int faction, Regency regency) in _regencies)
        {
            writer.WriteInt32(faction);
            writer.WriteInt32(regency.Heir);
            writer.WriteInt32(regency.Regent);
            writer.WriteInt32(regency.Predecessor);
            writer.WriteInt32((int)regency.Rule);
        }
    }

    private void LoadRegencies(SimReader reader)
    {
        _regencies.Clear();
        if (!reader.TryReadTag(RegencyTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count <= 0 || count > _factions.Length || count > reader.Remaining / (sizeof(int) * 5))
        {
            throw new InvalidDataException("Invalid regency count.");
        }

        for (int i = 0; i < count; i++)
        {
            int faction = reader.ReadInt32();
            var regency = new Regency(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), (RegencyRule)reader.ReadInt32());
            if (!ValidFaction(faction) || regency.Rule is not (RegencyRule.Family or RegencyRule.Temple or RegencyRule.Council)
                || CharacterById(regency.Heir) is null || (regency.Predecessor != -1 && CharacterById(regency.Predecessor) is null)
                || _factions[faction].Ruler != regency.Regent || (regency.Regent != -1 && CharacterById(regency.Regent) is null)
                || !_regencies.TryAdd(faction, regency))
            {
                throw new InvalidDataException("Invalid regency.");
            }
        }
    }
}
