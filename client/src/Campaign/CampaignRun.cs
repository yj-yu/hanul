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
public sealed class CampaignRun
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
            _chronicle.Add(Describe(e));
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

    /// <summary>The person takes an open errand of the court they act for; the hero for themselves, a court for its own general.</summary>
    public void TakeMission(int characterId, int missionId)
    {
        _simulation.Submit(new TakeMissionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, MissionId = missionId });
    }

    public void AbandonMission(int characterId, int missionId)
    {
        _simulation.Submit(new AbandonMissionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, MissionId = missionId });
    }

    /// <summary>The court grants one of its regions in fief.</summary>
    public void GrantFief(int characterId, int region)
    {
        _simulation.Submit(new GrantFiefCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = characterId, Region = region });
    }

    /// <summary>What an errand is about, in a few words: the region, or the outlaws and where they were last seen.</summary>
    public string MissionTarget(Mission mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Kind != MissionKind.HuntOutlaws)
        {
            return RegionName(mission.Region);
        }

        Army? band = World.ArmyById(mission.TargetArmy);
        int at = band is { IsAlive: true, Node: >= 0 } ? band.Node : mission.Region;
        return Loc.F("{0} 근처 도적 {1}명", RegionName(at), band?.Strength ?? 0);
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

    public string FactionName(int faction) => faction >= 0 && faction < World.Factions.Count ? World.Factions[faction].Names.Local() : Loc.T("무주");

    /// <summary>A culture's Korean name, or its id when the content does not know it.</summary>
    public string CultureName(ContentId culture) => Content.TryGetCulture(culture, out Culture? found) && found is not null ? found.Names.Local() : culture.ToString();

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
            return Loc.T("도적떼");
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
        _ => Loc.F("{0} 공략", RegionName(e.Region)),
    };

    private static string ContractEndName(ContractEnd why) => why switch
    {
        ContractEnd.Expired => Loc.T("기한이 찼다"),
        ContractEnd.Unpaid => Loc.T("급료가 끊겼다"),
        ContractEnd.Quit => Loc.T("스스로 떠났다"),
        _ => Loc.T("입조했다"),
    };

    private string Describe(CampaignEvent e)
    {
        string when = Clock(e.Tick);
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.BattleOpened => Loc.F("{0} {1}에서 조우: {2} 대 {3}", when, where, ArmyName(e.ArmyA), ArmyName(e.ArmyB)),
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
            CampaignEventKind.Marriage => Loc.F("{0} {1} {2} {3}에서 혼인했다", when, PeopleText.With(PersonName(e.CharacterA)), PeopleText.Subject(PersonName(e.CharacterB)), where),
            CampaignEventKind.MarriageRefused => Loc.F("{0} {1} {2}의 청혼을 거절했다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA)),
            CampaignEventKind.Birth => Loc.F("{0} {1}에서 {2} {3} 낳았다", when, where, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.ComingOfAge => Loc.F("{0} {1} 성년이 되어 궁정에 들었다", when, PeopleText.Subject(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterDied => Loc.F("{0} {1} {2}에서 세상을 떠났다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.CharacterFell => Loc.F("{0} {1} {2}에서 {3} 이끌다 전사했다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(ArmyName(e.ArmyA))),
            CampaignEventKind.CharacterCaptured => Loc.F("{0} {1} {2}에서 {3} 사로잡았다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterEscaped => Loc.F("{0} {1} {2}(으)로 몸을 피했다", when, PeopleText.Subject(PersonName(e.CharacterA)), where),
            CampaignEventKind.CharacterReleased => Loc.F("{0} {1} {2} 풀어주었다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.CharacterExecuted => Loc.F("{0} {1} {2}에서 {3} 처형했다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.RulerSucceeded => Loc.F("{0} {1} {2}의 새 군주가 되었다", when, PeopleText.Subject(PersonName(e.CharacterA)), FactionName(e.Faction)),
            CampaignEventKind.BandHired => Loc.F("{0} {1} {2}에서 {3} 용병단을 {4}에 들였다", when, PeopleText.Subject(FactionName(e.Faction)), where, PeopleName(e.People), ArmyName(e.ArmyA)),
            CampaignEventKind.BandDismissed => Loc.F("{0} {1} {2} 용병단을 {3}에서 내보냈다", when, PeopleText.Subject(FactionName(e.Faction)), PeopleName(e.People), ArmyName(e.ArmyA)),
            CampaignEventKind.BandFell => Loc.F("{0} {1}의 {2} 용병단이 {3}에서 마지막 하나까지 쓰러졌다", when, ArmyName(e.ArmyA), PeopleName(e.People), where),
            CampaignEventKind.HeirNamed => Loc.F("{0} {1} {2} 후계로 세웠다", when, PeopleText.Subject(PersonName(e.CharacterB)), PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.TruceSigned => Loc.F("{0} {1} {2} 혼인으로 두 해의 휴전을 맺었다", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value))),
            CampaignEventKind.HouseRose => Loc.F("{0} {1}의 가문이 {2}의 반열에 올랐다", when, PersonName(e.CharacterA), PeopleText.RankName((HouseRank)e.Value)),
            CampaignEventKind.ItemFound => Loc.F("{0} {1} {2}에서 {3} 얻었다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.ItemGiven => Loc.F("{0} {1} {2}에게 {3} 내렸다", when, PeopleText.Subject(PersonName(e.CharacterB)), PersonName(e.CharacterA), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.ItemTaken => Loc.F("{0} {1} 패한 {2}에게서 {3} 빼앗았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.ItemInherited => Loc.F("{0} {1} 세상을 떠난 {2}의 {3} 물려받았다", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), PeopleText.Object(ItemName(e.Value))),
            CampaignEventKind.WarDeclared => Loc.F("{0} {1} {2}에 전쟁을 선포했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.PeaceOffered => Loc.F("{0} {1} {2}에 화친을 청했다{3}", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), (e.Amount > 0 ? Loc.F(" (은 {0})", e.Amount) : string.Empty)),
            CampaignEventKind.PeaceMade => Loc.F("{0} {1} {2} 화친을 맺고 한 해의 휴전에 들어갔다{3}", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value)), (e.Amount > 0 ? Loc.F(" (은 {0})", e.Amount) : string.Empty)),
            CampaignEventKind.AllianceOffered => Loc.F("{0} {1} {2}에 동맹을 청했다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.AllianceFormed => Loc.F("{0} {1} {2} 동맹을 맺었다", when, PeopleText.With(FactionName(e.Faction)), PeopleText.Subject(FactionName(e.Value))),
            CampaignEventKind.AllianceBroken => Loc.F("{0} {1} {2}과의 동맹을 깨뜨렸다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value)),
            CampaignEventKind.GiftSent => Loc.F("{0} {1} {2}에 은 {3}을 선물로 보냈다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), e.Amount),
            CampaignEventKind.RansomOffered => Loc.F("{0} {1} {2}의 몸값으로 은 {3}을 {4}에 요구했다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), e.Amount, FactionName(e.Value)),
            CampaignEventKind.RansomPaid => Loc.F("{0} {1} 은 {2}을 치르고 {3} 되찾았다", when, PeopleText.Subject(FactionName(e.Faction)), e.Amount, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.OfferRefused => Loc.F("{0} {1} {2}의 {3} 제안을 물리쳤다", when, PeopleText.Subject(FactionName(e.Faction)), FactionName(e.Value), PeopleText.ActionName((DiplomaticAction)e.Amount)),
            CampaignEventKind.OfferLapsed => Loc.F("{0} {1}의 {2} 제안이 답을 듣지 못하고 지나갔다", when, FactionName(e.Value), PeopleText.ActionName((DiplomaticAction)e.Amount)),
            CampaignEventKind.OutlawsGathered => Loc.F("{0} {1}에 도적 {2}명이 모여들었다", when, where, e.Amount),
            CampaignEventKind.OutlawsScattered => Loc.F("{0} {1} {2}에서 도적떼를 흩어버렸다; {3} 은 {4}을 거두었다", when, PeopleText.Subject(ArmyName(e.ArmyB)), where, PeopleText.Subject(e.CharacterA >= 0 ? PersonName(e.CharacterA) : FactionName(e.Faction)), e.Amount),
            CampaignEventKind.BandRaised => Loc.F("{0} {1} {2}에서 {3}명을 모아 부대를 일으켰다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.BandGrew => Loc.F("{0} {1} {2}에서 {3}명을 더 모았다", when, PeopleText.Subject(PersonName(e.CharacterA)), where, e.Amount),
            CampaignEventKind.ContractSigned => Loc.F("{0} {1} {2}의 부대와 {3}일, 하루 은 {4}의 의뢰를 맺었다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterA), e.Value, e.Amount),
            CampaignEventKind.ContractEnded => Loc.F("{0} {1}의 부대가 {2}의 의뢰에서 벗어났다 ({3})", when, PersonName(e.CharacterA), FactionName(e.Faction), ContractEndName((ContractEnd)e.Value)),
            CampaignEventKind.Deserted => Loc.F("{0} {1}의 부대에서 급료를 못 받은 {2}명이 달아났다", when, PersonName(e.CharacterA), e.Amount),
            CampaignEventKind.FieldRansom => Loc.F("{0} {1} {2}에게 은 {3}을 치르고 {4} 되찾았다", when, PeopleText.Subject(FactionName(e.Faction)), PersonName(e.CharacterB), e.Amount, PeopleText.Object(PersonName(e.CharacterA))),
            CampaignEventKind.EnteredService => Loc.F("{0} {1} {2} 앞에서 {3}에 충성을 맹세했다{4}", when, PeopleText.Subject(PersonName(e.CharacterA)), PersonName(e.CharacterB), FactionName(e.Faction), (e.ArmyA >= 0 ? Loc.T(" (부대와 함께)") : string.Empty)),
            CampaignEventKind.MissionPosted => Loc.F("{0} {1} 임무를 내걸었다: {2} (은 {3})", when, PeopleText.Subject(FactionName(e.Faction)), MissionLine(e), e.Amount),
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
            _ => $"{when} {e.Kind}",
        };
    }
}
