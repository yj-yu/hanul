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

    /// <summary>Squad size multiplier for headless runs (1 = about 380 soldiers).</summary>
    public int Scale { get; private set; } = 1;

    public string? ContentRoot { get; private set; }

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
                case "--scale":
                    options.Scale = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--content":
                    options.ContentRoot = Next(args, ref i, arg);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'. Use --help.");
            }
        }

        return options;
    }

    public static string Usage =>
        """
        hanul-server [--role gateway|zone|battle|director|all] [--port N] [--content DIR]
                     [--headless-ticks N] [--seed N] [--scale N]

          --role            Which services this process hosts (default: all).
          --port            UDP port for player connections (default: 27015).
          --content         Content root (default: the content/ folder found above the working directory).
          --headless-ticks  Run a battle without network for N ticks, print 'hash=<xxhash64>' and exit.
          --seed            World seed for a headless run (default: 1).
          --scale           Squad size multiplier for a headless run (default: 1).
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
