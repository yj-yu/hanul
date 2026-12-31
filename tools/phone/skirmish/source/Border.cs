using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

internal record TownView(int Id, string Name, int X, int Y, int Terrain, int Owner, bool Capital,
    int Food, int Recruits, int Order, int Walls, int Development, int Income, int Capturing,
    int[] Links, bool CanRaise, int Price, string[] Buildings, string Project, int Days);
internal record ForceView(int Id, int Side, int Culture, string Leader, int Valour, int Command, int Strength,
    int Maximum, int Node, int Area, int Edge, int Food, int Morale, int Fatigue, bool Militia, bool Acting,
    int State, double X, double Y, int[] Path);
internal record ProjectView(int Id, string Name, int Price, int Days, string Detail, bool Available);
internal record EngagementView(int Id, int Region, int Ally, int Rival, bool Siege, bool Playable, int Weather);
internal record RealmView(int Tick, int Seed, int Seat, int Side, string Season, int Day, int Hour, int Victor,
    int Silver, int Tax, int Limit, TownView[] Towns, ForceView[] Armies, EngagementView? Encounter);
internal record SkillView(string Name, string Description, int Cost, int Rank);
internal record ClashResult(int Winner, int SideA, int SideB, int Region, int A, int B, int Left, int Right);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RealmView))]
[JsonSerializable(typeof(ProjectView[]))]
[JsonSerializable(typeof(ClashResult))]
[JsonSerializable(typeof(SkillView[]))]
internal partial class ViewJson : JsonSerializerContext { }

internal static partial class Program
{
    private const string Left = "core:culture/hanmoe";
    private const string Right = "core:culture/cheonwon";
    private static ContentDatabase? _full;
    private static Simulation<CampaignWorld> _realm = null!;
    private static CampaignWorld Land => _realm.World;
    private static int _ruler, _id;
    private static CampaignAi _rival = null!, _deputy = null!;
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
    public static void OpenBorder(int side, int seed, string save, bool ferry)
    {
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
            if (old.Header.Scenario != CampaignSetup.BorderWarScenario.ToString() || old.Header.HeroMode
                || old.Header.Left != Left || old.Header.Right != Right || old.Header.PlayerFaction is < 0 or > 1)
            {
                throw new InvalidDataException("Expected a border war.");
            }
            _ruler = old.Header.PlayerFaction;
            _realm = new Simulation<CampaignWorld>(old.World);
        }
        else
        {
            _ruler = side is 0 or 1 ? side : throw new ArgumentOutOfRangeException(nameof(side));
            var plan = CampaignSetup.BorderWar(_full, (ulong)seed, ContentId.Parse(Left), ContentId.Parse(Right));
            _realm = new Simulation<CampaignWorld>(CampaignWorld.Create(ferry ? plan.AtMaenaru() : plan));
        }

        _id = 0;
        _fieldId = -1;
        _rival = new CampaignAi(1 - _ruler, 1 - _ruler);
        _deputy = CampaignAi.ForDelegated(_ruler, _ruler);
        _bands = new BandsAi();
    }

    [JSExport]
    public static string KeepBorder()
    {
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), Left, Right, Land.Seed,
            _ruler, -1, Land.Content.Version, "국경 전쟁", Land.Factions[_ruler].Names.Ko, DateTime.UtcNow.ToString("O"), Land.Tick);
        byte[] data = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []), Land);
        using var result = new MemoryStream();
        using (var zipped = new DeflateStream(result, CompressionLevel.Fastest, true))
        {
            zipped.Write(data);
        }
        return Convert.ToBase64String(result.ToArray());
    }

    private static void AdvanceLand()
    {
        foreach (SimCommand command in _rival.Think(Land))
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
    }

    [JSExport]
    public static int AdvanceBorder(int ticks)
    {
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
            towns[i] = new TownView(i, data.Names.Ko, data.Position.X, data.Position.Y,
                (int)data.Terrain, town.Owner, w.IsSeat(i), town.Food, town.Recruits, realm.Order, w.WallsOf(i),
                realm.Development, w.RegionIncome(i), town.CapturingFaction, w.LinksOf(i).ToArray(), ready,
                ready ? w.RaisePrice(_ruler, i) : 0, realm.Buildings.Select(b => w.BuildingList[b].Names.Ko).ToArray(),
                realm.Project >= 0 ? w.BuildingList[realm.Project].Names.Ko : "", realm.ProjectDays);
        }

        ForceView ArmyView(Army a)
        {
            var leader = w.CharacterById(a.General);
            var p = w.PositionOf(a);
            return new ForceView(a.Id, a.Faction, Array.IndexOf(Nations, a.Culture.Name),
                leader?.Name ?? (a.Militia ? "수비대" : a.Outlaw ? "도적단" : "별동대"),
                leader?.Valour ?? 0, leader?.Command ?? 0, a.Strength, a.FullStrength, a.Node, w.RegionOf(a), a.EdgeTo,
                a.Food.FloorToInt(), a.Morale.FloorToInt(), a.Fatigue.FloorToInt(), a.Militia, a.Delegated, (int)a.State,
                p.X.ToDouble(), p.Y.ToDouble(), a.Path.ToArray());
        }

        var view = new RealmView(w.Tick, (int)w.Seed, w.CapitalOf(_ruler), _ruler, w.CurrentSeason?.Names.Ko ?? "",
            w.DayOfSeason, w.HourOfDay, w.Victor, w.Factions[_ruler].Silver, (int)w.RealmOfFaction(_ruler).Tax,
            w.ArmyCapOf(_ruler), towns, w.Armies.Where(a => a.IsAlive).Select(ArmyView).ToArray(), Encounter());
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
                    work.Description?.Ko ?? "", check == BuildCheck.Ok));
            }
        }
        return JsonSerializer.Serialize(list.ToArray(), ViewJson.Default.ProjectViewArray);
    }

    [JSExport]
    public static bool OrderBorder(string kind, int a, int b)
    {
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
            "go" when army && b >= 0 && b < Land.RegionCount =>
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
            _ => null,
        };
        if (cmd is null)
        {
            return false;
        }

        _realm.Submit(cmd);
        AdvanceLand();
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
        return new EngagementView(clash.Id, clash.Region, flip ? y.Id : x.Id, flip ? x.Id : y.Id, siege, playable, (int)weather);
    }

    [JSExport]
    public static string ActiveSkills()
    {
        var skills = World.Generals[0].Stats.Skills.Select(s =>
            new SkillView(s.Names.Ko, s.Description?.Ko ?? "", s.Stamina, s.Rank)).ToArray();
        return JsonSerializer.Serialize(skills, ViewJson.Default.SkillViewArray);
    }

    [JSExport]
    public static string EnterField()
    {
        if (Encounter() is not { Playable: true } clash)
        {
            throw new InvalidOperationException("A playable land encounter is required.");
        }
        PendingBattle p = Land.PendingBattles[0];
        _fieldId = clash.Id;
        _reverse = p.ArmyB == clash.Ally;
        return Deploy(CampaignBattles.Setup(Land, p, CampaignBattles.SeedFor(Land.Seed, p), _reverse));
    }

    [JSExport]
    public static string CloseField(bool automatic)
    {
        PendingBattle p = Land.PendingBattles[0];
        Army a = Land.ArmyById(p.ArmyA)!;
        Army b = Land.ArmyById(p.ArmyB)!;
        int initialA = a.Strength;
        int initialB = b.Strength;
        BattleResultCommand result;
        if (automatic)
        {
            result = CampaignBattles.FightScaledHeadless(Land, p, 5, 6000, -1, _id++);
        }
        else
        {
            if (_fieldId != p.Id || !World.IsOver)
            {
                throw new InvalidOperationException("This engagement is not complete.");
            }
            var outcome = CampaignBattles.Outcome(World, World.Squads.Count(q => q.Side == 0), _reverse);
            result = CampaignBattles.ResultCommand(Land, p, outcome, -1, _id++);
        }
        var report = new ClashResult(result.Winner, a.Faction, b.Faction, p.Region, initialA, initialB,
            result.SurvivorsA.Sum(), result.SurvivorsB.Sum());
        _fieldId = -1;
        _realm.Submit(result);
        AdvanceLand();
        return JsonSerializer.Serialize(report, ViewJson.Default.ClashResult);
    }
}
