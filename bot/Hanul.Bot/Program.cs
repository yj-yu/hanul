using System.Diagnostics;
using System.Globalization;
using Hanul.Shared.Net;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

// hanul-bot --connect host:port [--bots N] [--content DIR] [--seconds N]
string host = "127.0.0.1";
int port = 27015;
int bots = 1;
string? contentRoot = null;
int seconds = 600;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--connect":
        {
            string[] parts = args[++i].Split(':');
            host = parts[0];
            port = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : port;
            break;
        }

        case "--bots":
            bots = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--content":
            contentRoot = args[++i];
            break;
        case "--seconds":
            seconds = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        default:
            Console.Error.WriteLine($"Unknown argument '{args[i]}'. Usage: hanul-bot --connect host:port [--bots N] [--content DIR] [--seconds N]");
            return 2;
    }
}

ContentDatabase content = ContentDatabase.LoadDirectory(FindContent(contentRoot));
var clients = new List<(BattleClient Client, BattleAi? Ai)>();
for (int i = 0; i < bots; i++)
{
    var client = new BattleClient(content, $"bot-{i}");
    int index = i;
    client.Log += line => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"bot-{index}: {line}"));
    client.Connect(host, port);
    clients.Add((client, null));
}

var clock = Stopwatch.StartNew();
int lastTick = -1;
while (clock.Elapsed.TotalSeconds < seconds)
{
    bool anyAlive = false;
    for (int i = 0; i < clients.Count; i++)
    {
        (BattleClient client, BattleAi? ai) = clients[i];
        client.Poll();
        if (client.State == BattleClientState.Playing && client.World is BattleWorld world)
        {
            anyAlive = true;
            ai ??= new BattleAi(client.Side, client.PlayerId, (ulong)client.PlayerId * 7919);
            clients[i] = (client, ai);
            if (world.Tick != lastTick)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    client.Submit(command);
                }
            }
        }
        else if (client.State is BattleClientState.Connecting or BattleClientState.Joining)
        {
            anyAlive = true;
        }
    }

    if (clients.Count > 0 && clients[0].Client.World is BattleWorld w && w.Tick != lastTick && w.Tick % 100 == 0)
    {
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"tick={w.Tick} hash={clients[0].Client.LastHash:x16} ping={clients[0].Client.Ping}ms queued={clients[0].Client.QueuedTicks} desyncs={clients[0].Client.DesyncCount} alive={w.AliveCount(0)}/{w.AliveCount(1)}"));
    }

    lastTick = clients.Count > 0 && clients[0].Client.World is BattleWorld ww ? ww.Tick : lastTick;
    if (!anyAlive)
    {
        break;
    }

    if (clients.Count > 0 && clients[0].Client.World is { IsOver: true })
    {
        Console.WriteLine("battle over");
        break;
    }

    Thread.Sleep(5);
}

foreach ((BattleClient client, _) in clients)
{
    client.Dispose();
}

return 0;

static string FindContent(string? explicitRoot)
{
    if (!string.IsNullOrEmpty(explicitRoot))
    {
        return Path.GetFullPath(explicitRoot);
    }

    foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        string? dir = start;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "content");
            if (File.Exists(Path.Combine(candidate, "core", "pack.json")))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }
    }

    throw new DirectoryNotFoundException("No content folder found. Pass --content <dir>.");
}
