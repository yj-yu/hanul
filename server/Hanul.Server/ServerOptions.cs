using System.Globalization;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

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

    /// <summary>Number of consecutive seeds to run for each headless siege setup.</summary>
    public int SiegeMatrixSeeds { get; private set; }

    /// <summary>When positive, run the border war on the campaign map for this many game days, print the chronicle and hash, and exit.</summary>
    public int HeadlessDays { get; private set; }

    /// <summary>Fight a campaign tick's battles one after another instead of on all cores (to compare timings).</summary>
    public bool SerialBattles { get; private set; }

    /// <summary>Squad size multiplier for headless runs (1 = about 380 soldiers).</summary>
    public int Scale { get; private set; } = 1;

    /// <summary>Campaign scenario for a headless run: "border" (two cultures, ten regions), "world" (every culture, the whole continent) or a scenario id.</summary>
    public string Scenario { get; private set; } = "border";

    /// <summary>Annals of past games for a headless campaign (--legacy FILE): the new world lays their ruins, barrows and fields.</summary>
    public string? Legacy { get; private set; }

    /// <summary>Where a headless campaign records itself as a new age (--write-legacy FILE; ages already there are kept).</summary>
    public string? WriteLegacy { get; private set; }

    public string? ContentRoot { get; private set; }

    /// <summary>Culture id of the left army in a headless run.</summary>
    public string LeftCulture { get; private set; } = "core:culture/hanmoe";

    /// <summary>Culture id of the right army in a headless run.</summary>
    public string RightCulture { get; private set; } = "core:culture/cheonwon";

    /// <summary>Region terrain the battlefield is drawn from (plain, river, coast, forest, hills, mountain, steppe, desert, jungle); null is the flat benchmark field.</summary>
    public Terrain? Terrain { get; private set; }

    /// <summary>Sky over the battle (--weather clear|rain|fog|snow); clear by default.</summary>
    public BattleWeather Weather => WeatherOverride ?? BattleWeather.Clear;
    internal BattleWeather? WeatherOverride { get; private set; }

    /// <summary>Fight an assault on a walled town (--siege): the left side besieges, the right side holds the wall.</summary>
    public bool Siege { get; private set; }

    /// <summary>Skirmish armies also field their sorcerer circles and monsters.</summary>
    public bool Wonders { get; private set; }

    /// <summary>Days the besiegers had to build engines before the assault (--siege-days N, implies --siege): ladders, then a ram, then towers.</summary>
    public int SiegeDays => SiegeDaysOverride ?? 0;
    internal int? SiegeDaysOverride { get; private set; }

    /// <summary>Exact engines for a headless assault (--siege-kit rams,towers,ladders); overrides --siege-days there.</summary>
    public SiegeKit? SiegeKit { get; private set; }

    /// <summary>Ticks between a client's command arriving and it executing (lockstep input delay).</summary>
    public int InputDelayTicks { get; private set; } = 2;

    public int MaxPlayers { get; private set; } = 2;

    /// <summary>When positive, a headless run prints every squad and general this many game seconds apart.</summary>
    public int TraceSeconds { get; private set; }

    /// <summary>With <see cref="TraceSeconds"/>: also list every soldier of units whose name contains this text.</summary>
    public string? TraceSoldiers { get; private set; }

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
                case "--siege-matrix":
                    options.SiegeMatrixSeeds = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    ArgumentOutOfRangeException.ThrowIfLessThan(options.SiegeMatrixSeeds, 1, arg);
                    break;
                case "--serial-battles":
                    options.SerialBattles = true;
                    break;
                case "--headless-days":
                    options.HeadlessDays = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--scale":
                    options.Scale = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--scenario":
                    options.Scenario = Next(args, ref i, arg);
                    break;
                case "--legacy":
                    options.Legacy = Next(args, ref i, arg);
                    break;
                case "--write-legacy":
                    options.WriteLegacy = Next(args, ref i, arg);
                    break;
                case "--content":
                    options.ContentRoot = Next(args, ref i, arg);
                    break;
                case "--left":
                    options.LeftCulture = Next(args, ref i, arg);
                    break;
                case "--right":
                    options.RightCulture = Next(args, ref i, arg);
                    break;
                case "--terrain":
                    options.Terrain = Enum.Parse<Terrain>(Next(args, ref i, arg), ignoreCase: true);
                    break;
                case "--wonders":
                    options.Wonders = true;
                    break;
                case "--siege":
                    options.Siege = true;
                    break;
                case "--siege-kit":
                    options.Siege = true;
                    int[] kit = Array.ConvertAll(Next(args, ref i, arg).Split(','), part => int.Parse(part, CultureInfo.InvariantCulture));
                    if (kit.Length != 3)
                    {
                        throw new ArgumentException("--siege-kit requires rams,towers,ladders.");
                    }

                    options.SiegeKit = new SiegeKit(kit[0], kit[1], kit[2]);
                    break;
                case "--siege-days":
                    options.Siege = true;
                    options.SiegeDaysOverride = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--weather":
                    options.WeatherOverride = Enum.Parse<BattleWeather>(Next(args, ref i, arg), ignoreCase: true);
                    break;
                case "--input-delay":
                    options.InputDelayTicks = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--max-players":
                    options.MaxPlayers = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--trace-seconds":
                    options.TraceSeconds = int.Parse(Next(args, ref i, arg), CultureInfo.InvariantCulture);
                    break;
                case "--trace-soldiers":
                    options.TraceSoldiers = Next(args, ref i, arg);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'. Use --help.");
            }
        }

        if (options.SiegeMatrixSeeds > 0)
        {
            if (options.HeadlessDays > 0 || options.TraceSeconds > 0 || options.TraceSoldiers is not null)
            {
                throw new ArgumentException("--siege-matrix cannot be combined with a campaign or a battle trace.");
            }

            if (options.HeadlessTicks < 0 || options.Seed > ulong.MaxValue - (ulong)(options.SiegeMatrixSeeds - 1))
            {
                throw new ArgumentException("--siege-matrix needs a nonnegative tick limit and a valid seed range.");
            }
        }

        return options;
    }

    public static string Usage =>
        """
        hanul-server [--role gateway|zone|battle|director|all] [--port N] [--content DIR]
                     [--headless-ticks N | --headless-days N] [--seed N] [--scale N] [--left ID] [--right ID] [--terrain NAME] [--wonders] [--scenario border|world]
                     [--siege-matrix N] [--weather clear|rain|fog|snow] [--siege-days N | --siege-kit R,T,L]
                     [--input-delay N] [--max-players N] [--trace-seconds N] [--trace-soldiers NAME]

          --role            Which services this process hosts (default: all).
          --port            UDP port for player connections (default: 27015).
          --content         Content root (default: the content/ folder found above the working directory).
          --headless-ticks  Run a battle without network for N ticks, print 'hash=<xxhash64>' and exit.
          --siege-matrix    Run N consecutive seeds per terrain, weather and kit. Writes stable CSV to stdout.
                            Use --terrain, --weather or --siege-days/--siege-kit to narrow the matrix.
                            --headless-ticks sets the battle limit (default: five game minutes per battle).
          --serial-battles  Run campaign or siege-matrix battles one at a time (the default runs them in parallel).
          --headless-days   Run a campaign for N game days, print its chronicle and hash, and exit.
          --scenario        Campaign for --headless-days: border (two cultures, ten regions, default), world (all seven, sixty regions) or a scenario id.
          --legacy FILE    Carry the annals in FILE into a new headless campaign.
          --write-legacy FILE  Record the resulting age in FILE.
          --seed            World seed for a headless run (default: 1).
          --scale           Squad size multiplier for a headless run (default: 1).
          --left, --right   Culture ids of the two armies or factions (default: hanmoe vs cheonwon).
          --wonders         Skirmish armies also field their sorcerer circle and monsters.
          --terrain         Draw the battlefield for a region terrain (plain, river, coast, forest, hills, mountain, steppe, desert, jungle); default: flat.
          --input-delay     Ticks between receiving a player's command and running it (default: 2).
          --max-players     Players a battle accepts; sides without a player are AI-driven (default: 2).
          --trace-seconds   In a headless run, print every squad and general every N game seconds.
          --trace-soldiers  With --trace-seconds, also list every soldier of units whose name contains NAME.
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
