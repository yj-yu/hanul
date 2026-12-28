using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hanul.Client.KeyMap;
using Hanul.Shared.Actions;
using Hanul.Shared.Sense;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The command bar's search: the screens and commands of the map, the codex, places and people are found by meaning
/// and by name, and the things the actor can do now by the action search, all from one line of typed words.
/// </summary>
public sealed partial class CampaignRun
{
    private Task<MeaningIndex>? _fixedMeanings;
    private MeaningIndex? _tableMeanings;

    /// <summary>Everything the words may mean, best first, at most <paramref name="count"/>.</summary>
    public List<CommandHit> Find(string words, int count = 9)
    {
        var hits = new List<CommandHit>();
        if (string.IsNullOrWhiteSpace(words))
        {
            string[] shortcuts = HeroMode
                ? new[] { "hero.journal", "map.people", "hero.market", "hero.books", "map.chronicle", "map.codex" }
                : new[] { "map.realm", "map.council", "map.people", "map.chronicle", "map.codex" };
            foreach (string id in shortcuts)
            {
                if (hits.Count >= count) break;
                if (CommandAvailable?.Invoke(id) == false || HotkeyTable.Find(id) is not { } def) continue;

                var entry = new MeaningEntry(MeaningKind.Menu, id, Loc.T(def.Label), Array.Empty<string>(), Array.Empty<string>());
                hits.Add(new CommandHit(entry.Kind, entry.Name, Detail(entry), 0, entry, null));
            }
            return hits;
        }

        MeaningIndex fixedIndex = _fixedMeanings is { IsCompletedSuccessfully: true } built ? built.Result : _tableMeanings ??= BuildFixedMeanings(LoadSense());
        foreach (MeaningHit hit in fixedIndex.Search(words, count, e => e.Kind switch
        {
            MeaningKind.Menu => CommandAvailable?.Invoke(e.Handle) != false,
            MeaningKind.Lore => KnowsLore(int.Parse(e.Handle)),
            _ => true,
        }))
        {
            hits.Add(new CommandHit(hit.Entry.Kind, hit.Entry.Name, Detail(hit.Entry), hit.Score, hit.Entry, null));
        }

        if (HeroMode && World.BooksOf(HeroId) is { Count: > 0 } books)
        {
            // The books carried are few and change slowly; their vectors come from the encoder's cache after the first time.
            ISentenceEncoder? encoder = _encoder is { IsCompletedSuccessfully: true } open && open.Result is { } deep ? deep : LoadSense();
            var shelf = new List<MeaningEntry>();
            foreach (int book in books)
            {
                BookDef def = World.BookList[book];
                string opening = def.Pages.Count > 0 ? def.Pages[0].Local() : string.Empty;
                opening = opening.Length > 120 ? opening[..120] : opening;
                shelf.Add(new MeaningEntry(MeaningKind.Book, book.ToString(System.Globalization.CultureInfo.InvariantCulture), def.Names.Local(),
                    new[] { def.Names.Local(), opening }, new[] { def.Names.Ko, def.Names.En, def.Author.Local() }));
            }

            foreach (MeaningHit hit in new MeaningIndex(shelf, encoder).Search(words, count))
            {
                hits.Add(new CommandHit(hit.Entry.Kind, hit.Entry.Name, Loc.T("서책"), hit.Score, hit.Entry, null));
            }
        }

        foreach (MeaningHit hit in new MeaningIndex(LivingMeanings(), null).Search(words, count))
        {
            hits.Add(new CommandHit(hit.Entry.Kind, hit.Entry.Name, Detail(hit.Entry), hit.Score, hit.Entry, null));
        }

        if (ActionContextFor() is { } context)
        {
            List<ActionOption> options = Advisor.Options(context).Where(o => o.Open && CanOffer(o.Entry)).ToList();
            foreach (ActionMatch match in Search.Search(words, options, options.Count))
            {
                string why = match.Intent >= 0 ? Advisor.Catalog.Intents[match.Intent].Names.Local() : Loc.T("할 일");
                hits.Add(new CommandHit(null, match.Option.Entry.Names.Local(), why, match.Score + ActionLift, null, match.Option));
            }
        }

        // Several action names can open the same screen; collapse them before applying the row limits.
        return CommandHit.RankDistinct(hits, count, actionLimit: 4);
    }

    /// <summary>The action search's scale sits lower than the meaning index's; this puts a good deed beside a good screen.</summary>
    private const float ActionLift = 0.12f;

    /// <summary>Builds the screens-and-codex index on the transformer once it is warm (called from <see cref="WarmSense"/>).</summary>
    private void WarmMeanings(Task<CachedEncoder?> encoder, string cache, CancellationToken stop)
    {
        List<MeaningEntry> entries = FixedMeaningEntries();
        _fixedMeanings = TrackSense(Task.Run(async () =>
        {
            CachedEncoder? model = await encoder.ConfigureAwait(false);
            stop.ThrowIfCancellationRequested();
            var index = new MeaningIndex(entries, (ISentenceEncoder?)model ?? LoadSense());
            if (model is not null)
            {
                SaveCache(model, cache, stop);
            }

            return index;
        }, stop));
    }

    private MeaningIndex BuildFixedMeanings(ISentenceEncoder? encoder) => new(FixedMeaningEntries(), encoder);

    internal bool MatchesUnavailableCommand(string query)
    {
        if (CommandAvailable is null || string.IsNullOrWhiteSpace(query))
        {
            return false;
        }

        string name = query.Trim();
        bool known = false;
        foreach (HotkeyDef def in SearchableCommands())
        {
            if (!string.Equals(Loc.T(def.Label), name, StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            if (CommandAvailable(def.Id))
            {
                return false;
            }
            known = true;
        }

        return known;
    }

    private IEnumerable<HotkeyDef> SearchableCommands() =>
        HotkeyTable.In(HotkeyScope.Map, HeroMode ? HotkeyScope.HeroMap : HotkeyScope.ArmyMap)
            .Where(def => def.Group != MenuGroup.None && def.Id != "map.command");

    /// <summary>The map's commands in this way of playing and every codex entry (filtered by what is known when searched).</summary>
    private List<MeaningEntry> FixedMeaningEntries()
    {
        var entries = new List<MeaningEntry>();
        foreach (HotkeyDef def in SearchableCommands())
        {
            string[] meanings = HotkeyMeanings.Of.TryGetValue(def.Id, out string[]? words) ? words : Array.Empty<string>();
            entries.Add(new MeaningEntry(MeaningKind.Menu, def.Id, Loc.T(def.Label), meanings, new[] { def.Label }));
        }

        for (int i = 0; i < World.LoreDefs.Count; i++)
        {
            LoreDef lore = World.LoreDefs[i];
            entries.Add(new MeaningEntry(MeaningKind.Lore, i.ToString(System.Globalization.CultureInfo.InvariantCulture), lore.Names.Local(),
                new[] { lore.Names.Local(), lore.Summary.Local() }, new[] { lore.Names.Ko, lore.Names.En }));
        }

        return entries;
    }

    /// <summary>
    /// Places and the people who matter to the actor now (kin, companions, their court, rulers, those in the same place),
    /// found by name and by what they are to the actor ("아내", "주군"). Rebuilt on every search: the living change.
    /// </summary>
    private List<MeaningEntry> LivingMeanings()
    {
        var entries = new List<MeaningEntry>();
        for (int r = 0; r < World.RegionCount; r++)
        {
            var region = World.RegionData(r);
            if (region.IsSea)
            {
                continue;
            }

            int owner = World.Regions[r].Owner;
            entries.Add(new MeaningEntry(MeaningKind.Place, r.ToString(System.Globalization.CultureInfo.InvariantCulture), region.Names.Local(),
                Array.Empty<string>(), owner >= 0 ? new[] { FactionName(owner) } : Array.Empty<string>()));
        }

        if (Actor is not { } actor)
        {
            return entries;
        }

        var why = new SortedDictionary<int, List<string>>();
        void Add(int id, params string[] roles)
        {
            if (id < 0 || id == actor.Id || World.CharacterById(id) is not { IsAlive: true })
            {
                return;
            }

            if (!why.TryGetValue(id, out List<string>? list))
            {
                why[id] = list = new List<string>();
            }

            list.AddRange(roles);
        }

        Add(actor.Spouse, Loc.T("배우자"), "아내", "남편", "wife", "husband", "spouse");
        Add(actor.Father, Loc.T("아버지"), "아버지", "father");
        Add(actor.Mother, Loc.T("어머니"), "어머니", "mother");
        var companions = new List<Character>();
        World.CompanionsOf(actor.Id, companions);
        foreach (Character companion in companions)
        {
            Add(companion.Id, Loc.T("동료"), "동료", "companion");
        }

        int here = HeroMode ? StationaryTownOf(actor) : World.LocationOf(actor);
        if (HeroMode)
        {
            foreach ((int person, PersonTrailClue clue) in PersonTrailClues(actor, here))
            {
                Add(person, clue.Source switch
                {
                    PersonTrailSource.MetInTown => Loc.T("만난 사람"),
                    PersonTrailSource.HouseMediation => Loc.T("중재를 함께 받은 사람"),
                    PersonTrailSource.RoadGreeting => Loc.T("길에서 만난 사람"),
                    PersonTrailSource.RoadDirections => Loc.T("길을 알려 준 사람"),
                    _ => Loc.T("소문으로 들은 사람"),
                });
            }
        }

        foreach (Character person in World.People)
        {
            if (!person.IsAlive)
            {
                continue;
            }

            if (person.Father == actor.Id || person.Mother == actor.Id)
            {
                Add(person.Id, Loc.T("자식"), "아들", "딸", "자식", "son", "daughter", "child");
            }
            else if (person.Post == CharacterPost.Ruler)
            {
                Add(person.Id, Loc.F("{0}의 군주", FactionName(person.Faction)), "군주", "왕", "ruler", "king");
            }
            else if (actor.Faction >= 0 && person.Faction == actor.Faction)
            {
                Add(person.Id, Loc.T("같은 나라"), "신하", "vassal");
            }
            else if ((HeroMode ? here >= 0 && StationaryTownOf(person) == here : World.LocationOf(person) == here)
                && person.IsAdultAt(World.Day, World.DaysPerYear))
            {
                Add(person.Id, Loc.T("이곳 사람"));
            }
        }

        if (actor.Faction >= 0 && actor.Faction < World.Factions.Count && World.Factions[actor.Faction].Ruler is int ruler && ruler != actor.Id)
        {
            Add(ruler, "주군", "lord", "liege");
        }

        foreach ((int id, List<string> roles) in why)
        {
            Character person = World.CharacterById(id)!;
            entries.Add(new MeaningEntry(MeaningKind.Person, id.ToString(System.Globalization.CultureInfo.InvariantCulture), person.Shown(),
                Array.Empty<string>(), roles.Distinct().ToList()));
            _roles[id] = roles[0];
        }

        return entries;
    }

    private readonly Dictionary<int, string> _roles = new();

    private string Detail(MeaningEntry entry) => entry.Kind switch
    {
        MeaningKind.Menu => Loc.F("화면, {0}", Hotkeys.Caption(entry.Handle)),
        MeaningKind.Lore => Loc.T("도감"),
        MeaningKind.Place => World.Regions[int.Parse(entry.Handle)].Owner is int owner and >= 0 ? FactionName(owner) : Loc.T("무주"),
        MeaningKind.Person => _roles.TryGetValue(int.Parse(entry.Handle), out string? role) ? role : string.Empty,
        _ => string.Empty,
    };
}
