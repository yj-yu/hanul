using Hanul.Client.Session;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

/// <summary>A local practice battle with a wide ridge and a lower approach visible from the same deployment.</summary>
internal static class RidgePractice
{
    public const ulong Seed = 3;
    public static readonly ContentId OwnCulture = ContentId.Parse("core:culture/cheonwon");
    public static readonly ContentId EnemyCulture = ContentId.Parse("core:culture/karamsar");

    public static BattleSetup Create(ContentDatabase content)
    {
        var own = new ArmySetup(0, OwnCulture, new SquadSetup[]
        {
            new(ContentId.Parse("core:unit/cheonwon_archer"), 18, FixVec2.FromInts(100, 58), Fix64.Zero),
            new(ContentId.Parse("core:unit/cheonwon_spear"), 24, FixVec2.FromInts(106, 65), Fix64.Zero),
        });
        var enemy = new ArmySetup(1, EnemyCulture, new SquadSetup[]
        {
            new(ContentId.Parse("core:unit/karamsar_archer"), 18, FixVec2.FromInts(132, 59), Fix64.Pi),
            new(ContentId.Parse("core:unit/karamsar_cavalry"), 18, FixVec2.FromInts(133, 69), Fix64.Pi),
        });
        var generals = new GeneralSetup[]
        {
            new(0, 0, FixVec2.FromInts(97, 58), Fix64.Zero, BattleSetup.GeneralStatsOf(content, OwnCulture)),
            new(1, 1, FixVec2.FromInts(134, 64), Fix64.Pi, BattleSetup.GeneralStatsOf(content, EnemyCulture)),
        };
        return new BattleSetup(content, Seed, own, enemy, generals, field: Battlefield.Generate(Seed, Terrain.Hills));
    }
}

public partial class BattleScene
{
    private void PrepareRidgePractice()
    {
        if (!_ridgePractice || _session is not LocalBattleSession local)
        {
            return;
        }

        _commandMode = true;
        _commandCam = ToPixels(FixVec2.FromInts(111, 60));
        _zoom = _zoomTarget = 0.8f;
        _zoomGiven = true;
        _lastOrder = Loc.T("능선과 길목을 살펴보고 부대를 배치하자");
        local.SetPaused(true);
        RefreshHints();
    }
}