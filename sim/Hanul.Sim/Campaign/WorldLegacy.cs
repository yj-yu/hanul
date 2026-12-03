using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How an age of the world came to its end.</summary>
public enum AgeEnding : byte
{
    /// <summary>The player laid the age down of their own will.</summary>
    LaidDown,

    /// <summary>One court conquered the land.</summary>
    Conquest,

    /// <summary>One court grew so rich and orderly the age was called its own.</summary>
    Prosperity,

    /// <summary>One court raised the Heavenspire again and held it.</summary>
    Heavenspire,

    /// <summary>The played hero died with nobody to take up their story.</summary>
    LineEnded,
}

/// <summary>What became of a court by the end of its age.</summary>
public enum RealmFate : byte
{
    /// <summary>Still stood when the age ended.</summary>
    Endured,

    /// <summary>Lost its last ground.</summary>
    Fell,

    /// <summary>Won the age.</summary>
    Triumphed,
}

/// <summary>A court of a past age: its name, culture, seat, how much land it held at the end and what became of it.</summary>
public sealed record AgeRealm(LocalizedText Names, ContentId Culture, ContentId Seat, int Regions, RealmFate Fate, LocalizedText Ruler);

/// <summary>
/// A person a past age remembers: name, culture, the court they served, renown, where they were last (or died),
/// battles won, and the relic of the age they carried (an index into <see cref="AgeRecord.Relics"/>, or -1).
/// </summary>
public sealed record AgePerson(LocalizedText Names, ContentId Culture, LocalizedText Realm, int Fame, bool Played, bool Died,
    ContentId Region, int Victories, int Relic, LocalizedText? Honour = null);

/// <summary>A storied piece of a past age: its kind, the name people knew it by, its renown, its last holder and where it was last.</summary>
public sealed record AgeRelic(ContentId Def, LocalizedText Names, int Renown, LocalizedText Holder, ContentId Region, int Marks);

/// <summary>A field of a past age where many battles were fought, and how many.</summary>
public sealed record AgeField(ContentId Region, int Battles);

/// <summary>A decision recorded in the annals with its place and the words used at the time.</summary>
public sealed record AgeDecision(ContentId Beat, ContentId Region, LocalizedText Scene, LocalizedText Choice, LocalizedText? Echo = null, ContentId? EchoBeat = null);

/// <summary>
/// One finished game, as the next worlds remember it: when and how it ended, its courts, its people of renown, its
/// relics and its bloodiest fields. <see cref="Key"/> tells games apart, so recording the same game again replaces its age.
/// </summary>
public sealed record AgeRecord(
    int Number,
    string Key,
    string Scenario,
    int Days,
    AgeEnding Ending,
    LocalizedText Victor,
    IReadOnlyList<AgeRealm> Realms,
    IReadOnlyList<AgePerson> People,
    IReadOnlyList<AgeRelic> Relics,
    IReadOnlyList<AgeField> Fields)
{
    public IReadOnlyList<AgeDecision> Decisions { get; init; } = Array.Empty<AgeDecision>();
}

/// <summary>Names the sim cannot make by itself (people's names in both languages, an artifact's earned title).</summary>
public interface ILegacyNames
{
    LocalizedText Person(Character person);

    LocalizedText Relic(Item item);
}

/// <summary>Names as the sim knows them, for hosts without the client's words: a person's own name in both tongues, a relic by its kind.</summary>
public sealed class PlainLegacyNames : ILegacyNames
{
    private readonly ContentDatabase _content;

    public PlainLegacyNames(ContentDatabase content)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
    }

    public LocalizedText Person(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return new LocalizedText { Ko = person.Name, En = person.Name };
    }

    public LocalizedText Relic(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _content.TryGetItem(item.Def, out ItemDef? def) && def is not null ? def.Names : new LocalizedText { Ko = item.Def.Name, En = item.Def.Name };
    }
}

/// <summary>
/// 천추사 (the annals of the ages): the history of every game the player finished, carried from world to world in a
/// local file. A new world reads it and seeds itself with what the past left behind: the ruins of fallen seats, the
/// barrows of heroes with the relics they bore, and fields where the restless dead still walk. The legacy is plain
/// data; it enters a world only through <see cref="CampaignSetup.Legacy"/>, and a world without one is unchanged.
/// </summary>
public sealed class WorldLegacy
{
    /// <summary>Ages the annals keep; the oldest is forgotten first.</summary>
    public const int MaxAges = 12;

    /// <summary>Courts, people, relics and fields an age keeps at most.</summary>
    public const int MaxRealms = 24;

    public const int MaxPeople = 10;

    public const int MaxRelics = 10;

    public const int MaxFields = 4;

    /// <summary>Fame a person needs to be remembered (the played hero always is).</summary>
    public const int RememberedFame = 20;

    /// <summary>Battles won on one field before it is remembered.</summary>
    public const int RememberedBattles = 3;

    private const uint Magic = 0x5447_4148; // "HAGT"

    private const int OriginalVersion = 1;
    private const int HonourVersion = 2;
    private const int DecisionVersion = 3;
    private const int EchoVersion = 4;
    private const int EchoBeatVersion = 5;
    private const int WiderDecisionsVersion = 6;
    private const int OriginalMaxDecisions = 8;
    private const int MaxDecisions = 32;

    private readonly List<AgeRecord> _ages = new();

    public WorldLegacy()
    {
    }

    public WorldLegacy(IEnumerable<AgeRecord> ages)
    {
        ArgumentNullException.ThrowIfNull(ages);
        foreach (AgeRecord age in ages)
        {
            _ages.Add(age);
        }

        Renumber();
    }

    /// <summary>The remembered ages, oldest first; an age's Number counts from the first age ever recorded.</summary>
    public IReadOnlyList<AgeRecord> Ages => _ages;

    /// <summary>Adds an age (replacing one with the same key in place) and forgets the oldest beyond <see cref="MaxAges"/>.</summary>
    public void Add(AgeRecord age)
    {
        ArgumentNullException.ThrowIfNull(age);
        int at = _ages.FindIndex(a => a.Key == age.Key);
        if (at >= 0)
        {
            _ages[at] = age with { Number = _ages[at].Number };
            return;
        }

        int number = _ages.Count == 0 ? 1 : _ages[^1].Number + 1;
        _ages.Add(age with { Number = number });
        while (_ages.Count > MaxAges)
        {
            _ages.RemoveAt(0);
        }
    }

    /// <summary>Registers a finished campaign or adds witnesses to the record of the same ending.</summary>
    internal AgeArchiveChange RecordConclusion(CampaignWorld world, string key, string scenario, int playedHero, AgeEnding ending, ILegacyNames names)
    {
        int index = _ages.FindIndex(age => age.Key == key);
        if (index < 0)
        {
            Add(CaptureConclusion());
            return AgeArchiveChange.Recorded;
        }

        AgeRecord archived = _ages[index];
        if (world.Day < archived.Days)
        {
            return AgeArchiveChange.Unchanged;
        }

        IReadOnlyList<AgeDecision> witnessed = RecordDecisions(world, playedHero);
        var current = witnessed.ToDictionary(decision => decision.Beat);
        if (archived.Decisions.Any(saved => !current.TryGetValue(saved.Beat, out AgeDecision? decision) || !AgreesWith(saved, decision)))
        {
            return AgeArchiveChange.Unchanged;
        }

        if (archived.Ending == AgeEnding.LaidDown && ending != AgeEnding.LaidDown)
        {
            AgeRecord concluded = CaptureConclusion();
            _ages[index] = concluded with { Number = archived.Number, Decisions = AddWitnesses(archived, witnessed, current) };
            return AgeArchiveChange.Recorded;
        }

        AgeDecision[] decisions = AddWitnesses(archived, witnessed, current);
        if (archived.Decisions.SequenceEqual(decisions))
        {
            return AgeArchiveChange.Unchanged;
        }

        _ages[index] = archived with { Decisions = decisions };
        return AgeArchiveChange.Amended;

        AgeRecord CaptureConclusion()
        {
            AgeRecord snapshot = Record(world, key, scenario, playedHero, ending, names);
            return world.VictoryDay >= 0 && (ending is AgeEnding.Conquest or AgeEnding.Prosperity or AgeEnding.Heavenspire)
                ? snapshot with { Days = world.VictoryDay }
                : snapshot;
        }
    }

    private static bool AgreesWith(AgeDecision saved, AgeDecision current)
    {
        if (saved.Region != current.Region || saved.Choice != current.Choice)
        {
            return false;
        }

        return saved.Echo is null || current.Echo is null
            || (saved.EchoBeat is { } before && current.EchoBeat is { } after ? before == after : saved.Echo == current.Echo);
    }

    private static AgeDecision[] AddWitnesses(AgeRecord archived, IReadOnlyList<AgeDecision> witnessed,
        IReadOnlyDictionary<ContentId, AgeDecision> current)
    {
        var present = archived.Decisions.Select(decision => decision.Beat).ToHashSet();
        return archived.Decisions.Select(saved =>
        {
            AgeDecision seen = current[saved.Beat];
            return saved with { Echo = saved.Echo ?? seen.Echo, EchoBeat = saved.EchoBeat ?? seen.EchoBeat };
        }).Concat(witnessed.Where(decision => !present.Contains(decision.Beat))).Take(MaxDecisions).ToArray();
    }

    private void Renumber()
    {
        for (int i = 1; i < _ages.Count; i++)
        {
            if (_ages[i].Number <= _ages[i - 1].Number)
            {
                _ages[i] = _ages[i] with { Number = _ages[i - 1].Number + 1 };
            }
        }
    }

    // ---------------------------------------------------------------- recording an age

    /// <summary>
    /// The age a world has lived so far: its courts by fate and size, its most renowned people (the played hero first),
    /// its storied relics (and whatever the played hero carried), and its most fought-over fields.
    /// </summary>
    public static AgeRecord Record(CampaignWorld world, string key, string scenario, int playedHero, AgeEnding ending, ILegacyNames names)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(names);
        var empty = new LocalizedText { Ko = string.Empty, En = string.Empty };

        // Relics: storied pieces by renown, and the played hero's own gear whatever its fame.
        var relicItems = new List<Item>();
        foreach (Item item in world.Items)
        {
            if (!world.Content.TryGetItem(item.Def, out ItemDef? def) || def is null)
            {
                continue;
            }

            bool heroGear = playedHero >= 0 && item.Owner == playedHero && item.Equipped;
            if (heroGear || CampaignWorld.StageFor(world.RenownOf(item)) >= 2)
            {
                relicItems.Add(item);
            }
        }

        relicItems.Sort((a, b) =>
        {
            bool heroA = playedHero >= 0 && a.Owner == playedHero && a.Equipped;
            bool heroB = playedHero >= 0 && b.Owner == playedHero && b.Equipped;
            if (heroA != heroB)
            {
                return heroA ? -1 : 1;
            }

            int byRenown = world.RenownOf(b).CompareTo(world.RenownOf(a));
            return byRenown != 0 ? byRenown : a.Id.CompareTo(b.Id);
        });
        if (relicItems.Count > MaxRelics)
        {
            relicItems.RemoveRange(MaxRelics, relicItems.Count - MaxRelics);
        }

        var relics = new List<AgeRelic>(relicItems.Count);
        foreach (Item item in relicItems)
        {
            Character? holder = item.Owner >= 0 && item.Owner < world.People.Count ? world.People[item.Owner] : null;
            int where = holder is null ? item.Region : world.LocationOf(holder);
            relics.Add(new AgeRelic(item.Def, names.Relic(item), world.RenownOf(item), holder is null ? empty : names.Person(holder), RegionId(world, where), item.Marks.Count));
        }

        var honours = new Dictionary<int, LocalizedText>();
        foreach (LifeWork work in world.LifeWorks)
        {
            honours[work.Person] = world.AspirationDefs[work.Aspiration].Stages[^1].Title;
        }

        // Keep the played hero first, then bridge completed life goals into the next age.
        var folk = new List<Character>();
        foreach (Character person in world.People)
        {
            if (person.Id == playedHero || person.Fame >= RememberedFame || honours.ContainsKey(person.Id))
            {
                folk.Add(person);
            }
        }

        folk.Sort((a, b) =>
        {
            if ((a.Id == playedHero) != (b.Id == playedHero))
            {
                return a.Id == playedHero ? -1 : 1;
            }

            int byHonour = honours.ContainsKey(b.Id).CompareTo(honours.ContainsKey(a.Id));
            if (byHonour != 0)
            {
                return byHonour;
            }

            int byFame = b.Fame.CompareTo(a.Fame);
            return byFame != 0 ? byFame : a.Id.CompareTo(b.Id);
        });
        if (folk.Count > MaxPeople)
        {
            folk.RemoveRange(MaxPeople, folk.Count - MaxPeople);
        }

        var people = new List<AgePerson>(folk.Count);
        foreach (Character person in folk)
        {
            int relic = relicItems.FindIndex(i => i.Owner == person.Id);
            int victories = 0;
            foreach (Deed deed in person.Deeds)
            {
                victories += deed.Kind == DeedKind.Victory ? 1 : 0;
            }

            LocalizedText realm = person.Faction >= 0 && person.Faction < world.Factions.Count ? world.Factions[person.Faction].Names : empty;
            people.Add(new AgePerson(names.Person(person), person.Culture, realm, person.Fame, person.Id == playedHero,
                !person.IsAlive, RegionId(world, world.LocationOf(person)), victories, relic, honours.GetValueOrDefault(person.Id)));
        }

        // Courts: the victor first, then by the land they held, the fallen by where they began.
        var realms = new List<(AgeRealm Realm, int Order)>();
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Faction faction = world.Factions[f];
            int held = world.RegionsHeld(f);
            RealmFate fate = world.Victor == f ? RealmFate.Triumphed : held == 0 ? RealmFate.Fell : RealmFate.Endured;
            int seat = world.CapitalOf(f);
            if (seat < 0)
            {
                seat = faction.Seat >= 0 ? faction.Seat : CultureCapital(world, faction.Culture);
            }

            Character? ruler = world.RulerOf(f);
            realms.Add((new AgeRealm(faction.Names, faction.Culture, RegionId(world, seat), held, fate, ruler is null ? empty : names.Person(ruler)), f));
        }

        realms.Sort((a, b) =>
        {
            int byFate = Rank(b.Realm.Fate).CompareTo(Rank(a.Realm.Fate));
            if (byFate != 0)
            {
                return byFate;
            }

            int byLand = b.Realm.Regions.CompareTo(a.Realm.Regions);
            return byLand != 0 ? byLand : a.Order.CompareTo(b.Order);
        });

        // Fields: where the most battles were won, counted from everyone's deeds.
        var fought = new int[world.RegionCount];
        foreach (Character person in world.People)
        {
            foreach (Deed deed in person.Deeds)
            {
                if (deed.Kind == DeedKind.Victory && deed.Subject >= 0 && deed.Subject < fought.Length)
                {
                    fought[deed.Subject]++;
                }
            }
        }

        var fields = new List<AgeField>();
        var order = Enumerable.Range(0, fought.Length).Where(r => fought[r] >= RememberedBattles).OrderByDescending(r => fought[r]).ThenBy(r => r).Take(MaxFields);
        foreach (int r in order)
        {
            fields.Add(new AgeField(world.RegionData(r).Id, fought[r]));
        }

        LocalizedText victor = world.Victor >= 0 && world.Victor < world.Factions.Count ? world.Factions[world.Victor].Names : empty;
        return new AgeRecord(0, key, scenario ?? string.Empty, world.Day, ending, victor,
            realms.Take(MaxRealms).Select(r => r.Realm).ToList(), people, relics, fields)
        {
            Decisions = RecordDecisions(world, playedHero).TakeLast(MaxDecisions).ToArray(),
        };

        static int Rank(RealmFate fate) => fate switch
        {
            RealmFate.Triumphed => 2,
            RealmFate.Fell => 1,
            _ => 0,
        };
    }

    /// <summary>How the age ends when the world stops today: the victory if one was won, else the player's own word.</summary>
    public static AgeEnding EndingOf(CampaignWorld world, bool lineEnded)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (lineEnded)
        {
            return AgeEnding.LineEnded;
        }

        return world.Victor >= 0 ? world.VictoryKind switch
        {
            VictoryKind.Conquest => AgeEnding.Conquest,
            VictoryKind.Prosperity => AgeEnding.Prosperity,
            VictoryKind.Heavenspire => AgeEnding.Heavenspire,
            _ => AgeEnding.LaidDown,
        } : AgeEnding.LaidDown;
    }

    private static IReadOnlyList<AgeDecision> RecordDecisions(CampaignWorld world, int playedHero)
    {
        var chosen = new Dictionary<int, int>();
        for (int i = 0; i < world.SagaLog.Count; i++)
        {
            SagaEntry entry = world.SagaLog[i];
            SagaBeatDef beat = world.SagaBeats[entry.Beat];
            if (!beat.KeepInAnnals || (uint)world.SagaChosen(i) >= (uint)beat.Options.Count)
            {
                continue;
            }

            if (playedHero >= 0 && entry.Hero != playedHero
                && chosen.TryGetValue(entry.Beat, out int earlier) && world.SagaLog[earlier].Hero == playedHero)
            {
                continue;
            }

            chosen[entry.Beat] = i;
        }

        return chosen.Values.Order().Select(index =>
        {
            SagaEntry entry = world.SagaLog[index];
            SagaBeatDef beat = world.SagaBeats[entry.Beat];
            int option = world.SagaChosen(index);
            var echo = RecordDecisionEcho(world, index, entry, beat, option);
            return new AgeDecision(beat.Id, RegionId(world, entry.Region), beat.Names, beat.Options[option].Names,
                echo?.Text, echo?.Beat);
        }).ToArray();
    }

    private static (ContentId Beat, LocalizedText Text)? RecordDecisionEcho(CampaignWorld world, int index, SagaEntry decision, SagaBeatDef source, int option)
    {
        for (int i = world.SagaLog.Count - 1; i > index; i--)
        {
            SagaEntry followup = world.SagaLog[i];
            bool sameKeeper = source.Scope == SagaScope.Hero ? followup.Hero == decision.Hero : followup.Court == decision.Court;
            SagaBeatDef beat = world.SagaBeats[followup.Beat];
            if (sameKeeper && beat.Scope == source.Scope && beat.AnnalsEcho is { } echo && echo.Beat == source.Id
                && beat.When.Chose.Any(choice => choice.Beat == source.Id && choice.Option == option))
            {
                return (beat.Id, echo.Text);
            }
        }

        return null;
    }

    private static ContentId RegionId(CampaignWorld world, int region) =>
        region >= 0 && region < world.RegionCount ? world.RegionData(region).Id : default;

    private static int CultureCapital(CampaignWorld world, ContentId culture)
    {
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region region = world.RegionData(r);
            if (region.Capital && region.Culture == culture)
            {
                return r;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- the file

    /// <summary>The annals as bytes (a small binary file the client keeps beside its settings).</summary>
    public byte[] ToBytes()
    {
        var writer = new SimWriter(8 * 1024);
        writer.WriteUInt32(Magic);
        int version = _ages.Any(age => age.Decisions.Count > OriginalMaxDecisions) ? WiderDecisionsVersion
            : _ages.Any(age => age.Decisions.Any(decision => decision.Echo is not null && decision.EchoBeat.HasValue)) ? EchoBeatVersion
            : _ages.Any(age => age.Decisions.Any(decision => decision.Echo is not null)) ? EchoVersion
            : _ages.Any(age => age.Decisions.Count > 0) ? DecisionVersion
            : _ages.Any(age => age.People.Any(person => person.Honour is not null)) ? HonourVersion : OriginalVersion;
        writer.WriteInt32(version);
        Write(writer, version);
        return writer.ToArray();
    }

    /// <summary>Reads annals written by <see cref="ToBytes"/>. Throws <see cref="InvalidDataException"/> on anything else.</summary>
    public static WorldLegacy FromBytes(ReadOnlyMemory<byte> data)
    {
        var reader = new SimReader(data);
        try
        {
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Not a Heavenspire annals file.");
            }

            int version = reader.ReadInt32();
            if (version is not (OriginalVersion or HonourVersion or DecisionVersion or EchoVersion or EchoBeatVersion or WiderDecisionsVersion))
            {
                throw new InvalidDataException($"Annals format {version} is not readable by this build.");
            }

            WorldLegacy legacy = Read(reader, version);
            if (!reader.EndOfData)
            {
                throw new InvalidDataException("Unexpected trailing data in the annals.");
            }

            return legacy;
        }
        catch (Exception ex) when (ex is not InvalidDataException)
        {
            throw new InvalidDataException("The annals are cut short or damaged.", ex);
        }
    }

    /// <summary>Writes the ages (used both by the file and by a world's snapshot).</summary>
    private void Write(SimWriter writer, int version)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(_ages.Count);
        foreach (AgeRecord age in _ages)
        {
            writer.WriteInt32(age.Number);
            writer.WriteString(age.Key);
            writer.WriteString(age.Scenario);
            writer.WriteInt32(age.Days);
            writer.WriteByte((byte)age.Ending);
            WriteText(writer, age.Victor);
            writer.WriteInt32(age.Realms.Count);
            foreach (AgeRealm realm in age.Realms)
            {
                WriteText(writer, realm.Names);
                writer.WriteString(realm.Culture.Value ?? string.Empty);
                writer.WriteString(realm.Seat.Value ?? string.Empty);
                writer.WriteInt32(realm.Regions);
                writer.WriteByte((byte)realm.Fate);
                WriteText(writer, realm.Ruler);
            }

            writer.WriteInt32(age.People.Count);
            foreach (AgePerson person in age.People)
            {
                WriteText(writer, person.Names);
                writer.WriteString(person.Culture.Value ?? string.Empty);
                WriteText(writer, person.Realm);
                writer.WriteInt32(person.Fame);
                writer.WriteBool(person.Played);
                writer.WriteBool(person.Died);
                writer.WriteString(person.Region.Value ?? string.Empty);
                writer.WriteInt32(person.Victories);
                writer.WriteInt32(person.Relic);
                if (version >= HonourVersion)
                {
                    writer.WriteBool(person.Honour is not null);
                    if (person.Honour is { } honour)
                    {
                        WriteText(writer, honour);
                    }
                }
            }

            writer.WriteInt32(age.Relics.Count);
            foreach (AgeRelic relic in age.Relics)
            {
                writer.WriteString(relic.Def.Value ?? string.Empty);
                WriteText(writer, relic.Names);
                writer.WriteInt32(relic.Renown);
                WriteText(writer, relic.Holder);
                writer.WriteString(relic.Region.Value ?? string.Empty);
                writer.WriteInt32(relic.Marks);
            }

            writer.WriteInt32(age.Fields.Count);
            foreach (AgeField field in age.Fields)
            {
                writer.WriteString(field.Region.Value ?? string.Empty);
                writer.WriteInt32(field.Battles);
            }

            if (version >= DecisionVersion)
            {
                writer.WriteInt32(age.Decisions.Count);
                foreach (AgeDecision decision in age.Decisions)
                {
                    writer.WriteString(decision.Beat.Value ?? string.Empty);
                    writer.WriteString(decision.Region.Value ?? string.Empty);
                    WriteText(writer, decision.Scene);
                    WriteText(writer, decision.Choice);
                    if (version >= EchoVersion)
                    {
                        writer.WriteBool(decision.Echo is not null);
                        if (decision.Echo is { } echo)
                        {
                            WriteText(writer, echo);
                            if (version >= EchoBeatVersion)
                            {
                                writer.WriteString(decision.EchoBeat?.Value ?? string.Empty);
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Reads ages written by <see cref="Write"/>.</summary>
    private static WorldLegacy Read(SimReader reader, int version)
    {
        ArgumentNullException.ThrowIfNull(reader);
        int count = Count(reader, MaxAges);
        var ages = new List<AgeRecord>(count);
        for (int a = 0; a < count; a++)
        {
            int number = reader.ReadInt32();
            string key = reader.ReadString();
            string scenario = reader.ReadString();
            int days = reader.ReadInt32();
            var ending = (AgeEnding)reader.ReadByte();
            LocalizedText victor = ReadText(reader);
            int realmCount = Count(reader, MaxRealms);
            var realms = new List<AgeRealm>(realmCount);
            for (int i = 0; i < realmCount; i++)
            {
                LocalizedText names = ReadText(reader);
                ContentId culture = Id(reader.ReadString());
                ContentId seat = Id(reader.ReadString());
                int regions = reader.ReadInt32();
                var fate = (RealmFate)reader.ReadByte();
                realms.Add(new AgeRealm(names, culture, seat, regions, fate, ReadText(reader)));
            }

            int peopleCount = Count(reader, MaxPeople);
            var people = new List<AgePerson>(peopleCount);
            for (int i = 0; i < peopleCount; i++)
            {
                LocalizedText names = ReadText(reader);
                ContentId culture = Id(reader.ReadString());
                LocalizedText realm = ReadText(reader);
                int fame = reader.ReadInt32();
                bool played = reader.ReadBool();
                bool died = reader.ReadBool();
                ContentId region = Id(reader.ReadString());
                int victories = reader.ReadInt32();
                int relic = reader.ReadInt32();
                LocalizedText? honour = version >= HonourVersion && reader.ReadBool() ? ReadText(reader) : null;
                people.Add(new AgePerson(names, culture, realm, fame, played, died, region, victories, relic, honour));
            }

            int relicCount = Count(reader, MaxRelics);
            var relics = new List<AgeRelic>(relicCount);
            for (int i = 0; i < relicCount; i++)
            {
                ContentId def = Id(reader.ReadString());
                LocalizedText names = ReadText(reader);
                int renown = reader.ReadInt32();
                LocalizedText holder = ReadText(reader);
                ContentId region = Id(reader.ReadString());
                relics.Add(new AgeRelic(def, names, renown, holder, region, reader.ReadInt32()));
            }

            int fieldCount = Count(reader, MaxFields);
            var fields = new List<AgeField>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                ContentId region = Id(reader.ReadString());
                fields.Add(new AgeField(region, reader.ReadInt32()));
            }

            var age = new AgeRecord(number, key, scenario, days, ending, victor, realms, people, relics, fields);
            if (version >= DecisionVersion)
            {
                int decisionCount = Count(reader, version >= WiderDecisionsVersion ? MaxDecisions : OriginalMaxDecisions);
                var decisions = new List<AgeDecision>(decisionCount);
                for (int i = 0; i < decisionCount; i++)
                {
                    ContentId beat = Id(reader.ReadString());
                    ContentId region = Id(reader.ReadString());
                    if (beat.Value is null)
                    {
                        throw new InvalidDataException("A choice in the annals is missing its scene.");
                    }
                    LocalizedText scene = ReadText(reader);
                    LocalizedText choice = ReadText(reader);
                    LocalizedText? echo = version >= EchoVersion && reader.ReadBool() ? ReadText(reader) : null;
                    ContentId echoBeat = version >= EchoBeatVersion && echo is not null ? Id(reader.ReadString()) : default;
                    decisions.Add(new AgeDecision(beat, region, scene, choice, echo, echoBeat.Value is null ? null : echoBeat));
                }
                age = age with { Decisions = decisions };
            }
            ages.Add(age);
        }

        return new WorldLegacy(ages);
    }

    private static int Count(SimReader reader, int max)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > max)
        {
            throw new InvalidDataException("The annals are cut short or damaged.");
        }

        return count;
    }

    private static ContentId Id(string text) => ContentId.TryParse(text, out ContentId id) ? id : default;

    private static void WriteText(SimWriter writer, LocalizedText text)
    {
        writer.WriteString(text.Ko ?? string.Empty);
        writer.WriteString(text.En ?? string.Empty);
    }

    private static LocalizedText ReadText(SimReader reader)
    {
        string ko = reader.ReadString();
        return new LocalizedText { Ko = ko, En = reader.ReadString() };
    }
}
