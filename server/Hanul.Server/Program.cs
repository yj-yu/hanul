using System.Diagnostics;
using System.Globalization;
using Hanul.Server;
using Hanul.Server.Headless;
using Hanul.Shared.Protocol;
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

Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"hanul-server protocol {ProtocolVersion.Current} role={options.Role} port={options.Port}"));

ContentDatabase content;
try
{
    string contentRoot = ContentLocator.Resolve(options.ContentRoot);
    content = ContentDatabase.LoadDirectory(contentRoot);
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"content {content.Version} fingerprint={content.Fingerprint:x16} units={content.Units.Count()} from {contentRoot}"));
}
catch (Exception ex) when (ex is IOException or ContentException)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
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
        options.Scale);
    stopwatch.Stop();
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"ticks={result.Ticks} seed={options.Seed} soldiers={result.Soldiers} winner={result.Winner} ended={result.EndTick} alive={result.AliveLeft}/{result.AliveRight} rallies={result.Rallies} elapsed_ms={stopwatch.ElapsedMilliseconds}"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"hash={result.Hash:x16}"));
    return 0;
}

Console.WriteLine("Network roles are not implemented yet (sprint 1). Use --headless-ticks to run the simulation core.");
return 0;
