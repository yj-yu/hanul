using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>The books a person has read and the sets whose riddle they have answered, by content index.</summary>
public sealed class Bookshelf
{
    internal Bookshelf(int person, int books, int sets)
    {
        Person = person;
        Books = new bool[books];
        Sets = new bool[sets];
        Order = new List<int>();
    }

    public int Person { get; }

    internal bool[] Books { get; }

    internal bool[] Sets { get; }

    /// <summary>Books in the order they came to hand.</summary>
    internal List<int> Order { get; }

    /// <summary>The last day the person browsed a town's shelves; one visit a day.</summary>
    internal int BrowseDay { get; set; } = -1;
}

/// <summary>How a book came to hand.</summary>
public enum BookWay : byte
{
    /// <summary>Read at a house that lends it.</summary>
    Read,

    /// <summary>Bought for its price.</summary>
    Bought,

    /// <summary>Carried out of a wild site.</summary>
    Found,
}

/// <summary>
/// 서책: the world's books. Heroes read them at libraries, temples and schools, buy them at shops and markets, and
/// carry them out of ruins and tombs. Each teaches the lore it tells and may point at a hidden place; gathering a set
/// answers its riddle, which gives a small lasting gift to an ability (capped) and brings a skill into flower.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Hours spent at the shelves on one visit.</summary>
    public const int BrowseHours = 3;

    /// <summary>The most any ability gains from all the riddles answered together.</summary>
    public const int MaxBookAbility = 3;

    /// <summary>How far (in hops) a book's hint reaches for the hidden place it names.</summary>
    public const int BookHintHops = 12;

    private BookDef[] _bookDefs = Array.Empty<BookDef>();
    private BookSetDef[] _bookSetDefs = Array.Empty<BookSetDef>();
    private int[] _bookSetOf = Array.Empty<int>();
    private readonly List<Bookshelf> _shelves = new();

    public IReadOnlyList<BookDef> BookList => _bookDefs;

    public IReadOnlyList<BookSetDef> BookSetList => _bookSetDefs;

    /// <summary>The set a book (by index) belongs to, or -1.</summary>
    public int BookSetOf(int book) => book >= 0 && book < _bookSetOf.Length ? _bookSetOf[book] : -1;

    private void InitBooks()
    {
        _bookDefs = _content.Books.ToArray();
        _bookSetDefs = _content.BookSets.ToArray();
        _bookSetOf = new int[_bookDefs.Length];
        Array.Fill(_bookSetOf, -1);
        for (int s = 0; s < _bookSetDefs.Length; s++)
        {
            foreach (ContentId id in _bookSetDefs[s].Books)
            {
                int b = BookIndex(id);
                if (b >= 0)
                {
                    _bookSetOf[b] = s;
                }
            }
        }
    }

    public int BookIndex(ContentId id) => Array.FindIndex(_bookDefs, d => d.Id == id);

    /// <summary>The person's shelf, or null before their first book.</summary>
    public Bookshelf? ShelfOf(int person)
    {
        int lo = 0;
        int hi = _shelves.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            int found = _shelves[mid].Person;
            if (found == person)
            {
                return _shelves[mid];
            }

            if (found < person)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return null;
    }

    public bool HasRead(int person, int book) => ShelfOf(person) is { } shelf && book >= 0 && book < shelf.Books.Length && shelf.Books[book];

    public bool SetAnswered(int person, int set) => ShelfOf(person) is { } shelf && set >= 0 && set < shelf.Sets.Length && shelf.Sets[set];

    /// <summary>The books the person has read, in the order they came to hand.</summary>
    public IReadOnlyList<int> BooksOf(int person) => ShelfOf(person)?.Order ?? (IReadOnlyList<int>)Array.Empty<int>();

    /// <summary>How many books of a set the person has read.</summary>
    public int SetProgress(int person, int set)
    {
        int count = 0;
        if (ShelfOf(person) is { } shelf && set >= 0 && set < _bookSetDefs.Length)
        {
            foreach (ContentId id in _bookSetDefs[set].Books)
            {
                int b = BookIndex(id);
                count += b >= 0 && shelf.Books[b] ? 1 : 0;
            }
        }

        return count;
    }

    private Bookshelf ShelfFor(int person)
    {
        Bookshelf? shelf = ShelfOf(person);
        if (shelf is not null)
        {
            return shelf;
        }

        shelf = new Bookshelf(person, _bookDefs.Length, _bookSetDefs.Length);
        int at = 0;
        while (at < _shelves.Count && _shelves[at].Person < person)
        {
            at++;
        }

        _shelves.Insert(at, shelf);
        return shelf;
    }

    /// <summary>Whether the town the person stands in has the structure (by its index) on one of its lots.</summary>
    private bool TownHas(int region, int structure)
    {
        if (region < 0 || region >= _regions.Length || structure < 0 || _regionData[region].IsSea)
        {
            return false;
        }

        List<TownLot> lots = TownPlanOf(region).Lots;
        for (int i = 0; i < lots.Count; i++)
        {
            if (lots[i].Structure == structure)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The book the shelves of a structure would hand the person today, and whether it must be bought; -1 when nothing
    /// unread is kept there. The pick turns with the day, so coming back another day may show another book.
    /// </summary>
    public (int Book, bool Buy) BookOnShelf(Character person, ContentId structure)
    {
        ArgumentNullException.ThrowIfNull(person);
        int region = LocationOf(person);
        if (region < 0 || !TownHas(region, StructureIndexOf(structure)))
        {
            return (-1, false);
        }

        Region town = _regionData[region];
        var archive = new BookArchiveCopy(town.Id, structure);
        List<int>? named = null;
        var lend = new List<int>();
        var sell = new List<int>();
        for (int b = 0; b < _bookDefs.Length; b++)
        {
            BookDef def = _bookDefs[b];
            if (HasRead(person.Id, b))
            {
                continue;
            }

            if (def.ArchiveCopies.Contains(archive))
            {
                // Let readers find the copy announced by the story on their first visit.
                if (def.AfterHeroStory.HasValue)
                {
                    if (BookStoryAvailable(def, person.Id))
                    {
                        return (b, false);
                    }

                    continue;
                }

                (named ??= new List<int>()).Add(b);
                continue;
            }

            if (def.Cultures.Count > 0 && !def.Cultures.Contains(town.Culture))
            {
                continue;
            }

            if (def.ReadAt.Contains(structure) && BookStoryAvailable(def, person.Id))
            {
                lend.Add(b);
            }
            else if (def.SoldAt.Contains(structure) && BookStoryAvailable(def, person.Id))
            {
                sell.Add(b);
            }
        }

        if (named is { Count: > 0 })
        {
            return (named[(Day + region) % named.Count], false);
        }

        if (lend.Count > 0)
        {
            return (lend[(Day + region) % lend.Count], false);
        }

        return sell.Count > 0 ? (sell[(Day + region) % sell.Count], true) : (-1, false);
    }

    private bool BookStoryAvailable(BookDef book, int reader)
    {
        if (book.AfterHeroStory is not { } story)
        {
            return true;
        }

        int beat = BeatIndex(story);
        int entry = LatestHeroSagaEntry(beat, reader);
        return entry >= 0 && (_beatDefs[beat].Options.Count == 0 || SagaChosen(entry) >= 0);
    }

    /// <summary>Why the person cannot browse the structure's shelves today: a life-state code, "keeper", "browsed", "none" (no such house here, or nothing unread), "silver"; null when they can.</summary>
    public string? BrowseObstacle(Character person, ContentId structure)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!IsHero(person.Id))
        {
            return "keeper";
        }

        if (ShelfOf(person.Id) is { } shelf && shelf.BrowseDay == Day)
        {
            return "browsed";
        }

        if (LifeStateObstacle(person) is { } state)
        {
            return state;
        }

        (int book, bool buy) = BookOnShelf(person, structure);
        if (book < 0)
        {
            return "none";
        }

        return buy && person.Silver < _bookDefs[book].Price ? "silver" : null;
    }

    private void BrowseBooks(BrowseBooksCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || BrowseObstacle(hero, command.Structure) is not null)
        {
            return;
        }

        (int book, bool buy) = BookOnShelf(hero, command.Structure);
        if (buy)
        {
            hero.Silver -= _bookDefs[book].Price;
        }

        ShelfFor(hero.Id).BrowseDay = Day;
        LifeRecord record = Life(hero);
        record.BusyUntil = Math.Max(record.BusyUntil, Tick) + BrowseHours * TicksPerHour;
        GainBook(hero, book, buy ? BookWay.Bought : BookWay.Read, LocationOf(hero));
    }

    /// <summary>The heart of a wild site may give up a book kept in sites of its kind.</summary>
    private void BookFromSite(Character hero, Site site)
    {
        SiteCategory category = _siteKindDefs[site.Kind].Category;
        var fits = new List<int>();
        for (int b = 0; b < _bookDefs.Length; b++)
        {
            if (!HasRead(hero.Id, b) && _bookDefs[b].FoundIn.Contains(category) && BookStoryAvailable(_bookDefs[b], hero.Id))
            {
                fits.Add(b);
            }
        }

        if (fits.Count > 0)
        {
            GainBook(hero, fits[(site.Id + Day) % fits.Count], BookWay.Found, site.Region);
        }
    }

    /// <summary>The person reads a book: its lore is learned, its hidden place comes to light, and a set may be answered (tests call it directly).</summary>
    internal void GainBook(Character person, int book, BookWay way, int region)
    {
        Bookshelf shelf = ShelfFor(person.Id);
        if (book < 0 || shelf.Books[book])
        {
            return;
        }

        shelf.Books[book] = true;
        shelf.Order.Add(book);
        BookDef def = _bookDefs[book];
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BookRead, region, -1, -1, person.Faction, person.Id, Value: book, Amount: (int)way));
        foreach (ContentId lore in def.Teaches)
        {
            HearTale(person, lore, region);
        }

        foreach (ContentId kind in def.Reveals)
        {
            RevealKind(person, region, kind);
        }

        int set = _bookSetOf[book];
        if (set >= 0 && !shelf.Sets[set] && SetProgress(person.Id, set) == _bookSetDefs[set].Books.Count)
        {
            AnswerSet(person, shelf, set, region);
        }
    }

    /// <summary>The nearest unfound site of the kind, within <see cref="BookHintHops"/>, comes to light for the reader.</summary>
    private void RevealKind(Character person, int region, ContentId kind)
    {
        Explorer? explorer = ExplorerOf(person.Id);
        if (explorer is null || region < 0)
        {
            return;
        }

        List<int> ring = Rings(region, BookHintHops);
        for (int i = 0; i < ring.Count; i++)
        {
            int[] sites = _sitesIn[ring[i]];
            for (int s = 0; s < sites.Length; s++)
            {
                Site site = _sites[sites[s]];
                if (_siteKindDefs[site.Kind].Id == kind && explorer.Sites[site.Id] < SiteKnowledge.Found)
                {
                    FindSite(person, explorer, site);
                    return;
                }
            }
        }
    }

    private void AnswerSet(Character person, Bookshelf shelf, int set, int region)
    {
        shelf.Sets[set] = true;
        BookSetDef def = _bookSetDefs[set];
        person.Fame += def.Fame;
        int rise = 0;
        if (def.Skill is { } skillId && SkillIndex(skillId) is var skill and >= 0)
        {
            LifeRecord record = Life(person);
            int level = LifeRecord.LevelOf(record.Practice[skill]);
            int target = Math.Min(LifeRecord.MaxLevel, level + def.Levels);
            rise = target - level;
            Practise(person, skill, Math.Max(0, LifeRecord.LevelPractice[target] - record.Practice[skill]));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.BookSetAnswered, region, -1, -1, person.Faction, person.Id, Value: set, Amount: rise));
    }

    /// <summary>What the riddles answered add to an ability, at most <see cref="MaxBookAbility"/>.</summary>
    private int BookAbilityBonus(Character person, string key)
    {
        if (ShelfOf(person.Id) is not { } shelf)
        {
            return 0;
        }

        int bonus = 0;
        for (int s = 0; s < _bookSetDefs.Length; s++)
        {
            if (shelf.Sets[s] && _bookSetDefs[s].Abilities.TryGetValue(key, out int shift))
            {
                bonus += shift;
            }
        }

        return Math.Min(MaxBookAbility, bonus);
    }

    private void WriteBooksHash(StateHasher hasher)
    {
        hasher.Add(_shelves.Count);
        for (int i = 0; i < _shelves.Count; i++)
        {
            Bookshelf shelf = _shelves[i];
            hasher.Add(shelf.Person);
            hasher.Add(shelf.BrowseDay);
            hasher.Add(shelf.Order.Count);
            for (int b = 0; b < shelf.Order.Count; b++)
            {
                hasher.Add(shelf.Order[b]);
            }

            for (int s = 0; s < shelf.Sets.Length; s++)
            {
                hasher.Add(shelf.Sets[s] ? 1 : 0);
            }
        }
    }

    // Ids, not indices, so a snapshot survives books added to the content since it was taken.
    private void SaveBooks(SimWriter writer)
    {
        writer.WriteInt32(_shelves.Count);
        for (int i = 0; i < _shelves.Count; i++)
        {
            Bookshelf shelf = _shelves[i];
            writer.WriteInt32(shelf.Person);
            writer.WriteInt32(shelf.BrowseDay);
            writer.WriteInt32(shelf.Order.Count);
            for (int b = 0; b < shelf.Order.Count; b++)
            {
                writer.WriteString(_bookDefs[shelf.Order[b]].Id.Value);
            }

            WriteFlags(writer, shelf.Sets, _bookSetDefs, d => d.Id);
        }
    }

    private void LoadBooks(SimReader reader)
    {
        _shelves.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            var shelf = new Bookshelf(reader.ReadInt32(), _bookDefs.Length, _bookSetDefs.Length) { BrowseDay = reader.ReadInt32() };
            int books = reader.ReadInt32();
            for (int b = 0; b < books; b++)
            {
                int book = BookIndex(ContentId.Parse(reader.ReadString()));
                if (book >= 0 && !shelf.Books[book])
                {
                    shelf.Books[book] = true;
                    shelf.Order.Add(book);
                }
            }

            ReadFlags(reader, shelf.Sets, id => Array.FindIndex(_bookSetDefs, d => d.Id == id));
            _shelves.Add(shelf);
        }
    }
}
