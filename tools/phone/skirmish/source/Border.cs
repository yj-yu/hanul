using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

internal record ConstructionView(int Paid, int Refund, int Hold, bool Raided);
internal record TownView(int Id, string Name, int X, int Y, int Terrain, int Owner, bool Capital,
    int Food, int Recruits, int Order, int Walls, int Development, int Income, int Capturing,
    int[] Links, bool CanRaise, int Price, string[] Buildings, string Project, int Days,
    int Governor, string Official, int TargetOrder, int Recruitment, int Capacity, int Hurry, int Capture, bool Sea, int Muster, ConstructionView? Work);
internal record ForceView(int Id, int Side, int Culture, string Leader, int Valour, int Command, int Strength,
    int Maximum, int Node, int Area, int Edge, int Food, int Morale, int Fatigue, bool Militia, bool Acting,
    int State, double X, double Y, int[] Path, int Commander, FaceView? Portrait, int Arrival,
    int FatigueAtGoal, int? Hungry, int Hp, int Attack, int Defense, int Victories, int Allegiance, bool Outlaw);
internal record ProjectView(int Id, string Name, int Price, int Days, string Detail, bool Available, int Upkeep, string Effects);
internal record EngagementView(int Id, int Region, int Ally, int Rival, bool Siege, bool Playable, int Weather, PledgeView[] Pledges);
internal record RealmView(int Tick, int Seed, int Seat, int Side, string Season, int Day, int Hour, int Victor,
    int Silver, int Tax, int Limit, TownView[] Towns, ForceView[] Armies, EngagementView? Encounter,
    bool Continent, NationView[] Nations, AccountView Ledger, int Date, int Goal, int MinDay, int VictoryType,
    int[] Affairs, int[] Offers, int Learned, string Study, int TotalStudies, int RaiseMinimum, DecisionView[] Decisions,
    int StudyId, int[] KnownStudies);
internal record SkillView(string Name, string Description, int Cost, int Rank);
internal record ClashResult(int Winner, int SideA, int SideB, int Region, int A, int B, int Left, int Right, PledgeResult? Pledge = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RealmView))]
[JsonSerializable(typeof(ProjectView[]))]
[JsonSerializable(typeof(ClashResult))]
[JsonSerializable(typeof(SkillView[]))]
[JsonSerializable(typeof(OfficerCard))]
[JsonSerializable(typeof(CourtView))]
[JsonSerializable(typeof(MarchBriefing[]))]
[JsonSerializable(typeof(DraftView))]
internal partial class ViewJson : JsonSerializerContext { }

internal static partial class Program
{
    private const string Left = "core:culture/hanmoe";
    private const string Right = "core:culture/cheonwon";
    private static ContentDatabase? _full;
    private static Simulation<CampaignWorld> _realm = null!;
    private static CampaignWorld Land => _realm.World;
    private static int _ruler, _id;
    private static bool _continent;
    private static CampaignAi[] _rivals = [];
    private static CampaignAi _deputy = null!;
    private static BandsAi _bands = null!;
    private static int _fieldId = -1;
    private static bool _reverse;

    [JSExport]
    public static void LoadBorderAssets(byte[] bytes)
    {
        if (_full is not null)
        {
            return;
        }

        using var zip = new ZipArchive(new MemoryStream(bytes, false));
        var record = zip.GetEntry("catalogue-v1.bin");
        if (record is null || record.Length is < 4 or > 32000000)
        {
            throw new InvalidDataException("Invalid campaign catalogue.");
        }
        var block = new byte[record.Length];
        using var data = record.Open();
        data.ReadExactly(block);
        int count = BinaryPrimitives.ReadInt32LittleEndian(block);
        if (count is < 1 or > 30000)
        {
            throw new InvalidDataException("Invalid record count.");
        }
        var files = new ContentFile[count];
        int cursor = 4;
        for (int i = 0; i < files.Length; i++)
        {
            int chars = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(cursor));
            int length = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(cursor + 2));
            cursor += 6;
            string name = Encoding.UTF8.GetString(block, cursor, chars);
            cursor += chars;
            files[i] = new ContentFile(name, block.AsMemory(cursor, length));
            cursor += length;
        }
        if (cursor != block.Length)
        {
            throw new InvalidDataException("Unexpected trailing campaign content.");
        }
        _full = ContentDatabase.Load(files);
    }

    // This is the original ten-region scenario. Load the full campaign only
    // when a player chooses the map so the quick battle stays lightweight.
    [JSExport]
    public static void OpenBorder(int side, int seed, string save, bool ferry) =>
        OpenRealm(side, seed, save, ferry, false, "");

    [JSExport]
    public static void OpenRealm(int side, int seed, string save, bool ferry, bool continent, string draft)
    {
        Decisions.Clear();
        _fieldPledge=null;
        _settled=null;
        ArgumentNullException.ThrowIfNull(_full);
        if (save.Length > 0)
        {
            if (save.Length > 6000000)
            {
                throw new InvalidDataException("Invalid campaign length.");
            }

            using var stream = new MemoryStream(Convert.FromBase64String(save));
            using var zipped = new DeflateStream(stream, CompressionMode.Decompress);
            using var plain = new MemoryStream();
            byte[] chunk = new byte[16384];
            while (zipped.Read(chunk) is int length and > 0)
            {
                if (plain.Length + length > 16 * 1024 * 1024)
                {
                    throw new InvalidDataException("Invalid campaign size.");
                }
                plain.Write(chunk.AsSpan(0, length));
            }
            var old = CampaignSaveFile.Restore(_full, plain.ToArray());
            _continent = old.Header.Scenario == CampaignSetup.WorldWarScenario.ToString();
            if ((!_continent && (old.Header.Scenario != CampaignSetup.BorderWarScenario.ToString()
                || old.Header.Left != Left || old.Header.Right != Right)) || old.Header.HeroMode
                || (uint)old.Header.PlayerFaction >= old.World.Factions.Count)
            {
                throw new InvalidDataException("Expected a phone campaign.");
            }
            _ruler = old.Header.PlayerFaction;
            _realm = new Simulation<CampaignWorld>(old.World);
        }
        else
        {
            _continent = continent;
            var plan = continent ? CampaignSetup.WorldWar(_full,(ulong)seed)
                : CampaignSetup.BorderWar(_full, (ulong)seed, ContentId.Parse(Left), ContentId.Parse(Right));
            // A menu selection is an art/culture index. In a live game players and orders use faction ids.
            _ruler = Enumerable.Range(0, plan.Factions.Count)
                .First(f => Nations[side] == plan.Factions[f].Culture.Name);
            if (draft.Length != 0)
            {
                var pick = JsonSerializer.Deserialize(draft, ViewJson.Default.DraftView)
                    ?? throw new InvalidDataException("Missing commander.");
                int index = Enumerable.Range(0,plan.Armies.Count).First(i=>plan.Armies[i].Faction==_ruler
                    && _full.GetRegion(plan.Armies[i].Region).Capital != (ferry && !continent));
                plan = plan.WithCommander(index, pick.ToHero(plan.Factions[_ruler].Culture));
            }
            plan = plan.WithOfficerTraining();
            _realm = new Simulation<CampaignWorld>(CampaignWorld.Create(ferry && !continent ? plan.AtMaenaru() : plan));
        }

        _id = 0;
        _fieldId = -1;
        _rivals = Enumerable.Range(0, Land.Factions.Count).Where(i => i != _ruler)
            .Select(i => new CampaignAi(i, i)).ToArray();
        _deputy = CampaignAi.ForDelegated(_ruler, _ruler);
        _bands = new BandsAi();
    }

    [JSExport]
    public static string KeepBorder()
    {
        var scenario = _continent ? CampaignSetup.WorldWarScenario : CampaignSetup.BorderWarScenario;
        var header = new CampaignSaveHeader(scenario.ToString(), Left, Right, Land.Seed,
            _ruler, -1, Land.Content.Version, _continent ? "대륙 전쟁" : "국경 전쟁", Land.Factions[_ruler].Names.Ko, DateTime.UtcNow.ToString("O"), Land.Tick);
        byte[] data = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), Land);
        using var result = new MemoryStream();
        using (var zipped = new DeflateStream(result, CompressionLevel.Fastest, true))
        {
            zipped.Write(data);
        }
        return Convert.ToBase64String(result.ToArray());
    }

    private static bool AdvanceLand(bool stopForNews = false, bool answering = false)
    {
        foreach (var court in _rivals)
        foreach (SimCommand command in court.Think(Land))
        {
            _realm.Submit(command);
        }
        foreach (SimCommand command in _deputy.Think(Land))
        {
            _realm.Submit(command);
        }
        foreach (SimCommand command in _bands.Think(Land))
        {
            _realm.Submit(command);
        }
        _realm.Advance();
        if (Land.Events.Count != 0)
        {
            // Commands precede automatic expiry on the same simulation tick.
            foreach (var e in Land.Events)
            {
                if (e.Faction != _ruler) continue;
                if (e.Kind is CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken)
                    _settled=e;
                if (e.Kind != CampaignEventKind.AffairAnswered) continue;
                ReportDecision(e,!answering);
                answering=false;
            }
        }
        bool news = stopForNews && Land.Events.Any(e => e.Kind switch
        {
            CampaignEventKind.RegionCaptured => true,
            CampaignEventKind.WarDeclared or CampaignEventKind.PeaceMade or
                CampaignEventKind.AllianceBroken or CampaignEventKind.AllianceFormed =>
                    e.Faction == _ruler || e.Value == _ruler,
            CampaignEventKind.PeaceOffered or CampaignEventKind.AllianceOffered or
                CampaignEventKind.RansomOffered => e.Value == _ruler,
            CampaignEventKind.ArmyDestroyed or CampaignEventKind.ArmyDisbanded or
                CampaignEventKind.BuildingCompleted or CampaignEventKind.DoctrineLearned or
                CampaignEventKind.WagesUnpaid or CampaignEventKind.AffairRaised or CampaignEventKind.AffairAnswered => e.Faction == _ruler,
            _ => false,
        });
        Land.ClearEvents();
        return news;
    }

    // Player-facing clock. A single fast-forward batch may span several hours, but
    // a general that reaches a town must be able to act on the very tick of arrival.
    // The precise, uninterrupted AdvanceBorder clock remains available for replays.
    [JSExport]
    public static int AdvanceRealm(int ticks)
    {
        Decisions.Clear();
        int end = Land.Tick + Math.Clamp(ticks, 0, CampaignWorld.TicksPerDay);
        Army[] marching = Land.Armies.Where(a => a.Faction == _ruler && !a.Delegated &&
            !a.Militia && a.State == ArmyState.Marching).ToArray();
        var peaceful = Land.Regions.Where(r => r.Owner == _ruler && r.CapturingFaction < 0).ToArray();
        while (Land.Tick < end && Land.Victor < 0 && Land.PendingBattles.Count == 0)
        {
            if (AdvanceLand(stopForNews: true)) break;
            foreach (var a in marching)
                if (a.State != ArmyState.Marching) return Land.Tick;
            foreach (var garrison in peaceful)
                if (garrison.CapturingFaction >= 0) return Land.Tick;
        }
        return Land.Tick;
    }

    [JSExport]
    public static int AdvanceBorder(int ticks)
    {
        Decisions.Clear();
        int end = Land.Tick + Math.Clamp(ticks, 0, CampaignWorld.TicksPerDay);
        while (Land.Tick < end && Land.Victor < 0 && Land.PendingBattles.Count == 0)
        {
            AdvanceLand();
        }
        return Land.Tick;
    }

    [JSExport]
    public static string ReadBorder()
    {
        CampaignWorld w = Land;
        var towns = new TownView[w.RegionCount];
        for (int i = 0; i < towns.Length; i++)
        {
            Region data = w.RegionData(i);
            RegionState town = w.Regions[i];
            RegionRealm realm = w.RealmOf(i);
            bool ready = w.CanRaiseArmy(_ruler, i);
            // ProjectPaid includes any rush payment. Use the same integer
            // refund and work stoppages as CancelBuild and the daily update.
            ConstructionView? work = town.Owner == _ruler && realm.Project >= 0
                ? new ConstructionView(realm.ProjectPaid, realm.ProjectPaid / 2, w.ConstructionHoldDays(i),
                    w.Armies.Any(a => a.IsAlive && a.Node == i && a.Raiding))
                : null;
            towns[i] = new TownView(i, data.Names.Ko, data.Position.X, data.Position.Y,
                (int)data.Terrain, town.Owner, w.IsSeat(i), town.Food, town.Recruits, realm.Order, w.WallsOf(i),
                realm.Development, w.RegionIncome(i), town.CapturingFaction, w.LinksOf(i).ToArray(), ready,
                town.Owner == _ruler && !w.IsSea(i) && town.Recruits>=CampaignWorld.RaiseMinimum ? w.RaisePrice(_ruler, i) : 0, realm.Buildings.Select(b => w.BuildingList[b].Names.Ko).ToArray(),
                realm.Project >= 0 ? w.BuildingList[realm.Project].Names.Ko : "", realm.ProjectDays,
                w.GovernorOf(i)?.Id ?? -1, w.GovernorOf(i)?.Name ?? "", town.Owner < 0 ? 0 : w.OrderTargetOf(i),
                w.RecruitsPerDay(i), w.FoodCap(i), realm.Project >= 0 ? w.HurryPrice(i) : 0,
                town.CaptureTicks, w.IsSea(i),
                // Reserve pools can exceed the unit cap. Show the actual size after rounding each squad.
                ready ? w.RaisedSquads(_ruler, i).Sum(squad => squad.Count) : 0, work);
        }

        ForceView ArmyView(Army a)
        {
            var leader = w.CharacterById(a.General);
            var p = w.PositionOf(a);
            ArmyMarchForecast? prediction = a.State == ArmyState.Marching && a.Faction == _ruler
                ? w.ForecastMarch(a, a.Path) : null;
            // The player can see an opposing column on its current road. Only
            // forecast the next gate, without disclosing any later orders.
            var approach = a.Faction != _ruler && a.State == ArmyState.Marching && a.Node < 0
                ? w.ForecastMarch(a, Array.Empty<int>())?.ArrivalTick : null;
            var combat = w.GeneralStatsFor(a);
            return new ForceView(a.Id, a.Faction, Array.IndexOf(Nations, a.Culture.Name),
                leader?.Name ?? (a.Militia ? "수비대" : a.Outlaw ? "도적단" : "별동대"),
                leader?.Valour ?? 0, leader?.Command ?? 0, a.Strength, a.FullStrength, a.Node, w.RegionOf(a), a.EdgeTo,
                a.Food.FloorToInt(), a.Morale.FloorToInt(), a.Fatigue.FloorToInt(), a.Militia, a.Delegated, (int)a.State,
                p.X.ToDouble(), p.Y.ToDouble(), a.Faction == _ruler ? a.Path.ToArray() : [], a.General, Face(leader),
                prediction?.ArrivalTick ?? approach ?? -1, prediction?.ArrivalFatigue.FloorToInt() ?? 0,
                prediction?.FirstShortfallTick, combat.Hp, combat.Attack, combat.Defense, leader?.Victories ?? 0, w.SideOf(a), a.Outlaw);
        }

        var view = new RealmView(w.Tick, (int)w.Seed, w.CapitalOf(_ruler), _ruler, w.CurrentSeason?.Names.Ko ?? "",
            w.DayOfSeason, w.HourOfDay, w.Victor, w.Factions[_ruler].Silver, (int)w.RealmOfFaction(_ruler).Tax,
            w.ArmyCapOf(_ruler), towns, w.Armies.Where(a => a.IsAlive).Select(ArmyView).ToArray(), Encounter(),
            _continent, Enumerable.Range(0, w.Factions.Count).Select(Nation).ToArray(), Ledger(towns),
            w.Day, (towns.Count(t => !t.Sea) * w.Victory.ConquestPercent + 99) / 100,
            w.Victory.MinDay, (int)w.VictoryKind, w.PendingAffairs.Where(a=>a.Faction==_ruler).Select(a=>a.Id).ToArray(),
            w.Offers.Where(o=>o.To==_ruler).Select(o=>o.Id).ToArray(), w.RealmOfFaction(_ruler).Doctrines.Count,
            w.RealmOfFaction(_ruler).Researching is int study and >=0 ? w.DoctrineList[study].Names.Ko : "",
            w.DoctrineList.Count(d=>d.Culture is null || d.Culture==w.Factions[_ruler].Culture),
            CampaignWorld.RaiseMinimum, Decisions.ToArray(), w.RealmOfFaction(_ruler).Researching,
            w.RealmOfFaction(_ruler).Doctrines.ToArray());
        return JsonSerializer.Serialize(view, ViewJson.Default.RealmView);
    }

    [JSExport]
    public static string Projects(int town)
    {
        if (town < 0 || town >= Land.RegionCount || Land.Regions[town].Owner != _ruler)
        {
            return "[]";
        }
        var list = new List<ProjectView>();
        for (int i = 0; i < Land.BuildingList.Count; i++)
        {
            BuildCheck check = Land.CanBuild(_ruler, town, i);
            if (check is BuildCheck.Ok or BuildCheck.Silver)
            {
                var work = Land.BuildingList[i];
                list.Add(new ProjectView(i, work.Names.Ko, Land.BuildPrice(_ruler, i), Land.BuildDays(_ruler, i),
                    work.Description?.Ko ?? "", check == BuildCheck.Ok, work.Upkeep, Effects(work.Effects)));
            }
        }
        return JsonSerializer.Serialize(list.ToArray(), ViewJson.Default.ProjectViewArray);
    }

    [JSExport]
    public static bool OrderBorder(string kind, int a, int b)
    {
        Decisions.Clear();
        if (Land.PendingBattles.Count > 0 || Land.Victor >= 0)
        {
            return false;
        }
        bool town = a >= 0 && a < Land.RegionCount && Land.Regions[a].Owner == _ruler;
        bool army = Land.ArmyById(a) is { IsAlive: true, Militia: false } force && force.Faction == _ruler;
        int t = Land.Tick;
        int f = _ruler;
        SimCommand? cmd = kind switch
        {
            "go" when army && b >= 0 && b < Land.RegionCount && CanMarch(a,b) =>
                new ArmyMoveCommand { Tick = t, PlayerId = f, Sequence = _id++, ArmyId = a, Target = Land.RegionData(b).Id },
            "halt" when army =>
                new ArmyHaltCommand { Tick = t, PlayerId = f, Sequence = _id++, ArmyId = a },
            "delegate" when army =>
                new DelegateArmyCommand { Tick = t, PlayerId = f, Sequence = _id++, ArmyId = a, Delegated = b != 0 },
            "tax" when a is >= 0 and < 3 =>
                new TaxCommand { Tick = t, PlayerId = f, Sequence = _id++, Level = (TaxLevel)a },
            "recruit" when town && Land.CanRaiseArmy(f, a) =>
                new RaiseArmyCommand { Tick = t, PlayerId = f, Sequence = _id++, Region = a },
            "build" when town && b >= 0 && b < Land.BuildingList.Count && Land.CanBuild(f, a, b) == BuildCheck.Ok =>
                new BuildCommand { Tick = t, PlayerId = f, Sequence = _id++, Region = a, Building = Land.BuildingList[b].Id },
            _ => StrategyOrder(kind, a, b, town, army),
        };
        if (cmd is null)
        {
            return false;
        }

        _realm.Submit(cmd);
        AdvanceLand(answering: kind == "answer");
        return true;
    }

    private static EngagementView? Encounter()
    {
        if (Land.PendingBattles.Count == 0)
        {
            return null;
        }
        PendingBattle clash = Land.PendingBattles[0];
        Army x = Land.ArmyById(clash.ArmyA)!;
        Army y = Land.ArmyById(clash.ArmyB)!;
        bool flip = y.Faction == _ruler;
        bool siege = CampaignBattles.AssaultOf(Land, clash) != null;
        bool playable = !siege && (x.Faction == _ruler || y.Faction == _ruler)
            && Array.IndexOf(Nations, x.Culture.Name) >= 0 && Array.IndexOf(Nations, y.Culture.Name) >= 0
            && x.Squads.Count <= 24 && y.Squads.Count <= 24;
        BattleWeather weather = WeatherRules.Draw(CampaignBattles.SeedFor(Land.Seed, clash), Land.CurrentSeason?.Weather);
        return new EngagementView(clash.Id, clash.Region, flip ? y.Id : x.Id, flip ? x.Id : y.Id, siege, playable, (int)weather,
            Offers(clash,flip ? y : x));
    }

    [JSExport]
    public static string ActiveSkills()
    {
        var skills = World.Generals[0].Stats.Skills.Select(s =>
            new SkillView(s.Names.Ko, s.Description?.Ko ?? "", s.Stamina, s.Rank)).ToArray();
        return JsonSerializer.Serialize(skills, ViewJson.Default.SkillViewArray);
    }

    [JSExport]
    public static string EnterField() => DeployPledged(0);

    [JSExport]
    public static string DeployPledged(int kind)
    {
        if (Encounter() is not { Playable: true } clash)
        {
            throw new InvalidOperationException("A playable land encounter is required.");
        }
        PendingBattle p = Land.PendingBattles[0];
        _fieldId = clash.Id;
        _reverse = p.ArmyB == clash.Ally;
        _fieldPledge = SelectedPledge(p,kind);
        return Deploy(CampaignBattles.Setup(Land, p, CampaignBattles.SeedFor(Land.Seed, p), _reverse, pledge:_fieldPledge));
    }

    [JSExport]
    public static string CloseField(bool automatic) => FinishPledged(automatic,0);

    [JSExport]
    public static string FinishPledged(bool automatic, int kind) => FinishBattle(automatic,kind,false);

    [JSExport]
    public static string ObserveBattle(int kind) => FinishBattle(true,kind,true);

    private static string FinishBattle(bool automatic, int kind, bool observe)
    {
        Decisions.Clear();
        PendingBattle p = Land.PendingBattles[0];
        Army a = Land.ArmyById(p.ArmyA)!;
        Army b = Land.ArmyById(p.ArmyB)!;
        int initialA = a.Strength;
        int initialB = b.Strength;
        var pledge=automatic ? SelectedPledge(p,kind) : _fieldPledge;
        var terms=pledge is { } signed ? Terms(p,signed.Army == a.Id ? a : b,signed.Kind) : null;
        BattleResultCommand result;
        if (automatic)
        {
            result = observe || pledge != null ? ResolveAutomatic(p,pledge,observe)
                : CampaignBattles.FightScaledHeadless(Land, p, 5, 6000, -1, _id++);
        }
        else
        {
            if (_fieldId != p.Id || !World.IsOver)
            {
                throw new InvalidOperationException("This engagement is not complete.");
            }
            var outcome = CampaignBattles.Outcome(World, World.Squads.Count(q => q.Side == 0), _reverse);
            result = CampaignBattles.ResultCommand(Land, p, outcome with { Pledge = pledge }, -1, _id++);
        }
        var report = new ClashResult(result.Winner, Land.SideOf(a), Land.SideOf(b), p.Region, initialA, initialB,
            result.SurvivorsA.Sum(), result.SurvivorsB.Sum());
        _fieldId = -1;
        _fieldPledge=null;
        _settled=null;
        _realm.Submit(result);
        AdvanceLand();
        if (terms != null && _settled is { } evt && evt.ArmyA == pledge?.Army)
            report=report with { Pledge=new PledgeResult(terms,evt.Kind==CampaignEventKind.BattlePledgeKept,
                evt.People,evt.Amount,evt.WitnessRegard) };
        return JsonSerializer.Serialize(report, ViewJson.Default.ClashResult);
    }
}
