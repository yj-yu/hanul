using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A work ordered from an artisan: who pays, which court, who makes it, the pattern, the funding and when it is done.</summary>
public sealed record Commission(int Id, int Patron, int Court, int Artisan, ContentId Craft, int Funds, int StartDay, int DoneDay);

/// <summary>
/// 보물의 내력 (artifacts with a life of their own), after the artifacts of the great dynasty games. Every item earns
/// renown in the world: battles won with it, the fame of the hands that hold it, the generations it passes down. As renown
/// grows it rises through four fame stages (unknown, famed, storied, legendary); each stage sharpens what it gives and adds
/// to the house's prestige, and a rise earns it a title such as "Breaker of the North Ford". Every item keeps a history
/// of who held it and what it saw. Patrons commission new works from artisans of their court or a town master; the
/// artisan's ability, the funding and luck decide how fine the work turns out, and an inspired courtier may come asking
/// for the means to make a masterpiece. Artifact events (the rise, the finished work, covetous rivals, thieves, old
/// claims) are court events marked <c>artifact</c> that this system fires, never the court's own draw. Nothing here draws from the world's random
/// stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Renown at which a piece becomes famed, storied and legendary.</summary>
    public static readonly int[] StageRenown = { 0, 30, 90, 220 };

    /// <summary>The highest fame stage.</summary>
    public const int MaxStage = 3;

    /// <summary>Renown a won battle gives every piece the winner wore.</summary>
    public const int VictoryRenown = 4;

    /// <summary>Lines of history an item keeps: the first and the latest.</summary>
    public const int MaxMarks = 16;

    /// <summary>Works a patron may have in hand at once.</summary>
    public const int MaxCommissions = 2;

    /// <summary>The ability a hired town master works with.</summary>
    public const int MasterSkill = 50;

    /// <summary>Silver of a naming feast.</summary>
    public const int NamingFeastCost = 80;

    /// <summary>Prestige a naming feast brings the house.</summary>
    public const int NamingFeastPrestige = 6;

    /// <summary>Days between a court's chances of an artifact event, and the odds in a hundred of one on that day.</summary>
    public const int ArtifactEventEvery = 30;

    public const int ArtifactEventOdds = 35;

    /// <summary>Odds in a hundred that a court's or hero's artifact turn, when they have lost a piece, is spent on the hunt for it.</summary>
    public const int RecoveryOdds = 30;

    /// <summary>Renown a piece earns for having been lost and brought home again.</summary>
    public const int RecoveryRenown = 10;

    private const ulong ArtifactSalt = 0xA57F_AC75;

    /// <summary>The event that comes when an artifact rises in fame.</summary>
    public static readonly ContentId RiseEvent = ContentId.Parse("core:event/artifact_rises");

    /// <summary>The event that comes when a commissioned work is finished.</summary>
    public static readonly ContentId FinishedEvent = ContentId.Parse("core:event/artifact_finished");

    /// <summary>The event that comes when a courtier is inspired to make something.</summary>
    public static readonly ContentId InspiredEvent = ContentId.Parse("core:event/artifact_inspired");

    /// <summary>The event that comes when a house that once held the piece asks for it back.</summary>
    public static readonly ContentId ClaimEvent = ContentId.Parse("core:event/artifact_old_claim");

    private readonly List<Commission> _commissions = new();
    private readonly List<(int Pending, int Item, int Craft)> _eventItems = new();
    private int _nextCommissionId;
    private CraftDef[]? _craftDefs;
    private RelicTitleDef[]? _relicTitles;

    /// <summary>The patterns artisans make, in id order; a command's Craft indexes this list.</summary>
    public IReadOnlyList<CraftDef> CraftDefs => _craftDefs ??= _content.Crafts.ToArray();

    /// <summary>The titles artifacts earn, in id order; an item's Title indexes this list.</summary>
    public IReadOnlyList<RelicTitleDef> RelicTitles => _relicTitles ??= _content.RelicTitles.ToArray();

    /// <summary>Works in hand, by id.</summary>
    public IReadOnlyList<Commission> Commissions => _commissions;

    // ---------------------------------------------------------------- renown and stages

    /// <summary>Renown a piece starts with by its tier: plain ware nothing, a legend already storied.</summary>
    public static int BaseRenown(ItemDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        return def.Tier switch
        {
            >= 4 => 90,
            3 => 30,
            2 => 5,
            _ => 0,
        };
    }

    /// <summary>The renown of the piece: what its tier starts with plus what it earned.</summary>
    public int RenownOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return BaseRenown(ItemDefOf(item)) + item.Renown;
    }

    /// <summary>The fame stage a renown makes: 0 unknown, 1 famed, 2 storied, 3 legendary.</summary>
    public static int StageFor(int renown)
    {
        int stage = 0;
        for (int s = 1; s <= MaxStage; s++)
        {
            if (renown >= StageRenown[s])
            {
                stage = s;
            }
        }

        return stage;
    }

    /// <summary>The piece's fame stage as the world has acknowledged it.</summary>
    public static int StageOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Math.Clamp(item.Stage, 0, MaxStage);
    }

    /// <summary>Renown the piece needs for its next stage, or -1 at the top.</summary>
    public int NextStageRenown(Item item)
    {
        int stage = StageFor(RenownOf(item));
        return stage >= MaxStage ? -1 : StageRenown[stage + 1];
    }

    /// <summary>What the piece's stage adds to an ability it already shifts: one point per stage.</summary>
    private static int StageAbility(Item item, int shift) => shift > 0 ? StageOf(item) : 0;

    /// <summary>Prestige a year the piece's fame adds for its house: two per stage and two for a title.</summary>
    public static int StagePrestige(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (2 * StageOf(item)) + (item.Title >= 0 ? 2 : 0);
    }

    /// <summary>The combat percentages a named piece gains from its renown stage.</summary>
    public static (int HpPercent, int AttackPercent, int SpeedPercent) StageGearPercent(Item item, ItemDef def)
    {
        int stage = StageOf(item);
        return def.Slot switch
        {
            ItemSlot.Weapon => (0, 3 * stage, 0),
            ItemSlot.Armour => (3 * stage, 0, 0),
            ItemSlot.Mount => (0, 0, 2 * stage),
            _ => (0, 0, 0),
        };
    }

    private static (int Hp, int Attack, int Speed) StageGear(Item item, ItemDef def, GeneralStats archetype)
    {
        var (hp, attack, speed) = StageGearPercent(item, def);
        return (archetype.Hp * hp / 100, archetype.Attack * attack / 100, speed);
    }

    /// <summary>The piece earns renown, with a line of history when <paramref name="mark"/> is given.</summary>
    internal void GainRenown(Item item, int amount, ItemMarkKind? mark = null, int subject = -1)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (amount <= 0)
        {
            return;
        }

        item.Renown += amount;
        if (mark is { } kind)
        {
            AddMark(item, kind, subject);
        }
    }

    private void AddMark(Item item, ItemMarkKind kind, int subject)
    {
        if (item.Marks.Count > 0 && item.Marks[^1] is { } last && last.Day == Day && last.Kind == kind && last.Subject == subject)
        {
            return;
        }

        if (item.Marks.Count >= MaxMarks)
        {
            // Keep how it came into the world; forget the oldest of the rest.
            item.Marks.RemoveAt(1);
        }

        item.Marks.Add(new ItemMark(Day, kind, subject));
    }

    /// <summary>Houses that once held the piece as an heirloom and hold it no more: those who may ask for it back.</summary>
    public IReadOnlyList<int> OldClaimantsOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var houses = new List<int>();
        Character? holder = CharacterById(item.Owner);
        int holderHouse = holder?.House ?? -1;
        for (int m = 0; m < item.Marks.Count; m++)
        {
            if (item.Marks[m].Kind != ItemMarkKind.Held || CharacterById(item.Marks[m].Subject) is not { } past)
            {
                continue;
            }

            int house = past.House;
            if (house >= 0 && house != holderHouse && HouseById(house) is { } h && CharacterById(h.Head) is { IsAlive: true } && !houses.Contains(house))
            {
                houses.Add(house);
            }
        }

        houses.Sort();
        return houses;
    }

    /// <summary>The person's most renowned piece (no charts), or null.</summary>
    public Item? TopArtifactOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Item? best = null;
        int bestRenown = -1;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner != person.Id || ItemDefOf(item).Chart is not null)
            {
                continue;
            }

            int renown = RenownOf(item);
            if (renown > bestRenown)
            {
                best = item;
                bestRenown = renown;
            }
        }

        return best;
    }

    /// <summary>The artifact a pending event concerns: the one it was fired for, or the subject's most renowned piece.</summary>
    public Item? EventItemOf(PendingCourtEvent pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        for (int i = 0; i < _eventItems.Count; i++)
        {
            if (_eventItems[i].Pending == pending.Id)
            {
                return ItemById(_eventItems[i].Item);
            }
        }

        if (CharacterById(pending.Subject) is not { } subject)
        {
            return null;
        }

        return CourtEventDefs.FirstOrDefault(d => d.Id == pending.EventId) is { Recovery: true } ? LostPieceOf(subject) : TopArtifactOf(subject);
    }

    /// <summary>
    /// The most renowned piece the person once held and has lost (stolen, or left where they fell) that lies unclaimed in the
    /// land, or null: the piece a hunt can bring back.
    /// </summary>
    public Item? LostPieceOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        Item? best = null;
        int bestRenown = -1;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner >= 0 || item.Region < 0 || ItemDefOf(item).Chart is not null || LastHolder(item) != person.Id)
            {
                continue;
            }

            int renown = RenownOf(item);
            if (renown > bestRenown)
            {
                best = item;
                bestRenown = renown;
            }
        }

        return best;
    }

    /// <summary>The last person the piece's history says held it, or -1.</summary>
    private static int LastHolder(Item item)
    {
        for (int m = item.Marks.Count - 1; m >= 0; m--)
        {
            if (item.Marks[m].Kind is ItemMarkKind.Held or ItemMarkKind.Recovered || (item.Marks[m].Kind == ItemMarkKind.Made && item.Marks[m].Subject >= 0))
            {
                return item.Marks[m].Subject;
            }
        }

        return -1;
    }

    /// <summary>The lost piece comes home: back in the hands of the one who lost it, with a story to its name.</summary>
    private void Recover(Item item, Character person, int faction)
    {
        int region = item.Region;
        GiveTo(item, person);
        AddMark(item, ItemMarkKind.Recovered, person.Id);
        item.Keeper = person.Id;
        item.Renown += RecoveryRenown;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArtifactRecovered, region, -1, -1, faction, person.Id, -1, -1, item.Id, 0));
    }

    /// <summary>The craft a pending event concerns (an inspiration), or -1.</summary>
    public int EventCraftOf(PendingCourtEvent pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        for (int i = 0; i < _eventItems.Count; i++)
        {
            if (_eventItems[i].Pending == pending.Id)
            {
                return _eventItems[i].Craft;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- titles

    /// <summary>The kind of title the piece's life calls for now.</summary>
    private (RelicTitleWhen When, int Subject) TitleReason(Item item)
    {
        Character? holder = CharacterById(item.Owner);
        if (item.Legend >= 3)
        {
            for (int m = item.Marks.Count - 1; m >= 0; m--)
            {
                if (item.Marks[m].Kind == ItemMarkKind.Victory)
                {
                    return (RelicTitleWhen.Victory, item.Marks[m].Subject);
                }
            }
        }

        if (item.Maker >= 0)
        {
            return (RelicTitleWhen.Crafted, item.Maker);
        }

        if (item.Heirloom >= 0)
        {
            return (RelicTitleWhen.Heirloom, item.Heirloom);
        }

        return (RelicTitleWhen.Renown, holder?.Id ?? -1);
    }

    /// <summary>The piece earns a title fitting its life, if it has none and one fits; true when it did.</summary>
    internal bool GiveTitle(Item item)
    {
        if (item.Title >= 0 || RelicTitles.Count == 0)
        {
            return false;
        }

        (RelicTitleWhen when, int subject) = TitleReason(item);
        if (subject < 0)
        {
            when = RelicTitleWhen.Renown;
            subject = item.Owner;
        }

        if (subject < 0)
        {
            return false;
        }

        ItemSlot slot = ItemDefOf(item).Slot;
        var fits = new List<int>();
        for (int t = 0; t < RelicTitles.Count; t++)
        {
            RelicTitleDef def = RelicTitles[t];
            if (def.When == when && (def.Slots.Count == 0 || def.Slots.Contains(slot)))
            {
                fits.Add(t);
            }
        }

        if (fits.Count == 0)
        {
            return false;
        }

        item.Title = fits[(int)(((long)item.Id * 7 + Day + subject * 3) % fits.Count)];
        item.TitleSubject = subject;
        AddMark(item, ItemMarkKind.Named, item.Title);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArtifactNamed, LocationOfItem(item), -1, -1, FactionOfHolder(item), item.Owner, -1, -1, item.Id, item.Title));
        return true;
    }

    private int LocationOfItem(Item item) => CharacterById(item.Owner) is { } holder ? LocationOf(holder) : item.Region;

    private int FactionOfHolder(Item item) => CharacterById(item.Owner)?.Faction ?? -1;

    // ---------------------------------------------------------------- the daily round

    private void ArtifactsDaily()
    {
        PruneEventItems();
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Keeper == -2)
            {
                // First sight: how it came into the world, and its stage without fanfare.
                item.Keeper = item.Owner;
                item.Stage = StageFor(RenownOf(item));
                if (item.Marks.Count == 0)
                {
                    AddMark(item, item.Maker >= 0 ? ItemMarkKind.Crafted : ItemMarkKind.Made, item.Maker >= 0 ? item.Maker : item.Owner);
                }

                continue;
            }

            if (item.Keeper != item.Owner)
            {
                Passed(item);
            }

            if ((Day + item.Id) % ArtifactEventEvery == 0)
            {
                MonthlyRenown(item);
            }

            if (StageFor(RenownOf(item)) > StageOf(item))
            {
                Rise(item);
            }
        }

        CommissionsDaily();
        for (int f = 0; f < _factions.Length; f++)
        {
            if ((Day + f) % ArtifactEventEvery == 0)
            {
                CourtArtifactEvent(f);
            }
        }

        for (int h = 0; h < _heroes.Count; h++)
        {
            if (CharacterById(_heroes[h]) is { IsAlive: true, Faction: < 0 } hero && (Day + hero.Id) % ArtifactEventEvery == 0)
            {
                RoadArtifactEvent(hero);
            }
        }
    }

    private void PruneEventItems()
    {
        for (int i = _eventItems.Count - 1; i >= 0; i--)
        {
            if (PendingCourtEventById(_eventItems[i].Pending) is null)
            {
                _eventItems.RemoveAt(i);
            }
        }
    }

    /// <summary>The piece changed hands since it was last seen: a line of history, and renown when it passes down a house.</summary>
    private void Passed(Item item)
    {
        Character? before = CharacterById(item.Keeper);
        Character? now = CharacterById(item.Owner);
        if (now is not null)
        {
            AddMark(item, ItemMarkKind.Held, now.Id);
            if (before is not null && !before.IsAlive && before.House >= 0 && before.House == now.House)
            {
                // Handed down a generation: the house's story becomes the piece's.
                item.Renown += 5;
            }
        }
        else if (item.Region >= 0 && (item.Marks.Count == 0 || item.Marks[^1].Kind != ItemMarkKind.Stolen))
        {
            AddMark(item, ItemMarkKind.Lost, item.Region);
        }

        item.Keeper = item.Owner;
    }

    /// <summary>Each month a held piece borrows from its holder's renown, more as an heirloom or a treasure of note.</summary>
    private void MonthlyRenown(Item item)
    {
        if (CharacterById(item.Owner) is not { IsAlive: true } holder)
        {
            return;
        }

        ItemDef def = ItemDefOf(item);
        if (def.Chart is not null || (def.Slot != ItemSlot.Treasure && !item.Equipped))
        {
            return;
        }

        int gain = Math.Min(3, holder.Fame / 60) + (item.Heirloom >= 0 ? 1 : 0) + (def.Tier >= 3 ? 1 : 0);
        item.Renown += gain;
    }

    /// <summary>The piece rises a stage: history, a title, and the holder is asked how to mark it.</summary>
    private void Rise(Item item)
    {
        item.Stage = StageFor(RenownOf(item));
        AddMark(item, ItemMarkKind.Rose, item.Stage);
        Character? holder = CharacterById(item.Owner);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArtifactRose, LocationOfItem(item), -1, -1, holder?.Faction ?? -1, item.Owner, -1, -1, item.Id, item.Stage));
        if (item.Stage >= 2)
        {
            GiveTitle(item);
        }

        if (holder is { IsAlive: true } && holder.IsAdultAt(Day, DaysPerYear) && !Awaiting(holder.Id))
        {
            FireArtifactEvent(RiseEvent, holder, -1, item.Id, -1);
        }
    }

    // ---------------------------------------------------------------- events

    /// <summary>
    /// Fires an artifact event for the subject about the item (or the craft, for an inspiration). A ruler's and a hero's
    /// wait for an answer; anyone else answers by their nature at once. False when the event is unknown.
    /// </summary>
    internal bool FireArtifactEvent(ContentId eventId, Character subject, int other, int item, int craft)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (!_content.TryGetCourtEvent(eventId, out CourtEventDef? def) || def is null)
        {
            return false;
        }

        int court = ValidFaction(subject.Faction) ? subject.Faction : -1;
        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, subject.Id, other, court, Day, Day + CourtEventDays);
        _eventItems.Add((pending.Id, item, craft));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1, court, subject.Id, other, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        if (IsHero(subject.Id) || subject.Post == CharacterPost.Ruler)
        {
            _pendingCourtEvents.Add(pending);
            return true;
        }

        Resolve(pending, NaturalChoice(def, subject));
        return true;
    }

    /// <summary>
    /// Fires an event for the person outside the world's own draw, for screenshot tooling and tests only (never from a
    /// command or the sim's own rounds): an artifact event about their most renowned piece, or any event as it is.
    /// </summary>
    public bool FireEventForTools(ContentId eventId, Character subject, int other)
    {
        ArgumentNullException.ThrowIfNull(subject);
        bool hunt = CourtEventDefs.FirstOrDefault(d => d.Id == eventId) is { Recovery: true };
        int item = (hunt ? LostPieceOf(subject) : TopArtifactOf(subject))?.Id ?? -1;
        int craft = eventId == InspiredEvent && CraftDefs.Count > 0 && CharacterById(other) is { } artisan ? BestCraftFor(artisan, 0) : -1;
        return FireArtifactEvent(eventId, subject, other, item, craft);
    }

    /// <summary>The artifact events this system fires on its own occasions (a rise, a finished work, an inspiration, an old claim).</summary>
    public static bool IsSystemArtifactEvent(ContentId id) => id == RiseEvent || id == FinishedEvent || id == InspiredEvent || id == ClaimEvent;

    /// <summary>The artifact events a court or the road may draw: marked artifact, not a chain step, hunts only when asked for.</summary>
    private List<CourtEventDef> DrawableArtifactEvents(bool road, bool recovery = false)
    {
        var defs = new List<CourtEventDef>();
        foreach (CourtEventDef def in CourtEventDefs)
        {
            if (def.Artifact && !def.ChainOnly && !IsSystemArtifactEvent(def.Id) && def.Recovery == recovery && (def.Subject == CourtEventSubject.Road) == road)
            {
                defs.Add(def);
            }
        }

        return defs;
    }

    /// <summary>Now and then something befalls a court's artifacts: an inspired artisan, a covetous rival, a thief, an old claim.</summary>
    private void CourtArtifactEvent(int f)
    {
        Character? ruler = RulerOf(f);
        if (ruler is null || !ruler.IsAlive)
        {
            return;
        }

        DeterministicRandom random = DayRandom(f, ArtifactSalt);
        if (random.NextInt(100) >= ArtifactEventOdds)
        {
            return;
        }

        int roll = random.NextInt(100);
        if (roll < RecoveryOdds && TryHunt(ruler, random, road: false))
        {
            return;
        }

        if (roll < 35)
        {
            Inspire(f, ruler, random);
            return;
        }

        // A piece of note held at this court.
        var held = new List<Item>();
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (CharacterById(item.Owner) is { IsAlive: true } holder && (holder.Id == ruler.Id || Eligible(holder, f)) && ItemDefOf(item).Chart is null
                && (StageOf(item) >= 1 || ItemDefOf(item).Tier >= 2))
            {
                held.Add(item);
            }
        }

        if (held.Count == 0)
        {
            return;
        }

        Item piece = held[random.NextInt(held.Count)];
        Character owner = _people[piece.Owner];
        if (Awaiting(owner.Id))
        {
            return;
        }

        if (roll < 50 && OldClaimantsOf(piece) is { Count: > 0 } claimants)
        {
            int head = _houses[claimants[random.NextInt(claimants.Count)]].Head;
            if (head != owner.Id)
            {
                FireArtifactEvent(ClaimEvent, owner, head, piece.Id, -1);
            }

            return;
        }

        List<CourtEventDef> defs = DrawableArtifactEvents(road: false);
        if (defs.Count == 0)
        {
            return;
        }

        CourtEventDef def = defs[random.NextInt(defs.Count)];
        int other = -1;
        if (def.Other is not null)
        {
            Character? pick = PickOther(owner, f, def.Other == "rival");
            if (pick is null)
            {
                return;
            }

            other = pick.Id;
        }

        FireArtifactEvent(def.Id, owner, other, piece.Id, -1);
    }

    /// <summary>A hero of the road with something worth stealing or showing now and then meets an artifact event of the road.</summary>
    private void RoadArtifactEvent(Character hero)
    {
        DeterministicRandom random = DayRandom(hero.Id, ArtifactSalt ^ 0x52);
        if (random.NextInt(100) >= ArtifactEventOdds || Awaiting(hero.Id))
        {
            return;
        }

        if (random.NextInt(100) < RecoveryOdds && TryHunt(hero, random, road: true))
        {
            return;
        }

        if (TopArtifactOf(hero) is not { } piece)
        {
            return;
        }

        List<CourtEventDef> defs = DrawableArtifactEvents(road: true);
        if (defs.Count == 0)
        {
            return;
        }

        CourtEventDef def = defs[random.NextInt(defs.Count)];
        if (def.Other is not null)
        {
            return;
        }

        FireArtifactEvent(def.Id, hero, -1, piece.Id, -1);
    }

    /// <summary>Word of a piece the person lost: a hunt for it begins (a recovery event of the court or the road).</summary>
    private bool TryHunt(Character person, DeterministicRandom random, bool road)
    {
        if (Awaiting(person.Id) || LostPieceOf(person) is not { } lost)
        {
            return false;
        }

        List<CourtEventDef> defs = DrawableArtifactEvents(road, recovery: true);
        if (defs.Count == 0)
        {
            return false;
        }

        CourtEventDef def = defs[random.NextInt(defs.Count)];
        return def.Other is null && FireArtifactEvent(def.Id, person, -1, lost.Id, -1);
    }

    /// <summary>The grown member of the court the subject likes least (rival) or best, or null.</summary>
    private Character? PickOther(Character subject, int f, bool rival)
    {
        Character? pick = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Id == subject.Id || !person.IsAlive || person.Faction != f || !AdultPost(person.Post))
            {
                continue;
            }

            int score = rival ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
            if (score > bestScore)
            {
                bestScore = score;
                pick = person;
            }
        }

        return pick;
    }

    /// <summary>A gifted courtier, struck by an idea, asks the ruler for the means to make it (the inspiration of the dynasty games).</summary>
    private void Inspire(int f, Character ruler, DeterministicRandom random)
    {
        if (Awaiting(ruler.Id) || CommissionsOf(ruler.Id) >= MaxCommissions || CraftDefs.Count == 0)
        {
            return;
        }

        Character? artisan = null;
        int craft = -1;
        int best = 59;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!Eligible(person, f) || ArtisanBusy(person.Id))
            {
                continue;
            }

            int c = BestCraftFor(person, random.NextInt(CraftDefs.Count));
            int skill = ArtisanSkill(person, CraftDefs[c]);
            if (skill > best)
            {
                best = skill;
                artisan = person;
                craft = c;
            }
        }

        if (artisan is not null)
        {
            FireArtifactEvent(InspiredEvent, ruler, artisan.Id, -1, craft);
        }
    }

    /// <summary>The craft the person is best at; ties go to the first from <paramref name="start"/> on.</summary>
    private int BestCraftFor(Character person, int start)
    {
        int best = start;
        int bestSkill = -1;
        for (int k = 0; k < CraftDefs.Count; k++)
        {
            int c = (start + k) % CraftDefs.Count;
            int skill = ArtisanSkill(person, CraftDefs[c]);
            if (skill > bestSkill)
            {
                bestSkill = skill;
                best = c;
            }
        }

        return best;
    }

    /// <summary>What happens to a court's artifacts when an option of an artifact event is taken.</summary>
    private void ApplyArtifactEffect(CourtEffect effect, PendingCourtEvent pending, Character subject, Character? other)
    {
        Item? item = EventItemOf(pending);
        switch (effect.Kind)
        {
            case CourtEffectKind.ArtifactRenown when item is not null:
                if (effect.Amount > 0)
                {
                    GainRenown(item, effect.Amount, ItemMarkKind.Honoured, subject.Id);
                }
                else
                {
                    item.Renown = Math.Max(-BaseRenown(ItemDefOf(item)), item.Renown + effect.Amount);
                }

                break;
            case CourtEffectKind.ArtifactTitle when item is not null:
                GiveTitle(item);
                break;
            case CourtEffectKind.ArtifactGive when item is not null && item.Owner == subject.Id && other is { IsAlive: true }:
                item.Heirloom = -1;
                GiveTo(item, other);
                break;
            case CourtEffectKind.ArtifactLose when item is not null && item.Owner == subject.Id:
                AddMark(item, ItemMarkKind.Stolen, subject.Id);
                Drop(item, LocationOf(subject));
                item.Heirloom = -1;
                break;
            case CourtEffectKind.ArtifactRecover when item is not null && item.Owner < 0:
                Recover(item, subject, pending.Court);
                break;
            case CourtEffectKind.Commission when other is { IsAlive: true }:
            {
                int craft = EventCraftOf(pending);
                StartCommission(subject, pending.Court, other.Id, craft >= 0 ? craft : BestCraftFor(other, 0), Math.Clamp(effect.Amount, 0, 2));
                break;
            }
        }
    }

    // ---------------------------------------------------------------- tests of skill

    /// <summary>The odds in a hundred that the subject passes the option's test (100 with none).</summary>
    public int CheckOdds(CourtEventOption option, Character subject)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(subject);
        if (option.Check is not { } check || !Enum.TryParse(check.Ability, ignoreCase: true, out Ability ability))
        {
            return 100;
        }

        int odds = 50 + EffectiveAbility(subject, ability) - check.Difficulty;
        foreach (KeyValuePair<string, int> trait in check.Traits)
        {
            if (TraitNamed(trait.Key) is { } t && subject.HasTrait(t))
            {
                odds += trait.Value;
            }
        }

        return Math.Clamp(odds, 10, 95);
    }

    /// <summary>The effects the answer brings: with a test, rolled from the event's own stream, the effects or the failure.</summary>
    private IReadOnlyList<CourtEffect> OptionEffects(PendingCourtEvent pending, int option, CourtEventOption chosen, Character subject)
    {
        if (chosen.Check is null)
        {
            return chosen.Effects;
        }

        int odds = CheckOdds(chosen, subject);
        var random = new DeterministicRandom(_soulSeed ^ ArtifactSalt ^ ((ulong)(pending.Id + 1) * 0x9E37_79B9_7F4A_7C15UL) ^ (ulong)(option + 1));
        bool passed = random.NextInt(100) < odds;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventOutcome, LocationOf(subject), option, -1, pending.Court, subject.Id, pending.Other, Value: passed ? 1 : 0, Amount: pending.Id));
        return passed ? chosen.Effects : chosen.Failure;
    }

    // ---------------------------------------------------------------- commissions

    /// <summary>Works the patron has in hand.</summary>
    public int CommissionsOf(int patron)
    {
        int count = 0;
        for (int i = 0; i < _commissions.Count; i++)
        {
            if (_commissions[i].Patron == patron)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Whether the person is at work on a commission.</summary>
    public bool ArtisanBusy(int person)
    {
        for (int i = 0; i < _commissions.Count; i++)
        {
            if (_commissions[i].Artisan == person && person >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The ability the artisan brings to the pattern (a hired master brings <see cref="MasterSkill"/>).</summary>
    public int ArtisanSkill(Character? artisan, CraftDef craft)
    {
        ArgumentNullException.ThrowIfNull(craft);
        if (artisan is null)
        {
            return MasterSkill;
        }

        int skill = Enum.TryParse(craft.Ability, ignoreCase: true, out Ability ability) ? EffectiveAbility(artisan, ability) : MasterSkill;
        return skill + (artisan.HasTrait(CharacterTrait.Scholarly) ? 5 : 0) + (artisan.HasTrait(CharacterTrait.Stubborn) ? 3 : 0);
    }

    /// <summary>Silver the commission costs: the pattern's price by the funding (1x, 2x, 3x), half again for a hired master.</summary>
    public static int CommissionCost(CraftDef craft, int funds, bool hiredMaster)
    {
        ArgumentNullException.ThrowIfNull(craft);
        int cost = craft.Silver * (1 + Math.Clamp(funds, 0, 2));
        return hiredMaster ? cost * 3 / 2 : cost;
    }

    /// <summary>The patron commissioning from the command's player: the played hero, or the ruler of the faction.</summary>
    private Character? PatronOf(int playerId)
    {
        int hero = HeroOf(playerId);
        if (hero >= 0)
        {
            return CharacterById(hero);
        }

        return ValidFaction(playerId) ? RulerOf(playerId) : null;
    }

    /// <summary>Why the patron cannot commission the craft from the artisan with the funding, or null: busy, artisan, silver, craft.</summary>
    public string? CommissionObstacle(Character patron, int craft, int artisan, int funds)
    {
        ArgumentNullException.ThrowIfNull(patron);
        if (craft < 0 || craft >= CraftDefs.Count || funds is < 0 or > 2)
        {
            return "craft";
        }

        if (!patron.IsAlive || CommissionsOf(patron.Id) >= MaxCommissions)
        {
            return "busy";
        }

        if (artisan >= 0)
        {
            Character? maker = CharacterById(artisan);
            bool court = maker is { IsAlive: true } && (maker.Id == patron.Id || (ValidFaction(patron.Faction) && maker.Faction == patron.Faction && AdultPost(maker.Post))
                || IsCompanionOf(patron, maker));
            if (!court || ArtisanBusy(artisan))
            {
                return "artisan";
            }
        }

        int cost = CommissionCost(CraftDefs[craft], funds, artisan < 0);
        bool fromTreasury = !IsHero(patron.Id) && patron.Post == CharacterPost.Ruler && ValidFaction(patron.Faction);
        int purse = fromTreasury ? _factions[patron.Faction].Silver : patron.Silver;
        return purse < cost ? "silver" : null;
    }

    private static bool IsCompanionOf(Character patron, Character maker) =>
        maker.Post == CharacterPost.Companion && maker.Follows == patron.Id;

    private void CommissionArtifact(CommissionArtifactCommand command)
    {
        Character? patron = PatronOf(command.PlayerId);
        if (patron is null || CommissionObstacle(patron, command.Craft, command.Artisan, command.Funds) is not null)
        {
            return;
        }

        int cost = CommissionCost(CraftDefs[command.Craft], command.Funds, command.Artisan < 0);
        bool fromTreasury = !IsHero(patron.Id) && patron.Post == CharacterPost.Ruler && ValidFaction(patron.Faction);
        if (fromTreasury)
        {
            _factions[patron.Faction].Silver -= cost;
        }
        else
        {
            patron.Silver -= cost;
        }

        StartCommission(patron, ValidFaction(patron.Faction) ? patron.Faction : -1, command.Artisan, command.Craft, command.Funds);
    }

    /// <summary>The work is begun (already paid for).</summary>
    private void StartCommission(Character patron, int court, int artisan, int craft, int funds)
    {
        if (craft < 0 || craft >= CraftDefs.Count || CommissionsOf(patron.Id) >= MaxCommissions || (artisan >= 0 && ArtisanBusy(artisan)))
        {
            return;
        }

        CraftDef def = CraftDefs[craft];
        var commission = new Commission(_nextCommissionId++, patron.Id, court, artisan, def.Id, funds, Day, Day + def.Days);
        _commissions.Add(commission);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CommissionBegun, LocationOf(patron), -1, -1, court, patron.Id, artisan, Value: craft, Amount: commission.DoneDay));
    }

    /// <summary>The quality of the finished work (artisan's skill, funding, luck) and the renown it starts with.</summary>
    public static int RenownForQuality(int quality) => quality switch
    {
        >= 125 => StageRenown[3],
        >= 100 => StageRenown[2],
        >= 72 => StageRenown[1],
        _ => 10,
    };

    private void CommissionsDaily()
    {
        for (int i = 0; i < _commissions.Count; i++)
        {
            Commission commission = _commissions[i];
            Character? patron = CharacterById(commission.Patron);
            Character? artisan = CharacterById(commission.Artisan);
            if (patron is null || !patron.IsAlive || (commission.Artisan >= 0 && (artisan is null || !artisan.IsAlive)))
            {
                // The patron or the hands that made it are gone: the work is left unfinished.
                _commissions.RemoveAt(i);
                i--;
                continue;
            }

            if (Day < commission.DoneDay)
            {
                continue;
            }

            _commissions.RemoveAt(i);
            i--;
            Finish(commission, patron, artisan);
        }
    }

    private void Finish(Commission commission, Character patron, Character? artisan)
    {
        if (!_content.TryGetCraft(commission.Craft, out CraftDef? craft) || craft is null || !_content.TryGetItem(craft.Item, out ItemDef? def) || def is null)
        {
            return;
        }

        var random = new DeterministicRandom(_soulSeed ^ ArtifactSalt ^ ((ulong)(commission.Id + 1) * 0xD6E8_FEB8_6659_FD93UL));
        int quality = ArtisanSkill(artisan, craft) + (commission.Funds * 15) + random.NextInt(40);
        Item item = Forge(def, patron);
        item.Maker = commission.Artisan;
        item.Renown = RenownForQuality(quality) - BaseRenown(def);
        item.Stage = StageFor(RenownOf(item));
        item.Keeper = patron.Id;
        AddMark(item, ItemMarkKind.Crafted, commission.Artisan);
        if (item.Stage >= 1 && commission.Artisan >= 0)
        {
            GiveTitle(item);
        }

        if (artisan is not null)
        {
            artisan.Fame += 2 + (item.Stage * 3);
            artisan.ChangeRelation(patron.Id, 5 + (commission.Funds * 3));
            patron.ChangeRelation(artisan.Id, 3);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ArtifactCrafted, LocationOf(patron), -1, -1, commission.Court, patron.Id, commission.Artisan, -1, item.Id, quality));
        if (!Awaiting(patron.Id))
        {
            FireArtifactEvent(FinishedEvent, patron, artisan?.Id ?? -1, item.Id, -1);
        }
    }

    // ---------------------------------------------------------------- naming

    /// <summary>Why the holder cannot hold a naming feast for the item, or null: owner, stage, named, silver.</summary>
    public string? NamingObstacle(Character holder, Item item)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(item);
        if (item.Owner != holder.Id || ItemDefOf(item).Chart is not null)
        {
            return "owner";
        }

        if (item.Title >= 0)
        {
            return "named";
        }

        if (StageOf(item) < 1)
        {
            return "stage";
        }

        bool fromTreasury = !IsHero(holder.Id) && holder.Post == CharacterPost.Ruler && ValidFaction(holder.Faction);
        return (fromTreasury ? _factions[holder.Faction].Silver : holder.Silver) < NamingFeastCost ? "silver" : null;
    }

    private void NameArtifact(NameArtifactCommand command)
    {
        Character? holder = PatronOf(command.PlayerId);
        Item? item = ItemById(command.ItemId);
        if (holder is null || item is null || NamingObstacle(holder, item) is not null)
        {
            return;
        }

        bool fromTreasury = !IsHero(holder.Id) && holder.Post == CharacterPost.Ruler && ValidFaction(holder.Faction);
        if (fromTreasury)
        {
            _factions[holder.Faction].Silver -= NamingFeastCost;
        }
        else
        {
            holder.Silver -= NamingFeastCost;
        }

        if (GiveTitle(item))
        {
            AddPrestige(HouseOf(holder), NamingFeastPrestige);
            GainRenown(item, 5, ItemMarkKind.Honoured, holder.Id);
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteArtifactHash(StateHasher hasher)
    {
        hasher.Add(_items.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            hasher.Add(item.Renown);
            hasher.Add(item.Stage);
            hasher.Add(item.Title);
            hasher.Add(item.TitleSubject);
            hasher.Add(item.Maker);
            hasher.Add(item.Keeper);
            hasher.Add(item.Marks.Count);
            for (int m = 0; m < item.Marks.Count; m++)
            {
                hasher.Add(item.Marks[m].Day);
                hasher.Add((byte)item.Marks[m].Kind);
                hasher.Add(item.Marks[m].Subject);
            }
        }

        hasher.Add(_commissions.Count);
        foreach (Commission c in _commissions)
        {
            hasher.Add(c.Id);
            hasher.Add(c.Patron);
            hasher.Add(c.Court);
            hasher.Add(c.Artisan);
            hasher.Add(c.Craft.Value);
            hasher.Add(c.Funds);
            hasher.Add(c.StartDay);
            hasher.Add(c.DoneDay);
        }

        hasher.Add(_eventItems.Count);
        foreach ((int pending, int item, int craft) in _eventItems)
        {
            hasher.Add(pending);
            hasher.Add(item);
            hasher.Add(craft);
        }

        hasher.Add(_nextCommissionId);
    }

    private void SaveArtifacts(SimWriter writer)
    {
        writer.WriteInt32(_items.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            writer.WriteInt32(item.Renown);
            writer.WriteInt32(item.Stage);
            writer.WriteInt32(item.Title);
            writer.WriteInt32(item.TitleSubject);
            writer.WriteInt32(item.Maker);
            writer.WriteInt32(item.Keeper);
            writer.WriteInt32(item.Marks.Count);
            for (int m = 0; m < item.Marks.Count; m++)
            {
                writer.WriteInt32(item.Marks[m].Day);
                writer.WriteByte((byte)item.Marks[m].Kind);
                writer.WriteInt32(item.Marks[m].Subject);
            }
        }

        writer.WriteInt32(_commissions.Count);
        foreach (Commission c in _commissions)
        {
            writer.WriteInt32(c.Id);
            writer.WriteInt32(c.Patron);
            writer.WriteInt32(c.Court);
            writer.WriteInt32(c.Artisan);
            writer.WriteString(c.Craft.Value);
            writer.WriteInt32(c.Funds);
            writer.WriteInt32(c.StartDay);
            writer.WriteInt32(c.DoneDay);
        }

        writer.WriteInt32(_eventItems.Count);
        foreach ((int pending, int item, int craft) in _eventItems)
        {
            writer.WriteInt32(pending);
            writer.WriteInt32(item);
            writer.WriteInt32(craft);
        }

        writer.WriteInt32(_nextCommissionId);
    }

    private void LoadArtifacts(SimReader reader)
    {
        int count = reader.ReadInt32();
        if (count != _items.Count)
        {
            throw new InvalidDataException($"Snapshot has artifact lines for {count} items, the world holds {_items.Count}.");
        }

        for (int i = 0; i < count; i++)
        {
            Item item = _items[i];
            item.Renown = reader.ReadInt32();
            item.Stage = reader.ReadInt32();
            item.Title = reader.ReadInt32();
            item.TitleSubject = reader.ReadInt32();
            item.Maker = reader.ReadInt32();
            item.Keeper = reader.ReadInt32();
            item.Marks.Clear();
            int marks = reader.ReadInt32();
            for (int m = 0; m < marks; m++)
            {
                item.Marks.Add(new ItemMark(reader.ReadInt32(), (ItemMarkKind)reader.ReadByte(), reader.ReadInt32()));
            }
        }

        _commissions.Clear();
        int commissions = reader.ReadInt32();
        for (int i = 0; i < commissions; i++)
        {
            _commissions.Add(new Commission(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), ContentId.Parse(reader.ReadString()), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _eventItems.Clear();
        int links = reader.ReadInt32();
        for (int i = 0; i < links; i++)
        {
            _eventItems.Add((reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }

        _nextCommissionId = reader.ReadInt32();
    }
}
