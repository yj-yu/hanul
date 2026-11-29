using Godot;
using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client;

/// <summary>
/// First scene. Proves that the client links the simulation core and can read the content packs by
/// running a short headless skirmish and showing its state hash. The real boot flow (Steam auth,
/// world select) replaces this in a later sprint.
/// </summary>
public partial class Boot : Node2D
{
    public override void _Ready()
    {
        string status;
        try
        {
            ContentDatabase content = ContentDatabase.LoadDirectory(ContentPaths.Resolve());
            BattleSetup setup = BattleSetup.Skirmish(
                content,
                seed: 42,
                ContentId.Parse("core:culture/hanmoe"),
                ContentId.Parse("core:culture/cheonwon"));
            var simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));
            simulation.Run(SimClock.BattleTicks(5));
            status = Loc.F("protocol {0} · content {1} · 5초 전투 해시 {2:x16}", ProtocolVersion.Current, content.Version, simulation.LastHash);
        }
        catch (System.IO.IOException ex)
        {
            status = Loc.F("콘텐츠를 찾을 수 없습니다: {0}", ex.Message);
        }

        GD.Print(status);
        GetNode<Label>("Status").Text = status;
    }
}
