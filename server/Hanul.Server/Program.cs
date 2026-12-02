using System.Diagnostics;
using System.Globalization;
using Hanul.Server;
using Hanul.Server.Headless;
using Hanul.Server.Net;
using Hanul.Shared.Protocol;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

ServerOptions options;
try
{
    options = ServerOptions.Parse(args);
}
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine(ServerOptions.Usage);
    return 2;
}

if (options.ShowHelp)
{
    Console.WriteLine(ServerOptions.Usage);
    return 0;
}

TextWriter diagnostics = options.SiegeMatrixSeeds > 0 ? Console.Error : Console.Out;
diagnostics.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"hanul-server protocol {ProtocolVersion.Current} role={options.Role} port={options.Port}"));

ContentDatabase content;
try
{
    string contentRoot = ContentLocator.Resolve(options.ContentRoot);
    content = ContentDatabase.LoadDirectory(contentRoot);
    diagnostics.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"content {content.Version} fingerprint={content.Fingerprint:x16} units={content.Units.Count()} from {contentRoot}"));
}
catch (Exception ex) when (ex is IOException or ContentException)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}

if (options.SiegeMatrixSeeds > 0)
{
    HeadlessSiegeMatrix.Run(content, options, Console.Out);
    return 0;
}

if (options.HeadlessDays > 0)
{
    var stopwatch = Stopwatch.StartNew();
    ContentId scenario = CampaignSetup.ScenarioId(options.Scenario);
    CampaignSetup setup = scenario == CampaignSetup.BorderWarScenario
        ? CampaignSetup.BorderWar(content, options.Seed, ContentId.Parse(options.LeftCulture), ContentId.Parse(options.RightCulture))
        : CampaignSetup.FromScenario(content, scenario, options.Seed);
    WorldLegacy? legacy = null;
    if (options.Legacy is { } legacyPath)
    {
        try
        {
            legacy = WorldLegacyFile.Read(legacyPath, out bool recovered);
            if (recovered)
            {
                Console.Error.WriteLine("Read the annals from their backup.");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 3;
        }
    }
    setup = setup.WithLegacy(legacy);
    HeadlessCampaign.ParallelBattles = !options.SerialBattles;
    HeadlessCampaignResult result = HeadlessCampaign.Run(setup, options.HeadlessDays);
    stopwatch.Stop();
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"scenario={options.Scenario} days={options.HeadlessDays} ticks={result.Ticks} seed={options.Seed} battles={result.Battles} captures={result.Captures} regions={string.Join('/', result.RegionsOwned)} armies_alive={result.ArmiesAlive} elapsed_ms={stopwatch.ElapsedMilliseconds} battle_ms={result.BattleMilliseconds} map_us_per_tick={result.MapMicrosecondsPerTick}"));
    if ((options.Legacy is not null || options.WriteLegacy is not null) && result.World is { } finished)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"past ages: {legacy?.Ages.Count ?? 0} annals, {finished.AgeSites.Count} places of the past laid, {finished.Items.Count(i => finished.AgeRelicOf(i) is not null)} relics brought back"));
        if (options.WriteLegacy is { } outPath)
        {
            try
            {
                WorldLegacy annals = WorldLegacyFile.Record(outPath, existing =>
                {
                    int number = existing.Ages.Count == 0 ? 1 : existing.Ages[^1].Number + 1;
                    string key = string.Create(CultureInfo.InvariantCulture, $"{scenario.Value}/{options.Seed}/age-{number}");
                    return WorldLegacy.Record(finished, key, scenario.Value, -1, WorldLegacy.EndingOf(finished, lineEnded: false), new PlainLegacyNames(content));
                }, legacy);
                AgeRecord age = annals.Ages[^1];
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"age {age.Number} recorded: {age.Realms.Count} courts, {age.People.Count} people, {age.Relics.Count} relics, {age.Fields.Count} fields -> {outPath}"));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex.Message);
                return 3;
            }
        }
    }

    Console.WriteLine($"life's works: {result.LifeWorks}");
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"hash={result.Hash:x16}"));
    return 0;
}

if (options.HeadlessTicks > 0)
{
    var stopwatch = Stopwatch.StartNew();
    HeadlessResult result = HeadlessBattle.Run(
        content,
        options.Seed,
        options.HeadlessTicks,
        ContentId.Parse(options.LeftCulture),
        ContentId.Parse(options.RightCulture),
        options.Scale,
        options.TraceSeconds,
        traceSoldiers: options.TraceSoldiers,
        terrain: options.Terrain,
        weather: options.Weather,
        siege: options.Siege,
        siegeDays: options.SiegeDays,
        kit: options.SiegeKit,
        wonders: options.Wonders);
    stopwatch.Stop();
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"ticks={result.Ticks} seed={options.Seed} soldiers={result.Soldiers} winner={result.Winner} ended={result.EndTick} alive={result.AliveLeft}/{result.AliveRight} rallies={result.Rallies} fled={result.Fled} flank={result.FlankHits} rear={result.RearHits} duels={result.Duels} encircled={result.Encircled} disordered={result.DisorderedHits} burned={result.Burned}{(options.Siege ? $" gate={result.GateHp} engines_lost={result.EnginesLost}/{result.Engines}" : string.Empty)} elapsed_ms={stopwatch.ElapsedMilliseconds}"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"hash={result.Hash:x16}"));
    return 0;
}

if (options.Role is ServerRole.Battle or ServerRole.All)
{
    var descriptor = new BattleDescriptor(options.Seed, ContentId.Parse(options.LeftCulture), ContentId.Parse(options.RightCulture), options.Scale, options.Terrain, options.Weather, options.Siege, options.SiegeDays);
    using var server = new BattleServer(content, descriptor, new BattleServerOptions(options.Port, options.InputDelayTicks, options.MaxPlayers));
    server.Log += line => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[{DateTime.UtcNow:HH:mm:ss}] {line}"));
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cancellation.Cancel();
    };
    server.Start();
    server.Run(cancellation.Token);
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"battle finished: ticks={server.CurrentTick} winner={server.World.Winner} hash={server.LastHash:x16}"));
    return 0;
}

Console.WriteLine("Gateway, zone and director roles are not implemented yet. Use --role battle or --headless-ticks.");
return 0;
