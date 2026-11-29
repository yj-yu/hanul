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
    private readonly List<string> _chronicle = new();
    private readonly List<CampaignEvent> _fresh = new();
    private readonly HashSet<int> _answeredBattles = new();
    private double _accumulator;
    private int _sequence;
    private int _hostSequence;

    public CampaignRun(ContentDatabase content, CampaignSetup setup, int playerFaction, bool autoplay)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        PlayerFaction = playerFaction;
        Autoplay = autoplay;
        FightOwnBattles = !autoplay;
        _simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        for (int f = 0; f < World.Factions.Count; f++)
        {
            if (autoplay || f != playerFaction)
            {
                _commanders.Add(new CampaignAi(f, playerId: f));
            }
        }
    }

    public ContentDatabase Content { get; }

    public CampaignSetup Setup { get; }

    public CampaignWorld World => _simulation.World;

    public int PlayerFaction { get; }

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
            if (FightOwnBattles && !_answeredBattles.Contains(pending[i].Id) && Involves(pending[i], PlayerFaction))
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

        foreach (CampaignAi ai in _commanders)
        {
            foreach (SimCommand command in ai.Think(world))
            {
                _simulation.Submit(command);
            }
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
        _simulation.Submit(new ArmyMoveCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId, Target = target });
    }

    public void Halt(int armyId)
    {
        _simulation.Submit(new ArmyHaltCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId });
    }

    public void Pursue(int armyId, int targetArmyId)
    {
        _simulation.Submit(new ArmyPursueCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId, TargetArmyId = targetArmyId });
    }

    public void Raid(int armyId)
    {
        _simulation.Submit(new ArmyRaidCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId });
    }

    public void Merge(int armyId, int intoArmyId)
    {
        _simulation.Submit(new ArmyMergeCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId, IntoArmyId = intoArmyId });
    }

    public bool Involves(PendingBattle battle, int faction)
    {
        ArgumentNullException.ThrowIfNull(battle);
        return World.ArmyById(battle.ArmyA)?.Faction == faction || World.ArmyById(battle.ArmyB)?.Faction == faction;
    }

    public string FactionName(int faction) => faction >= 0 && faction < World.Factions.Count ? World.Factions[faction].Names.Ko : "무주";

    /// <summary>A culture's Korean name, or its id when the content does not know it.</summary>
    public string CultureName(ContentId culture) => Content.TryGetCulture(culture, out Culture? found) && found is not null ? found.Names.Ko : culture.ToString();

    /// <summary>Sends envoys to a drifter; the world answers with a CharacterRecruited or CharacterRefused event.</summary>
    public void Recruit(int characterId)
    {
        _simulation.Submit(new RecruitCharacterCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = characterId });
    }

    /// <summary>Makes someone a general of an army, a governor of a region, or a plain courtier again.</summary>
    public void Appoint(int characterId, CharacterPost post, int target)
    {
        _simulation.Submit(new AppointCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = characterId, Post = post, Target = target });
    }

    public void Propose(int characterId, int spouseId)
    {
        _simulation.Submit(new ProposeMarriageCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = characterId, SpouseId = spouseId });
    }

    /// <summary>The ruler names one of their blood or house heir to the seat.</summary>
    public void NameHeir(int characterId)
    {
        _simulation.Submit(new NameHeirCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = characterId });
    }

    public void Educate(int childId, Ability focus)
    {
        _simulation.Submit(new EducateCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = childId, Focus = focus });
    }

    public void DecidePrisoner(int characterId, PrisonerFate fate)
    {
        _simulation.Submit(new PrisonerCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, CharacterId = characterId, Fate = fate });
    }

    /// <summary>Korean name of a people by world index; a stranger's name for anything else.</summary>
    public string PeopleName(int people) => people >= 0 && people < World.PeopleCount ? World.FolkOf(people).Names.Ko : "낯선 겨레";

    /// <summary>Hires the people's band into the army; the sim checks village, standing, silver and room.</summary>
    public void HireBand(int armyId, ContentId people, int band) =>
        _simulation.Submit(new HireBandCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId, People = people, Band = band });

    /// <summary>Sends the army's mercenary block at that index home.</summary>
    public void DismissBand(int armyId, int squad) =>
        _simulation.Submit(new DismissBandCommand { Tick = World.Tick, PlayerId = PlayerFaction, Sequence = _sequence++, ArmyId = armyId, Squad = squad });

    public string RegionName(int region) => region >= 0 ? World.RegionData(region).Names.Ko : "들판";

    public string ArmyName(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        if (army is null)
        {
            return $"{armyId}군";
        }

        return army.Militia
            ? $"{FactionName(army.Faction)} 민병({army.Strength}명)"
            : $"{FactionName(army.Faction)} {army.Id + 1}군({army.Strength}명)";
    }

    /// <summary>An army's name without its strength, for one that has just merged away.</summary>
    public string ArmyLabel(int armyId)
    {
        Army? army = World.ArmyById(armyId);
        return army is null ? $"{armyId}군" : army.Militia ? $"{FactionName(army.Faction)} 민병" : $"{FactionName(army.Faction)} {army.Id + 1}군";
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

    private string Describe(CampaignEvent e)
    {
        string when = Clock(e.Tick);
        string where = RegionName(e.Region);
        return e.Kind switch
        {
            CampaignEventKind.BattleOpened => $"{when} {where}에서 조우: {ArmyName(e.ArmyA)} 대 {ArmyName(e.ArmyB)}",
            CampaignEventKind.BattleResolved => e.Faction >= 0
                ? $"{when} {where} 전투, {FactionName(e.Faction)} 승리: {ArmyName(e.ArmyA)} / {ArmyName(e.ArmyB)}"
                : $"{when} {where} 전투 무승부: {ArmyName(e.ArmyA)} / {ArmyName(e.ArmyB)}",
            CampaignEventKind.RegionCaptured => $"{when} {FactionName(e.Faction)}이(가) {where}을(를) 차지했다",
            CampaignEventKind.ArmyDestroyed => $"{when} {ArmyName(e.ArmyA)}이(가) {where}에서 사라졌다",
            CampaignEventKind.ArmyStarving => $"{when} {ArmyName(e.ArmyA)}이(가) {where}에서 굶주린다",
            CampaignEventKind.ArmyDisbanded => $"{when} {ArmyName(e.ArmyA)}이(가) {where}에서 해산해 징집병이 되었다",
            CampaignEventKind.MilitiaRaised => $"{when} {where}의 백성이 무기를 들었다: {ArmyName(e.ArmyA)}",
            CampaignEventKind.RaidBegun => $"{when} {ArmyName(e.ArmyA)}이(가) {where}을(를) 약탈하기 시작했다",
            CampaignEventKind.RegionPlundered => $"{when} {where}이(가) {ArmyName(e.ArmyA)}에게 남김없이 털렸다",
            CampaignEventKind.ArmyMerged => $"{when} {ArmyLabel(e.ArmyA)}이(가) {where}에서 {ArmyName(e.ArmyB)}에 합류했다",
            CampaignEventKind.CharacterRecruited => $"{when} {FactionName(e.Faction)}이(가) {where}에서 {PersonName(e.CharacterA)}을(를) 등용했다",
            CampaignEventKind.CharacterRefused => $"{when} {PersonName(e.CharacterA)}이(가) {FactionName(e.Faction)}의 제안을 거절했다",
            CampaignEventKind.CharacterLeft => $"{when} {PersonName(e.CharacterA)}이(가) {FactionName(e.Faction)}을(를) 떠나 {where}에서 유랑을 시작했다",
            CampaignEventKind.CharacterAppointed => e.ArmyA >= 0
                ? $"{when} {PersonName(e.CharacterA)}이(가) {ArmyName(e.ArmyA)}의 장수가 되었다"
                : $"{when} {PersonName(e.CharacterA)}이(가) {where}에 임명되었다",
            CampaignEventKind.Marriage => $"{when} {PersonName(e.CharacterA)}과(와) {PersonName(e.CharacterB)}이(가) {where}에서 혼인했다",
            CampaignEventKind.MarriageRefused => $"{when} {PersonName(e.CharacterB)}이(가) {PersonName(e.CharacterA)}의 청혼을 거절했다",
            CampaignEventKind.Birth => $"{when} {where}에서 {PersonName(e.CharacterB)}이(가) {PersonName(e.CharacterA)}을(를) 낳았다",
            CampaignEventKind.ComingOfAge => $"{when} {PersonName(e.CharacterA)}이(가) 성년이 되어 궁정에 들었다",
            CampaignEventKind.CharacterDied => $"{when} {PersonName(e.CharacterA)}이(가) {where}에서 세상을 떠났다",
            CampaignEventKind.CharacterFell => $"{when} {PersonName(e.CharacterA)}이(가) {where}에서 {ArmyName(e.ArmyA)}을(를) 이끌다 전사했다",
            CampaignEventKind.CharacterCaptured => $"{when} {FactionName(e.Faction)}이(가) {where}에서 {PersonName(e.CharacterA)}을(를) 사로잡았다",
            CampaignEventKind.CharacterEscaped => $"{when} {PersonName(e.CharacterA)}이(가) {where}(으)로 몸을 피했다",
            CampaignEventKind.CharacterReleased => $"{when} {FactionName(e.Faction)}이(가) {PersonName(e.CharacterA)}을(를) 풀어주었다",
            CampaignEventKind.CharacterExecuted => $"{when} {FactionName(e.Faction)}이(가) {where}에서 {PersonName(e.CharacterA)}을(를) 처형했다",
            CampaignEventKind.RulerSucceeded => $"{when} {PersonName(e.CharacterA)}이(가) {FactionName(e.Faction)}의 새 군주가 되었다",
            CampaignEventKind.BandHired => $"{when} {FactionName(e.Faction)}이(가) {where}에서 {PeopleName(e.People)} 용병단을 {ArmyName(e.ArmyA)}에 들였다",
            CampaignEventKind.BandDismissed => $"{when} {FactionName(e.Faction)}이(가) {PeopleName(e.People)} 용병단을 {ArmyName(e.ArmyA)}에서 내보냈다",
            CampaignEventKind.BandFell => $"{when} {ArmyName(e.ArmyA)}의 {PeopleName(e.People)} 용병단이 {where}에서 마지막 하나까지 쓰러졌다",
            CampaignEventKind.HeirNamed => $"{when} {PersonName(e.CharacterB)}이(가) {PersonName(e.CharacterA)}을(를) 후계로 세웠다",
            CampaignEventKind.TruceSigned => $"{when} {FactionName(e.Faction)}과(와) {FactionName(e.Value)}이(가) 혼인으로 두 해의 휴전을 맺었다",
            CampaignEventKind.HouseRose => $"{when} {PersonName(e.CharacterA)}의 가문이 {PeopleText.RankName((HouseRank)e.Value)}의 반열에 올랐다",
            _ => $"{when} {e.Kind}",
        };
    }
}
