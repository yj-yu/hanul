using System.Globalization;
using Hanul.Server;
using Hanul.Server.Headless;
using Hanul.Shared.Protocol;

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

if (options.HeadlessTicks > 0)
{
    ulong hash = HeadlessBattle.Run(options.Seed, options.HeadlessTicks);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ticks={options.HeadlessTicks} seed={options.Seed}"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"hash={hash:x16}"));
    return 0;
}

Console.WriteLine("Network roles are not implemented yet (sprint 1). Use --headless-ticks to run the simulation core.");
return 0;
