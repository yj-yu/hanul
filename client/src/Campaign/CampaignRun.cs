using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Shared.Time;

namespace Hanul.Client.Campaign;

/// <summary>
/// A war in progress on this machine: the campaign world, which faction the player leads, the AI for everyone else,
/// the clock and the chronicle. It is a plain object rather than a node so it survives the switch to the battle
/// scene and back; the map time stands still while the player fights.
/// </summary>
public sealed partial class CampaignRun
{
    public const int HostPlayerId = -1;
    public const int BattleTickLimit = 12000;

    internal SavedSearchLeg? SearchLeg { get; set; }

    private readonly Simulation<CampaignWorld> _simulation;
    private readonly List<CampaignAi> _commanders = new();
    private BandsAi _bands;
    private readonly ChronicleBook _chronicle = new();
    private readonly List<CampaignEvent> _fresh = new();
    private readonly HashSet<int> _answeredBattles = new();
    private Task? _fighting;
    private HeadlessBatch? _fightingBatch;
    private int _sequence;
    private int _hostSequence;

    /// <summary>
    /// Starts a war. With <paramref name="hero"/> the player lives one person instead of leading a court: the most
    /// promising drifter of <paramref name="heroCulture"/> (or of any culture) is theirs, every court is run by the AI,
    /// and the hero commands whatever army they come to lead.
    /// </summary>
    public CampaignRun(ContentDatabase content, CampaignSetup setup, int playerFaction, bool autoplay, bool hero = false, ContentId? heroCulture = null, int heroId = -1, int leadArmy = -1)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        ArgumentNullException.ThrowIfNull(setup);
        Setup = setup.WithOfficerTraining();
        AnnalsRunId = Guid.NewGuid();
        Autoplay = autoplay;
        FightOwnBattles = !autoplay;
        _simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(Setup));
        if (leadArmy >= 0 && World.ArmyById(leadArmy) is { General: >= 0 } vanguard)
            heroId = vanguard.General;
        HeroId = heroId >= 0 && World.CharacterById(heroId) is { IsAlive: true } ? heroId : World.CreatedHero >= 0 ? World.CreatedHero : hero ? PickHero(World, heroCulture) : -1;
        PlayerFaction = HeroId >= 0 ? -1 : playerFaction;
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (autoplay || f != PlayerFaction)
            {
                _commanders.Add(new CampaignAi(f, playerId: f));
            }
        }

        if (PlayerFaction >= 0 && !Autoplay)
        {
            // The armies the player hands over (위임) are run by the court's own AI, the rest wait for orders.
            _commanders.Add(CampaignAi.ForDelegated(PlayerFaction, PlayerFaction));
        }

        _bands = HeroId >= 0 ? new BandsAi(HeroId) : new BandsAi();
        if (HeroId >= 0)
        {
            _simulation.Submit(new ClaimHeroCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = HeroId, Needs = true });
        }
    }

    /// <summary>Resumes a saved war: the world comes back from the save, everyone but the player is run by the AI again.</summary>
    private CampaignRun(ContentDatabase content, CampaignSetup setup, CampaignWorld world, CampaignSaveHeader header, CampaignSaveExtras extras)
    {
        Content = content;
        Setup = setup;
        Autoplay = false;
        FightOwnBattles = true;
        _simulation = new Simulation<CampaignWorld>(world);
        HeroId = header.HeroId;
        LineEnded = HeroId >= 0 && World.CharacterById(HeroId) is { IsAlive: false };
        PlayerFaction = HeroId >= 0 ? -1 : header.PlayerFaction;
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (f != PlayerFaction)
            {
                _commanders.Add(new CampaignAi(f, playerId: f));
            }
        }

        if (PlayerFaction >= 0 && !Autoplay)
        {
            // The armies the player hands over (위임) are run by the court's own AI, the rest wait for orders.
            _commanders.Add(CampaignAi.ForDelegated(PlayerFaction, PlayerFaction));
        }

        _bands = HeroId >= 0 ? new BandsAi(HeroId) : new BandsAi();
        Delegation = extras.Delegation & AvailableDelegation;
        StewardId = extras.Steward;
        PreferredFieldAdvisor = extras.FieldAdvisor;
        _delegatedRoutineMonth = extras.DelegatedRoutineMonth;
        _chronicle.AddSaved(extras.Chronicle, extras.ChronicleLocations, extras.ChroniclePeople);
        RoadPlan = extras.RoadPlan;
        DojoVisit = extras.DojoVisit;
        FamilyVisit = extras.FamilyVisit;
        TrainingVisit = extras.TrainingVisit;
        BattleTechnique = extras.BattleTechnique;
        BattleOath = extras.BattlePledge;
        RumourVisit = extras.RumourVisit;
        if (extras.RumourNotes is { } notes)
            _rumourNotes.AddRange(notes);
        AnnalsRunId = extras.AnnalsRunId;
        RestoreFrontierReliefPostings(extras.FrontierRelief);
        _heardInStreet = extras.StreetNews;
        RestoreNewsLeg(extras.NewsLeg);
        _marketLeg = extras.MarketLeg;
        LastHostStop = extras.HostStop;
        BowlRound = extras.BowlRound;
        InnLunch = extras.InnLunch;
        ShiftWalk = extras.ShiftWalk;
        SharedBreaks = extras.SharedBreaks;
        _rallyCrews.AddRange(extras.RallyCrews);
        RoadFooting = extras.RoadFooting;
        // Restore the single previously requested halt in the new command
        // queue. No clock advance, travel order or gathering on load.
        if (RoadFooting is { PendingHalt: true } pending && pending.Fits(World, HeroId))
            HaltOnWay(true);
        SearchLeg = extras.SearchLeg;
        // Carry a v51 halt's actual companion forward when the player rides on.
        if (SearchLeg == null && RoadPlan == null && _marketLeg == null && _newsLeg == null
            && RoadFooting is { Searcher: not -1 } stop && stop.Fits(World, HeroId))
        {
            var bearer = new SavedSearchLeg(stop.Hero, stop.Way, stop.Departure, stop.Searcher);
            if (bearer.Fits(World, HeroId)) SearchLeg = bearer;
        }
        _loadedStep = extras.LocalStep;
        _searchWatch = extras.SearchWatch;
        LastRiceHandoff = extras.RiceHandoff;
        if (LastRiceHandoff is { } handoff && World.RallyAt(handoff.Region) is { } report)
            ArrivedWatches[handoff.Region] = report;
        if (extras.CompanyPay is { } pay) _companyPay.AddRange(pay);
        if (extras.Conversations is { } conversations)
        {
            _conversationHistory.AddRange(conversations);
        }
        if (extras.BattleReviews is { } battleReviews)
        {
            _recentBattleReviews.AddRange(battleReviews);
        }
        if (extras.ArmyManeuvers is { } maneuvers)
        {
            foreach (SavedArmyManeuver order in maneuvers)
            {
                TakeBackMarch(order.Army, revokeScope: false);
                _simulation.Submit(order.Command(World, PlayerId, _sequence++));
            }
        }
        if (extras.SupplyMarches is { } supplyMarches)
        {
            foreach (SavedSupplyMarch plan in supplyMarches)
                _supplyMarches[plan.Army] = plan;
            TrimSupplyMarches();
        }
        // Older saves stored answered IDs without the results. Offer those encounters again.
        if (extras.BattleResults is { } results)
        {
            foreach (SavedBattleResult result in results)
            {
                _answeredBattles.Add(result.BattleId);
                _simulation.Submit(result.Command(World.Tick, HostPlayerId, _hostSequence++));
                if (result.PlayerReview)
                    RequestPlayerBattleReview(World.PendingBattles.First(battle => battle.Id == result.BattleId));
            }
        }

        ScenarioKey = header.Scenario;
        LeftCulture = header.Left;
        RightCulture = header.Right;
    }

    public void SetGeneralTechnique(bool equipped)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SetGeneralTechniqueCommand
                { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Equipped = equipped });
        }
    }

    /// <summary>The scenario's full id, kept so the war can be saved and rebuilt.</summary>
    public string ScenarioKey { get; init; } = CampaignSetup.BorderWarScenario.ToString();

    /// <summary>The border war's two cultures (unused by other scenarios), kept for the save.</summary>
    public string LeftCulture { get; init; } = "core:culture/hanmoe";

    public string RightCulture { get; init; } = "core:culture/cheonwon";

    internal CampaignRoadPlan? RoadPlan { get; set; }
    internal SavedDojoVisit? DojoVisit { get; set; }
    internal SavedFamilyVisit? FamilyVisit { get; set; }
    internal SavedTrainingVisit? TrainingVisit { get; set; }
    private SavedBattleTechnique? BattleTechnique { get; set; }

    internal BattleTechniqueChoice? TechniqueFor(PendingBattle battle) =>
        BattleTechnique is { } saved && saved.Battle == battle.Id ? saved.Choice : null;

    internal void ChooseTechnique(PendingBattle battle, BattleTechniqueChoice? choice)
    {
        if (AwaitingBattle?.Id == battle.Id)
            BattleTechnique = choice is { } selected ? new SavedBattleTechnique(battle.Id, selected) : null;
    }

    private SavedBattlePledge? BattleOath { get; set; }

    internal PledgeChoice? PledgeFor(PendingBattle battle) =>
        BattleOath is { } saved && saved.Battle == battle.Id ? saved.Choice : null;

    internal void ChoosePledge(PendingBattle battle, BattlePledge kind)
    {
        if (AwaitingBattle != battle || AutoResolvingBattle is not null || !InvolvesPlayer(battle))
            return;

        var choice = new PledgeChoice(CampaignHandoff.PlayerArmyIsB(this, battle) ? battle.ArmyB : battle.ArmyA, kind);
        if (kind == BattlePledge.None)
            BattleOath = null;
        else if (World.PledgeFor(battle, choice) is not null)
            BattleOath = new SavedBattlePledge(battle.Id, choice);
    }

    private void ClearBattleChoices(PendingBattle battle)
    {
        if (BattleOath?.Battle == battle.Id)
            BattleOath = null;
        if (BattleTechnique?.Battle == battle.Id)
            BattleTechnique = null;
    }

    internal Guid? AnnalsRunId { get; }

    /// <summary>Writes the war as it stands into a save file; <paramref name="title"/> and the rest are for the load list.</summary>
    public byte[] Save(string title, string subtitle, string savedAt, SavedLocalStep? localStep = null)
    {
        var header = new CampaignSaveHeader(
            ScenarioKey, LeftCulture, RightCulture, World.Seed, PlayerFaction, HeroId, Content.Version, title, subtitle, savedAt, World.Tick);
        IReadOnlyList<SimCommand> pending = _simulation.Commands.Snapshot();
        SavedBattleResult[] results = pending.OfType<BattleResultCommand>()
            .Select(result => new SavedBattleResult(result.BattleId, result.Winner, result.SurvivorsA, result.SurvivorsB,
                _battleReviewsAwaited.ContainsKey(result.BattleId))
            {
                TechniquePractice = result.TechniquePractice,
                TechniqueUses = _battleReviewsAwaited.ContainsKey(result.BattleId) ? result.TechniqueUses : [],
                Pledge = result.Pledge,
                SevereWoundsA = result.SevereWoundsA,
                SevereWoundsB = result.SevereWoundsB,
            }).ToArray();

        SavedArmyManeuver[] maneuvers = PlayerManeuvers(pending).ToArray();
        var footing = RoadFooting;
        if (footing is { PendingHalt: true }
            && pending.OfType<HaltOnWayCommand>().LastOrDefault(command => command.Tick == World.Tick
                && command.PlayerId == CampaignWorld.HeroPlayerId(HeroId)) is not { Halt: true })
            footing = null;
        var (chronicle, chronicleLocations, chroniclePeople) = SavedChronicle();

        // A battle still running on a worker has no queued command, so it is fought after loading.
        return CampaignSaveFile.Write(header, new CampaignSaveExtras(chronicle, results.Select(result => result.BattleId).ToArray(),
            RoadPlan is { } route && route.Hero == HeroId && Hero is { IsAlive: true } ? route : null,
            AnnalsRunId, SaveFrontierReliefPostings(), _conversationHistory, results, BattleReviewsForSave(),
            maneuvers, _supplyMarches.Values.OrderBy(plan => plan.Army).ToArray(), DojoVisit, chronicleLocations, chroniclePeople,
            FamilyVisit, TrainingVisit, BattleTechnique, RumourVisit, RumourNotes, Delegation & AvailableDelegation,
            _delegatedRoutineMonth, StewardId, PreferredFieldAdvisor, _seasonalRoadWait ?? _readySeasonalRoad)
            {
                BattlePledge = BattleOath, StreetNews = _newsLeg.HasValue ? _heardInStreet : CurrentStreetNews,
                NewsLeg = _newsLeg,
                MarketLeg = _marketLeg,
                CompanyPay = _companyPay,
                HostStop = LastHostStop,
                BowlRound = BowlRound,
                InnLunch = InnLunch,
                ShiftWalk = ShiftWalk,
                SharedBreaks = SharedBreaks,
                RallyCrews = _rallyCrews,
                RoadFooting = footing,
                SearchLeg = SearchLeg,
                LocalStep = localStep ?? _loadedStep,
                SearchWatch = _searchWatch,
                RiceHandoff = LastRiceHandoff,
            }, World);
    }

    /// <summary>Opens a save written by <see cref="Save"/>. Throws <see cref="InvalidDataException"/> when the file cannot be used.</summary>
    public static CampaignRun Load(ContentDatabase content, byte[] data)
    {
        (CampaignSaveHeader header, CampaignSaveExtras extras, CampaignWorld world, CampaignSetup setup) = CampaignSaveFile.Restore(content, data);
        var run = new CampaignRun(content, setup, world, header, extras);
        // A loaded war has told its story so far already: no prologue, and no cards for the beats behind it.
        run.PrologueShown = true;
        run.SagaShown = world.SagaLog.Count;
        run.StoriesShown = world.Stories.Count;

        // A loaded war opens standing still at the speed the player likes.
        run.Time.SetLevel(GameOptions.ClockLevel);
        run.Time.Pause();
        run.AwaitingBattle = world.PendingBattles.FirstOrDefault(battle => !run._answeredBattles.Contains(battle.Id) && run.InvolvesPlayer(battle));
        if (run.AwaitingBattle is null && extras.SeasonalRoadWait is { } wait)
        {
            if (wait.Opening > world.Tick)
                run._seasonalRoadWait = wait;
            else
                run._readySeasonalRoad = wait;
        }
        return run;
    }

    /// <summary>The drifter a player would want to be: grown, of the culture when one is asked for, with the most name, silver and talent.</summary>
    public static int PickHero(CampaignWorld world, ContentId? culture)
    {
        ArgumentNullException.ThrowIfNull(world);
        int best = -1;
        int bestScore = int.MinValue;
        foreach (Character person in world.People)
        {
            if (!person.IsAlive || person.Post != CharacterPost.Drifter || person.Region < 0 || !person.IsAdultAt(world.Day, world.DaysPerYear))
            {
                continue;
            }

            int score = person.Fame * 3 + person.Silver / 10 + person.AbilitySum / 5 + (culture is null || person.Culture == culture.Value ? 1000 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                best = person.Id;
            }
        }

        return best;
    }

    public ContentDatabase Content { get; }

    public CampaignSetup Setup { get; }

    public CampaignWorld World => _simulation.World;

    public int PlayerFaction { get; }

    /// <summary>The character the player lives, or -1 when they lead a court instead.</summary>
    public int HeroId { get; private set; }

    /// <summary>True once the played hero died with nobody to take up their story: the world goes on, the player only watches.</summary>
    public bool LineEnded { get; private set; }

    public bool HeroMode => HeroId >= 0;

    public Character? Hero => HeroId >= 0 ? World.CharacterById(HeroId) : null;

    /// <summary>The id the player's commands carry: their faction, or their hero (the faction's seat once the hero rules it).</summary>
    public int PlayerId
    {
        get
        {
            if (!HeroMode)
            {
                return PlayerFaction;
            }

            Character? hero = Hero;
            return hero is { Post: CharacterPost.Ruler, Faction: >= 0 } ? hero.Faction : CampaignWorld.HeroPlayerId(HeroId);
        }
    }

    /// <summary>The court the player sees as theirs: their own faction, or the one their hero serves or is under contract to; -1 on the road.</summary>
    public int ViewFaction => HeroMode ? (Hero is { } hero ? World.ServiceOf(hero) : -1) : PlayerFaction;

    /// <summary>Whether the player speaks for the court they see: a faction player always, a hero only once they rule it.</summary>
    public bool RulesCourt => !HeroMode || Hero is { Post: CharacterPost.Ruler, Faction: >= 0 };

    /// <summary>Whether the player may order an army about: their faction's, or the one their hero leads.</summary>
    public bool Commands(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        if (!army.IsAlive || army.Militia)
        {
            return false;
        }

        // A hero orders the army they lead; once they rule, every army of their court as well (the AI no longer does).
        return HeroMode ? army.General == HeroId || (RulesCourt && !army.Free && army.Faction == Hero!.Faction) : army.Faction == PlayerFaction;
    }

    /// <summary>True when the AI also leads the player's faction (demos and screenshots).</summary>
    public bool Autoplay { get; }

    /// <summary>When true the map stops at the player's battles so they can take the field; off while the AI plays for them.</summary>
    public bool FightOwnBattles { get; set; }

    /// <summary>
    /// The world clock every campaign screen runs on: the player's pause and four speeds, holds while something waits
    /// for an answer, and the sleeping hero's quick nights.
    /// </summary>
    public WorldClock Time { get; } = new();

    /// <summary>The share of a frame the map's world may spend stepping, so the picture stays smooth on slow machines.</summary>
    public static double FrameBudgetMs => GameOptions.LowGraphics ? 6.0 : 10.0;

    /// <summary>Whether the played hero is asleep (the map then hurries through the night).</summary>
    public bool Sleeping => HeroMode && Hero is { } hero && World.IsAsleep(hero);

    internal bool SleepingInTown(int region) => HeroMode && Hero is { TravelTo: < 0, Army: < 0 } hero
        && hero.Region == region && World.IsAsleep(hero);

    public ulong LastHash => _simulation.LastHash;

    /// <summary>The chronicle, folded: repeats counted, routine news marked.</summary>
    public ChronicleBook Chronicle => _chronicle;

    /// <summary>The day part of a tick's date ("가을 3일"), the chronicle's day heading.</summary>
    public string DayOf(int tick)
    {
        (Season? season, int day) = World.SeasonAt(tick);
        return season is null ? Loc.F("{0}일", tick / CampaignWorld.TicksPerDay + 1) : Loc.F("{0} {1}일", season.Names.Local(), day + 1);
    }

    internal string CalendarDateWithYear(int tick, string date)
    {
        int year = World.YearOf(tick / CampaignWorld.TicksPerDay);
        int currentYear = World.YearOf(World.Day);
        if (year == currentYear + 1)
            return Loc.F("내년 {0}", date);
        return year == currentYear || World.SeasonAt(tick).Season is null ? date : Loc.F("{0}년 {1}", year, date);
    }

    /// <summary>The hour part of a tick's date ("08시").</summary>
    public static string HourOf(int tick) => Loc.F("{0:00}시", tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour);

    private (List<string> Lines, Dictionary<int, int> Locations, Dictionary<int, IReadOnlyList<int>> People) SavedChronicle()
    {
        var lines = new List<string>(_chronicle.Entries.Count);
        var locations = new Dictionary<int, int>();
        var people = new Dictionary<int, IReadOnlyList<int>>();
        foreach (ChronicleEntry entry in _chronicle.Entries)
        {
            if ((uint)entry.Region < (uint)World.RegionCount)
            {
                locations.Add(lines.Count, entry.Region);
            }

            if (entry.NamedPeople.Count > 0)
            {
                people.Add(lines.Count, entry.NamedPeople);
            }

            lines.Add(entry.Tick < 0 ? entry.Shown : $"{Clock(entry.Tick)} {entry.Shown}");
        }

        return (lines, locations, people);
    }

    /// <summary>Writes an event into the chronicle, folding repeats and sorting it by topic and weight.</summary>
    private void WriteChronicle(CampaignEvent e)
    {
        string text = EventText(e);
        bool ours = Touches(e);
        ChronicleWeight weight = ChronicleRules.WeightOf(e.Kind);
        if (ours && e.Kind is CampaignEventKind.BattleResolved or CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken)
        {
            weight = ChronicleWeight.Major;
        }
        else if (weight == ChronicleWeight.Routine && (Near(e.CharacterA) || Near(e.CharacterB)))
        {
            // The hero's own small news is still news to the one playing them.
            weight = ChronicleWeight.Normal;
        }

        string? key = null;
        string? summary = null;
        if (e.Kind is CampaignEventKind.SoulsMet)
        {
            // A town's talk: many pairs in one evening fold into one line.
            key = $"talk:{e.Region}";
            summary = Loc.F("{0}에서 사람들이 이야기를 나눴다", RegionName(e.Region));
        }
        else if (e.Kind is CampaignEventKind.LoreFound)
        {
            key = "lore";
            summary = Loc.F("도감에 새 이야기가 쌓였다 (마지막: {0})", World.LoreDefs[e.Value].Names.Local());
        }

        _chronicle.Add(e.Tick, text, ChronicleRules.TopicOf(e.Kind), weight, ours, key, summary,
            window: CampaignWorld.TicksPerDay * 3, region: e.Region, namedPeople: ChroniclePeople(e));
    }

    // Some event payloads reuse the character fields for regions or omit one of the people from the text.
    private IReadOnlyList<int> ChroniclePeople(CampaignEvent e)
    {
        int[] named = e.Kind switch
        {
            CampaignEventKind.HouseTieEchoed when e.HouseEcho is { ReachedAChild: true } history =>
                [e.CharacterA, e.CharacterB, history.Connection.WitnessA, history.Connection.WitnessB],
            CampaignEventKind.TwinsBorn => [e.People, e.CharacterA, e.CharacterB],
            CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken or CampaignEventKind.FieldKitchenSettled
                or CampaignEventKind.KitchenVisitSetOut or CampaignEventKind.KitchenVisitWaiting or CampaignEventKind.KitchenVisitMissed
                or CampaignEventKind.KitchenWatchStarted or CampaignEventKind.KitchenWatchFinished
                or CampaignEventKind.Marriage or CampaignEventKind.MarriageRefused or CampaignEventKind.HouseTieEchoed
                or CampaignEventKind.Birth or CampaignEventKind.HeirNamed or CampaignEventKind.RegencyStarted
                or CampaignEventKind.ItemInherited or CampaignEventKind.FiefInherited or CampaignEventKind.HeirSucceeded
                or CampaignEventKind.HeroRetired or CampaignEventKind.StoryInherited or CampaignEventKind.SuccessorNamed
                or CampaignEventKind.SoulsMet or CampaignEventKind.SwornKinship or CampaignEventKind.Duelled or CampaignEventKind.PersonalSupport
                or CampaignEventKind.PersonalFavorRepaid or CampaignEventKind.CourtReferral
                or CampaignEventKind.OfficerJoined or CampaignEventKind.OfficerLeft or CampaignEventKind.DiscipleTaken
                or CampaignEventKind.ChildhoodDiscussed or CampaignEventKind.SharedHousePeaceMeal or CampaignEventKind.HousePeaceHonoredAtInheritance
                or CampaignEventKind.HousePeaceHonoredInFaith or CampaignEventKind.InheritedFaithAccordHonored or CampaignEventKind.HousePeaceHonoredAtMarriage
                => [e.CharacterA, e.CharacterB],
            CampaignEventKind.ComingOfAge or CampaignEventKind.BloodTraitBorn or CampaignEventKind.CharacterDied
                or CampaignEventKind.CharacterFell or CampaignEventKind.CharacterRecruited or CampaignEventKind.CharacterLeft
                or CampaignEventKind.CharacterAppointed or CampaignEventKind.RulerSucceeded or CampaignEventKind.HouseRose
                => [e.CharacterA],
            _ => [],
        };

        return named.Length == 0 ? named : named.Where(id => World.CharacterById(id) is not null).Distinct().ToArray();
    }

    /// <summary>True when the event touches the played court, its armies, or the hero and their company.</summary>
    private bool Touches(CampaignEvent e)
    {
        if (Near(e.CharacterA) || Near(e.CharacterB))
        {
            return true;
        }

        if (ViewFaction < 0)
        {
            return false;
        }

        return e.Faction == ViewFaction || (e.ArmyA >= 0 && World.ArmyById(e.ArmyA)?.Faction == ViewFaction)
            || (e.ArmyB >= 0 && World.ArmyById(e.ArmyB)?.Faction == ViewFaction);
    }

    /// <summary>The events since the last call, for sounds and flashes; the chronicle keeps their words.</summary>
    public IReadOnlyList<CampaignEvent> TakeFreshEvents()
    {
        if (_fresh.Count == 0)
        {
            return Array.Empty<CampaignEvent>();
        }

        CampaignEvent[] taken = _fresh.ToArray();
        _fresh.Clear();
        return taken;
    }

    /// <summary>A battle of the player's that waits for them to fight it or hand it to the AI; map time stands still meanwhile.</summary>
    public PendingBattle? AwaitingBattle { get; private set; }

    /// <summary>The faction holding every region, or -1 while the war goes on.</summary>
    public int Winner
    {
        get
        {
            int owner = World.Regions[0].Owner;
            if (owner < 0)
            {
                return -1;
            }

            for (int r = 1; r < World.RegionCount; r++)
            {
                if (World.Regions[r].Owner != owner)
                {
                    return -1;
                }
            }

            return owner;
        }
    }

    /// <summary>Advances the map by real time at the current speed, stopping at a battle the player must answer.</summary>
    public void Update(double delta)
    {
        bool battle = AwaitingBattle is not null || AutoResolvingBattle is not null;
        Time.HoldWhile(ClockHold.Battle, battle);
        if (battle && _seasonalRoadWait is not null)
            StopSeasonalRoadWait();

        int fromTick = World.Tick;
        if (AutoResolvingBattle is { } autoBattle)
        {
            UpdateAutoBattle(autoBattle);
            if (World.Tick > fromTick)
                WatchCalendar(fromTick, World.Tick);
            return;
        }

        // A sleeping hero's night passes quickly: the clock runs at least at the sleep speed until they wake.
        if (Time.PlayerPaused || battle)
        {
            StopMusterWait();
            StopPorterWait();
        }
        Time.Floor = _musterWait != null || _tideWait is not null || _seasonalRoadWait is not null || WaitingForTraining ? WorldClock.Levels
            : Sleeping || WaitingForPractice is not null || WaitingForPorter != null ? WorldClock.SleepLevel : 0;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        // While explicitly waiting for a worker, let the clock use up to
        // one fifth of a slow frame. Retain the usual slice on fast displays
        // and check for arrivals, battles and other interruptions every tick.
        double slice = WaitingForPorter == null ? FrameBudgetMs : Math.Clamp(delta * 200.0, FrameBudgetMs, 30.0);
        long budget = (long)(slice * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        Time.Advance(delta, AdvanceClockTick, () => System.Diagnostics.Stopwatch.GetTimestamp() - started > budget);
        if (World.Tick > fromTick)
        {
            WatchCalendar(fromTick, World.Tick);
        }
    }

    /// <summary>
    /// Runs one map tick, fighting AI battles headless first; false when a battle waits for the player, or (with
    /// <paramref name="wait"/> false) while AI battles are still being fought off the main thread, so the frame keeps
    /// drawing and the map simply holds still until their results are in.
    /// </summary>
    public bool StepOnce(bool wait = true)
    {
        CampaignWorld world = World;
        if (AwaitingBattle is not null)
        {
            return false;
        }

        if (_fighting is not null)
        {
            if ((!wait || AutoResolvingBattle is not null) && !_fighting.IsCompleted)
            {
                return false;
            }

            FinishFighting();
        }
        else
        {
            IReadOnlyList<PendingBattle> pending = world.PendingBattles;
            for (int i = 0; i < pending.Count; i++)
            {
                if (FightOwnBattles && !Delegates(CampaignDelegation.Battles) && !_answeredBattles.Contains(pending[i].Id) && InvolvesPlayer(pending[i]))
                {
                    AwaitingBattle = pending[i];
                    return false;
                }
            }

            var toFight = new List<PendingBattle>();
            for (int i = 0; i < pending.Count; i++)
            {
                if (_answeredBattles.Add(pending[i].Id))
                {
                    toFight.Add(pending[i]);
                }
            }

            if (toFight.Count > 0)
            {
                // Battles the player is not in are fought side by side, one per core; results keep the pending order.
                HeadlessBatch batch = HeadlessBatch.Prepare(world, toFight, BattleTickLimit, DivisorOf);
                if (wait)
                {
                    batch.Fight();
                    SubmitResults(batch);
                }
                else
                {
                    StartFighting(batch);
                    return false;
                }
            }
        }

        int heroSeat = HeroMode && Hero is { Post: CharacterPost.Ruler } lord ? lord.Faction : -1;
        ApplyDelegatedRoutine();
        foreach (CampaignAi ai in _commanders)
        {
            if (ai.Faction != heroSeat)
                SubmitCourtOrders(ai);
        }

        if (heroSeat >= 0 && !Autoplay)
        {
            if (_heroCourtAide?.Faction != heroSeat)
                _heroCourtAide = CampaignAi.ForDelegated(heroSeat, heroSeat);
            SubmitCourtOrders(_heroCourtAide);
        }

        foreach (SimCommand command in _bands.Think(world))
        {
            _simulation.Submit(command);
        }

        var waitingCarts = HeroMode && !Autoplay ? world.RalliesBeforeMarket(HeroId) : [];
        _simulation.Advance();
        if (waitingCarts.Count != 0 || _rallyCrews.Count != 0) CheckRallyCrews(waitingCarts);
        if (_searchWatch is { } watch && !watch.Fits(world, HeroId)) _searchWatch = null;
        if (world.Tick % CampaignWorld.TicksPerDay == 0) CollectPay();
        CheckNewsLeg();
        CheckMarketLeg();
        _manualMarches.Clear();
        ApplySupplyMarchOrders();
        foreach (CampaignEvent e in world.Events)
        {
            if (!Hidden(e) && !QuietRealmEvent(e) && !QuietFaithEvent(e) && !QuietCultureEvent(e) && !QuietManorEvent(e) && !HiddenSaga(e))
            {
                WriteChronicle(e);
            }

            _fresh.Add(e);
            if (e.Kind == CampaignEventKind.RestedAtRoadStop && RoadPlan is { Shelter: { } shelter } road
                && e.CharacterA == road.Hero && e.Region == shelter.Region && e.Value == (int)shelter.Kind)
                RoadPlan = road with { Shelter = null };
            if (e.Kind == CampaignEventKind.WildGathered && e.CharacterA == HeroId && e.Amount == -1)
                SendSearcherHome(e);
            RecordRumourAftermath(e);
            RecordCompanionAnswer(e);
            if (e.Kind == CampaignEventKind.CompanionJoined) ForgetFormerCompanion(e.CharacterA);
            if (e.Kind == CampaignEventKind.CityWorkDone)
            {
                _latestCityOpening[e.Region] = e;
            }
            ObserveSeaFog(e);
            ObserveFrontierReliefPosting(e);
            ObservePlayerBattleReview(e);
            if (e.Kind == CampaignEventKind.SiblingLessonReunionOnRoad && FamilyVisit is { } meeting
                && meeting.Hero == e.CharacterA && meeting.Person == e.CharacterB
                && World.CharacterById(meeting.Person) is { } relative && PendingSiblingReunion(relative) is null)
                FamilyVisit = null;
            if (e.Kind == CampaignEventKind.TrainingBegun && DojoVisit is { } visit && visit.Hero == e.CharacterA
                && (uint)e.Value < (uint)world.DojoDefs.Count && world.DojoDefs[e.Value].Id == visit.School)
            {
                DojoVisit = null;
            }
            EventSeen?.Invoke(e);
            FollowTheLine(e);
            NoteOutcome(e);
            WatchStop(e);
        }
        // Let a confirmed salvage send the actual bearer home first. A halt
        // left open on the map must not reappoint a lost bearer on reload.
        if (SearchLeg is { } trail && (RoadPlan != null || !trail.Fits(world, HeroId)))
        {
            SearchLeg = null;
            if (RoadFooting is { } foot && foot.Hero == trail.Hero && foot.Way == trail.Way
                && foot.Departure == trail.Departure && foot.Searcher == trail.Searcher)
                RoadFooting = foot with { Searcher = -1 };
        }
        // A neighbourhood lantern can expire on the very tick the halt
        // is confirmed. Validate the rider after retiring the old bearer.
        if (RoadFooting is { PendingHalt: true } pendingStop)
        {
            var confirmed = pendingStop with { PendingHalt = false };
            RoadFooting = confirmed.Fits(world, HeroId) ? confirmed : null;
        }
        if (DojoVisit is { } planned && (Hero is not { IsAlive: true } visitor || visitor.Id != planned.Hero
            || (world.LocationOf(visitor) != planned.Region && RoadPlan?.Stops[^1] != planned.Region)))
        {
            DojoVisit = null;
        }
        if (FamilyVisit is { } family && !family.FitsJourney(world, HeroId, RoadPlan))
        {
            FamilyVisit = null;
        }
        CheckMarketDeliveryWait();
        CheckPracticeWait();
        CheckTrainingVisit();
        CheckRumourVisit();
        TrimSupplyMarches();
        CheckArmyCampWait();
        // Direct orders and battle resolutions can also end a watch without advancing the clock.
        if (_watchReminder is { } reminder && world.KitchenVisitFor(HeroId) != reminder)
        {
            // A long return march can spend many ticks between the invitation and the hall.
            if (reminder.Stage == KitchenVisitStage.Word && world.KitchenVisitFor(HeroId) is
                { Stage: KitchenVisitStage.Waiting } gate && gate.From == gate.To && gate.Visitor == reminder.Witness)
                _watchReminder = gate;
            else
            {
                _watchReminder = null;
                Time.Pause();
            }
        }
        CheckEscortPayment();

        world.ClearEvents();
        if (world.PendingBattles.Count == 0)
        {
            _answeredBattles.Clear();
        }

        return true;
    }

    /// <summary>True while AI battles are being fought off the main thread and the map waits for them.</summary>
    public bool FightingElsewhere => _fighting is not null;

    private void SubmitResults(HeadlessBatch batch)
    {
        foreach (BattleResultCommand result in batch.Commands(World, HostPlayerId, _hostSequence))
        {
            _simulation.Submit(result);
            _hostSequence++;
        }
    }

    private void StartFighting(HeadlessBatch batch)
    {
        _fightingBatch = batch;
        _fighting = Task.Run(batch.Fight);
    }

    private void FinishFighting()
    {
        Task work = _fighting!;
        HeadlessBatch batch = _fightingBatch!;
        _fighting = null;
        _fightingBatch = null;
        work.GetAwaiter().GetResult();
        SubmitResults(batch);
    }

    internal PendingBattle? AutoResolvingBattle { get; private set; }

    /// <summary>Lets the battle AI fight the waiting encounter while the campaign map keeps drawing.</summary>
    public void AutoResolve(PendingBattle battle, BattleTechniqueChoice? technique = null)
    {
        ArgumentNullException.ThrowIfNull(battle);
        if (AwaitingBattle?.Id != battle.Id || _fighting is not null || AutoResolvingBattle is not null)
        {
            return;
        }

        StartFighting(HeadlessBatch.Prepare(World, [battle], BattleTickLimit, technique: technique, pledge: PledgeFor(battle)));
        AutoResolvingBattle = battle;
    }

    private void UpdateAutoBattle(PendingBattle battle)
    {
        if (AwaitingBattle is not null)
        {
            if (!_fighting!.IsCompleted)
            {
                return;
            }

            try
            {
                FinishFighting();
            }
            catch (Exception error)
            {
                Godot.GD.PushError(error.ToString());
                Note(Loc.T("자동 전투를 끝내지 못했습니다. 출전 방식을 다시 고를 수 있습니다."));
                AutoResolvingBattle = null;
                return;
            }

            _answeredBattles.Add(battle.Id);
            ClearBattleChoices(battle);
            RequestPlayerBattleReview(battle);
            AwaitingBattle = null;
        }

        // A second playable encounter can open before this tick applies its results.
        // Otherwise keep polling any distant battles even if the player's clock is paused.
        if (StepOnce(wait: false) || AwaitingBattle is not null)
        {
            AutoResolvingBattle = null;
        }
    }

    /// <summary>Applies the outcome of a battle the player fought on the field.</summary>
    public void Resolve(PendingBattle battle, BattleOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(outcome);
        _answeredBattles.Add(battle.Id);
        PledgeChoice? pledge = PledgeFor(battle);
        ClearBattleChoices(battle);
        RequestPlayerBattleReview(battle);
        _simulation.Submit(new BattleResultCommand
        {
            Tick = World.Tick,
            PlayerId = HostPlayerId,
            Sequence = _hostSequence++,
            BattleId = battle.Id,
            Winner = outcome.Winner,
            SurvivorsA = outcome.SurvivorsA,
            SurvivorsB = outcome.SurvivorsB,
            TechniquePractice = World.EligibleBattleTechniquePractice(battle, outcome.TechniquePractice),
            TechniqueUses = outcome.TechniqueUses,
            Pledge = pledge,
            SevereWoundsA = outcome.SevereWoundsA,
            SevereWoundsB = outcome.SevereWoundsB,
        });
        if (AwaitingBattle?.Id == battle.Id)
        {
            AwaitingBattle = null;
        }

        StepOnce();
    }

    private IEnumerable<SavedArmyManeuver> PlayerManeuvers(IReadOnlyList<SimCommand> pending)
    {
        foreach (SimCommand command in pending)
        {
            if (PlayerManeuver(command) is { } order)
            {
                yield return order;
            }
        }
    }

    private SavedArmyManeuver? PlayerManeuver(SimCommand command) =>
        command.PlayerId == PlayerId && command.Tick == World.Tick
            ? SavedArmyManeuver.FromCommand(World, command) : null;

    internal SavedArmyManeuver? PendingArmyManeuver(int armyId = -1)
    {
        if (_simulation.Commands.Count == 0)
            return null;

        SavedArmyManeuver? pending = null;
        foreach (SavedArmyManeuver order in PlayerManeuvers(_simulation.Commands.Snapshot()))
        {
            if (armyId < 0 || order.Army == armyId)
                pending = order;
        }
        return pending;
    }

    internal bool CanWithdrawArmyOrders(Army army) =>
        Time.PlayerPaused && AwaitingBattle is null && AutoResolvingBattle is null
        && army.IsAlive && Commands(army) && PendingArmyManeuver(army.Id) is not null;

    internal bool WithdrawArmyOrders(int armyId)
    {
        if (World.ArmyById(armyId) is not { } army || !CanWithdrawArmyOrders(army))
            return false;

        IReadOnlyList<int>? resumedPath = null;
        foreach (SimCommand command in _simulation.Commands.Snapshot())
        {
            if (PlayerManeuver(command) is not { } order || order.Army != armyId)
                continue;

            if (order.Kind == SavedArmyManeuverKind.March && order.FixedPath is { } path)
                resumedPath = path;
            _simulation.Commands.Remove(command);
        }

        // Earlier v9 saves recorded a supply halt's route separately while the army was still marching.
        // They also omitted the parked route when a resume was queued at camp.
        if (army is { Node: < 0, Path.Count: > 0 })
            _supplyMarches.Remove(armyId);
        else if (army is { Node: >= 0, State: ArmyState.Idle } && resumedPath is not null)
            _supplyMarches.TryAdd(armyId, new SavedSupplyMarch(armyId, army.Node, resumedPath));

        return true;
    }

    public void March(int armyId, ContentId target, ContentId? via = null)
    {
        TakeBackMarch(armyId);
        _simulation.Submit(new ArmyMoveCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Target = target, Via = via });
    }

    /// <summary>The court whose armies the player's words command: their own, or the one their hero rules; -1 for none.</summary>
    public int OrderFaction => !HeroMode ? PlayerFaction : Hero is { Post: CharacterPost.Ruler, Faction: >= 0 } hero ? hero.Faction : -1;

    /// <summary>Hands an army to the court's AI (위임), or takes it back.</summary>
    public void Delegate(int armyId, bool delegated)
    {
        if (!delegated)
            TakeBackMarch(armyId, revokeIndividual: false);
        SubmitArmyDelegation(armyId, delegated);
    }

    private void SubmitArmyDelegation(int armyId, bool delegated)
    {
        _simulation.Submit(new DelegateArmyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Delegated = delegated });
    }

    /// <summary>Reads a sentence as orders for the player's armies and gives them; returns what was ordered, or null when it was no order.</summary>
    public string? GiveOrders(string text) => GiveOrders(text, out _);

    /// <summary>Applies a typed order and reports whether the wording explicitly refused it.</summary>
    public string? GiveOrders(string text, out bool prohibited) =>
        SubmitSpokenOrders(ReadSpokenOrders(text, out prohibited));

    internal string? GiveRestatedOrders(string text)
    {
        var orders = new List<Hanul.Shared.Orders.Order>();
        var addressed = new HashSet<int>();
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            List<Hanul.Shared.Orders.Order> batch = ReadSpokenOrders(line, out _, requireAddress: true);
            if (batch.Count == 0 || batch.Any(order => !addressed.Add(order.ArmyId)))
            {
                return null;
            }

            orders.AddRange(batch);
        }

        return SubmitSpokenOrders(orders);
    }

    private List<Hanul.Shared.Orders.Order> ReadSpokenOrders(string text, out bool prohibited, bool requireAddress = false) =>
        Hanul.Shared.Orders.OrderParser.Parse(World, OrderFaction, text,
            r => new[] { World.RegionData(r).Names.Ko, World.RegionData(r).Names.En },
            p => World.CharacterById(p) is { } c ? new[] { c.Name, c.Shown() } : Array.Empty<string>(),
            out prohibited, requireAddress);

    private string? SubmitSpokenOrders(IReadOnlyList<Hanul.Shared.Orders.Order> orders)
    {
        if (orders.Count == 0)
        {
            return null;
        }

        var lines = new List<string>();
        foreach (Hanul.Shared.Orders.Order order in orders)
        {
            if (order.Verb != Hanul.Shared.Orders.OrderVerb.Delegate)
                TakeBackMarch(order.ArmyId, revokeIndividual: order.Verb is Hanul.Shared.Orders.OrderVerb.March or Hanul.Shared.Orders.OrderVerb.Halt or Hanul.Shared.Orders.OrderVerb.Raid);
            foreach (SimCommand command in Hanul.Shared.Orders.OrderParser.Commands(World, order, PlayerId, ref _sequence))
            {
                _simulation.Submit(command);
            }

            Army? army = World.Armies.FirstOrDefault(a => a.Id == order.ArmyId);
            string who = army is null ? Loc.T("군") : PersonName(army.General);
            lines.Add(order.Verb switch
            {
                Hanul.Shared.Orders.OrderVerb.March => Loc.F("{0} → {1} 진군", who, RegionName(order.Region)),
                Hanul.Shared.Orders.OrderVerb.Halt => Loc.F("{0} 멈춤", who),
                Hanul.Shared.Orders.OrderVerb.Raid => Loc.F("{0} 약탈", who),
                Hanul.Shared.Orders.OrderVerb.Delegate => Loc.F("{0}에게 군을 맡김", who),
                _ => Loc.F("{0}의 군을 직접 지휘", who),
            });
        }

        return string.Join(" / ", lines);
    }

    public void PrioritizeReinforcements(int armyId, int region, ContentId? unit)
    {
        _simulation.Submit(new ArmyReinforcementPriorityCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Region = region, Unit = unit,
        });
    }

    public void Halt(int armyId) => SubmitArmyHalt(armyId);

    private void SubmitArmyHalt(int armyId, SavedSupplyMarch? supplyMarch = null)
    {
        TakeBackMarch(armyId);
        _simulation.Submit(new ArmyHaltCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, SupplyMarch = supplyMarch,
        });
    }

    public void Pursue(int armyId, int targetArmyId)
    {
        TakeBackMarch(armyId);
        _simulation.Submit(new ArmyPursueCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, TargetArmyId = targetArmyId });
    }

    public void Raid(int armyId)
    {
        TakeBackMarch(armyId);
        _simulation.Submit(new ArmyRaidCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId });
    }

    public void HireWonders(int armyId, bool beasts)
    {
        _simulation.Submit(new HireWondersCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Beasts = beasts });
    }

    public void Merge(int armyId, int intoArmyId)
    {
        TakeBackMarch(armyId);
        TakeBackMarch(intoArmyId);
        _simulation.Submit(new ArmyMergeCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, IntoArmyId = intoArmyId });
    }

    /// <summary>
    /// Battles between courts the player has no part in are fought as quarter-size fields (same rules, losses scaled
    /// back; about 94% the same winner and 6% loss error against the full fight, see ScaledBattleTests); the
    /// player's own and their court's battles are always fought in full.
    /// </summary>
    public bool QuickDistantBattles { get; set; } = true;

    private const int DistantBattleDivisor = 4;

    private int DivisorOf(PendingBattle battle) =>
        !QuickDistantBattles || InvolvesPlayer(battle) || (ViewFaction >= 0 && Involves(battle, ViewFaction)) ? 1 : DistantBattleDivisor;

    public bool Involves(PendingBattle battle, int faction)
    {
        ArgumentNullException.ThrowIfNull(battle);
        return World.ArmyById(battle.ArmyA)?.Faction == faction || World.ArmyById(battle.ArmyB)?.Faction == faction;
    }

    /// <summary>A line of the player's own in the chronicle: why an order did nothing, or what they just chose.</summary>
    public void Note(string line)
    {
        _chronicle.Add(World.Tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true, window: CampaignWorld.TicksPerHour);
    }

    /// <summary>A battle the player takes the field in: one of their faction's, or one the hero's army stands in.</summary>
    public bool InvolvesPlayer(PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        if (!HeroMode)
        {
            return Involves(battle, PlayerFaction);
        }

        return World.ArmyById(battle.ArmyA)?.General == HeroId || World.ArmyById(battle.ArmyB)?.General == HeroId;
    }

    /// <summary>The hero gathers men of the land where they stand into a band of their own, or into the one they lead.</summary>
    public void RaiseBand(ContentId unit, int count)
    {
        if (HeroMode)
        {
            _simulation.Submit(new RaiseBandCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = HeroId, Unit = unit, Count = count });
        }
    }

    /// <summary>The hero's band takes a court's contract, or walks away from the one it holds with -1.</summary>
    public void Contract(int faction)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ContractCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = HeroId, Faction = faction });
        }
    }

    /// <summary>The hero swears to the court whose land they stand in.</summary>
    public void EnterService(int faction)
    {
        if (HeroMode)
        {
            _simulation.Submit(new EnterServiceCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Faction = faction });
        }
    }

    /// <summary>The hero leaves their court for the road.</summary>
    public void LeaveService()
    {
        if (HeroMode)
        {
            _simulation.Submit(new LeaveServiceCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero takes to the hills: a drifter gathers outlaws where they stand, a captain turns their band outlaw.</summary>
    public void TurnOutlaw()
    {
        if (HeroMode)
        {
            _simulation.Submit(new TurnOutlawCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero asks for someone's hand where the two stand, with a gift of silver paid only on a yes.</summary>
    public void ProposeAsHero(int spouseId, int gift)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HeroProposeCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, SpouseId = spouseId, Gift = gift });
        }
    }

    /// <summary>The hero asks a drifter standing with them to ride along as a companion.</summary>
    public void HireCompanion(int characterId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HireCompanionCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = characterId });
        }
    }

    /// <summary>A lone hero rides to a neighbouring region, or turns back when it is the one they stand in.</summary>
    public void Travel(int region, bool cliffPath = false, bool abandonTraining = false,
        ReliefEscortDeparture? reliefEscort = null, BanditHuntOffer? banditHunt = null, bool marketGuide = false,
        int markedCrossing = -1)
    {
        if (HeroMode)
        {
            if (_newsLeg is { Army: -1 }) ForgetNewsLeg();
            ForgetMarketLeg();
            _simulation.Submit(new TravelCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                Region = region, CliffPath = cliffPath, AbandonTraining = abandonTraining, ReliefEscort = reliefEscort, BanditHunt = banditHunt,
                MarketGuide = marketGuide, MarkedCrossing = markedCrossing,
            });
        }
    }

    /// <summary>The hero takes the next step at a site: visits, enters, presses on a room, or with <paramref name="press"/> false walks out of the delve.</summary>
    public void ExploreSite(int site, bool press = true, bool survey = false, bool detour = false)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ExploreSiteCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Site = site, Press = press, Survey = survey, Detour = detour });
        }
    }

    /// <summary>The hero combs the region they stand in for hidden places.</summary>
    public void SearchRegion()
    {
        if (HeroMode)
        {
            _simulation.Submit(new SearchRegionCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero reads, or buys, a book at the shelves of a town house.</summary>
    public void BrowseBooks(ContentId structure)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BrowseBooksCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Structure = structure });
        }
    }

    /// <summary>The hero hires a local guide.</summary>
    public void HireGuide()
    {
        if (HeroMode)
        {
            _simulation.Submit(new HireGuideCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero buys a chart from the town's map-seller.</summary>
    public void BuyChart(ContentId chart)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BuyChartCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Chart = chart });
        }
    }

    /// <summary>The hero sets (or with <see cref="MapMark.None"/> clears) a mark on a region of their map.</summary>
    public void MarkMap(int region, MapMark mark, string? note = null)
    {
        if (HeroMode)
        {
            _simulation.Submit(new MarkMapCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Region = region, Mark = mark, Note = note });
        }
    }

    /// <summary>The hero's map of the world, or null outside the hero's road.</summary>
    public Explorer? Explorer => HeroMode ? World.ExplorerOf(HeroId) : null;

    /// <summary>The hero swears an oath aloud.</summary>
    public void SwearOath(ContentId oath)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SwearOathCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Oath = oath });
        }
    }

    /// <summary>The hero plays the day's card player at the tavern where they stand, with a tactic.</summary>
    public void PlayCards(CardTactic tactic, bool stakePiece = false)
    {
        if (HeroMode)
        {
            _simulation.Submit(new PlayCardsCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Tactic = tactic, StakePiece = stakePiece });
        }
    }

    /// <summary>The hero buys the best horse they can afford at the fair where they stand.</summary>
    public void BuyHorse(bool mare)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BuyHorseCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Mare = mare });
        }
    }

    /// <summary>The hero stakes silver on a runner of the next race at the seat where they stand.</summary>
    public void BetOnRace(int runner, int stake)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BetOnRaceCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Runner = runner, Stake = stake });
        }
    }

    /// <summary>The hero challenges the master of training hall <paramref name="dojo"/> where they stand.</summary>
    public void ChallengeHall(int dojo)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ChallengeHallCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Dojo = dojo });
        }
    }

    /// <summary>The hero recites on theme <paramref name="poem"/> at the poetry gathering of the court where they stand.</summary>
    public void ComposePoem(int poem)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ComposePoemCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Poem = poem });
        }
    }

    /// <summary>The hero holds camp game <paramref name="game"/> for the army they lead.</summary>
    public void DoKindness(int kindness)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DoKindnessCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Kindness = kindness });
        }
    }

    public void CallVolunteers()
    {
        if (HeroMode)
        {
            _simulation.Submit(new CallVolunteersCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    internal bool MournField(int region, int rite, bool ownArmyOnly)
    {
        if (Hero is not { } hero || World.LocationOf(hero) != region || AwaitingBattle is not null || AutoResolvingBattle is not null
            || World.RiteObstacle(hero, rite) is not null || ownArmyOnly && !World.CanHonorOwnArmy(hero))
        {
            return false;
        }

        _simulation.Submit(new MournFieldCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, ExpectedRegion = region,
            Rite = rite, OwnArmyOnly = ownArmyOnly,
        });
        if (Time.PlayerPaused)
            StepOnce();

        return true;
    }

    public void HonorMemorial(int site, bool prayer = false, bool tend = false)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HonorMemorialCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                Site = site, Prayer = prayer, Tend = tend,
            });
            if (Time.PlayerPaused)
            {
                StepOnce();
            }
        }
    }

    internal bool CanShareArmySpoils(Army army) =>
        AwaitingBattle is null && AutoResolvingBattle is null && _campWait is null
        && Hero is { } hero && army.General == hero.Id && PendingArmyManeuver(army.Id) is null
        && World.RevelsFor(army).Any(custom => World.ShareSpoilsObstacle(hero, custom) is null);

    internal string OrderSpoilsShare(SpoilsShareQuote quote)
    {
        string changed = Loc.T("전리품을 나눌 조건이 달라졌습니다.");
        if (Hero is not { } hero || World.ArmyById(quote.Pool.Army) is not { } army || !CanShareArmySpoils(army)
            || World.QuoteSpoilsShare(hero, quote.Revel) != quote)
        {
            return changed;
        }

        _simulation.Submit(new ShareSpoilsCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Revel = quote.Revel, Expected = quote,
        });
        string ordered = Loc.T("전리품을 나누라고 지시했습니다.");
        if (!Time.PlayerPaused)
            return ordered;

        bool shared = false;
        void Observe(CampaignEvent e)
        {
            if (e.Kind == CampaignEventKind.SpoilsShared && e.ArmyA == army.Id && e.Value == quote.Revel)
                shared = true;
        }

        EventSeen += Observe;
        try
        {
            if (!StepOnce())
                return ordered;

            return shared ? Loc.F("전리품 분배 완료. 장수 몫 은 {0}, 병사 몫 은 {1}", quote.Kept, quote.SoldiersShare) : changed;
        }
        finally
        {
            EventSeen -= Observe;
        }
    }

    public void Proclaim(int proclamation)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ProclaimCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Proclamation = proclamation });
        }
    }

    public void HoldCampGame(int game)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HoldCampGameCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Game = game });
        }
    }

    /// <summary>The hero buys a fighting cock of line <paramref name="fowl"/> (-1 for the best they can afford) at the town's cockpit.</summary>
    public void BuyRooster(int fowl = -1)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BuyRoosterCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Fowl = fowl });
        }
    }

    /// <summary>The hero pairs their birds <paramref name="a"/> and <paramref name="b"/> for a chick.</summary>
    public void BreedRoosters(int a, int b)
    {
        if (HeroMode)
        {
            _simulation.Submit(new BreedRoostersCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, A = a, B = b });
        }
    }

    /// <summary>The hero feeds their bird <paramref name="rooster"/>.</summary>
    public void FeedRooster(int rooster)
    {
        if (HeroMode)
        {
            _simulation.Submit(new FeedRoosterCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Rooster = rooster });
        }
    }

    /// <summary>The hero challenges the town's wrestling champion on market day.</summary>
    public void Wrestle()
    {
        if (HeroMode)
        {
            _simulation.Submit(new WrestleCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    public void FightRooster(int rooster, int stake)
    {
        if (HeroMode)
        {
            _simulation.Submit(new FightRoosterCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Rooster = rooster, Stake = stake });
        }
    }

    /// <summary>The hero buys a treasure-map piece from the town's peddler.</summary>
    public void BuyMapPiece()
    {
        if (HeroMode)
        {
            _simulation.Submit(new BuyMapPieceCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero digs for treasure <paramref name="treasure"/> where they stand.</summary>
    public void DigTreasure(int treasure)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DigTreasureCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Treasure = treasure });
        }
    }

    /// <summary>The hero enrols at training hall <paramref name="dojo"/> in the town where they stand.</summary>
    public void TrainAtDojo(int dojo)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TrainAtDojoCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Dojo = dojo });
        }
    }

    /// <summary>The hero pays the teller where they stand for a fortune.</summary>
    public void AskFortune()
    {
        if (HeroMode)
        {
            _simulation.Submit(new AskFortuneCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero pairs their best stallion and mare.</summary>
    public void BreedHorses()
    {
        if (HeroMode)
        {
            _simulation.Submit(new BreedHorsesCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero answers the story a companion told them: help with it, or turn away.</summary>
    public void AnswerStory(bool help)
    {
        if (HeroMode)
        {
            _simulation.Submit(new AnswerStoryCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Help = help });
        }
    }

    /// <summary>The hero (or the court, for its ruler) pays to have a legend of this kind told about them.</summary>
    public void TellLegend(ContentId legend)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TellLegendCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Legend = legend });
        }
        else if (PlayerFaction >= 0)
        {
            _simulation.Submit(new TellLegendCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Legend = legend });
        }
    }

    /// <summary>Who the viewer's legends are about: the hero, or the played court's ruler; null for none.</summary>
    public Character? LegendPatron => HeroMode ? Hero : PlayerFaction >= 0 ? World.CharacterById(World.Factions[PlayerFaction].Ruler) : null;

    /// <summary>The silver that would pay for the viewer's legend: the hero's purse or the court's treasury.</summary>
    public int LegendPurse => HeroMode ? Hero?.Silver ?? 0 : PlayerFaction >= 0 ? World.Factions[PlayerFaction].Silver : 0;

    /// <summary>The hero hunts the beast in the region where they stand.</summary>
    public void HuntMonster(int? target = null, bool bait = false)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HuntMonsterCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                Target = target, Bait = bait,
            });
        }
    }

    /// <summary>The hero sends one of their companions away.</summary>
    public void SwearKinship(int characterId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SwearKinshipCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = characterId });
        }
    }

    /// <summary>The hero sets the plan of their days: morning, afternoon and evening, carried out until changed.</summary>
    public void SetAgenda(IReadOnlyList<AgendaSlot> slots)
    {
        SetDelegation(Delegation & ~CampaignDelegation.Routine);
        SubmitAgenda(slots);
    }

    private void SubmitAgenda(IReadOnlyList<AgendaSlot> slots)
    {
        if (HeroMode)
        {
            PlannedAgenda = slots.ToArray();
            _simulation.Submit(new SetAgendaCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Slots = PlannedAgenda });
        }
    }

    /// <summary>Does one part of the day at once, from the door it belongs to (출사 at the office, rest at the inn).</summary>
    public void ActNow(AgendaSlot slot)
    {
        if (HeroMode)
        {
            _simulation.Submit(new ActNowCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Slot = slot });
        }
    }

    /// <summary>출전: the hero takes command of one of their court's armies standing in town.</summary>
    public void TakeField(int armyId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TakeFieldCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, ArmyId = armyId });
        }
    }

    /// <summary>The hero hands back the army they lead and stays in town.</summary>
    public void StandDown()
    {
        if (HeroMode)
        {
            _simulation.Submit(new StandDownCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>Whether the map stops at the start of every month for the hero's screen (장수제); on unless the player turned it off.</summary>
    public bool MonthTurns => (AutoPause & AutoPauseKind.Month) != 0;

    /// <summary>"1년 초봄" for the month that holds the tick: the calendar's year and the early, middle or late part of the season.</summary>
    public string MonthName(int tick)
    {
        // The year of the age of strife, as the time bar and the saga tell it.
        Hanul.Shared.Time.WorldDate date = Hanul.Shared.Time.WorldDate.Of(World, tick);
        return $"{TimeText.YearName(date)} {TimeText.MonthName(date)}";
    }

    /// <summary>The slots last sent with <see cref="SetAgenda"/>, which the world takes on its next tick; null before any.</summary>
    public AgendaSlot[]? PlannedAgenda { get; private set; }

    /// <summary>The hero lies down for some hours where they stand: in their room, at home, or rough.</summary>
    public void Sleep(int hours)
    {
        if (HeroMode)
        {
            _simulation.Submit(new SleepCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Hours = hours });
        }
    }

    /// <summary>The hero pays the inn where they stand for some nights.</summary>
    public void Lodge(int nights)
    {
        if (HeroMode)
        {
            _simulation.Submit(new LodgeCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Nights = nights });
        }
    }

    /// <summary>When the played hero dies, the player's story passes to the heir the world named, or ends with them.</summary>
    private void FollowTheLine(CampaignEvent e)
    {
        if (!HeroMode)
        {
            return;
        }

        if (e.Kind is CampaignEventKind.HeirSucceeded or CampaignEventKind.HeroRetired && e.CharacterB == HeroId)
        {
            HeroId = e.CharacterA;
            _companyPay.Clear();
            LastHostStop = null;
            BowlRound = null;
            InnLunch = null;
            ShiftWalk = null;
            SharedBreaks = [];
            _rallyCrews.Clear();
            RoadFooting = null;
            SearchLeg = null;
            _searchWatch = null;
            ForgetMarketLeg();
            LastRiceHandoff = null;
            _delegatedRoutineMonth = -1;
            SetDelegation(Delegation & ~CampaignDelegation.Government);
            StewardId = -1;
            LatestStewardReport = null;
            PreferredFieldAdvisor = -1;
            _rumourNotes.Clear();
            RumourVisit = null;
            _bands = new BandsAi(HeroId);
            PlannedAgenda = null;
            RoadPlan = null;
            StopTideWait();
            StopSeasonalRoadWait();
            StopBanditDusk();
            StopRoadWakeWait();
            StopTrainingWait();
            StopPracticeWait();
            if (!Autoplay)
            {
                Time.Pause();
            }
        }
        else if (e.Kind == CampaignEventKind.HeroLineEnded && e.CharacterA == HeroId)
        {
            LineEnded = true;
        }
    }

    internal (LineageEntry Entry, int Previous)? RecentHandover(Character hero)
    {
        IReadOnlyList<LineageEntry> line = World.Lineage;
        for (int i = line.Count - 1; i >= 0; i--)
        {
            LineageEntry entry = line[i];
            if (entry.Hero != hero.Id || entry.ToDay >= 0)
            {
                continue;
            }
            if (entry.Generation <= 1 || World.Day - entry.FromDay > 3)
            {
                return null;
            }

            for (int j = i - 1; j >= 0; j--)
            {
                LineageEntry previous = line[j];
                if (previous.Line == entry.Line && previous.Generation == entry.Generation - 1)
                {
                    return (entry, previous.Hero);
                }
            }
            return null;
        }
        return null;
    }

    /// <summary>The hero names a kinsman or companion to take up their story after them.</summary>
    public void NameSuccessor(int characterId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new NameSuccessorCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = characterId });
        }
    }

    /// <summary>The hero takes a companion as their disciple.</summary>
    public void TakeDisciple(int characterId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TakeDiscipleCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = characterId });
        }
    }

    /// <summary>The hero spends a day teaching the disciples at their side.</summary>
    public void Teach()
    {
        if (HeroMode)
        {
            _simulation.Submit(new TeachCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero steps back and hands the story to their heir.</summary>
    public void Retire(RetirementQuote? review = null)
    {
        if (HeroMode)
        {
            _simulation.Submit(new RetireCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
                ReliefMissionId = review is { TransfersRelief: true } quote ? quote.Mission : -1,
                SuccessorId = review?.Successor ?? -1, Expected = review,
            });
        }
    }

    /// <summary>The hero drills the band they captain for a day.</summary>
    public void Drill()
    {
        if (HeroMode)
        {
            _simulation.Submit(new DrillCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero buys a house in the town they stand in.</summary>
    public void BuyHome()
    {
        if (HeroMode)
        {
            _simulation.Submit(new BuyHomeCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    /// <summary>The hero buys meals of road food for the saddlebag.</summary>
    public void Pack(int meals)
    {
        if (HeroMode)
        {
            _simulation.Submit(new PackCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Meals = meals });
        }
    }

    /// <summary>The hero sits down to a proper meal.</summary>
    public void Dine()
    {
        if (HeroMode)
        {
            _simulation.Submit(new DineCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    public void DismissCompanion(int characterId)
    {
        if (HeroMode)
        {
            _simulation.Submit(new DismissCompanionCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = characterId });
        }
    }

    /// <summary>The event of the road waiting on the hero's answer, if any.</summary>
    public PendingCourtEvent? HeroPendingEvent()
    {
        if (!HeroMode)
        {
            return null;
        }

        foreach (PendingCourtEvent pending in World.PendingCourtEvents)
        {
            if (pending.Subject == HeroId)
            {
                return pending;
            }
        }

        return null;
    }

    /// <summary>The person takes an open errand of the court they act for; the hero for themselves, a court for its own general.</summary>
    public void TakeMission(int characterId, int missionId)
    {
        _simulation.Submit(new TakeMissionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, MissionId = missionId });
    }

    public void AbandonMission(int characterId, int missionId)
    {
        _simulation.Submit(new AbandonMissionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, MissionId = missionId });
    }

    /// <summary>The person the player plots as: their hero, or the ruler of their court.</summary>
    public Character? Schemer => HeroMode ? Hero : World.RulerOf(PlayerFaction);

    public void StartScheme(int ownerId, SchemeKind kind, int target, int region = -1) =>
        _simulation.Submit(new StartSchemeCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, OwnerId = ownerId, Kind = kind, Target = target, Region = region });

    public void AbandonScheme(int schemeId) =>
        _simulation.Submit(new AbandonSchemeCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, SchemeId = schemeId });

    public void AppointSpymaster(int characterId) =>
        _simulation.Submit(new AppointSpymasterCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId });

    public void UseHook(int holderId, int targetId, HookDemand demand) =>
        _simulation.Submit(new UseHookCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, HolderId = holderId, TargetId = targetId, Demand = demand });

    public void ExposeSecret(int holderId, int secretId) =>
        _simulation.Submit(new ExposeSecretCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, HolderId = holderId, SecretId = secretId });

    public void PressClaim(int region) =>
        _simulation.Submit(new PressClaimCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });

    public void AnswerFaction(int courtFactionId, bool accept) =>
        _simulation.Submit(new AnswerFactionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CourtFactionId = courtFactionId, Accept = accept });

    public void UnlockLegacy(int houseId, LegacyTrack track) =>
        _simulation.Submit(new UnlockLegacyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, HouseId = houseId, Track = track });

    public void ChooseCourtEvent(int eventId, int option, int mediator = -1) =>
        _simulation.Submit(new ChooseCourtEventCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, EventId = eventId, Option = option, Mediator = mediator,
        });

    /// <summary>A court event's text with the people's names filled in.</summary>
    public string CourtEventText(PendingCourtEvent pending)
    {
        CourtEventDef def = Content.GetCourtEvent(pending.EventId);
        if (def.Other == "house_feud" && World.HouseReconciliationSupport(pending) is { Inherited: true } inherited)
            return Loc.F("집안에 전해진 이야기를 꺼냈다. {0} 앞에서 어디까지 말했는지 두 사람 모두 알고 있었다.",
                PersonName(inherited.Mediator));
        if (def.Other == "house_feud" && World.CharacterById(pending.Subject) is { } subject
            && World.HouseConnectionForMeeting(pending.Id) is { } tie
            && World.RecentHouseMediation(subject, tie, pending.Other) is { } memory)
            return Loc.F("지난번 {0} 앞에서 나눈 이야기부터 다시 꺼냈다. 그날 들은 상대의 말이 아직 귀에 남아 있다.",
                PersonName(memory.Value));
        return EventWords(def.Text.Local(), pending);
    }

    internal bool ServeKitchen(FieldKitchenOffer offer, FieldKitchenChoice choice)
    {
        if (!HeroMode || Time.Running || AwaitingBattle is not null || FightingElsewhere
            || World.FieldKitchenFor(HeroId) != offer)
            return false;

        int start = _fresh.Count;
        _simulation.Submit(new FieldKitchenCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Choice = choice,
        });
        return StepOnce() && _fresh.Skip(start).Any(e => e.Kind == CampaignEventKind.FieldKitchenSettled
            && e.CharacterA == offer.Commander && e.Value == (int)choice);
    }

    internal string PledgeVerdict(CampaignEvent e)
    {
        bool kept = e.Kind == CampaignEventKind.BattlePledgeKept;
        bool home = e.Value == (int)BattlePledge.Homecoming;
        string goal = home ? Loc.F("생환 {0}명", e.People) : Loc.T("승전");
        string verdict = kept ? Loc.F("{0} 약속 이행", goal) : Loc.F("{0} 약속 파기", goal);
        string stake = home ? Loc.T("지역 은혜")
            : World.CharacterById(e.CharacterA) is { } person && World.HouseOf(person) is not null ? Loc.T("가문 위신") : Loc.T("명성");
        string witness = e.CharacterB < 0 ? "" : "  " + Loc.F("{0} 호감 {1:+0;-0;0}", PersonName(e.CharacterB), e.WitnessRegard);
        return verdict + "  " + Loc.F("{0} {1:+0;-0;0}", stake, e.Amount) + witness;
    }

    /// <summary>Whether the chronicle keeps quiet about the event: other people's plots and choices are nobody's business.</summary>
    private bool Hidden(CampaignEvent e)
    {
        int me = Schemer?.Id ?? -1;
        return e.Kind switch
        {
            CampaignEventKind.SchemeStarted or CampaignEventKind.SchemeSucceeded or CampaignEventKind.SchemeFailed => e.CharacterA != me,
            CampaignEventKind.SecretUncovered => e.Faction != ViewFaction,
            CampaignEventKind.ArmyRationsBoughtWithSpoils => !Near(e.CharacterA) && !HereOrOurs(e.Region)
                && (HeroMode || e.Faction != ViewFaction),
            CampaignEventKind.SpoilsTaken or CampaignEventKind.NamedRoadGreeting or CampaignEventKind.MarketFoodBought or CampaignEventKind.MarketFoodDonated or CampaignEventKind.RoadFoodGiven or CampaignEventKind.RoadFoodRepaid or CampaignEventKind.RoadFoodWarningShared or CampaignEventKind.RoadFoodDirectionsShared or CampaignEventKind.RoadDirectionsStoryShared
                or CampaignEventKind.FrontierReliefDispatched => !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.MarketHomewardDelayed or CampaignEventKind.MarketHomewardArrived or CampaignEventKind.MarketWelcomeAccepted => !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.KitchenVisitSetOut or CampaignEventKind.KitchenVisitWaiting or CampaignEventKind.KitchenVisitMissed
                or CampaignEventKind.KitchenWatchStarted or CampaignEventKind.KitchenWatchFinished => !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.BattleWoundBurden => World.ArmyById(e.ArmyA) is not { } army || !Commands(army),
            CampaignEventKind.CaptiveRoadAdvice => !HeroMode || e.CharacterB != HeroId,
            CampaignEventKind.MarketCargoPosted => !HeroMode || e.ReliefCargo is null || e.CharacterA != HeroId,
            CampaignEventKind.InnGuestWelcomed or CampaignEventKind.InnPartyLodged or CampaignEventKind.SponsoredReliefRecognized => true,
            CampaignEventKind.IndependentSchoolLessonHeld => true,
            CampaignEventKind.PilgrimSponsored or CampaignEventKind.PilgrimReferred or CampaignEventKind.PilgrimThanked =>
                !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.SiblingLessonReunionOnRoad => !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.ChildhoodDiscussed when KnowsSiblingHousehold(e) => false,
            CampaignEventKind.ChildhoodWitnessed or CampaignEventKind.ChildhoodDiscussed or CampaignEventKind.ChildhoodApplied
                or CampaignEventKind.SiblingLessonReunion or CampaignEventKind.SiblingRoadDirections =>
                !Near(e.CharacterA) && !Near(e.CharacterB) && !(RulesCourt && e.Faction >= 0 && e.Faction == ViewFaction),
            CampaignEventKind.MissionPosted when e.CharacterA >= 0 => !Near(e.CharacterA) && !(RulesCourt && e.Faction == ViewFaction),
            CampaignEventKind.CourtEventFired or CampaignEventKind.CourtEventChosen or CampaignEventKind.CourtEventOutcome or CampaignEventKind.CommissionBegun => e.CharacterA != me,
            CampaignEventKind.SchemeExposed => e.CharacterA != me && e.CharacterB != me && e.Faction != ViewFaction,
            CampaignEventKind.SiteFound or CampaignEventKind.SiteRumoured or CampaignEventKind.SiteVisited or CampaignEventKind.DelveStep
                or CampaignEventKind.SiteCleared or CampaignEventKind.Landfall or CampaignEventKind.FeatEarned or CampaignEventKind.ChartStudied
                or CampaignEventKind.GuideHired or CampaignEventKind.Searched => !HeroMode || e.CharacterA != HeroId,
            // People's own lives: what they set out to do is for the book (I), what touches us or where we stand is news.
            CampaignEventKind.AimTaken or CampaignEventKind.AimAbandoned => true,
            CampaignEventKind.WildDanger or CampaignEventKind.WildDangerWarded or CampaignEventKind.WildHunted or CampaignEventKind.WildHuntFailed
                or CampaignEventKind.WildGathered or CampaignEventKind.WildSpiritSpared or CampaignEventKind.WildSpiritFled
                or CampaignEventKind.CatchSold or CampaignEventKind.PasserMet or CampaignEventKind.PasserNews or CampaignEventKind.EscortPaid
                or CampaignEventKind.BanditsBarred or CampaignEventKind.BanditsPaid or CampaignEventKind.BanditsBroken
                or CampaignEventKind.BanditsBeatHero or CampaignEventKind.BanditsSlipped
                or CampaignEventKind.TurnedBackFromBandits
                or CampaignEventKind.TurnedBackOnBanditReport => !HeroMode || e.CharacterA != HeroId,
            CampaignEventKind.BanditsCamped or CampaignEventKind.BanditsGone or CampaignEventKind.HighwayLaid or CampaignEventKind.HighwayLost =>
                !HereOrOurs(e.Region) && !(e.Value >= 0 && e.Value < World.Ways.Count && HereOrOurs(World.Ways[e.Value].B)),
            CampaignEventKind.Arrived => !Near(e.CharacterA),
            CampaignEventKind.SoulsMet or CampaignEventKind.WandererAppeared => !Near(e.CharacterA) && !Near(e.CharacterB) && !HereOrOurs(e.Region),
            CampaignEventKind.OfficerJoined or CampaignEventKind.OfficerLeft => !Near(e.CharacterA) && !Near(e.CharacterB) && (ViewFaction < 0 || e.Faction != ViewFaction),
            CampaignEventKind.AimFulfilled or CampaignEventKind.SoughtService or CampaignEventKind.Duelled =>
                !Near(e.CharacterA) && !Near(e.CharacterB) && !HereOrOurs(e.Region) && (ViewFaction < 0 || e.Faction != ViewFaction),
            CampaignEventKind.MonthBegan => !HeroMode || e.CharacterA != HeroId,
            // Legends: our own and those that take our towns are news; a far court's tale reaching a far town is not.
            CampaignEventKind.LegendTold or CampaignEventKind.LegendComplete => !Mine(e.CharacterA) && !HereOrOurs(e.Region) && e.Faction != ViewFaction,
            CampaignEventKind.LegendDisplaced => !Mine(e.CharacterA) && !Mine(e.CharacterB),
            CampaignEventKind.EncounterOpened => true,
            CampaignEventKind.AspirationTaken or CampaignEventKind.AspirationRose
                or CampaignEventKind.AspirationFulfilled or CampaignEventKind.AspirationForsaken => AspirationHidden(e),
            _ => HiddenStratagem(e),
        };
    }

    /// <summary>The viewer's legends' subject: the hero, or the played court's ruler.</summary>
    private bool Mine(int characterId) => characterId >= 0 && characterId == LegendPatron?.Id;

    /// <summary>The hero, or someone riding in the hero's company.</summary>
    private bool Near(int characterId) =>
        characterId >= 0 && HeroMode && HeroId >= 0 && (characterId == HeroId || World.CharacterById(characterId)?.Follows == HeroId);

    /// <summary>The region the hero stands in, or one of the played court's own.</summary>
    private bool HereOrOurs(int region)
    {
        if (region < 0)
        {
            return false;
        }

        if (HeroMode)
        {
            return Hero is { } hero && World.LocationOf(hero) == region;
        }

        return ViewFaction >= 0 && World.Regions[region].Owner == ViewFaction;
    }

    private string SchemeLine(CampaignEvent e) => (SchemeKind)e.Value switch
    {
        SchemeKind.Network => Loc.F("{0} 궁정에 {1}", FactionName(e.Amount), IntrigueText.Scheme(SchemeKind.Network)),
        SchemeKind.Fabricate => Loc.F("{0}에 대한 {1}", RegionName(e.Amount), IntrigueText.Scheme(SchemeKind.Fabricate)),
        var kind => $"{PersonName(e.CharacterB)} {IntrigueText.Scheme(kind)}",
    };

    /// <summary>The court grants one of its regions in fief.</summary>
    /// <summary>The army one commands standing in the region (the hero's own, or any of the played court's), or null.</summary>
    public Army? MyArmyAt(int region)
    {
        foreach (Army army in World.Armies)
        {
            if (!army.IsAlive || army.Militia || army.Free || World.RegionOf(army) != region)
            {
                continue;
            }

            if (HeroMode ? army.General == HeroId && HeroId >= 0 : army.Faction == PlayerFaction)
            {
                return army;
            }
        }

        return null;
    }

    /// <summary>Calls a court member to ride beside the army's general as an officer, or sends one home.</summary>
    public void CallOfficer(int armyId, int characterId, bool dismiss)
    {
        _simulation.Submit(new CallOfficerCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, CharacterId = characterId, Dismiss = dismiss });
    }

    public void GrantFief(int characterId, int region)
    {
        _simulation.Submit(new GrantFiefCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, Region = region });
    }

    /// <summary>What an errand is about, in a few words: the region, or the outlaws and where they were last seen.</summary>
    public string MissionTarget(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Kind == MissionKind.Introduce)
        {
            return $"{PersonName(mission.TargetCharacter)} → {RegionName(World.CapitalOf(mission.Faction))}";
        }

        if (mission.Kind == MissionKind.DeliverRelief)
        {
            HardshipDef? def = World.ReliefDefinitionOf(mission);
            string place = RegionName(mission.Region);
            return def?.Delivery?.Cargo is { } cargo ? $"{place}, {def.Names.Local()}, {cargo.Local()}"
                : def is not null ? Loc.F("{0}, {1}", place, def.Names.Local()) : place;
        }

        if (mission.Kind == MissionKind.Escort)
        {
            return Loc.F("{0} ({1}명 이상)", RegionName(mission.Region), mission.Needs);
        }

        if (mission.Kind != MissionKind.HuntOutlaws)
        {
            return RegionName(mission.Region);
        }

        Army? band = World.ArmyById(mission.TargetArmy);
        int at = band is { IsAlive: true, Node: >= 0 } ? band.Node : mission.Region;
        string who = band is { General: >= 0 } ? Loc.F("{0} 패거리", PersonName(band.General)) : Loc.T("도적");
        return Loc.F("{0} 근처 {1} {2}명", RegionName(at), who, band?.Strength ?? 0);
    }

    /// <summary>What the court asks in a quest's own words, with the court, the destination and the person filled in; null for a court's own errand.</summary>
    public string? QuestText(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        QuestDef? def = World.QuestOf(mission);
        if (def is null)
        {
            return null;
        }

        int region = mission.Kind == MissionKind.Introduce ? World.CapitalOf(mission.Faction) : mission.Region;
        return def.Text.Local().Replace("{court}", FactionName(mission.Faction)).Replace("{region}", RegionName(region)).Replace("{target}", PersonName(mission.TargetCharacter));
    }

    /// <summary>The title a rank carries at a court, in the court's own culture; "무품" for none.</summary>
    public string RankTitle(int faction, int rank)
    {
        if (rank <= 0)
        {
            return PeopleText.RankTitle(0);
        }

        if (faction >= 0 && faction < World.Factions.Count && Content.TryGetCulture(World.Factions[faction].Culture, out Culture? culture)
            && culture?.Ranks is { } ranks && rank - 1 < ranks.Count)
        {
            return ranks[rank - 1].Local();
        }

        return PeopleText.RankTitle(rank);
    }

    public string RankTitle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return RankTitle(person.Faction, person.Rank);
    }

    /// <summary>An ambition's name, or "?" for an index the content no longer has.</summary>
    public string AmbitionName(int ambition) => ambition >= 0 && ambition < World.AmbitionDefs.Count ? World.AmbitionDefs[ambition].Names.Local() : "?";

    /// <summary>A ruler's vow as the world hears it, with the ruler and the rival court named.</summary>
    public string AmbitionVowText(int faction, int ruler, int ambition, int target) =>
        ambition >= 0 && ambition < World.AmbitionDefs.Count
            ? SoulText.Fill(World.AmbitionDefs[ambition].Vow.Local(), key => key switch { "ruler" => PersonName(ruler), "target" => FactionName(target), _ => null })
            : "?";

    /// <summary>The court's ruler's vow in force with how far it has come, or an empty string.</summary>
    public string AmbitionLine(int faction)
    {
        if (World.AmbitionOf(faction) is not { } vow)
        {
            return string.Empty;
        }

        (int done, int goal) = World.AmbitionProgress(faction);
        int daysLeft = Math.Max(0, vow.Day + World.AmbitionDefs[vow.Ambition].Days - World.Day);
        return Loc.F("뜻: {0} ({1}/{2}, {3}일 남음)", AmbitionName(vow.Ambition), Math.Min(done, goal), goal, daysLeft);
    }

    /// <summary>A lifestyle's name, or "?" for an index the content no longer has.</summary>
    public string LifestyleName(int lifestyle) => lifestyle >= 0 && lifestyle < World.LifestyleDefs.Count ? World.LifestyleDefs[lifestyle].Names.Local() : "?";

    /// <summary>A perk's name, or "?".</summary>
    public string PerkName(int lifestyle, int perk) =>
        lifestyle >= 0 && lifestyle < World.LifestyleDefs.Count && perk >= 0 && perk < World.LifestyleDefs[lifestyle].Perks.Count
            ? World.LifestyleDefs[lifestyle].Perks[perk].Names.Local() : "?";

    /// <summary>Whether the player chooses for this person: their own hero, or the ruler of the court they play.</summary>
    public bool SpeaksFor(Character person) =>
        person.Id == HeroId || (person.Post == CharacterPost.Ruler && person.Faction >= 0 && person.Faction == PlayerId);

    /// <summary>Turns the player's hero or ruler to another lifestyle; perks already won are kept.</summary>
    public void ChooseLifestyle(Character person, int lifestyle)
    {
        int player = person.Id == HeroId ? CampaignWorld.HeroPlayerId(HeroId) : PlayerId;
        _simulation.Submit(new ChooseLifestyleCommand { Tick = World.Tick, PlayerId = player, Sequence = _sequence++, CharacterId = person.Id, Lifestyle = lifestyle });
    }

    public string FactionName(int faction) => faction >= 0 && faction < World.Factions.Count ? World.Factions[faction].Names.Local() : Loc.T("무주");

    /// <summary>A culture's Korean name, or its id when the content does not know it.</summary>
    public string CultureName(ContentId culture) => Content.TryGetCulture(culture, out Culture? found) && found is not null ? found.Names.Local() : culture.ToString();

    internal bool RecruitPending(int person) => _simulation.Commands.Count > 0 &&
        _simulation.Commands.Snapshot().Any(command => command is RecruitCharacterCommand order &&
            order.CharacterId == person && order.PlayerId == PlayerId && order.Tick == World.Tick);

    /// <summary>Sends envoys to a drifter; the world answers with a CharacterRecruited or CharacterRefused event.</summary>
    public void Recruit(int characterId)
    {
        if (RecruitPending(characterId)) return;
        _simulation.Submit(new RecruitCharacterCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId });
    }

    /// <summary>Makes someone a general of an army, a governor of a region, or a plain courtier again.</summary>
    public void Appoint(int characterId, CharacterPost post, int target)
    {
        _simulation.Submit(new AppointCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, Post = post, Target = target });
    }

    public void Propose(int characterId, int spouseId)
    {
        _simulation.Submit(new ProposeMarriageCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, SpouseId = spouseId });
    }

    /// <summary>The ruler names one of their blood or house heir to the seat.</summary>
    public void NameHeir(int characterId)
    {
        _simulation.Submit(new NameHeirCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId });
    }

    /// <summary>The ruler hands one of their own items to a grown person of the court.</summary>
    public void GiveItem(int itemId, int characterId)
    {
        _simulation.Submit(new GiveItemCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ItemId = itemId, CharacterId = characterId });
    }

    /// <summary>The holder wears or puts away one of their items.</summary>
    public void EquipItem(int itemId, bool equip)
    {
        _simulation.Submit(new EquipItemCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ItemId = itemId, Equip = equip });
    }

    /// <summary>The court acts toward another faction: war, an offer of peace or alliance, a broken pact or a gift.</summary>
    public void Diplomacy(int target, DiplomaticAction action, int silver = 0)
    {
        _simulation.Submit(new DiplomacyCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Target = target, Action = action, Silver = silver });
    }

    public void AnswerOffer(int offerId, bool accept)
    {
        _simulation.Submit(new AnswerOfferCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, OfferId = offerId, Accept = accept });
    }

    public string ItemName(int itemId) => World.ItemById(itemId) is { } item ? World.ItemDefOf(item).Names.Local() : Loc.T("물건");

    /// <summary>A campaign day as a date: 3년 봄 12일, or so many years before the world began.</summary>
    public string DayText(int day)
    {
        int perYear = Math.Max(1, World.DaysPerYear);
        if (day < 0)
        {
            return Loc.F("{0}년 전", (-day + perYear - 1) / perYear);
        }

        (Season? season, int inSeason) = World.SeasonOf(day);
        int year = day / perYear + 1;
        return season is null ? Loc.F("{0}년 {1}일", year, day % perYear + 1) : Loc.F("{0}년 {1} {2}일", year, season.Names.Local(), inSeason + 1);
    }

    /// <summary>The name of an aim by its index in the campaign's list.</summary>
    public string AimName(int index) => index >= 0 && index < World.AimList.Count ? World.AimList[index].Names.Local() : Loc.T("뜻");

    /// <summary>One line of a chronicle in Korean.</summary>
    public string DescribeDeed(Deed deed) => deed.Kind switch
    {
        DeedKind.Victory => Loc.F("{0}에서 이겼다", RegionName(deed.Subject)),
        DeedKind.Defeat => Loc.F("{0}에서 졌다", RegionName(deed.Subject)),
        DeedKind.Captured => Loc.F("{0}에 사로잡혔다", FactionName(deed.Subject)),
        DeedKind.Freed => Loc.F("{0} 풀어 주었다", PeopleText.Subject(FactionName(deed.Subject))),
        DeedKind.Escaped => Loc.F("{0}에서 빠져나왔다", RegionName(deed.Subject)),
        DeedKind.Married => Loc.F("{0} 혼인했다", PeopleText.With(PersonName(deed.Subject))),
        DeedKind.Child => Loc.F("{0} 태어났다", PeopleText.Subject(PersonName(deed.Subject))),
        DeedKind.Crowned => Loc.F("{0}의 군주가 되었다", FactionName(deed.Subject)),
        DeedKind.CrownedAfterRegency => Loc.T("성년이 되어 섭정을 마치고 왕위에 올랐다"),
        DeedKind.NamedHeir => Loc.F("{0}의 후계가 되었다", PersonName(deed.Subject)),
        DeedKind.Recruited => Loc.F("{0} 섬기기 시작했다", PeopleText.Object(FactionName(deed.Subject))),
        DeedKind.Left => Loc.F("{0} 떠났다", PeopleText.Object(FactionName(deed.Subject))),
        DeedKind.Appointed => Loc.F("{0} 맡았다", PeopleText.Object(ArmyName(deed.Subject))),
        DeedKind.TookRegion => Loc.F("{0} 손에 넣었다", PeopleText.Object(RegionName(deed.Subject))),
        DeedKind.GotItem => Loc.F("{0} 얻었다", PeopleText.Object(ItemName(deed.Subject))),
        DeedKind.ScatteredOutlaws => Loc.F("{0}에서 도적떼를 소탕했다", RegionName(deed.Subject)),
        DeedKind.RaisedBand => Loc.F("{0}에서 부대를 일으켰다", RegionName(deed.Subject)),
        DeedKind.TookContract => Loc.F("{0}의 의뢰를 받았다", FactionName(deed.Subject)),
        DeedKind.SworeService => Loc.F("{0} 섬기기로 맹세했다", PeopleText.Object(FactionName(deed.Subject))),
        DeedKind.DidMission => Loc.F("{0}에서 조정의 임무를 해냈다", RegionName(deed.Subject)),
        DeedKind.FailedMission => Loc.F("{0}의 임무를 그르쳤다", RegionName(deed.Subject)),
        DeedKind.RoseInRank => Loc.F("{0}품의 격에 올랐다", deed.Subject),
        DeedKind.GotFief => Loc.F("{0} 봉토로 받았다", PeopleText.Object(RegionName(deed.Subject))),
        DeedKind.LostFief => Loc.F("봉토 {0} 잃었다", PeopleText.Object(RegionName(deed.Subject))),
        DeedKind.InheritedFief => Loc.F("봉토 {0} 물려받았다", PeopleText.Object(RegionName(deed.Subject))),
        DeedKind.SchemeDone => Loc.T("꾸미던 일을 이루었다"),
        DeedKind.PlotExposed => Loc.T("음모가 드러났다"),
        DeedKind.BrokeDown => Loc.F("마음이 무너졌다({0})", IntrigueText.Afflictions((Affliction)deed.Subject)),
        DeedKind.Deposed => Loc.F("{0}의 옥좌에서 밀려났다", FactionName(deed.Subject)),
        DeedKind.WonClaim => Loc.F("명분대로 {0} 되찾았다", PeopleText.Object(RegionName(deed.Subject))),
        DeedKind.TookLegacy => Loc.F("가문에 {0} 유산을 세웠다", IntrigueText.Legacy((LegacyTrack)deed.Subject)),
        DeedKind.TurnedOutlaw => Loc.F("{0}에서 산으로 들어가 도적 두목이 되었다", RegionName(deed.Subject)),
        DeedKind.Pardoned => Loc.F("{0}의 사면을 받고 입조했다", FactionName(deed.Subject)),
        DeedKind.JoinedCompany => Loc.F("{0}의 길벗이 되었다", PersonName(deed.Subject)),
        DeedKind.PartedWays => Loc.F("{0}의 곁을 떠났다", PersonName(deed.Subject)),
        DeedKind.TookCompanion => Loc.F("{0} 길벗으로 맞았다", PeopleText.Object(PersonName(deed.Subject))),
        DeedKind.SworeKinship => Loc.F("{0}하고 의형제를 맺었다", PersonName(deed.Subject)),
        DeedKind.RoseFromCommons => Loc.F("{0} 장원의 백성에서 관직에 올랐다", RegionName(deed.Subject)),
        DeedKind.FulfilledAim => Loc.F("뜻을 이루었다: {0}", AimName(deed.Subject)),
        DeedKind.WonDuel => Loc.F("결투에서 {0} 꺾었다", PeopleText.Object(PersonName(deed.Subject))),
        DeedKind.LostDuel => Loc.F("결투에서 {0}에게 졌다", PersonName(deed.Subject)),
        DeedKind.TookUpStory => Loc.F("{0}의 뒤를 이어 이야기를 맡았다", PersonName(deed.Subject)),
        DeedKind.TookDisciple => Loc.F("{0}를 제자로 들였다", PersonName(deed.Subject)),
        _ => Loc.T("가문을 세웠다"),
    };

    public void Educate(int childId, Ability focus)
    {
        _simulation.Submit(new EducateCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = childId, Focus = focus });
    }

    public void DecidePrisoner(int characterId, PrisonerFate fate)
    {
        _simulation.Submit(new PrisonerCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, Fate = fate });
    }

    /// <summary>Korean name of a people by world index; a stranger's name for anything else.</summary>
    public string PeopleName(int people) => people >= 0 && people < World.PeopleCount ? World.FolkOf(people).Names.Local() : Loc.T("낯선 겨레");

    /// <summary>Hires the people's band into the army; the sim checks village, standing, silver and room.</summary>
    public void HireBand(int armyId, ContentId people, int band) =>
        _simulation.Submit(new HireBandCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, People = people, Band = band });

    /// <summary>Sends the army's mercenary block at that index home.</summary>
    public void DismissBand(int armyId, int squad) =>
        _simulation.Submit(new DismissBandCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Squad = squad });

    public string RegionName(int region) => region >= 0 ? World.RegionData(region).Names.Local() : Loc.T("들판");

    public string ArmyName(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null)
        {
            return Loc.F("{0}군", armyId);
        }

        return Loc.F("{0}({1}명)", ArmyLabel(armyId), army.Strength);
    }

    /// <summary>An army's name without its strength: a court's army or levy, an outlaw band, or a captain's band.</summary>
    public string ArmyLabel(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null)
        {
            return Loc.F("{0}군", armyId);
        }

        if (army.Outlaw)
        {
            return army.General >= 0 ? Loc.F("{0} 패거리", PersonName(army.General)) : Loc.T("도적떼");
        }

        if (army.Free)
        {
            string band = army.General >= 0 ? Loc.F("{0} 부대", PersonName(army.General)) : Loc.T("주인 없는 부대");
            return army.Employer >= 0 ? Loc.F("{0}[{1} 의뢰]", band, FactionName(army.Employer)) : band;
        }

        return army.Militia ? Loc.F("{0} 민병", FactionName(army.Faction)) : Loc.F("{0} {1}군", FactionName(army.Faction), army.Id + 1);
    }

    /// <summary>A person's full name in their culture's order, or "누군가" for a name the world no longer knows.</summary>
    public string PersonName(int characterId) => World.CharacterById(characterId)?.Shown() ?? Loc.T("누군가");

    /// <summary>What an heir took from the elder, from the inheritance flags of a StoryInherited event.</summary>
    public static string InheritanceText(int flags)
    {
        var parts = new List<string>();
        if ((flags & CampaignWorld.InheritedNemesis) != 0)
        {
            parts.Add(Loc.T("원한"));
        }

        if ((flags & CampaignWorld.InheritedOath) != 0)
        {
            parts.Add(Loc.T("복수의 서약"));
        }

        if ((flags & CampaignWorld.InheritedTalent) != 0)
        {
            parts.Add(Loc.T("재능"));
        }

        if ((flags & CampaignWorld.InheritedTemper) != 0)
        {
            parts.Add(Loc.T("기질"));
        }

        if ((flags & CampaignWorld.InheritedFame) != 0)
        {
            parts.Add(Loc.T("이름"));
        }

        if ((flags & CampaignWorld.InheritedRelief) != 0)
        {
            parts.Add(Loc.T("구호 약속"));
        }

        if ((flags & CampaignWorld.InheritedTravelNotes) != 0)
            parts.Add(Loc.T("여행 지도와 기록"));

        return parts.Count == 0 ? Loc.T("이야기만을") : PeopleText.Object(string.Join(", ", parts));
    }

    /// <summary>"봄 12일 07시" while the seasons turn, "12일 07시" when they do not.</summary>
    public string Clock(int tick)
    {
        (Season? season, int day) = World.SeasonAt(tick);
        string hour = Loc.F("{0:00}시", tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour);
        return season is null ? Loc.F("{0}일 {1}", tick / CampaignWorld.TicksPerDay + 1, hour) : Loc.F("{0} {1}일 {2}", season.Names.Local(), day + 1, hour);
    }

    private string MissionLine(CampaignEvent e) => (MissionKind)e.Value switch
    {
        MissionKind.HuntOutlaws => Loc.F("{0} 근처의 도적떼 토벌", RegionName(e.Region)),
        MissionKind.DriveOut => Loc.F("{0}의 침입자 축출", RegionName(e.Region)),
        MissionKind.Courier => Loc.F("{0}까지 심부름", RegionName(e.Region)),
        MissionKind.DeliverRelief => Loc.F("{0}에 구호 물자 전달", RegionName(e.Region)),
        MissionKind.Escort => Loc.F("{0}까지 호위", RegionName(e.Region)),
        MissionKind.Introduce => Loc.F("{0} 천거", PersonName(e.CharacterB)),
        _ => Loc.F("{0} 공략", RegionName(e.Region)),
    };

    private static string ContractEndName(ContractEnd why) => why switch
    {
        ContractEnd.Expired => Loc.T("기한이 찼다"),
        ContractEnd.Unpaid => Loc.T("급료가 끊겼다"),
        ContractEnd.Quit => Loc.T("스스로 떠났다"),
        ContractEnd.Lost => Loc.T("부대가 흩어졌다"),
        _ => Loc.T("입조했다"),
    };

    private string SiteName(int site) => site >= 0 && site < World.Sites.Count ? ExploreText.SiteName(World, World.Sites[site]) : "?";

    private static string DelveLine(DelveOutcome outcome) => outcome switch
    {
        DelveOutcome.Entered => Loc.T("어둠 속으로 들어섰다"),
        DelveOutcome.Treasure => Loc.T("은을 찾았다"),
        DelveOutcome.Item => Loc.T("물건을 찾았다"),
        DelveOutcome.TrapAvoided => Loc.T("덫을 비켜 갔다"),
        DelveOutcome.Trap => Loc.T("덫에 걸렸다"),
        DelveOutcome.GuardianBeaten => Loc.T("지키던 것을 물리쳤다"),
        DelveOutcome.Guardian => Loc.T("지키던 것에게 당했다"),
        DelveOutcome.Lore => Loc.T("옛 글귀를 읽었다"),
        DelveOutcome.Empty => Loc.T("빈 방이었다"),
        DelveOutcome.Detour => Loc.T("옆길로 방을 우회했다"),
        DelveOutcome.Heart => Loc.T("가장 깊은 곳에 닿았다"),
        DelveOutcome.HeartGuarded => Loc.T("가장 깊은 곳의 주인에게 밀려났다"),
        DelveOutcome.CarriedOut => Loc.T("정신을 잃고 실려 나왔다"),
        DelveOutcome.Left => Loc.T("짐을 챙겨 나왔다"),
        _ => Loc.T("둘러보았다"),
    };

    internal string HouseMemorialLine(HouseMemorial memorial) => memorial.Included
        ? Loc.F("{0}에서 {1}의 이름을 불러 추모했다.", RegionName(memorial.Region), PersonName(memorial.Fallen))
        : Loc.F("{0} 위령제에서 {1}의 이름이 빠졌다.", RegionName(memorial.Region), PersonName(memorial.Fallen));

    private string HouseEchoText(CampaignEvent e, string when) => $"{when} {HouseEchoLine(e, includeOrigins: true)}";

    internal string HouseEchoLine(CampaignEvent e, bool includeOrigins = false)
    {
        string a = PersonName(e.CharacterA);
        string b = PersonName(e.CharacterB);
        HouseEchoDetails details = e.HouseEcho!.Value;
        string line = details.Kind switch
        {
            HouseEcho.Marriage when details.Connection.Regard > 0 => Loc.F("{0} {1}의 집안에 입은 은혜를 기억해 혼인을 맺었다", PeopleText.Subject(a), b),
            HouseEcho.Marriage => Loc.F("{0} {1} 혼인하며 두 집안의 오랜 앙금을 누그러뜨렸다", PeopleText.Subject(a), PeopleText.With(b)),
            HouseEcho.MarriageRefused => Loc.F("두 집안의 원한 때문에 {0} {1}의 혼담이 멎었다", PeopleText.With(a), b),
            HouseEcho.Inheritance when details.Connection.Regard > 0 => Loc.F("{0} 집안에 입은 은혜를 기억해 {1}의 상속에 힘을 보탰다", PeopleText.Subject(a), b),
            HouseEcho.Inheritance => Loc.F("{0} 옛 원한을 들어 {1}의 상속에 반발했다", PeopleText.Subject(a), b),
            HouseEcho.Faith when details.Connection.Regard > 0 => Loc.F("{0} {1} 다른 신앙을 따르지만 집안 사이의 은혜를 기억해 서로의 예법을 받아들였다", PeopleText.With(a), PeopleText.Topic(b)),
            HouseEcho.Faith => Loc.F("{0} {1}의 신앙을 두고 반발했다. 예전 집안의 원한까지 다시 불거졌다", PeopleText.Subject(a), b),
            HouseEcho.Pact => Loc.F("{0} {1} 두 집안이 어려울 때 서로 돕기로 서약했다", PeopleText.With(a), PeopleText.Subject(b)),
            HouseEcho.PactRefused => Loc.F("{0} {1}의 가문 동맹 제안을 받아들이지 않았다", PeopleText.Subject(b), a),
            HouseEcho.PactRenewed => Loc.F("{0} {1} 지금 약속이 끝나는 날부터 4년 더 서로 돕기로 했다", PeopleText.Subject(a), PeopleText.With(b)),
            HouseEcho.PactRenewalRefused => Loc.F("{0} 협력을 잇자는 {1}의 제안을 고사했다. 지금 약속은 기한까지 이어진다", PeopleText.Subject(b), a),
            HouseEcho.Repayment => Loc.F("{0} {1}에게 은 {2}푼을 건네 옛 은혜를 갚았다", PeopleText.Subject(a), b, details.Silver),
            HouseEcho.Aid => Loc.F("{0} 집안끼리 맺은 서약을 지켜 {1}에게 은 {2}푼을 건넸다", PeopleText.Subject(a), b, details.Silver),
            HouseEcho.AidDeferred => Loc.F("{0} 형편이 어려워 {1}에게 건넬 은을 마련하지 못했다", PeopleText.Subject(a), b),
            HouseEcho.AidRefused => Loc.F("{0} 가문 서약을 들어 도움을 청한 {1}의 부탁을 거절했다", PeopleText.Subject(a), b),
            HouseEcho.Mediated => Loc.F("{0} {1} 앞에서 {2} 서로의 이야기를 끝까지 들었다.",
                PeopleText.Subject(a), PersonName(details.Mediator), PeopleText.With(b)),
            HouseEcho.Reconciliation => Loc.F("{0} {1} 만나 두 집안이 물려받은 원한을 끝냈다", PeopleText.Subject(a), PeopleText.Object(b)),
            HouseEcho.ReconciliationRefused => Loc.F("{0} 내민 손을 {1} 잡지 않았다. 두 집안의 원한은 남았다", PeopleText.Subject(a), PeopleText.Subject(b)),
            HouseEcho.Truce => Loc.F("{0} {1} 한 해 동안 집안의 원한을 이유로 보복하거나 혼담을 막지 않기로 했다", PeopleText.Subject(a), PeopleText.With(b)),
            HouseEcho.TruceRefused => Loc.F("{0} 내민 휴전 제안을 {1} 받아들이지 않았다", PeopleText.Subject(a), PeopleText.Subject(b)),
            HouseEcho.TruceReconciliationRefused => Loc.F("{0} 화해를 청한 {1}의 손을 잡지 않았다. 지금 휴전은 기한까지 이어진다", PeopleText.Subject(b), a),
            HouseEcho.TruceRenewed => Loc.F("{0} {1} 지금 맺은 휴전이 끝나는 날부터 한 해 더 보복을 삼가기로 했다", PeopleText.Subject(a), PeopleText.With(b)),
            HouseEcho.TruceRenewalRefused => Loc.F("{0} 휴전을 더 잇자는 {1}의 제안을 거절했다. 지금 휴전은 기한까지 이어진다", PeopleText.Subject(b), a),
            HouseEcho.TruceBroken => Loc.F("{0}의 결투에서 {1} 목숨을 잃었다. 두 집안의 휴전이 깨졌다", a, PeopleText.Subject(b)),
            HouseEcho.MemorialRestored when details.Connection.Memorial is { } restored
                => Loc.F("{0} {1} 함께 {2}의 이름을 불렀다. 빠졌던 이름이 두 집안 제문에 올랐다.",
                    PeopleText.Subject(a), PeopleText.With(b), PersonName(restored.Fallen)),
            HouseEcho.MemorialRefused => Loc.F("{0} 함께 제문을 읽자는 {1}의 청을 거절했다.", PeopleText.Subject(b), a),
            HouseEcho.RetaliationWon => Loc.F("{0} 가문의 원한을 갚겠다며 맞선 결투에서 {1}에게 이겼다", PeopleText.Subject(a), b),
            HouseEcho.RetaliationLost => Loc.F("{0} 가문의 원한을 걸고 결투에 나섰으나 {1}에게 졌다", PeopleText.Subject(a), b),
            HouseEcho.Reproach => Loc.F("{0} 사람들이 보는 앞에서 원한을 꺼냈지만 {1} 결투를 거절했다", PeopleText.Subject(a), PeopleText.Topic(b)),
            _ => throw new ArgumentOutOfRangeException(nameof(e)),
        };

        if (details.SupportDecidedPact)
            line += ". " + Loc.T("예전에 받은 도움이 마음을 돌렸다.");

        if (details.TruceDecidedReconciliation)
            line += ". " + Loc.T("서로 보복을 삼가며 지낸 시간이 마음을 돌렸다.");

        if (details.LessonSpeaker >= 0)
            line += ". " + (details.Kind == HouseEcho.Reconciliation
                ? Loc.F("{0} 어릴 적 들은 두 집안의 이야기를 꺼내 상대의 마음을 돌렸다.", PeopleText.Subject(PersonName(details.LessonSpeaker)))
                : Loc.F("{0} 어릴 적 적어 둔 약속을 꺼내 두 집안의 휴전을 도왔다.", PeopleText.Subject(PersonName(details.LessonSpeaker))));

        if (includeOrigins && details.ReachedAChild)
        {
            line += " " + Loc.F("이야기의 시작은 {0} {1} 사이에 있었다.",
                PeopleText.With(PersonName(details.Connection.WitnessA)), PersonName(details.Connection.WitnessB));
        }

        return line;
    }

    private string EventText(CampaignEvent e)
    {
        string line = Describe(e);
        string when = Clock(e.Tick);
        return line.StartsWith(when + " ", StringComparison.Ordinal) ? line[(when.Length + 1)..] : line;
    }

    private string Describe(CampaignEvent e)
    {
        string when = Clock(e.Tick);
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.FleetSailed => Loc.F("{0} {1} 배 {2}척으로 {3}에서 {4}(으)로 출항했다", when, PeopleText.Subject(ArmyName(e.ArmyA)), e.Amount, where, RegionName(e.Value)),
            CampaignEventKind.FleetHeld => Loc.F("{0} {1} {2}에서 배가 모자라 출항하지 못했다 (필요 {3}척)", when, PeopleText.Subject(ArmyName(e.ArmyA)), where, e.Amount),
            CampaignEventKind.FleetLanded => Loc.F("{0} {1} {2}에 상륙했다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where),
            CampaignEventKind.NavalBattle => Loc.F("{0} {1} 해전: {2} {3} 꺾었다 (이긴 쪽 {4}명, 진 쪽 {5}명 수장)", when, where, PeopleText.Subject(ArmyName(e.ArmyA)), PeopleText.Object(ArmyName(e.ArmyB)), e.Value, e.Amount),
            CampaignEventKind.Storm => Loc.F("{0} {1}에서 {2} 폭풍을 만나 {3}명을 잃었다", when, where, PeopleText.Subject(ArmyName(e.ArmyA)), e.Amount),
            CampaignEventKind.SeaLaneOpened => Loc.F("{0} {1}의 뱃길이 열렸다", when, where),
            CampaignEventKind.SeaExplored => Loc.F("{0} {1} {2}에 항해사를 보내 {3}곳을 새로 알았다", when, PeopleText.Subject(FactionName(e.Faction)), where, e.Amount),
            CampaignEventKind.ContinentSighted => Loc.F("{0} {1} {2}에서 {3} 발견했다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(World.Content.GetContinent(World.ContinentList[e.Value]).Names.Local())),
            CampaignEventKind.TradeOpened => Loc.F("{0} {1} {2}와(과) 교역을 텄다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.FleetRaised => Loc.F("{0} {1} {2}에 함대를 띄웠다: {3} (배 {4}척)", when, PeopleText.Subject(FactionName(e.Faction)), where, ArmyName(e.ArmyA), e.Amount),
            CampaignEventKind.TradeCut => Loc.F("{0} {1} {2}와(과)의 교역이 끊겼다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.ReinforcementPriorityApplied => Loc.F("{0} {1} {2}에서 우선 지정한 병과에 신병 {3}명을 배치했다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where, e.Amount),
            CampaignEventKind.ReinforcementPriorityCancelled => Loc.F("{0} {1} {2}의 우선 충원 지정을 취소했다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where),
            CampaignEventKind.BattleOpened => Loc.F("{0} {1}에서 조우: {2} 대 {3}", when, where, ArmyName(e.ArmyA), ArmyName(e.ArmyB)),
            CampaignEventKind.FieldKitchenSettled => (FieldKitchenChoice)e.Value switch
            {
                FieldKitchenChoice.Tend => Loc.F("{0} {1}에서 {2} 중상병 {3}명에게 죽을 끓여 주었다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), e.People),
                FieldKitchenChoice.Share => Loc.F("{0} {1} 주민에게 {2} 군량 {3}인분을 나누었다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
                _ => Loc.F("{0} {1}에서 {2} 행군을 위해 군량을 아꼈다", when, where, PeopleText.Subject(PersonName(e.CharacterA))),
            },
            CampaignEventKind.KitchenVisitSetOut => Loc.F("{0} {1} {2}의 부대를 찾아 {3}에서 {4} 향해 떠났다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), RegionName(e.Value), PeopleText.Object(where)),
            CampaignEventKind.KitchenVisitWaiting when e.Amount == 2 => Loc.F("{0} {1} 부상병을 위해 {2} 관아의 문을 열었다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), where),
            CampaignEventKind.KitchenVisitWaiting when e.Amount == 3 => Loc.F("{0} 귀환병에게 {1} 소식을 들은 {2} 간병에 나섰다",
                when, RegionName(e.Value), PeopleText.Subject(PersonName(e.CharacterB))),
            CampaignEventKind.KitchenVisitWaiting when e.Amount == 1 => Loc.F("{0} 증인에게서 {1} 소식을 들은 {2} {3} 성문에 {4} 마중 나왔다",
                when, RegionName(e.Value), PeopleText.Subject(PersonName(e.CharacterB)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.KitchenVisitWaiting => Loc.F("{0} {1} {2}에 도착해 {3}의 부대를 기다린다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), where, PersonName(e.CharacterA)),
            CampaignEventKind.KitchenWatchStarted => Loc.F("{0} {1} {2}에서 {3}의 중상병 {4}명을 돌보기 시작했다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), where, PersonName(e.CharacterA), e.People),
            CampaignEventKind.KitchenWatchFinished => Loc.F("{0} {1} {2}에서 한 시간 동안 {3}의 부상병 곁을 지켰다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), where, PersonName(e.CharacterA))
                + (e.Amount > 0 ? " " + Loc.F("부대 피로 −{0}", e.Amount) : string.Empty),
            CampaignEventKind.KitchenVisitMissed => Loc.F("{0} {1} {2}에서 {3}의 부상병을 돌볼 수 없게 됐다",
                when, PeopleText.Subject(PersonName(e.CharacterB)), where, PersonName(e.CharacterA)),
            CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken =>
                $"{when} {where}  {PersonName(e.CharacterA)}  {PledgeVerdict(e)}",
            CampaignEventKind.BattleWoundBurden => Loc.F("{0} {1}의 중상병이 {2}명 돌아왔다.", when, ArmyName(e.ArmyA), e.People)
                + (e.Value > 0 ? " " + Loc.F("사기 −{0}", e.Value) : string.Empty)
                + (e.Amount > 0 ? " " + Loc.F("피로 +{0}", e.Amount) : string.Empty),
            CampaignEventKind.BattleResolved => e.Faction >= 0
                ? Loc.F("{0} {1} 전투, {2} 승리: {3} / {4}", when, where, FactionName(e.Faction), ArmyName(e.ArmyA), ArmyName(e.ArmyB))
                : Loc.F("{0} {1} 전투 무승부: {2} / {3}", when, where, ArmyName(e.ArmyA), ArmyName(e.ArmyB)),
            CampaignEventKind.RegionCaptured => Loc.F("{0} {1} {2} 차지했다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(where)),
            CampaignEventKind.ArmyDestroyed => Loc.F("{0} {1} {2}에서 사라졌다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where),
            CampaignEventKind.ArmyStarving => Loc.F("{0} {1} {2}에서 굶주린다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where),
            CampaignEventKind.ArmyDisbanded => Loc.F("{0} {1} {2}에서 해산해 징집병이 되었다", when, PeopleText.Subject(ArmyName(e.ArmyA)), where),
            CampaignEventKind.MilitiaRaised => Loc.F("{0} {1}의 백성이 무기를 들었다: {2}", when, where, ArmyName(e.ArmyA)),
            CampaignEventKind.RaidBegun => Loc.F("{0} {1} {2} 약탈하기 시작했다", when, PeopleText.Subject(ArmyName(e.ArmyA)), PeopleText.Object(where)),
            CampaignEventKind.RegionPlundered => Loc.F("{0} {1} {2}에게 남김없이 털렸다", when, PeopleText.Subject(where), ArmyName(e.ArmyA)),
            CampaignEventKind.ArmyMerged => Loc.F("{0} {1} {2}에서 {3}에 합류했다", when, PeopleText.Subject(ArmyLabel(e.ArmyA)), where, ArmyName(e.ArmyB)),
            CampaignEventKind.CharacterRecruited => Loc.F("{0} {1} {2}에서 {3} 등용했다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterRefused => Loc.F("{0} {1} {2}의 제안을 거절했다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction)),
            CampaignEventKind.CharacterLeft => Loc.F("{0} {1} {2} 떠나 {3}에서 유랑을 시작했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(FactionName(e.Faction)), where),
            CampaignEventKind.CharacterAppointed => e.ArmyA >= 0
                ? Loc.F("{0} {1} {2}의 장수가 되었다", when, PeopleText.Subject(PersonName(e.CharacterA)), ArmyName(e.ArmyA))
                : Loc.F("{0} {1} {2}에 임명되었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.CitySacked => Loc.F("{0} {1} {2} 약탈했다 (시장의 {3}%, 은 {4})", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(where), e.Value / 10, e.Amount),
            CampaignEventKind.SeaRaided => Loc.F("{0} {1}에서 {2}(으)로 가던 배들이 해적에게 털렸다 (은 {3})", when, where, RegionName(e.Value), e.Amount),
            CampaignEventKind.MerchantHouseFounded => Loc.F("{0} {1}에 새 상단이 섰다", when, where),
            CampaignEventKind.MerchantHouseFailed => Loc.F("{0} {1}의 상단 하나가 문을 닫았다", when, where),
            CampaignEventKind.HoardReleased => Loc.F("{0} {1}의 상단이 쌓아 둔 곡식 {2}을 풀었다", when, where, e.Amount),
            CampaignEventKind.CityFoodPolicyChanged => Loc.F(e.Amount > 0
                ? "{0} {1} 관아가 곡물난에 대응해 {2} 시행"
                : "{0} {1} 관아가 곡물난 대응 시책 {2} 종료",
                when, where, e.Value >= 0 && e.Value < World.PolicyList.Count ? World.PolicyList[e.Value].Names.Local() : "?"),
            CampaignEventKind.HoardSeized => Loc.F("{0} {1}의 관아가 상단이 쌓아 둔 곡식 {2}을 거두었다", when, where, e.Amount),
            CampaignEventKind.Arrested => Loc.F("{0} {1} {2}에서 붙잡혔다 (벌금 은 {3}, 옥살이 {4}일)", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount, e.Value),
            CampaignEventKind.VentureFounded => Loc.F("{0} {1} {2}에 가게를 열었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.VentureClosed => Loc.F("{0} {1}의 {2} 가게가 문을 닫았다", when, PersonName(e.CharacterA), where),
            CampaignEventKind.Marriage => Loc.F("{0} {1} {2} {3}에서 혼인했다", when, PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB)), where),
            CampaignEventKind.MarriageRefused => Loc.F("{0} {1} {2}의 청혼을 거절했다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA)),
            CampaignEventKind.HouseTieEchoed => HouseEchoText(e, when),
            CampaignEventKind.InheritedFaithAccordHonored => Loc.F("{0} {1} 선대가 {3}에서 맺은 약속을 지켰다. {2} {4} 신앙을 이어 갔다.",
                when, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Subject(PersonName(e.CharacterA)),
                RegionName(e.Amount), World.FaithList[e.Value].Names.Local()),
            CampaignEventKind.HousePeaceHonoredInFaith when e.People >= 0 =>
                Loc.F("{0} {1} 어릴 적 {5} 함께 적은 {3}의 화해 기록을 {2}에게 보여 주고 {4} 신앙을 지켰다.",
                    when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), RegionName(e.Amount),
                    World.FaithList[e.Value].Names.Local(), PeopleText.With(PersonName(e.People))),
            CampaignEventKind.HousePeaceHonoredInFaith => Loc.F("{0} {1} {3}에서 맺은 화해 덕분에 {2}의 조정에서 {4} 신앙을 지켰다",
                when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), RegionName(e.Amount), World.FaithList[e.Value].Names.Local()),
            CampaignEventKind.HousePeaceHonoredAtInheritance when e.People >= 0 =>
                Loc.F("{0} {1} {2} 어릴 적 {3} 듣고 자란 두 집안의 이야기를 꺼내자 상속을 지지했다.",
                    when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.With(PersonName(e.People))),
            CampaignEventKind.HousePeaceHonoredAtInheritance => Loc.F("{0} {1} {3}에서 맺은 화해를 기억해 {2}의 상속에 힘을 보탰다",
                when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), RegionName(e.Value)),
            CampaignEventKind.HousePeaceHonoredAtMarriage => Loc.F("{0} {1} {2} 혼인했다. 두 가문은 {3}에서 맺었던 화해를 기억했다.",
                when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.With(PersonName(e.CharacterB)), RegionName(e.Value)),
            CampaignEventKind.SharedHousePeaceMeal => Loc.F("{0} {1} {2} {3}에서 함께 밥을 먹으며 {4}의 화해를 떠올렸다.",
                when, PeopleText.With(PersonName(e.CharacterB)), PeopleText.Subject(PersonName(e.CharacterA)), RegionName(e.Region), RegionName(e.Value)),
            CampaignEventKind.PersonalSupport => e.Amount > 0
                ? Loc.F("{0} {1}에서 {2} {3}에게 은 {4}냥을 건넸다", when, where, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), e.Amount)
                : Loc.F("{0} {1}에서 {2} {3}의 이야기를 들어 주었다", when, where, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA)),
            CampaignEventKind.PersonalFavorRepaid => e.Amount > 0
                ? Loc.F("{0} {1}에서 {2} {3}에게 은 {4}냥으로 은혜를 갚았다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), e.Amount)
                : Loc.F("{0} {1}에서 {2} 시간을 내어 {3}의 은혜에 보답했다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.CourtReferral when e.Amount == 2 => Loc.F("{0} {1}에서 {2} {3} 서로 도우며 장터에서 일해 온 이야기가 두 조정에 전해졌다", when, where, PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB))),
            CampaignEventKind.CourtReferral when e.Amount == 1 => Loc.F("{0} {1}에서 {2} {3}의 도움을 두 고을 조정에 전했다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.CourtReferral => Loc.F("{0} {1}에서 {2} {3} 서로의 조정에 우호를 권했다", when, where, PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB))),
            CampaignEventKind.Birth => Loc.F("{0} {1}에서 {2} {3} 낳았다", when, where, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.ComingOfAge => Loc.F("{0} {1} 성년이 되어 궁정에 들었다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.TwinsBorn => Loc.F("{0} {1} 쌍둥이 {2}, {3} 낳았다", when, PeopleText.Subject(PersonName(e.People)), PersonName(e.CharacterA), PeopleText.Object(PersonName(e.CharacterB))),
            CampaignEventKind.BloodTraitBorn => Loc.F("{0} {1} {2} 타고 태어났다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(BloodText.Name(World, e.Value))),
            CampaignEventKind.CharacterDied => Loc.F("{0} {1} {2}에서 세상을 떠났다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.CharacterFell => Loc.F("{0} {1} {2}에서 {3} 이끌다 전사했다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(ArmyName(e.ArmyA))),
            CampaignEventKind.CharacterCaptured => Loc.F("{0} {1} {2}에서 {3} 사로잡았다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterEscaped => Loc.F("{0} {1} {2}(으)로 몸을 피했다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.GovernorSubmitted => Loc.F("{0} {1} 태수 {2} 새 주인 {3}에게 고개를 숙이고 고을을 계속 다스린다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction)),
            CampaignEventKind.CharacterReleased => Loc.F("{0} {1} {2} 풀어주었다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterExecuted => Loc.F("{0} {1} {2}에서 {3} 처형했다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.RulerSucceeded => Loc.F("{0} {1} {2}의 새 군주가 되었다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction)),
            CampaignEventKind.RegencyStarted => Loc.F("{0} {1} 어린 후계자 {2}의 섭정을 맡았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.BandHired => Loc.F("{0} {1} {2}에서 {3} 용병단을 {4}에 들였다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleName(e.People), ArmyName(e.ArmyA)),
            CampaignEventKind.BandDismissed => Loc.F("{0} {1} {2} 용병단을 {3}에서 내보냈다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleName(e.People), ArmyName(e.ArmyA)),
            CampaignEventKind.BandFell => Loc.F("{0} {1}의 {2} 용병단이 {3}에서 마지막 하나까지 쓰러졌다", when, ArmyName(e.ArmyA), PeopleName(e.People), where),
            CampaignEventKind.HeirNamed => Loc.F("{0} {1} {2} 후계로 세웠다", when, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.TruceSigned => Loc.F("{0} {1} {2} 혼인으로 두 해의 휴전을 맺었다", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value))),
            CampaignEventKind.HouseRose => Loc.F("{0} {1}의 가문이 {2}의 반열에 올랐다", when, PersonName(e.CharacterA), PeopleText.RankName((HouseRank)e.Value)),
            CampaignEventKind.ItemFound => Loc.F("{0} {1} {2}에서 {3} 얻었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.LocalCraftSold => Loc.F("{0} {1}에게 {2} 판매, 은 {3}", when, PersonName(e.CharacterB), ItemName(e.Value), e.Amount),
            CampaignEventKind.ItemGiven => Loc.F("{0} {1} {2}에게 {3} 내렸다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.ItemTaken => Loc.F("{0} {1} 패한 {2}에게서 {3} 빼앗았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.ItemInherited => Loc.F("{0} {1} 세상을 떠난 {2}의 {3} 물려받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.WarDeclared => Loc.F("{0} {1} {2}에 전쟁을 선포했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.PeaceOffered => Loc.F("{0} {1} {2}에 화친을 청했다{3}", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), (e.Amount > 0 ? Loc.F(" (은 {0})", e.Amount) : string.Empty)),
            CampaignEventKind.TermsDemanded => e.CharacterA >= 0
                ? Loc.F("{0} {1} {2}에 {3} 땅을 내놓고 화친하라고 요구했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), RegionName(e.CharacterA))
                : Loc.F("{0} {1} {2}에 은 {3}의 조공을 요구했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), e.Amount),
            CampaignEventKind.TributePaid => Loc.F("{0} {1} {2}에 은 {3}을 바치고 전쟁을 끝냈다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), e.Amount),
            CampaignEventKind.RegionCeded => Loc.F("{0} {1} {2} {3}에 내주고 전쟁을 끝냈다", when, PeopleText.Subject(FactionName(e.Value)), PeopleText.Object(RegionName(e.Region)), FactionName(e.Faction)),
            CampaignEventKind.PeaceMade => Loc.F("{0} {1} {2} 화친을 맺고 한 해의 휴전에 들어갔다{3}", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value)), (e.Amount > 0 ? Loc.F(" (은 {0})", e.Amount) : string.Empty)),
            CampaignEventKind.AllianceOffered => Loc.F("{0} {1} {2}에 동맹을 청했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.AllianceFormed => Loc.F("{0} {1} {2} 동맹을 맺었다", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value))),
            CampaignEventKind.AllianceBroken => Loc.F("{0} {1} {2}과의 동맹을 깨뜨렸다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.GiftSent => Loc.F("{0} {1} {2}에 은 {3}을 선물로 보냈다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), e.Amount),
            CampaignEventKind.RansomOffered => Loc.F("{0} {1} {2}의 몸값으로 은 {3}을 {4}에 요구했다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), e.Amount, FactionName(e.Value)),
            CampaignEventKind.RansomPaid => Loc.F("{0} {1} 은 {2}을 치르고 {3} 되찾았다", when, PeopleText.Subject(FactionName(e.Faction)), e.Amount, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.OfferRefused => Loc.F("{0} {1} {2}의 {3} 제안을 물리쳤다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), PeopleText.ActionName((DiplomaticAction)e.Amount)),
            CampaignEventKind.OfferLapsed => Loc.F("{0} {1}의 {2} 제안이 답을 듣지 못하고 지나갔다", when, FactionName(e.Value), PeopleText.ActionName((DiplomaticAction)e.Amount)),
            CampaignEventKind.OutlawsGathered => Loc.F("{0} {1}에 도적 {2}명이 모여들었다{3}", when, where, e.Amount, (e.CharacterA >= 0 ? Loc.F("; {0} 두목이 되었다", PeopleText.Subject(PersonName(e.CharacterA))) : string.Empty)),
            CampaignEventKind.OutlawsScattered => Loc.F("{0} {1} {2}에서 {3} 흩어버렸다; {4} 은 {5}을 거두었다", when, PeopleText.Subject(ArmyName(e.ArmyB)), where, (e.CharacterB >= 0 ? PersonName(e.CharacterB) + Loc.T(" 패거리를") : Loc.T("도적떼를")), PeopleText.Subject(e.CharacterA >= 0 ? PersonName(e.CharacterA) : FactionName(e.Faction)), e.Amount),
            CampaignEventKind.TurnedOutlaw => Loc.F("{0} {1} {2}에서 {3}명을 이끌고 산으로 들어갔다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.Pardoned => Loc.F("{0} {1} 두목 {2} 은 {3}에 사면하고 {4} 앞에서 받아들였다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(PersonName(e.CharacterA)), e.Amount, PersonName(e.CharacterB)),
            CampaignEventKind.Arrived => Loc.F("{0} {1} {2}에 닿았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.CompanionJoined => Loc.F("{0} {1} {2}에서 {3}의 길벗이 되었다{4}", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PersonName(e.CharacterB), (e.Amount > 0 ? Loc.F(" (은 {0})", e.Amount) : string.Empty)),
            CampaignEventKind.CompanionRefused => Loc.F("{0} {1} {2}의 길벗이 되기를 마다했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.CompanionLeft => Loc.F("{0} {1} {2}에서 {3}의 곁을 떠났다 ({4})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PersonName(e.CharacterB), PeopleText.Parting((CompanionParting)e.Value)),
            CampaignEventKind.AimTaken => Loc.F("{0} {1} 뜻을 세웠다: {2}", when, PeopleText.Subject(PersonName(e.CharacterA)), AimName(e.Value)),
            CampaignEventKind.AimAbandoned => Loc.F("{0} {1} 뜻을 접었다: {2}", when, PeopleText.Subject(PersonName(e.CharacterA)), AimName(e.Value)),
            CampaignEventKind.AimFulfilled => Loc.F("{0} {1} {2}에서 뜻을 이루었다: {3}", when, PeopleText.Subject(PersonName(e.CharacterA)), where, AimName(e.Value)),
            CampaignEventKind.SoughtService => e.Value == 1
                ? Loc.F("{0} {1} {2}에 찾아가 {3}의 사람이 되었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, FactionName(e.Faction))
                : Loc.F("{0} {1} {2}에 출사를 청했으나 {3}에게 거절당했다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), PersonName(e.CharacterB)),
            CampaignEventKind.SoulsMet => Loc.F("{0} {1}에서 {2} {3} 이야기를 나눴다", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.With(PersonName(e.CharacterB))),
            CampaignEventKind.Duelled => Loc.F("{0} {1}에서 {2} 결투 끝에 {3} 꺾었다{4}", when, where, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(PersonName(e.CharacterB)), e.Value == 1 ? Loc.T(" (흉터가 남았다)") : string.Empty),
            CampaignEventKind.OfficerJoined => e.Value == 1
                ? Loc.F("{0} {1} 부름을 받고 {2}의 부관으로 출전했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB))
                : Loc.F("{0} {1} 인연을 따라 {2}의 부관으로 자원해 출전했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.OfficerLeft => Loc.F("{0} {1} {2}의 곁을 떠났다 ({3})", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), SoulText.Parting((OfficerParting)e.Value)),
            CampaignEventKind.WandererAppeared => Loc.F("{0} 낯선 나그네 {1} {2}에 나타났다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.SwornKinship => Loc.F("{0} {1} {2}에서 {3}하고 의형제를 맺었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PersonName(e.CharacterB)),
            CampaignEventKind.Slept => e.Value == 1 ? Loc.F("{0} {1} {2}의 객방에서 잠들었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where) : Loc.F("{0} {1} {2}에서 한데 잠을 잤다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.Collapsed => Loc.F("{0} {1} {2}에서 지쳐 쓰러져 잠들었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.GeneralTechniqueLearned when e.TechniqueName is { } learned =>
                Loc.F("{0} {1} ‘{2}’ 기술을 익혔다", when, PeopleText.Subject(PersonName(e.CharacterA)), learned.Local()),
            CampaignEventKind.GeneralTechniqueAdvanced when e.TechniqueAdvance is { } advancement =>
                Loc.F("{0} {1} ‘{2}’ 숙련 {3}단계에 올랐다", when, PeopleText.Subject(PersonName(e.CharacterA)),
                    advancement.Current.Names.Local(), advancement.Current.Rank),
            CampaignEventKind.GeneralTechniquePractised when e.TechniqueName is { } practised =>
                Loc.F("{0} {1} ‘{2}’의 실전 숙련을 쌓았다 (+{3})", when, PeopleText.Subject(PersonName(e.CharacterA)),
                    practised.Local(), e.Amount),
            CampaignEventKind.RestedAfloat when World.CharacterById(e.CharacterA) is { } walker && World.IsTidalCrossing(walker) =>
                Loc.IsEnglish ? $"{when} {PersonName(e.CharacterA)} rested along the shore."
                    : $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 갯길에서 잠시 눈을 붙였다",
            CampaignEventKind.RestedAfloat => Loc.F("{0} {1} 항해하는 배에서 잠을 청했다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.WokeUp => Loc.F("{0} {1} 깨어났다 (피로 {2})", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Value),
            CampaignEventKind.Lodged => Loc.F("{0} {1} {2}의 주막에 {3}밤 방을 잡았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.TrailMealCooked when e.CharacterA == HeroId =>
                e.CharacterB >= 0
                    ? Loc.F("{0} 길에서 {1}와 {2} 끼니를 나눴다", when, PersonName(e.CharacterB), World.CommodityList[e.Amount].Names.Local())
                    : Loc.F("{0} 길에서 {1} 한 단위로 끼니를 지었다", when, World.CommodityList[e.Amount].Names.Local()),
            CampaignEventKind.Dined => Loc.F("{0} {1} {2}에서 배불리 먹었다 (은 {3})", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.Robbed => Loc.F("{0} {1} 한데서 자다가 은 {2}을 털렸다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.Hungry => e.Value >= 2 ? Loc.F("{0} {1} 굶주리고 있다 — 끼니를 들어야 한다", when, PeopleText.Subject(PersonName(e.CharacterA))) : Loc.F("{0} {1} 배가 고프다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.HeirSucceeded => e.Amount > 0
                ? Loc.F("{0} {1} 세상을 떠난 {2}의 뒤를 이어 이야기를 잇는다 — 동료 {3}명이 함께 따른다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), e.Amount)
                : Loc.F("{0} {1} 세상을 떠난 {2}의 뒤를 이어 이야기를 잇는다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.HeroRetired => e.Amount > 0
                ? Loc.F("{0} {1} 물러나고 {2} 이야기를 이어받았다 — 동료 {3}명이 함께 따른다", when, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Subject(PersonName(e.CharacterA)), e.Amount)
                : Loc.F("{0} {1} 물러나고 {2} 이야기를 이어받았다", when, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.StoryInherited => Loc.F("{0} {1}대 {2} — {3}에게서 {4} 물려받았다", when, e.Value, PersonName(e.CharacterA), PersonName(e.CharacterB), InheritanceText(e.Amount)),
            CampaignEventKind.DiscipleTaken => Loc.F("{0} {1} {2}를 제자로 들였다 — 제자 {3}명", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), e.Amount),
            CampaignEventKind.Taught => e.Amount > 0
                ? Loc.F("{0} {1} 하루 제자를 가르쳤다 — {2}명이 {3} 한 걸음 배웠다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount, PeopleText.Ability((Ability)e.Value))
                : Loc.F("{0} {1} 하루 제자를 가르쳤지만 배울 것이 없었다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.AmbitionVowed => $"{when} {AmbitionVowText(e.Faction, e.CharacterA, e.Value, e.Amount)}",
            CampaignEventKind.PerkWon when World.CharacterById(e.CharacterA) is { } p && (p.Post == CharacterPost.Ruler || p.Id == HeroId) =>
                Loc.F("{0} {1} {2}에서 새 재주를 얻었다: {3}", when, PeopleText.Subject(PersonName(e.CharacterA)), LifestyleName(e.Value), PerkName(e.Value, e.Amount)),
            CampaignEventKind.AmbitionKept => Loc.F("{0} {1} 뜻을 이루었다: {2}", when, PeopleText.Subject(PersonName(e.CharacterA)), AmbitionName(e.Value)),
            CampaignEventKind.AmbitionFailed => Loc.F("{0} {1} 뜻을 이루지 못했다: {2}", when, PeopleText.Subject(PersonName(e.CharacterA)), AmbitionName(e.Value)),
            CampaignEventKind.SuccessorNamed => Loc.F("{0} {1} {2}에게 뒤를 맡겼다 — 내가 쓰러지면 이야기는 이 사람에게로", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB)),
            CampaignEventKind.HeroLineEnded => Loc.F("{0} {1} 세상을 떠났다 — 뒤를 이을 사람이 없어 이야기는 여기서 끝난다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.FamilyEvening => Loc.F("{0} {1} 집에서 식구 {2}명과 저녁을 보냈다 — 하루의 무게가 가벼워진다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.FamilyMovedIn => Loc.F("{0} {1} {2}의 새 집으로 들어왔다", when, PeopleText.Subject(PersonName(e.CharacterB)), where),
            CampaignEventKind.Seasoned => e.CharacterA >= 0
                ? Loc.F("{0} {1}의 무리에서 살아 넘긴 풋내기 {2}명이 노련병이 됐다", when, PersonName(e.CharacterA), e.Amount)
                : Loc.F("{0} {1} 살아 넘긴 풋내기 {2}명이 노련병이 됐다", when, ArmyLabel(e.ArmyA), e.Amount),
            CampaignEventKind.Drilled => Loc.F("{0} {1} 하루 내내 무리를 조련했다 — 풋내기 {2}명이 노련병이 됐다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.HomeBought => Loc.F("{0} {1} {2}에 은 {3}을 주고 집을 샀다 — 이제 돌아갈 곳이 있다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.RoadRestWelcomeRenewed => Loc.F("{0} {1} {2}의 찻집에 {3}의 이름을 전하고 환대를 이어받았다.",
                when, PeopleText.Subject(PersonName(e.CharacterA)), where, PersonName(e.CharacterB)),
            CampaignEventKind.RestedAtRoadStop => Loc.F("{0} {1} {2}의 {3}에서 {4}시간 쉬기로 했다",
                when, PeopleText.Subject(PersonName(e.CharacterA)), where, LifeText.RoadRestStopName((RoadRestStopKind)e.Value), e.Amount),
            CampaignEventKind.RoadMealGiven => Loc.F("{0} {1} {2}에서 길양식 한 끼를 받았다", when,
                PeopleText.Subject(PersonName(e.CharacterA)), e.RoadMealSource?.Local() ?? where),
            CampaignEventKind.Packed => e.Value < 0 ? Loc.F("{0} {1} 길양식 {2}끼를 사서 챙겼다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount) : Loc.F("{0} {1} 길양식 {2}끼를 챙겨 길을 나선다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount),
            CampaignEventKind.Camped => e.Amount > 0
                ? (e.Value >= 1 ? Loc.F("{0} {1} 길벗 {2}명과 불가에 둘러앉아 밤을 난다 — 이야기가 오가며 정이 든다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount) : Loc.F("{0} {1} 길벗 {2}명과 빈속으로 한데서 밤을 난다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Amount))
                : (e.Value >= 1 ? Loc.F("{0} {1} 길가에 불을 피우고 밤을 난다", when, PeopleText.Subject(PersonName(e.CharacterA))) : Loc.F("{0} {1} 빈속으로 한데서 밤을 난다 — 지킬 사람이 없어 주머니가 위태롭다", when, PeopleText.Subject(PersonName(e.CharacterA)))),
            CampaignEventKind.ShortRoadCamp => Loc.F("{0} {1} 길가에 불을 피우고 잠깐 쉬었다", when,
                PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.RodePastBedtime => Loc.F("{0} {1} 야영을 미루고 밤길을 이어 갔다", when,
                PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.Weary => e.Value >= 2 ? Loc.F("{0} {1} 쓰러지기 직전이다 — 눕는 게 좋겠다", when, PeopleText.Subject(PersonName(e.CharacterA))) : Loc.F("{0} {1} 지쳐 간다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.BandRaised => Loc.F("{0} {1} {2}에서 {3}명을 모아 부대를 일으켰다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.VolunteersJoined => Loc.F("{0} {1}의 이름을 듣고 {2}의 젊은이 {3}명이 제 발로 무리에 들어왔다", when, PersonName(e.CharacterA), where, e.Amount),
            CampaignEventKind.BandGrew => Loc.F("{0} {1} {2}에서 {3}명을 더 모았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.ContractSigned => Loc.F("{0} {1} {2}의 부대와 {3}일, 하루 은 {4}의 의뢰를 맺었다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), e.Value, e.Amount),
            CampaignEventKind.ContractEnded => Loc.F("{0} {1}의 부대가 {2}의 의뢰에서 벗어났다 ({3})", when, PersonName(e.CharacterA), FactionName(e.Faction), ContractEndName((ContractEnd)e.Value)),
            CampaignEventKind.Deserted => Loc.F("{0} {1}의 부대에서 급료를 못 받은 {2}명이 달아났다", when, PersonName(e.CharacterA), e.Amount),
            CampaignEventKind.FieldRansom => Loc.F("{0} {1} {2}에게 은 {3}을 치르고 {4} 되찾았다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterB), e.Amount, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.EnteredService => Loc.F("{0} {1} {2} 앞에서 {3}에 충성을 맹세했다{4}", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), FactionName(e.Faction), (e.ArmyA >= 0 ? Loc.T(" (부대와 함께)") : string.Empty)),
            CampaignEventKind.MissionPosted => Loc.F("{0} {1} 임무를 내걸었다: {2} (은 {3}){4}", when, PeopleText.Subject(FactionName(e.Faction)), MissionLine(e), e.Amount, (e.CharacterA >= 0 ? Loc.F(" — {0}에게 이어진 임무", PersonName(e.CharacterA)) : string.Empty)),
            CampaignEventKind.MissionTaken => Loc.F("{0} {1} {2}의 임무를 맡았다: {3}", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), MissionLine(e)),
            CampaignEventKind.MissionDone => Loc.F("{0} {1} {2}의 임무({3})를 해내고 은 {4}을 받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), MissionLine(e), e.Amount),
            CampaignEventKind.MissionFailed => Loc.F("{0} {1} {2}의 임무({3})를 {4}", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), MissionLine(e), (e.Amount > 0 ? Loc.T("스스로 내려놓았다") : Loc.T("기한 안에 해내지 못했다"))),
            CampaignEventKind.MissionWithdrawn => Loc.F("{0} {1} 임무({2})를 거두었다", when, PeopleText.Subject(FactionName(e.Faction)), MissionLine(e)),
            CampaignEventKind.Promoted => Loc.F("{0} {1} {2}의 {3}에 올랐다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction), RankTitle(e.Faction, e.Value)),
            CampaignEventKind.FiefGranted => Loc.F("{0} {1} {2}에게 {3} 봉토로 내렸다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), PeopleText.Object(RegionName(e.Region))),
            CampaignEventKind.FiefLost => (FiefLoss)e.Value switch
            {
                FiefLoss.Conquered => Loc.F("{0} {1} 봉토 {2} 적에게 잃었다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(RegionName(e.Region))),
                FiefLoss.Left => Loc.F("{0} {1} 궁정을 떠나며 봉토 {2} 내놓았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(RegionName(e.Region))),
                _ => Loc.F("{0} {1}의 봉토 {2} 이을 사람 없이 조정에 돌아갔다", when, PersonName(e.CharacterA), PeopleText.Subject(RegionName(e.Region))),
            },
            CampaignEventKind.FiefInherited => Loc.F("{0} {1} 세상을 떠난 {2}의 봉토 {3} 물려받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(RegionName(e.Region))),
            CampaignEventKind.SchemeStarted => Loc.F("{0} 음모를 꾸미기 시작했다: {1}", when, SchemeLine(e)),
            CampaignEventKind.SchemeSucceeded => Loc.F("{0} 음모가 이루어졌다: {1}", when, SchemeLine(e)),
            CampaignEventKind.SchemeFailed => Loc.F("{0} 음모가 수포로 돌아갔다: {1}", when, SchemeLine(e)),
            CampaignEventKind.SchemeExposed => Loc.F("{0} {1}의 음모가 드러났다: {2}", when, PersonName(e.CharacterA), SchemeLine(e)),
            CampaignEventKind.Murdered => Loc.F("{0} {1} {2}에서 의문의 죽음을 맞았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.SecretUncovered => Loc.F("{0} 첩보 담당 {1} {2}의 비밀({3})을 캐냈다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), IntrigueText.Secret((SecretKind)e.Value)),
            CampaignEventKind.SecretExposed => Loc.F("{0} {1}의 비밀이 세상에 드러났다: {2}", when, PersonName(e.CharacterA), IntrigueText.Secret((SecretKind)e.Value)),
            CampaignEventKind.HookUsed => Loc.F("{0} {1} {2}의 약점을 쥐고 {3}했다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), IntrigueText.Demand((HookDemand)e.Value)),
            CampaignEventKind.StressBreak => Loc.F("{0} {1}의 마음이 무너졌다{2}", when, PersonName(e.CharacterA), (e.Value != 0 ? $" ({IntrigueText.Afflictions((Affliction)e.Value)})" : string.Empty)),
            CampaignEventKind.ClaimGained => Loc.F("{0} {1} {2}에 대한 {3} 명분을 얻었다", when, PeopleText.Subject(e.CharacterA >= 0 ? PersonName(e.CharacterA) : FactionName(e.Faction)), (e.Value == (int)ClaimKind.Throne ? FactionName(e.Faction) + Loc.T("의 옥좌") : where), IntrigueText.Claim((ClaimKind)e.Value)),
            CampaignEventKind.ClaimPressed => Loc.F("{0} {1} {2} 내세워 {3}에 명분 전쟁을 일으켰다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(where), FactionName(e.Value)),
            CampaignEventKind.ClaimWon => Loc.F("{0} {1} 명분대로 {2} 되찾고 {3}과의 전쟁을 끝냈다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(where), FactionName(e.Value)),
            CampaignEventKind.SpymasterAppointed => Loc.F("{0} {1} {2} 첩보 담당으로 세웠다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.FactionFormed => Loc.F("{0} {1} 궁정에 {2}가 생겼다 (우두머리 {3})", when, FactionName(e.Faction), IntrigueText.Faction((CourtFactionKind)e.Value), PersonName(e.CharacterA)),
            CampaignEventKind.FactionDemand => Loc.F("{0} {1}의 {2}가 군주에게 요구를 들이밀었다", when, FactionName(e.Faction), IntrigueText.Faction((CourtFactionKind)e.Value)),
            CampaignEventKind.FactionAnswered => Loc.F("{0} {1} {2}의 요구를 {3}", when, PeopleText.Subject(PersonName(e.CharacterB)), IntrigueText.Faction((CourtFactionKind)e.Amount), (e.Value == 1 ? Loc.T("받아들였다") : Loc.T("물리쳤다"))),
            CampaignEventKind.Revolt => Loc.F("{0} {1}에서 {2}가 들고일어났다: {3}", when, FactionName(e.Faction), IntrigueText.Faction((CourtFactionKind)e.Amount), (e.Value == 1 ? Loc.T("반란 성공") : Loc.T("진압됨"))),
            CampaignEventKind.LegacyUnlocked => Loc.F("{0} {1}의 가문이 {2} {3}단계 유산을 세웠다", when, PersonName(e.CharacterA), IntrigueText.Legacy((LegacyTrack)e.Value), e.Amount),
            CampaignEventKind.CourtEventFired => $"{when} {(e.Faction < 0 ? Loc.T("길 위의 사건") : e.Value >= 0 && e.Value < World.CourtEventDefs.Count && World.CourtEventDefs[e.Value].Dilemma ? Loc.T("군주의 고민") : Loc.T("궁정 사건"))}: {(e.Value >= 0 && e.Value < World.CourtEventDefs.Count ? World.CourtEventDefs[e.Value].Names.Local() : "?")}{(e.Faction < 0 && e.CharacterA == HeroId ? Loc.T(", 사건 창에서 답한다") : string.Empty)}",
            CampaignEventKind.CourtEventOutcome => Loc.F("{0} {1} {2}", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Value == 1 ? Loc.T("뜻을 이루었다") : Loc.T("뜻을 이루지 못했다")),
            CampaignEventKind.ArtifactRose => World.ItemById(e.Value) is { } rose ? Loc.F("{0} {1} {2} 물건이 되었다", when, PeopleText.Subject(ArtifactName(rose)), StageName(e.Amount)) : string.Empty,
            CampaignEventKind.ArtifactNamed => World.ItemById(e.Value) is { } named ? Loc.F("{0} {1}의 {2} 이제 「{3}」라 불린다", when, PersonName(e.CharacterA), World.ItemDefOf(named).Names.Local(), ArtifactTitle(named)) : string.Empty,
            CampaignEventKind.ArtifactCrafted => World.ItemById(e.Value) is { } made ? Loc.F("{0} {1} 공방에서 {2} 완성되었다", when, e.CharacterB >= 0 ? PersonName(e.CharacterB) + Loc.T("의") : Loc.T("이름난 장인의"), PeopleText.Subject(ArtifactName(made))) : string.Empty,
            CampaignEventKind.ArtifactRecovered => World.ItemById(e.Value) is { } back ? Loc.F("{0} {1} 잃었던 {2} 되찾았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.Object(ArtifactName(back))) : string.Empty,
            CampaignEventKind.CommissionBegun => Loc.F("{0} {1} {2} 일을 맡겼다", when, PeopleText.Subject(PersonName(e.CharacterA)), e.Value >= 0 && e.Value < World.CraftDefs.Count ? World.CraftDefs[e.Value].Names.Local() : "?"),
            CampaignEventKind.CourtEventChosen => Loc.F("{0} {1} {2} 쪽을 택했다", when, PeopleText.Subject(PersonName(e.CharacterA)), (e.Amount >= 0 && e.Amount < World.CourtEventDefs.Count && e.Value < World.CourtEventDefs[e.Amount].Options.Count ? World.CourtEventDefs[e.Amount].Options[e.Value].Names.Local() : "?")),
            CampaignEventKind.SiteFound => e.Amount > 0 ? Loc.F("{0} {1}에서 {2}을(를) 찾았다 (이름 +{3})", when, where, SiteName(e.Value), e.Amount) : Loc.F("{0} {1}에서 {2}을(를) 찾았다", when, where, SiteName(e.Value)),
            CampaignEventKind.SiteRumoured => Loc.F("{0} {1}에 {2}이(가) 있다는 소문을 들었다", when, where, SiteName(e.Value)),
            CampaignEventKind.SiteVisited => Loc.F("{0} {1}에 들렀다", when, SiteName(e.Value)),
            CampaignEventKind.DelveStep => Loc.F("{0} {1}: {2}", when, SiteName(e.Value), DelveLine((DelveOutcome)e.Amount)),
            CampaignEventKind.AgeRelicFound => Loc.F("{0} {1} {2}에서 {3}의 유물 {4} 되찾았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, Story.AgeText.AgeName(e.Amount), PeopleText.Object(World.ItemById(e.Value) is { } relic ? ArtifactName(relic) : ItemName(e.Value))),
            CampaignEventKind.SiteCleared => Loc.F("{0} {1}의 가장 깊은 곳에 닿았다! 은 {2}", when, SiteName(e.Value), e.Amount),
            CampaignEventKind.Landfall => Loc.F("{0} 새 땅 {1}에 처음 발을 디뎠다 ({2})", when, ExploreText.ContinentName(World, e.Value), where),
            CampaignEventKind.FeatEarned => Loc.F("{0} 업적: {1} (이름 +{2})", when, e.Value >= 0 && e.Value < World.FeatList.Count ? World.FeatList[e.Value].Names.Local() : "?", e.Amount),
            CampaignEventKind.ChartStudied => Loc.F("{0} 지도를 펼쳐 보고 새 소문을 적었다", when),
            CampaignEventKind.CaptiveRoadAdvice => Loc.F("{0} {1}에서 풀어 준 포로 {2}에게 {3} 거쳐 {4}까지 가는 길을 들었다",
                when, where, PersonName(e.CharacterA), PeopleText.Object(RegionName(e.Amount)), RegionName(e.Value)),
            CampaignEventKind.GuideHired => Loc.F("{0} {1}에서 길잡이를 샀다 (은 {2})", when, where, e.Amount),
            CampaignEventKind.Searched => e.Amount > 0 ? Loc.F("{0} {1}을(를) 뒤져 {2}곳을 찾았다", when, where, e.Amount) : Loc.F("{0} {1}을(를) 뒤졌지만 아무것도 찾지 못했다", when, where),
            CampaignEventKind.MonthBegan => Loc.F("{0} {1}의 달이 밝았다, 지난 달 일과 {2}번", when, MonthName(e.Tick + 1), e.Amount),
            _ => DescribeRealm(e, when) ?? DescribeFaith(e, when) ?? DescribeCulture(e, when) ?? DescribeManor(e, when) ?? DescribeFun(e, when) ?? DescribeStratagem(e, when) ?? DescribeSaga(e, when) ?? DescribeChildhood(e, when) ?? DescribeWilds(e, when) ?? AspirationLine(e, when) ?? $"{when} {e.Kind}",
        };
    }
}
