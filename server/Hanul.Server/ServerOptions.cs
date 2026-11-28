using System.Globalization;

namespace Hanul.Server;

public enum ServerRole
{
    Gateway,
    Zone,
    Battle,
    Director,
    All,
}

/// <summary>Command-line options. Kept dependency-free so the server binary stays small.</summary>
public sealed class ServerOptions
{
    public ServerRole Role { get; private set; } = ServerRole.All;

    public int Port { get; private set; } = 27015;

    public ulong Seed { get; private set; } = 1;

    /// <summary>When positive, run a headless battle for this many ticks, print the state hash and exit.</summary>
    public int HeadlessTicks { get; private set; }

    public bool ShowHelp { get; private set; }

    public static ServerOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new ServerOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help":
                case "-h":
                    options.ShowHelp = true;
                    break;
                case "--role":
                    options.Role = Enum.Parse<ServerRole>(Next(args, ref i, arg), ignoreCase: true);
                    break;
                case "--port":
                    options.Port = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--seed":
                    options.Seed = ulong.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--headless-ticks":
                    options.HeadlessTicks = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'. Use --help.");
            }
        }

        return options;
    }

    public static string Usage =>
        """
        hanul-server [--role gateway|zone|battle|director|all] [--port N] [--seed N] [--headless-ticks N]

          --role            Which services this process hosts (default: all).
          --port            UDP port for player connections (default: 27015).
          --seed            World seed for a headless run (default: 1).
          --headless-ticks  Run a battle without network for N ticks, print 'hash=<xxhash64>' and exit.
        """;

    private static string Next(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value after '{flag}'.");
        }

        index++;
        return args[index];
    }
}
