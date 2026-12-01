using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>An oath a person has sworn and not yet kept or broken: whom or where it names, what it was measured from, and its last day.</summary>
public sealed record SwornOath(int Person, ContentId Oath, int Target, int Baseline, int SwornDay, int Until);

/// <summary>
/// 서약: a hero swears to avenge, to win, to walk to a far region or to make a name before the days run out. The vow
/// lifts their abilities while it stands; kept, it pays renown and calm and raises an ability for good; broken by the
/// deadline it costs renown and sleep. A vengeance whose nemesis dies first is released without shame.
/// </summary>
public sealed partial class CampaignWorld
{
    private readonly List<SwornOath> _oaths = new();

    public IReadOnlyList<SwornOath> Oaths => _oaths;

    /// <summary>The oath the person has sworn and still stands under, or null.</summary>
    public SwornOath? OathOf(int person)
    {
        for (int i = 0; i < _oaths.Count; i++)
        {
            if (_oaths[i].Person == person)
            {
                return _oaths[i];
            }
        }

        return null;
    }

    /// <summary>Why the person cannot swear the oath now, or null: "dead", "sworn" (one at a time), "nemesis" (vengeance needs one), "place" (nowhere to stand).</summary>
    public string? OathObstacle(Character person, OathDef def)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(def);
        if (!person.IsAlive)
        {
            return "dead";
        }

        if (OathOf(person.Id) is not null)
        {
            return "sworn";
        }

        if (def.Kind == OathKind.Vengeance && CharacterById(person.Nemesis) is not { IsAlive: true })
        {
            return "nemesis";
        }

        if (def.Kind == OathKind.ReliefDelivery && ReliefMissionForVow(person) is null)
        {
            return "relief";
        }

        return def.Kind == OathKind.Pilgrimage && LocationOf(person) < 0 ? "place" : null;
    }

    private void SwearOath(SwearOathCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && _content.TryGetOath(command.Oath, out OathDef? def) && OathObstacle(hero, def!) is null)
        {
            Swear(hero, def!);
        }
    }

    /// <summary>The person swears the oath, which they must be able to (tests call it directly); a pilgrimage draws its far region now.</summary>
    internal SwornOath Swear(Character person, OathDef def)
    {
        int target = -1;
        int baseline = 0;
        int until = Day + def.Days;
        switch (def.Kind)
        {
            case OathKind.Vengeance:
                target = person.Nemesis;
                break;
            case OathKind.Victories:
                baseline = person.Victories;
                break;
            case OathKind.Renown:
                baseline = person.Fame;
                break;
            case OathKind.Pilgrimage:
                target = PilgrimageTarget(LocationOf(person));
                break;
            case OathKind.ReliefDelivery:
                Mission mission = ReliefMissionForVow(person) ?? throw new InvalidOperationException("A relief vow needs an active delivery.");
                target = mission.Id;
                until = Math.Min(until, mission.DueDay);
                break;
        }

        var oath = new SwornOath(person.Id, def.Id, target, baseline, Day, until);
        int at = 0;
        while (at < _oaths.Count && _oaths[at].Person < person.Id)
        {
            at++;
        }

        _oaths.Insert(at, oath);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OathSworn, LocationOf(person), -1, -1, person.Faction, person.Id, def.Kind == OathKind.Vengeance ? target : -1, Value: IndexOfOath(def.Id), Amount: target));
        return oath;
    }

    /// <summary>A land region at least three steps of road from where the swearer stands (the farthest, if none is that far), drawn from the world's dice.</summary>
    private int PilgrimageTarget(int from)
    {
        var far = new List<int>();
        int best = from;
        int bestSteps = -1;
        for (int i = 0; i < _landRegions.Length; i++)
        {
            int region = _landRegions[i];
            int steps = RoadSteps(from, region);
            if (steps >= 3)
            {
                far.Add(region);
            }

            if (steps > bestSteps)
            {
                bestSteps = steps;
                best = region;
            }
        }

        return far.Count == 0 ? best : far[Random.NextInt(far.Count)];
    }

    /// <summary>Steps of road between two regions by breadth-first search over the links; a large number when unreachable.</summary>
    private int RoadSteps(int from, int to)
    {
        if (from == to)
        {
            return 0;
        }

        var seen = new bool[_regionData.Length];
        var frontier = new List<int> { from };
        seen[from] = true;
        for (int steps = 1; frontier.Count > 0 && steps < 64; steps++)
        {
            var next = new List<int>();
            foreach (int region in frontier)
            {
                foreach (int link in LinksOf(region))
                {
                    if (link == to)
                    {
                        return steps;
                    }

                    if (!seen[link])
                    {
                        seen[link] = true;
                        next.Add(link);
                    }
                }
            }

            frontier = next;
        }

        return 999;
    }

    private void OathsDaily()
    {
        for (int i = 0; i < _oaths.Count; i++)
        {
            SwornOath oath = _oaths[i];
            Character? person = CharacterById(oath.Person);
            if (person is null || !person.IsAlive || !_content.TryGetOath(oath.Oath, out OathDef? def))
            {
                _oaths.RemoveAt(i--);
                continue;
            }

            Mission? relief = def!.Kind == OathKind.ReliefDelivery ? MissionById(oath.Target) : null;
            if (Kept(person, def, oath))
            {
                _oaths.RemoveAt(i--);
                KeepOath(person, def!, oath);
            }
            else if ((def.Kind == OathKind.Vengeance && CharacterById(oath.Target) is not { IsAlive: true })
                || (def.Kind == OathKind.ReliefDelivery && (relief is null || relief.State == MissionState.Withdrawn)))
            {
                _oaths.RemoveAt(i--);
                int related = def.Kind == OathKind.Vengeance ? oath.Target : -1;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.OathReleased, LocationOf(person), -1, -1, person.Faction,
                    person.Id, related, Value: IndexOfOath(def.Id)));
            }
            else if (Day > oath.Until || relief?.State == MissionState.Failed)
            {
                _oaths.RemoveAt(i--);
                person.Fame = Math.Max(0, person.Fame - def.BreakFame);
                AddStress(person, def.BreakStress);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.OathBroken, LocationOf(person), -1, -1, person.Faction, person.Id, Value: IndexOfOath(def.Id)));
            }
        }
    }

    private bool Kept(Character person, OathDef def, SwornOath oath) => def.Kind switch
    {
        OathKind.Vengeance => person.Deeds.Any(d => d.Kind == DeedKind.AvengedNemesis && d.Subject == oath.Target && d.Day >= oath.SwornDay),
        OathKind.Victories => person.Victories - oath.Baseline >= def.Goal,
        OathKind.Renown => person.Fame - oath.Baseline >= def.Goal,
        OathKind.ReliefDelivery => MissionById(oath.Target) is { Kind: MissionKind.DeliverRelief, State: MissionState.Done } mission
            && mission.Assignee == person.Id && mission.ClosedDay >= oath.SwornDay && mission.ClosedDay <= oath.Until,
        _ => LocationOf(person) == oath.Target,
    };

    private void KeepOath(Character person, OathDef def, SwornOath oath)
    {
        person.Fame += def.RewardFame;
        AddPiety(person, def.RewardPiety);
        AddStress(person, -def.RewardCalm);
        foreach (KeyValuePair<string, int> raise in def.Reward.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            person.Raise(AbilityOfKey(raise.Key), raise.Value);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.OathKept, LocationOf(person), -1, -1, person.Faction, person.Id, oath.Target, Value: IndexOfOath(def.Id)));
    }

    private Mission? ReliefMissionForVow(Character person) =>
        MissionOf(person.Id) is { Kind: MissionKind.DeliverRelief, RewardSilver: > 0 } mission
            && Day <= mission.DueDay && ReliefCrisisOf(mission) is not null ? mission : null;

    private OathDef? ReliefVowFor(Character courier, Mission mission) =>
        OathOf(courier.Id) is { } oath && oath.Target == mission.Id && Day >= oath.SwornDay && Day <= oath.Until
            && _content.TryGetOath(oath.Oath, out OathDef? def) && def is { Kind: OathKind.ReliefDelivery } ? def : null;

    /// <summary>What the person's standing oath adds to an ability (by lowercase name).</summary>
    private int OathAbilityBonus(Character person, string key) =>
        OathOf(person.Id) is { } oath && _content.TryGetOath(oath.Oath, out OathDef? def) && def!.Abilities.TryGetValue(key, out int shift) ? shift : 0;

    private int IndexOfOath(ContentId id)
    {
        int index = 0;
        foreach (OathDef def in _content.Oaths)
        {
            if (def.Id == id)
            {
                return index;
            }

            index++;
        }

        return -1;
    }

    private static Ability AbilityOfKey(string key) => key switch
    {
        "wisdom" => Ability.Wisdom,
        "command" => Ability.Command,
        "governance" => Ability.Governance,
        "charm" => Ability.Charm,
        _ => Ability.Valour,
    };

    // ---------------------------------------------------------------- hash, save, load

    private void WriteOathHash(StateHasher hasher)
    {
        hasher.Add(_oaths.Count);
        for (int i = 0; i < _oaths.Count; i++)
        {
            SwornOath oath = _oaths[i];
            hasher.Add(oath.Person);
            hasher.Add(oath.Oath.Value);
            hasher.Add(oath.Target);
            hasher.Add(oath.Baseline);
            hasher.Add(oath.SwornDay);
            hasher.Add(oath.Until);
        }
    }

    private void SaveOaths(SimWriter writer)
    {
        writer.WriteInt32(_oaths.Count);
        for (int i = 0; i < _oaths.Count; i++)
        {
            SwornOath oath = _oaths[i];
            writer.WriteInt32(oath.Person);
            writer.WriteString(oath.Oath.Value);
            writer.WriteInt32(oath.Target);
            writer.WriteInt32(oath.Baseline);
            writer.WriteInt32(oath.SwornDay);
            writer.WriteInt32(oath.Until);
        }
    }

    private void LoadOaths(SimReader reader)
    {
        _oaths.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int person = reader.ReadInt32();
            var id = ContentId.Parse(reader.ReadString());
            _oaths.Add(new SwornOath(person, id, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }
    }
}
