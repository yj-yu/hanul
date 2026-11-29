using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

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
    public const int ChronicleLength = 60;
    private const double TickSeconds = 1.0 / SimClock.ZoneTicksPerSecond;

    private readonly Simulation<CampaignWorld> _simulation;
    private readonly List<CampaignAi> _commanders = new();
    private readonly BandsAi _bands;
    private readonly List<string> _chronicle = new();
    private readonly List<CampaignEvent> _fresh = new();
    private readonly HashSet<int> _answeredBattles = new();
    private double _accumulator;
    private int _sequence;
    private int _hostSequence;

    /// <summary>
    /// Starts a war. With <paramref name="hero"/> the player lives one person instead of leading a court: the most
    /// promising drifter of <paramref name="heroCulture"/> (or of any culture) is theirs, every court is run by the AI,
    /// and the hero commands whatever army they come to lead.
    /// </summary>
    public CampaignRun(ContentDatabase content, CampaignSetup setup, int playerFaction, bool autoplay, bool hero = false, ContentId? heroCulture = null)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        Autoplay = autoplay;
        FightOwnBattles = !autoplay;
        _simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        HeroId = hero ? PickHero(World, heroCulture) : -1;
        PlayerFaction = HeroId >= 0 ? -1 : playerFaction;
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (autoplay || f != PlayerFaction)
            {
                _commanders.Add(new CampaignAi(f, playerId: f));
            }
        }

        _bands = HeroId >= 0 ? new BandsAi(HeroId) : new BandsAi();
        if (HeroId >= 0)
        {
            _simulation.Submit(new ClaimHeroCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, CharacterId = HeroId });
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
        PlayerFaction = HeroId >= 0 ? -1 : header.PlayerFaction;
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (f != PlayerFaction)
            {
                _commanders.Add(new CampaignAi(f, playerId: f));
            }
        }

        _bands = HeroId >= 0 ? new BandsAi(HeroId) : new BandsAi();
        _chronicle.AddRange(extras.Chronicle);
        foreach (int battle in extras.AnsweredBattles)
        {
            _answeredBattles.Add(battle);
        }

        ScenarioKey = header.Scenario;
        LeftCulture = header.Left;
        RightCulture = header.Right;
    }

    /// <summary>The scenario's full id, kept so the war can be saved and rebuilt.</summary>
    public string ScenarioKey { get; init; } = CampaignSetup.BorderWarScenario.ToString();

    /// <summary>The border war's two cultures (unused by other scenarios), kept for the save.</summary>
    public string LeftCulture { get; init; } = "core:culture/hanmoe";

    public string RightCulture { get; init; } = "core:culture/cheonwon";

    /// <summary>Writes the war as it stands into a save file; <paramref name="title"/> and the rest are for the load list.</summary>
    public byte[] Save(string title, string subtitle, string savedAt)
    {
        var header = new CampaignSaveHeader(
            ScenarioKey, LeftCulture, RightCulture, World.Seed, PlayerFaction, HeroId, Content.Version, title, subtitle, savedAt, World.Tick);
        var answered = new List<int>();
        foreach (PendingBattle battle in World.PendingBattles)
        {
            if (_answeredBattles.Contains(battle.Id))
            {
                answered.Add(battle.Id);
            }
        }

        return CampaignSaveFile.Write(header, new CampaignSaveExtras(_chronicle, answered), World);
    }

    /// <summary>Opens a save written by <see cref="Save"/>. Throws <see cref="InvalidDataException"/> when the file cannot be used.</summary>
    public static CampaignRun Load(ContentDatabase content, byte[] data)
    {
        (CampaignSaveHeader header, CampaignSaveExtras extras, CampaignWorld world, CampaignSetup setup) = CampaignSaveFile.Restore(content, data);
        return new CampaignRun(content, setup, world, header, extras);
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
    public int HeroId { get; }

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
        return army.IsAlive && !army.Militia && (HeroMode ? army.General == HeroId : army.Faction == PlayerFaction);
    }

    /// <summary>True when the AI also leads the player's faction (demos and screenshots).</summary>
    public bool Autoplay { get; }

    /// <summary>When true the map stops at the player's battles so they can take the field; off while the AI plays for them.</summary>
    public bool FightOwnBattles { get; set; }

    /// <summary>Game ticks per real tick: 0 pauses, 1 is real time (a day every 30 minutes), 8 and 32 hurry the war along.</summary>
    public int Speed { get; set; } = 8;

    public ulong LastHash => _simulation.LastHash;

    public IReadOnlyList<string> Chronicle => _chronicle;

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
        if (Speed <= 0 || AwaitingBattle is not null)
        {
            _accumulator = 0;
            return;
        }

        _accumulator += System.Math.Min(delta, 0.25);
        while (_accumulator >= TickSeconds)
        {
            _accumulator -= TickSeconds;
            for (int i = 0; i < Speed; i++)
            {
                if (!StepOnce())
                {
                    _accumulator = 0;
                    return;
                }
            }
        }
    }

    /// <summary>Runs one map tick, fighting AI battles headless first; false when a battle waits for the player.</summary>
    public bool StepOnce()
    {
        CampaignWorld world = World;
        if (AwaitingBattle is not null)
        {
            return false;
        }

        IReadOnlyList<PendingBattle> pending = world.PendingBattles;
        for (int i = 0; i < pending.Count; i++)
        {
            if (FightOwnBattles && !_answeredBattles.Contains(pending[i].Id) && InvolvesPlayer(pending[i]))
            {
                AwaitingBattle = pending[i];
                return false;
            }
        }

        for (int i = 0; i < pending.Count; i++)
        {
            if (_answeredBattles.Add(pending[i].Id))
            {
                _simulation.Submit(CampaignBattles.FightHeadless(world, pending[i], BattleTickLimit, HostPlayerId, _hostSequence++));
            }
        }

        int heroSeat = HeroMode && Hero is { Post: CharacterPost.Ruler } lord ? lord.Faction : -1;
        foreach (CampaignAi ai in _commanders)
        {
            if (ai.Faction == heroSeat)
            {
                // The hero sits on this court's seat now: the player speaks for it.
                continue;
            }

            foreach (SimCommand command in ai.Think(world))
            {
                _simulation.Submit(command);
            }
        }

        foreach (SimCommand command in _bands.Think(world))
        {
            _simulation.Submit(command);
        }

        _simulation.Step();
        foreach (CampaignEvent e in world.Events)
        {
            if (!Hidden(e) && !QuietRealmEvent(e))
            {
                _chronicle.Add(Describe(e));
            }

            _fresh.Add(e);
        }

        if (_chronicle.Count > ChronicleLength)
        {
            _chronicle.RemoveRange(0, _chronicle.Count - ChronicleLength);
        }

        world.ClearEvents();
        if (world.PendingBattles.Count == 0)
        {
            _answeredBattles.Clear();
        }

        return true;
    }

    /// <summary>Hands the waiting battle to the battle AI and applies the result at once.</summary>
    public void AutoResolve(PendingBattle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        if (_answeredBattles.Add(battle.Id))
        {
            _simulation.Submit(CampaignBattles.FightHeadless(World, battle, BattleTickLimit, HostPlayerId, _hostSequence++));
        }

        if (AwaitingBattle?.Id == battle.Id)
        {
            AwaitingBattle = null;
        }

        StepOnce();
    }

    /// <summary>Applies the outcome of a battle the player fought on the field.</summary>
    public void Resolve(PendingBattle battle, BattleOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(outcome);
        _answeredBattles.Add(battle.Id);
        _simulation.Submit(new BattleResultCommand
        {
            Tick = World.Tick,
            PlayerId = HostPlayerId,
            Sequence = _hostSequence++,
            BattleId = battle.Id,
            Winner = outcome.Winner,
            SurvivorsA = outcome.SurvivorsA,
            SurvivorsB = outcome.SurvivorsB,
        });
        if (AwaitingBattle?.Id == battle.Id)
        {
            AwaitingBattle = null;
        }

        StepOnce();
    }

    public void March(int armyId, ContentId target)
    {
        _simulation.Submit(new ArmyMoveCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Target = target });
    }

    public void Halt(int armyId)
    {
        _simulation.Submit(new ArmyHaltCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId });
    }

    public void Pursue(int armyId, int targetArmyId)
    {
        _simulation.Submit(new ArmyPursueCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, TargetArmyId = targetArmyId });
    }

    public void Raid(int armyId)
    {
        _simulation.Submit(new ArmyRaidCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId });
    }

    public void Merge(int armyId, int intoArmyId)
    {
        _simulation.Submit(new ArmyMergeCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, IntoArmyId = intoArmyId });
    }

    public bool Involves(PendingBattle battle, int faction)
    {
        ArgumentNullException.ThrowIfNull(battle);
        return World.ArmyById(battle.ArmyA)?.Faction == faction || World.ArmyById(battle.ArmyB)?.Faction == faction;
    }

    /// <summary>A line of the player's own in the chronicle: why an order did nothing, or what they just chose.</summary>
    public void Note(string line)
    {
        _chronicle.Add($"{Clock(World.Tick)} {line}");
        if (_chronicle.Count > ChronicleLength)
        {
            _chronicle.RemoveRange(0, _chronicle.Count - ChronicleLength);
        }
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
    public void Travel(int region)
    {
        if (HeroMode)
        {
            _simulation.Submit(new TravelCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Region = region });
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

    public void ChooseCourtEvent(int eventId, int option) =>
        _simulation.Submit(new ChooseCourtEventCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, EventId = eventId, Option = option });

    /// <summary>A court event's text with the people's names filled in.</summary>
    public string CourtEventText(PendingCourtEvent pending)
    {
        CourtEventDef def = Content.GetCourtEvent(pending.EventId);
        return def.Text.Ko.Replace("{subject}", PersonName(pending.Subject)).Replace("{other}", PersonName(pending.Other));
    }

    /// <summary>Whether the chronicle keeps quiet about the event: other people's plots and choices are nobody's business.</summary>
    private bool Hidden(CampaignEvent e)
    {
        int me = Schemer?.Id ?? -1;
        return e.Kind switch
        {
            CampaignEventKind.SchemeStarted or CampaignEventKind.SchemeSucceeded or CampaignEventKind.SchemeFailed => e.CharacterA != me,
            CampaignEventKind.SecretUncovered => e.Faction != ViewFaction,
            CampaignEventKind.CourtEventFired or CampaignEventKind.CourtEventChosen => e.CharacterA != me,
            CampaignEventKind.SchemeExposed => e.CharacterA != me && e.CharacterB != me && e.Faction != ViewFaction,
            _ => false,
        };
    }

    private string SchemeLine(CampaignEvent e) => (SchemeKind)e.Value switch
    {
        SchemeKind.Network => $"{FactionName(e.Amount)} 궁정에 {IntrigueText.Scheme(SchemeKind.Network)}",
        SchemeKind.Fabricate => $"{RegionName(e.Amount)}에 대한 {IntrigueText.Scheme(SchemeKind.Fabricate)}",
        var kind => $"{PersonName(e.CharacterB)} {IntrigueText.Scheme(kind)}",
    };

    /// <summary>The court grants one of its regions in fief.</summary>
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

        if (mission.Kind == MissionKind.Escort)
        {
            return $"{RegionName(mission.Region)} ({mission.Needs}명 이상)";
        }

        if (mission.Kind != MissionKind.HuntOutlaws)
        {
            return RegionName(mission.Region);
        }

        Army? band = World.ArmyById(mission.TargetArmy);
        int at = band is { IsAlive: true, Node: >= 0 } ? band.Node : mission.Region;
        string who = band is { General: >= 0 } ? $"{PersonName(band.General)} 패거리" : "도적";
        return $"{RegionName(at)} 근처 {who} {band?.Strength ?? 0}명";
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
        return def.Text.Ko.Replace("{court}", FactionName(mission.Faction)).Replace("{region}", RegionName(region)).Replace("{target}", PersonName(mission.TargetCharacter));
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
            return ranks[rank - 1].Ko;
        }

        return PeopleText.RankTitle(rank);
    }

    public string RankTitle(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return RankTitle(person.Faction, person.Rank);
    }

    public string FactionName(int faction) => faction >= 0 && faction < World.Factions.Count ? World.Factions[faction].Names.Ko : "무주";

    /// <summary>A culture's Korean name, or its id when the content does not know it.</summary>
    public string CultureName(ContentId culture) => Content.TryGetCulture(culture, out Culture? found) && found is not null ? found.Names.Ko : culture.ToString();

    /// <summary>Sends envoys to a drifter; the world answers with a CharacterRecruited or CharacterRefused event.</summary>
    public void Recruit(int characterId)
    {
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

    public string ItemName(int itemId) => World.ItemById(itemId) is { } item ? World.ItemDefOf(item).Names.Ko : "물건";

    /// <summary>A campaign day as a date: 3년 봄 12일, or so many years before the world began.</summary>
    public string DayText(int day)
    {
        int perYear = Math.Max(1, World.DaysPerYear);
        if (day < 0)
        {
            return $"{(-day + perYear - 1) / perYear}년 전";
        }

        (Season? season, int inSeason) = World.SeasonOf(day);
        int year = day / perYear + 1;
        return season is null ? $"{year}년 {day % perYear + 1}일" : $"{year}년 {season.Names.Ko} {inSeason + 1}일";
    }

    /// <summary>One line of a chronicle in Korean.</summary>
    public string DescribeDeed(Deed deed) => deed.Kind switch
    {
        DeedKind.Victory => $"{RegionName(deed.Subject)}에서 이겼다",
        DeedKind.Defeat => $"{RegionName(deed.Subject)}에서 졌다",
        DeedKind.Captured => $"{FactionName(deed.Subject)}에 사로잡혔다",
        DeedKind.Freed => $"{PeopleText.Subject(FactionName(deed.Subject))} 풀어 주었다",
        DeedKind.Escaped => $"{RegionName(deed.Subject)}에서 빠져나왔다",
        DeedKind.Married => $"{PeopleText.With(PersonName(deed.Subject))} 혼인했다",
        DeedKind.Child => $"{PeopleText.Subject(PersonName(deed.Subject))} 태어났다",
        DeedKind.Crowned => $"{FactionName(deed.Subject)}의 군주가 되었다",
        DeedKind.NamedHeir => $"{PersonName(deed.Subject)}의 후계가 되었다",
        DeedKind.Recruited => $"{PeopleText.Object(FactionName(deed.Subject))} 섬기기 시작했다",
        DeedKind.Left => $"{PeopleText.Object(FactionName(deed.Subject))} 떠났다",
        DeedKind.Appointed => $"{PeopleText.Object(ArmyName(deed.Subject))} 맡았다",
        DeedKind.TookRegion => $"{PeopleText.Object(RegionName(deed.Subject))} 손에 넣었다",
        DeedKind.GotItem => $"{PeopleText.Object(ItemName(deed.Subject))} 얻었다",
        DeedKind.ScatteredOutlaws => $"{RegionName(deed.Subject)}에서 도적떼를 소탕했다",
        DeedKind.RaisedBand => $"{RegionName(deed.Subject)}에서 부대를 일으켰다",
        DeedKind.TookContract => $"{FactionName(deed.Subject)}의 의뢰를 받았다",
        DeedKind.SworeService => $"{PeopleText.Object(FactionName(deed.Subject))} 섬기기로 맹세했다",
        DeedKind.DidMission => $"{RegionName(deed.Subject)}에서 조정의 임무를 해냈다",
        DeedKind.FailedMission => $"{RegionName(deed.Subject)}의 임무를 그르쳤다",
        DeedKind.RoseInRank => $"{deed.Subject}품의 격에 올랐다",
        DeedKind.GotFief => $"{PeopleText.Object(RegionName(deed.Subject))} 봉토로 받았다",
        DeedKind.LostFief => $"봉토 {PeopleText.Object(RegionName(deed.Subject))} 잃었다",
        DeedKind.InheritedFief => $"봉토 {PeopleText.Object(RegionName(deed.Subject))} 물려받았다",
        DeedKind.SchemeDone => "꾸미던 일을 이루었다",
        DeedKind.PlotExposed => "음모가 드러났다",
        DeedKind.BrokeDown => $"마음이 무너졌다({IntrigueText.Afflictions((Affliction)deed.Subject)})",
        DeedKind.Deposed => $"{FactionName(deed.Subject)}의 옥좌에서 밀려났다",
        DeedKind.WonClaim => $"명분대로 {PeopleText.Object(RegionName(deed.Subject))} 되찾았다",
        DeedKind.TookLegacy => $"가문에 {IntrigueText.Legacy((LegacyTrack)deed.Subject)} 유산을 세웠다",
        DeedKind.TurnedOutlaw => $"{RegionName(deed.Subject)}에서 산으로 들어가 도적 두목이 되었다",
        DeedKind.Pardoned => $"{FactionName(deed.Subject)}의 사면을 받고 입조했다",
        DeedKind.JoinedCompany => $"{PersonName(deed.Subject)}의 길벗이 되었다",
        DeedKind.PartedWays => $"{PersonName(deed.Subject)}의 곁을 떠났다",
        DeedKind.TookCompanion => $"{PeopleText.Object(PersonName(deed.Subject))} 길벗으로 맞았다",
        DeedKind.SworeKinship => $"{PersonName(deed.Subject)}하고 의형제를 맺었다",
        _ => "가문을 세웠다",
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
    public string PeopleName(int people) => people >= 0 && people < World.PeopleCount ? World.FolkOf(people).Names.Ko : "낯선 겨레";

    /// <summary>Hires the people's band into the army; the sim checks village, standing, silver and room.</summary>
    public void HireBand(int armyId, ContentId people, int band) =>
        _simulation.Submit(new HireBandCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, People = people, Band = band });

    /// <summary>Sends the army's mercenary block at that index home.</summary>
    public void DismissBand(int armyId, int squad) =>
        _simulation.Submit(new DismissBandCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ArmyId = armyId, Squad = squad });

    public string RegionName(int region) => region >= 0 ? World.RegionData(region).Names.Ko : "들판";

    public string ArmyName(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null)
        {
            return $"{armyId}군";
        }

        return $"{ArmyLabel(armyId)}({army.Strength}명)";
    }

    /// <summary>An army's name without its strength: a court's army or levy, an outlaw band, or a captain's band.</summary>
    public string ArmyLabel(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null)
        {
            return $"{armyId}군";
        }

        if (army.Outlaw)
        {
            return army.General >= 0 ? $"{PersonName(army.General)} 패거리" : "도적떼";
        }

        if (army.Free)
        {
            string captain = army.General >= 0 ? PersonName(army.General) : "주인 없는";
            return army.Employer >= 0 ? $"{captain} 부대[{FactionName(army.Employer)} 의뢰]" : $"{captain} 부대";
        }

        return army.Militia ? $"{FactionName(army.Faction)} 민병" : $"{FactionName(army.Faction)} {army.Id + 1}군";
    }

    /// <summary>A person's full name in their culture's order, or "누군가" for a name the world no longer knows.</summary>
    public string PersonName(int characterId) => World.CharacterById(characterId)?.Name ?? "누군가";

    /// <summary>"봄 12일 07시" while the seasons turn, "12일 07시" when they do not.</summary>
    public string Clock(int tick)
    {
        (Season? season, int day) = World.SeasonAt(tick);
        string hour = $"{tick % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour:00}시";
        return season is null ? $"{tick / CampaignWorld.TicksPerDay + 1}일 {hour}" : $"{season.Names.Ko} {day + 1}일 {hour}";
    }

    private string MissionLine(CampaignEvent e) => (MissionKind)e.Value switch
    {
        MissionKind.HuntOutlaws => $"{RegionName(e.Region)} 근처의 도적떼 토벌",
        MissionKind.DriveOut => $"{RegionName(e.Region)}의 침입자 축출",
        MissionKind.Courier => $"{RegionName(e.Region)}까지 심부름",
        MissionKind.Escort => $"{RegionName(e.Region)}까지 호위",
        MissionKind.Introduce => $"{PersonName(e.CharacterB)} 천거",
        _ => $"{RegionName(e.Region)} 공략",
    };

    private static string ContractEndName(ContractEnd why) => why switch
    {
        ContractEnd.Expired => "기한이 찼다",
        ContractEnd.Unpaid => "급료가 끊겼다",
        ContractEnd.Quit => "스스로 떠났다",
        ContractEnd.Lost => "부대가 흩어졌다",
        _ => "입조했다",
    };

    private string Describe(CampaignEvent e)
    {
        string when = Clock(e.Tick);
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.FleetSailed => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} 배 {e.Amount}척으로 {where}에서 {RegionName(e.Value)}(으)로 출항했다",
            CampaignEventKind.FleetHeld => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {where}에서 배가 모자라 출항하지 못했다 (필요 {e.Amount}척)",
            CampaignEventKind.FleetLanded => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {where}에 상륙했다",
            CampaignEventKind.NavalBattle => $"{when} {where} 해전: {PeopleText.Subject(ArmyName(e.ArmyA))} {PeopleText.Object(ArmyName(e.ArmyB))} 꺾었다 (이긴 쪽 {e.Value}명, 진 쪽 {e.Amount}명 수장)",
            CampaignEventKind.Storm => $"{when} {where}에서 {PeopleText.Subject(ArmyName(e.ArmyA))} 폭풍을 만나 {e.Amount}명을 잃었다",
            CampaignEventKind.SeaLaneOpened => $"{when} {where}의 뱃길이 열렸다",
            CampaignEventKind.SeaExplored => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에 항해사를 보내 {e.Amount}곳을 새로 알았다",
            CampaignEventKind.ContinentSighted => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에서 {PeopleText.Object(World.Content.GetContinent(World.ContinentList[e.Value]).Names.Ko)} 발견했다",
            CampaignEventKind.TradeOpened => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}와(과) 교역을 텄다",
            CampaignEventKind.FleetRaised => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에 함대를 띄웠다: {ArmyName(e.ArmyA)} (배 {e.Amount}척)",
            CampaignEventKind.TradeCut => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}와(과)의 교역이 끊겼다",
            CampaignEventKind.BattleOpened => $"{when} {where}에서 조우: {ArmyName(e.ArmyA)} 대 {ArmyName(e.ArmyB)}",
            CampaignEventKind.BattleResolved => e.Faction >= 0
                ? $"{when} {where} 전투, {FactionName(e.Faction)} 승리: {ArmyName(e.ArmyA)} / {ArmyName(e.ArmyB)}"
                : $"{when} {where} 전투 무승부: {ArmyName(e.ArmyA)} / {ArmyName(e.ArmyB)}",
            CampaignEventKind.RegionCaptured => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PeopleText.Object(where)} 차지했다",
            CampaignEventKind.ArmyDestroyed => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {where}에서 사라졌다",
            CampaignEventKind.ArmyStarving => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {where}에서 굶주린다",
            CampaignEventKind.ArmyDisbanded => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {where}에서 해산해 징집병이 되었다",
            CampaignEventKind.MilitiaRaised => $"{when} {where}의 백성이 무기를 들었다: {ArmyName(e.ArmyA)}",
            CampaignEventKind.RaidBegun => $"{when} {PeopleText.Subject(ArmyName(e.ArmyA))} {PeopleText.Object(where)} 약탈하기 시작했다",
            CampaignEventKind.RegionPlundered => $"{when} {PeopleText.Subject(where)} {ArmyName(e.ArmyA)}에게 남김없이 털렸다",
            CampaignEventKind.ArmyMerged => $"{when} {PeopleText.Subject(ArmyLabel(e.ArmyA))} {where}에서 {ArmyName(e.ArmyB)}에 합류했다",
            CampaignEventKind.CharacterRecruited => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에서 {PeopleText.Object(PersonName(e.CharacterA))} 등용했다",
            CampaignEventKind.CharacterRefused => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 제안을 거절했다",
            CampaignEventKind.CharacterLeft => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {PeopleText.Object(FactionName(e.Faction))} 떠나 {where}에서 유랑을 시작했다",
            CampaignEventKind.CharacterAppointed => e.ArmyA >= 0
                ? $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {ArmyName(e.ArmyA)}의 장수가 되었다"
                : $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에 임명되었다",
            CampaignEventKind.Marriage => $"{when} {PeopleText.With(PersonName(e.CharacterA))} {PeopleText.Subject(PersonName(e.CharacterB))} {where}에서 혼인했다",
            CampaignEventKind.MarriageRefused => $"{when} {PeopleText.Subject(PersonName(e.CharacterB))} {PersonName(e.CharacterA)}의 청혼을 거절했다",
            CampaignEventKind.Birth => $"{when} {where}에서 {PeopleText.Subject(PersonName(e.CharacterB))} {PeopleText.Object(PersonName(e.CharacterA))} 낳았다",
            CampaignEventKind.ComingOfAge => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 성년이 되어 궁정에 들었다",
            CampaignEventKind.TwinsBorn => $"{when} {PeopleText.Subject(PersonName(e.People))} 쌍둥이 {PersonName(e.CharacterA)}·{PeopleText.Object(PersonName(e.CharacterB))} 낳았다",
            CampaignEventKind.BloodTraitBorn => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {PeopleText.Object(BloodText.Name(World, e.Value))} 타고 태어났다",
            CampaignEventKind.CharacterDied => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 세상을 떠났다",
            CampaignEventKind.CharacterFell => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {PeopleText.Object(ArmyName(e.ArmyA))} 이끌다 전사했다",
            CampaignEventKind.CharacterCaptured => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에서 {PeopleText.Object(PersonName(e.CharacterA))} 사로잡았다",
            CampaignEventKind.CharacterEscaped => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}(으)로 몸을 피했다",
            CampaignEventKind.CharacterReleased => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PeopleText.Object(PersonName(e.CharacterA))} 풀어주었다",
            CampaignEventKind.CharacterExecuted => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에서 {PeopleText.Object(PersonName(e.CharacterA))} 처형했다",
            CampaignEventKind.RulerSucceeded => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 새 군주가 되었다",
            CampaignEventKind.BandHired => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {where}에서 {PeopleName(e.People)} 용병단을 {ArmyName(e.ArmyA)}에 들였다",
            CampaignEventKind.BandDismissed => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PeopleName(e.People)} 용병단을 {ArmyName(e.ArmyA)}에서 내보냈다",
            CampaignEventKind.BandFell => $"{when} {ArmyName(e.ArmyA)}의 {PeopleName(e.People)} 용병단이 {where}에서 마지막 하나까지 쓰러졌다",
            CampaignEventKind.HeirNamed => $"{when} {PeopleText.Subject(PersonName(e.CharacterB))} {PeopleText.Object(PersonName(e.CharacterA))} 후계로 세웠다",
            CampaignEventKind.TruceSigned => $"{when} {PeopleText.With(FactionName(e.Faction))} {PeopleText.Subject(FactionName(e.Value))} 혼인으로 두 해의 휴전을 맺었다",
            CampaignEventKind.HouseRose => $"{when} {PersonName(e.CharacterA)}의 가문이 {PeopleText.RankName((HouseRank)e.Value)}의 반열에 올랐다",
            CampaignEventKind.ItemFound => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {PeopleText.Object(ItemName(e.Value))} 얻었다",
            CampaignEventKind.ItemGiven => $"{when} {PeopleText.Subject(PersonName(e.CharacterB))} {PersonName(e.CharacterA)}에게 {PeopleText.Object(ItemName(e.Value))} 내렸다",
            CampaignEventKind.ItemTaken => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 패한 {PersonName(e.CharacterB)}에게서 {PeopleText.Object(ItemName(e.Value))} 빼앗았다",
            CampaignEventKind.ItemInherited => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 세상을 떠난 {PersonName(e.CharacterB)}의 {PeopleText.Object(ItemName(e.Value))} 물려받았다",
            CampaignEventKind.WarDeclared => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}에 전쟁을 선포했다",
            CampaignEventKind.PeaceOffered => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}에 화친을 청했다{(e.Amount > 0 ? $" (은 {e.Amount})" : string.Empty)}",
            CampaignEventKind.PeaceMade => $"{when} {PeopleText.With(FactionName(e.Faction))} {PeopleText.Subject(FactionName(e.Value))} 화친을 맺고 한 해의 휴전에 들어갔다{(e.Amount > 0 ? $" (은 {e.Amount})" : string.Empty)}",
            CampaignEventKind.AllianceOffered => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}에 동맹을 청했다",
            CampaignEventKind.AllianceFormed => $"{when} {PeopleText.With(FactionName(e.Faction))} {PeopleText.Subject(FactionName(e.Value))} 동맹을 맺었다",
            CampaignEventKind.AllianceBroken => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}과의 동맹을 깨뜨렸다",
            CampaignEventKind.GiftSent => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}에 은 {e.Amount}을 선물로 보냈다",
            CampaignEventKind.RansomOffered => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PersonName(e.CharacterA)}의 몸값으로 은 {e.Amount}을 {FactionName(e.Value)}에 요구했다",
            CampaignEventKind.RansomPaid => $"{when} {PeopleText.Subject(FactionName(e.Faction))} 은 {e.Amount}을 치르고 {PeopleText.Object(PersonName(e.CharacterA))} 되찾았다",
            CampaignEventKind.OfferRefused => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {FactionName(e.Value)}의 {PeopleText.ActionName((DiplomaticAction)e.Amount)} 제안을 물리쳤다",
            CampaignEventKind.OfferLapsed => $"{when} {FactionName(e.Value)}의 {PeopleText.ActionName((DiplomaticAction)e.Amount)} 제안이 답을 듣지 못하고 지나갔다",
            CampaignEventKind.OutlawsGathered => $"{when} {where}에 도적 {e.Amount}명이 모여들었다{(e.CharacterA >= 0 ? $"; {PeopleText.Subject(PersonName(e.CharacterA))} 두목이 되었다" : string.Empty)}",
            CampaignEventKind.OutlawsScattered => $"{when} {PeopleText.Subject(ArmyName(e.ArmyB))} {where}에서 {(e.CharacterB >= 0 ? PersonName(e.CharacterB) + " 패거리를" : "도적떼를")} 흩어버렸다; {PeopleText.Subject(e.CharacterA >= 0 ? PersonName(e.CharacterA) : FactionName(e.Faction))} 은 {e.Amount}을 거두었다",
            CampaignEventKind.TurnedOutlaw => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {e.Amount}명을 이끌고 산으로 들어갔다",
            CampaignEventKind.Pardoned => $"{when} {PeopleText.Subject(FactionName(e.Faction))} 두목 {PeopleText.Object(PersonName(e.CharacterA))} 은 {e.Amount}에 사면하고 {PersonName(e.CharacterB)} 앞에서 받아들였다",
            CampaignEventKind.Arrived => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에 닿았다",
            CampaignEventKind.CompanionJoined => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {PersonName(e.CharacterB)}의 길벗이 되었다{(e.Amount > 0 ? $" (은 {e.Amount})" : string.Empty)}",
            CampaignEventKind.CompanionRefused => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {PersonName(e.CharacterB)}의 길벗이 되기를 마다했다",
            CampaignEventKind.CompanionLeft => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {PersonName(e.CharacterB)}의 곁을 떠났다 ({PeopleText.Parting((CompanionParting)e.Value)})",
            CampaignEventKind.SwornKinship => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {PersonName(e.CharacterB)}하고 의형제를 맺었다",
            CampaignEventKind.BandRaised => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {e.Amount}명을 모아 부대를 일으켰다",
            CampaignEventKind.BandGrew => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 {e.Amount}명을 더 모았다",
            CampaignEventKind.ContractSigned => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PersonName(e.CharacterA)}의 부대와 {e.Value}일, 하루 은 {e.Amount}의 의뢰를 맺었다",
            CampaignEventKind.ContractEnded => $"{when} {PersonName(e.CharacterA)}의 부대가 {FactionName(e.Faction)}의 의뢰에서 벗어났다 ({ContractEndName((ContractEnd)e.Value)})",
            CampaignEventKind.Deserted => $"{when} {PersonName(e.CharacterA)}의 부대에서 급료를 못 받은 {e.Amount}명이 달아났다",
            CampaignEventKind.FieldRansom => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PersonName(e.CharacterB)}에게 은 {e.Amount}을 치르고 {PeopleText.Object(PersonName(e.CharacterA))} 되찾았다",
            CampaignEventKind.EnteredService => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {PersonName(e.CharacterB)} 앞에서 {FactionName(e.Faction)}에 충성을 맹세했다{(e.ArmyA >= 0 ? " (부대와 함께)" : string.Empty)}",
            CampaignEventKind.MissionPosted => $"{when} {PeopleText.Subject(FactionName(e.Faction))} 임무를 내걸었다: {MissionLine(e)} (은 {e.Amount}){(e.CharacterA >= 0 ? $" — {PersonName(e.CharacterA)}에게 이어진 임무" : string.Empty)}",
            CampaignEventKind.MissionTaken => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 임무를 맡았다: {MissionLine(e)}",
            CampaignEventKind.MissionDone => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 임무({MissionLine(e)})를 해내고 은 {e.Amount}을 받았다",
            CampaignEventKind.MissionFailed => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 임무({MissionLine(e)})를 {(e.Amount > 0 ? "스스로 내려놓았다" : "기한 안에 해내지 못했다")}",
            CampaignEventKind.MissionWithdrawn => $"{when} {PeopleText.Subject(FactionName(e.Faction))} 임무({MissionLine(e)})를 거두었다",
            CampaignEventKind.Promoted => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {FactionName(e.Faction)}의 {RankTitle(e.Faction, e.Value)}에 올랐다",
            CampaignEventKind.FiefGranted => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PersonName(e.CharacterA)}에게 {PeopleText.Object(RegionName(e.Region))} 봉토로 내렸다",
            CampaignEventKind.FiefLost => (FiefLoss)e.Value switch
            {
                FiefLoss.Conquered => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 봉토 {PeopleText.Object(RegionName(e.Region))} 적에게 잃었다",
                FiefLoss.Left => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 궁정을 떠나며 봉토 {PeopleText.Object(RegionName(e.Region))} 내놓았다",
                _ => $"{when} {PersonName(e.CharacterA)}의 봉토 {PeopleText.Subject(RegionName(e.Region))} 이을 사람 없이 조정에 돌아갔다",
            },
            CampaignEventKind.FiefInherited => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} 세상을 떠난 {PersonName(e.CharacterB)}의 봉토 {PeopleText.Object(RegionName(e.Region))} 물려받았다",
            CampaignEventKind.SchemeStarted => $"{when} 음모를 꾸미기 시작했다: {SchemeLine(e)}",
            CampaignEventKind.SchemeSucceeded => $"{when} 음모가 이루어졌다: {SchemeLine(e)}",
            CampaignEventKind.SchemeFailed => $"{when} 음모가 수포로 돌아갔다: {SchemeLine(e)}",
            CampaignEventKind.SchemeExposed => $"{when} {PersonName(e.CharacterA)}의 음모가 드러났다: {SchemeLine(e)}",
            CampaignEventKind.Murdered => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {where}에서 의문의 죽음을 맞았다",
            CampaignEventKind.SecretUncovered => $"{when} 첩보 담당 {PeopleText.Subject(PersonName(e.CharacterB))} {PersonName(e.CharacterA)}의 비밀({IntrigueText.Secret((SecretKind)e.Value)})을 캐냈다",
            CampaignEventKind.SecretExposed => $"{when} {PersonName(e.CharacterA)}의 비밀이 세상에 드러났다: {IntrigueText.Secret((SecretKind)e.Value)}",
            CampaignEventKind.HookUsed => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {PersonName(e.CharacterB)}의 약점을 쥐고 {IntrigueText.Demand((HookDemand)e.Value)}했다",
            CampaignEventKind.StressBreak => $"{when} {PersonName(e.CharacterA)}의 마음이 무너졌다{(e.Value != 0 ? $" ({IntrigueText.Afflictions((Affliction)e.Value)})" : string.Empty)}",
            CampaignEventKind.ClaimGained => $"{when} {PeopleText.Subject(e.CharacterA >= 0 ? PersonName(e.CharacterA) : FactionName(e.Faction))} {(e.Value == (int)ClaimKind.Throne ? FactionName(e.Faction) + "의 옥좌" : where)}에 대한 {IntrigueText.Claim((ClaimKind)e.Value)} 명분을 얻었다",
            CampaignEventKind.ClaimPressed => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PeopleText.Object(where)} 내세워 {FactionName(e.Value)}에 명분 전쟁을 일으켰다",
            CampaignEventKind.ClaimWon => $"{when} {PeopleText.Subject(FactionName(e.Faction))} 명분대로 {PeopleText.Object(where)} 되찾고 {FactionName(e.Value)}과의 전쟁을 끝냈다",
            CampaignEventKind.SpymasterAppointed => $"{when} {PeopleText.Subject(FactionName(e.Faction))} {PeopleText.Object(PersonName(e.CharacterA))} 첩보 담당으로 세웠다",
            CampaignEventKind.FactionFormed => $"{when} {FactionName(e.Faction)} 궁정에 {IntrigueText.Faction((CourtFactionKind)e.Value)}가 생겼다 (우두머리 {PersonName(e.CharacterA)})",
            CampaignEventKind.FactionDemand => $"{when} {FactionName(e.Faction)}의 {IntrigueText.Faction((CourtFactionKind)e.Value)}가 군주에게 요구를 들이밀었다",
            CampaignEventKind.FactionAnswered => $"{when} {PeopleText.Subject(PersonName(e.CharacterB))} {IntrigueText.Faction((CourtFactionKind)e.Amount)}의 요구를 {(e.Value == 1 ? "받아들였다" : "물리쳤다")}",
            CampaignEventKind.Revolt => $"{when} {FactionName(e.Faction)}에서 {IntrigueText.Faction((CourtFactionKind)e.Amount)}가 들고일어났다: {(e.Value == 1 ? "반란 성공" : "진압됨")}",
            CampaignEventKind.LegacyUnlocked => $"{when} {PersonName(e.CharacterA)}의 가문이 {IntrigueText.Legacy((LegacyTrack)e.Value)} {e.Amount}단계 유산을 세웠다",
            CampaignEventKind.CourtEventFired => $"{when} {(e.Faction < 0 ? "길 위의 사건" : "궁정 사건")}: {(e.Value >= 0 && e.Value < World.CourtEventDefs.Count ? World.CourtEventDefs[e.Value].Names.Ko : "?")}{(e.Faction < 0 && e.CharacterA == HeroId ? " · C 곁의 사람에서 1~4로 답한다" : string.Empty)}",
            CampaignEventKind.CourtEventChosen => $"{when} {PeopleText.Subject(PersonName(e.CharacterA))} {(e.Amount >= 0 && e.Amount < World.CourtEventDefs.Count && e.Value < World.CourtEventDefs[e.Amount].Options.Count ? World.CourtEventDefs[e.Amount].Options[e.Value].Names.Ko : "?")} 쪽을 택했다",
            _ => DescribeRealm(e, when) ?? $"{when} {e.Kind}",
        };
    }
}
