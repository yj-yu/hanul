using System.Diagnostics;
using Hanul.Server.Net;
using Hanul.Shared.Net;
using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Server.Tests;

/// <summary>End-to-end lockstep over loopback UDP: real LiteNetLib sockets, real packets, no threads.</summary>
public class LockstepTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly BattleDescriptor Descriptor = new(42, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"), 1);

    [Fact]
    public void TwoClientsFollowTheServerTickForTickWithMatchingHashes()
    {
        using var server = NewServer();
        using var left = new BattleClient(Content.Value, "left", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "right", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);

        PumpUntil(server, new[] { left, right }, () => left.State == BattleClientState.Playing && right.State == BattleClientState.Playing, ticks: 0);
        Assert.Equal(0, left.Side);
        Assert.Equal(1, right.Side);
        Assert.NotEqual(left.PlayerId, right.PlayerId);

        // Both players push their general forward every tick while the server runs 120 ticks.
        int sent = 0;
        PumpUntil(server, new[] { left, right }, () => left.Tick >= 120 && right.Tick >= 120, ticks: 400, beforeTick: () =>
        {
            left.Submit(Input(left.GeneralId, FixVec2.UnitX));
            right.Submit(Input(right.GeneralId, -FixVec2.UnitX));
            sent++;
        });

        Assert.True(sent > 100);
        Assert.Equal(0, left.DesyncCount);
        Assert.Equal(0, right.DesyncCount);
        Assert.Equal(server.Hashes[left.Tick - 1], left.LastHash);
        Assert.Equal(server.Hashes[right.Tick - 1], right.LastHash);

        // The input made it through: both generals moved towards the middle.
        Assert.True(left.World!.Generals[left.GeneralId].Position.X > Fix64.FromInt(66), "left general never moved");
        Assert.True(right.World!.Generals[right.GeneralId].Position.X < Fix64.FromInt(134), "right general never moved");
    }

    [Fact]
    public void LateJoinerLoadsASnapshotAndStaysInSync()
    {
        using var server = NewServer();
        for (int i = 0; i < 60; i++)
        {
            server.Tick();
        }

        using var late = new BattleClient(Content.Value, "late");
        late.Connect("127.0.0.1", server.Port);
        PumpUntil(server, new[] { late }, () => late.State == BattleClientState.Playing, ticks: 0);
        Assert.True(late.Tick >= 60, $"joined at tick {late.Tick}");

        PumpUntil(server, new[] { late }, () => late.Tick >= 140, ticks: 300);
        Assert.Equal(0, late.DesyncCount);
        Assert.Equal(server.Hashes[late.Tick - 1], late.LastHash);
    }

    [Fact]
    public void ADivergedClientResyncsFromASnapshot()
    {
        using var server = NewServer();
        using var client = new BattleClient(Content.Value, "glitchy", preferredSide: 0);
        client.Connect("127.0.0.1", server.Port);
        PumpUntil(server, new[] { client }, () => client.State == BattleClientState.Playing, ticks: 0);
        PumpUntil(server, new[] { client }, () => client.Tick >= 20, ticks: 100);
        Assert.Equal(0, client.DesyncCount);

        // Corrupt the client's world behind the server's back: a squad order that the server never saw.
        BattleWorld world = client.World!;
        world.Advance(new[] { new SquadOrderCommand { Tick = world.Tick, PlayerId = 9, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Attack } });

        PumpUntil(server, new[] { client }, () => client.ResyncCount >= 1 && client.Tick > 40, ticks: 300);
        Assert.True(client.DesyncCount >= 1, "the divergence was not detected");
        Assert.Equal(1, client.ResyncCount);

        PumpUntil(server, new[] { client }, () => client.Tick >= 100, ticks: 300);
        Assert.Equal(server.Hashes[client.Tick - 1], client.LastHash);
        Assert.Equal(1, client.DesyncCount);
    }

    [Fact]
    public void ServerDropsCommandsForUnitsThePlayerDoesNotOwn()
    {
        using var server = NewServer();
        using var client = new BattleClient(Content.Value, "cheater", preferredSide: 0);
        client.Connect("127.0.0.1", server.Port);
        PumpUntil(server, new[] { client }, () => client.State == BattleClientState.Playing, ticks: 0);

        int enemyGeneral = client.GeneralId == 0 ? 1 : 0;
        int enemySquad = server.World.Squads.First(s => s.Side == 1).Id;
        PumpUntil(server, new[] { client }, () => client.Tick >= 40, ticks: 200, beforeTick: () =>
        {
            client.Submit(Input(enemyGeneral, FixVec2.UnitY));
            client.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = enemySquad, Order = SquadOrderKind.Retreat });
        });

        // Nothing from this player ever ran: the only commands in the tick lists come from the AI (player ids 0/1).
        Assert.Equal(0, client.DesyncCount);
        Assert.NotEqual(SquadOrderKind.Retreat, client.World!.Squads[enemySquad].Order);
    }

    [Fact]
    public void ALocalCampaignWithdrawalIsUnavailableInAMultiplayerBattle()
    {
        using var server = NewServer();
        using var client = new BattleClient(Content.Value, "commander", preferredSide: 0);
        client.Connect("127.0.0.1", server.Port);
        PumpUntil(server, new[] { client }, () => client.State == BattleClientState.Playing, ticks: 0);
        int id = server.World.Squads.First(s => s.Side == 0).Id;
        PumpUntil(server, new[] { client }, () => client.Tick >= 40, ticks: 200, beforeTick: () =>
        {
            client.Submit(new SquadOrderCommand
            {
                Tick = 0, PlayerId = 0, Sequence = 0, SquadId = id, Order = SquadOrderKind.Extract,
            });
        });
        Assert.NotEqual(SquadOrderKind.Extract, server.World.Squads[id].Order);
        Assert.NotEqual(SquadOrderKind.Extract, client.World!.Squads[id].Order);
        Assert.Equal(0, client.DesyncCount);
    }

    [Fact]
    public void OnlyTheBesiegerCanRedirectATower()
    {
        using var server = NewServer(Descriptor with { Siege = true, SiegeDays = 4 });
        using var left = new BattleClient(Content.Value, "besieger", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "garrison", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);
        BattleClient[] clients = { left, right };
        PumpUntil(server, clients, () => clients.All(c => c.State == BattleClientState.Playing), ticks: 0);

        SiegeEngine tower = server.World.Engines.Single(e => e.Kind == SiegeEngineKind.Tower);
        SiegeEngineOrderCommand stop = new()
        {
            Tick = 0, PlayerId = 0, Sequence = 0, EngineId = tower.Id, Order = SiegeEngineOrderKind.Hold,
        };
        right.Submit(stop);
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= 10), ticks: 30);
        Assert.Equal(SiegeEngineState.Moving, tower.State);

        left.Submit(stop);
        PumpUntil(server, clients, () => clients.All(c => c.World!.Engines[tower.Id].State == SiegeEngineState.Holding), ticks: 30);
        int row = server.World.GateCentre.Y.FloorToInt() + 24;
        left.Submit(stop with { Order = SiegeEngineOrderKind.Deploy, Row = row });
        PumpUntil(server, clients, () => clients.All(c => c.World!.Engines[tower.Id].Dock.Y.FloorToInt() == row), ticks: 30);
        Assert.Equal(SiegeEngineState.Moving, tower.State);
        Assert.All(clients, c =>
        {
            Assert.Equal(0, c.DesyncCount);
            Assert.Equal(server.Hashes[c.Tick - 1], c.LastHash);
        });
    }

    [Fact]
    public void OnlyTheBesiegerCanWithdrawAWheeledEngine()
    {
        using var server = NewServer(Descriptor with { Siege = true, SiegeDays = 4, Terrain = Terrain.Plain });
        using var left = new BattleClient(Content.Value, "besieger", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "garrison", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);
        BattleClient[] clients = { left, right };
        PumpUntil(server, clients, () => clients.All(c => c.State == BattleClientState.Playing), ticks: 0);

        SiegeEngine tower = server.World.Engines.Single(e => e.Kind == SiegeEngineKind.Tower);
        FixVec2 dock = tower.Dock;
        PumpUntil(server, clients, () => clients.All(c => c.World!.Engines[tower.Id].State == SiegeEngineState.Docked), ticks: 1500);

        var withdraw = new SiegeEngineOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, EngineId = tower.Id, Order = SiegeEngineOrderKind.Withdraw,
        };
        int targetTick = server.World.Tick + 15;
        right.Submit(withdraw);
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= targetTick), ticks: 50);
        Assert.Equal(SiegeEngineState.Docked, tower.State);

        left.Submit(withdraw);
        PumpUntil(server, clients,
            () => clients.All(c => c.World!.Engines[tower.Id].State == SiegeEngineState.Withdrawing), ticks: 50);
        PumpUntil(server, clients,
            () => clients.All(c => c.World!.Engines[tower.Id].State == SiegeEngineState.Withdrawn), ticks: 1000);
        Assert.Equal(SiegeEngineState.Withdrawn, tower.State);
        Assert.True(tower.Position.X < dock.X);
        Assert.Equal(dock, tower.Dock);
        Assert.All(clients, c =>
        {
            Assert.Equal(tower.Position, c.World!.Engines[tower.Id].Position);
            Assert.Equal(0, c.DesyncCount);
            Assert.Equal(server.Hashes[c.Tick - 1], c.LastHash);
        });
    }

    [Fact]
    public void OnlyTheGarrisonCanBuildAGateBrace()
    {
        using var server = NewServer(Descriptor with { Siege = true, SiegeDays = 2, Terrain = Terrain.Plain });
        using var left = new BattleClient(Content.Value, "besieger", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "garrison", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);
        BattleClient[] clients = { left, right };
        PumpUntil(server, clients, () => clients.All(c => c.State == BattleClientState.Playing), ticks: 0);

        Squad builder = server.World.Squads.Where(server.World.CanBuildGateBrace)
            .MinBy(s => FixVec2.DistanceSquared(s.Anchor, server.World.GateBracePost))!;
        Assert.NotNull(builder);
        var order = new SquadOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, SquadId = builder.Id, Order = SquadOrderKind.BraceGate,
        };
        left.Submit(order);
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= 18), ticks: 50);
        Assert.Null(server.World.GateBraceBuilder);

        right.Submit(order);
        PumpUntil(server, clients, () => clients.All(c => c.World!.GateBraceBuilder?.Id == builder.Id), ticks: 50);
        PumpUntil(server, clients, () => clients.All(c => c.World!.GateBraceBuilt), ticks: 1500);
        Assert.True(server.World.GateBraceBuilt);
        Assert.Equal(server.World.GateBraceMaxHp, server.World.GateBraceHp);
        Assert.All(clients, c =>
        {
            Assert.Equal(server.World.GateBraceHp, c.World!.GateBraceHp);
            Assert.Equal(0, c.DesyncCount);
            Assert.Equal(server.Hashes[c.Tick - 1], c.LastHash);
        });
    }

    [Fact]
    public void ContendingTowerOrdersLeaveTheSameLaneReservedOnAllPeers()
    {
        using var server = NewServer(Descriptor with { Siege = true, SiegeDays = 8, Terrain = Terrain.Plain });
        using var left = new BattleClient(Content.Value, "besieger", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "garrison", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);
        BattleClient[] clients = { left, right };
        PumpUntil(server, clients, () => clients.All(c => c.State == BattleClientState.Playing), ticks: 0);

        SiegeEngine[] towers = server.World.Engines.Where(e => e.Kind == SiegeEngineKind.Tower).ToArray();
        Assert.Equal(2, towers.Length);
        var first = towers[0];
        var second = towers[1];
        FixVec2 secondDock = second.Dock;
        int middle = server.World.GateCentre.Y.FloorToInt();
        int row = Enumerable.Range(middle - 42, 85).First(candidate =>
            candidate != first.Dock.Y.FloorToInt() && candidate != second.Dock.Y.FloorToInt()
            && server.World.TryEngineDock(first, candidate, out _) && server.World.TryEngineDock(second, candidate, out _));

        var deploy = new SiegeEngineOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, EngineId = first.Id, Order = SiegeEngineOrderKind.Deploy, Row = row,
        };
        left.Submit(deploy);
        left.Submit(deploy with { EngineId = second.Id });
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= 20), ticks: 50);

        Assert.Equal(row, first.Dock.Y.FloorToInt());
        Assert.Equal(secondDock, second.Dock);
        Assert.All(clients, client =>
        {
            Assert.Equal(first.Dock, client.World!.Engines[first.Id].Dock);
            Assert.Equal(secondDock, client.World.Engines[second.Id].Dock);
            Assert.Equal(0, client.DesyncCount);
            Assert.Equal(server.Hashes[client.Tick - 1], client.LastHash);
        });
    }

    [Fact]
    public void TheGarrisonCanChooseAndRecallItsSortieInLockstep()
    {
        using var server = NewServer(Descriptor with { Siege = true, SiegeDays = 4, Terrain = Terrain.Hills });
        using var left = new BattleClient(Content.Value, "besieger", preferredSide: 0);
        using var right = new BattleClient(Content.Value, "garrison", preferredSide: 1);
        left.Connect("127.0.0.1", server.Port);
        right.Connect("127.0.0.1", server.Port);
        BattleClient[] clients = { left, right };
        PumpUntil(server, clients, () => clients.All(c => c.State == BattleClientState.Playing), ticks: 0);

        SiegeEngine tower = server.World.Engines.Single(e => e.Kind == SiegeEngineKind.Tower);
        Squad reserve = server.World.Squads.First(s => s.Side == 1 && server.World.UnitTypeOf(s).Role == UnitRole.Infantry);
        int automatic = Assert.IsType<int>(server.World.PreviewSortieExitRow(reserve, tower));
        int chosen = Assert.Single(server.World.PosternRows, row => row != automatic);
        SquadOrderCommand attack = new()
        {
            Tick = 0, PlayerId = 0, Sequence = 0, SquadId = reserve.Id, Order = SquadOrderKind.SabotageEngine,
            TargetSquadId = tower.Id, SortieExitRow = chosen,
        };
        right.Submit(attack);
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= 30), ticks: 60);
        Assert.Equal(SquadOrderKind.SabotageEngine, reserve.Order);
        Assert.Equal(chosen, server.World.PreviewSortieReturnRow(reserve));
        Assert.All(clients, c => Assert.Equal(chosen, c.World!.PreviewSortieReturnRow(c.World.Squads[reserve.Id])));
        SquadOrderCommand recall = attack with { Order = SquadOrderKind.RecallSortie, TargetSquadId = -1, SortieExitRow = -1 };
        left.Submit(recall);
        PumpUntil(server, clients, () => clients.All(c => c.Tick >= 40), ticks: 40);
        Assert.Equal(SquadOrderKind.SabotageEngine, reserve.Order);

        right.Submit(recall);
        PumpUntil(server, clients, () => clients.All(c => c.World!.Squads[reserve.Id].Order == SquadOrderKind.RecallSortie), ticks: 40);
        Assert.All(clients, c =>
        {
            Assert.Equal(0, c.DesyncCount);
            Assert.Equal(server.Hashes[c.Tick - 1], c.LastHash);
        });
    }

    private static BattleServer NewServer(BattleDescriptor? descriptor = null)
    {
        var server = new BattleServer(Content.Value, descriptor ?? Descriptor, new BattleServerOptions(Port: 0, InputDelayTicks: 2));
        server.Start();
        return server;
    }

    private static GeneralInputCommand Input(int generalId, FixVec2 move) => new()
    {
        Tick = 0,
        PlayerId = 0,
        Sequence = 0,
        GeneralId = generalId,
        Move = move,
        Aim = move,
        Buttons = GeneralButtons.None,
    };

    /// <summary>
    /// Pumps server and clients until <paramref name="done"/> holds. With <paramref name="ticks"/> above zero the
    /// server also advances, one tick per pump. Real sockets need a little wall time, hence the deadline.
    /// </summary>
    private static void PumpUntil(BattleServer server, BattleClient[] clients, Func<bool> done, int ticks, Action? beforeTick = null)
    {
        var deadline = Stopwatch.StartNew();
        int advanced = 0;
        while (!done())
        {
            if (deadline.Elapsed > TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException($"Condition not met after {advanced} ticks; client states: {string.Join(", ", clients.Select(c => $"{c.State}@{c.Tick}"))}");
            }

            if (ticks > 0 && advanced < ticks)
            {
                beforeTick?.Invoke();
                foreach (BattleClient client in clients)
                {
                    client.Poll();
                }

                server.Tick();
                advanced++;
            }
            else
            {
                server.Poll();
            }

            foreach (BattleClient client in clients)
            {
                client.Poll();
            }

            Thread.Sleep(1);
        }
    }
}

internal static class RepoPaths
{
    public static string ContentRoot => Path.Combine(RepoRoot, "content");

    public static string RepoRoot
    {
        get
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir, "Hanul.sln")))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir);
            }

            throw new InvalidOperationException("Could not find the repository root (Hanul.sln) above the test binary.");
        }
    }
}
