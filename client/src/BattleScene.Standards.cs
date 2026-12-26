using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    // On deployment one squad keeps the cloth seen on the road. Its own
    // living standard bearer carries it even if the commander rides away.
    private readonly Dictionary<int, ImageTexture> _marchStandards = new();
    private bool _marchStandardsSet;

    private void AssignMarchStandards()
    {
        if (_marchStandardsSet) return;
        _marchStandardsSet = true;
        if (World.IsSiege || World.GuardCart || CampaignHandoff.Battle is not { } battle
            || CampaignHandoff.Run is not { } run || run.World.IsSea(battle.Region)) return;

        foreach (General commander in World.Generals)
        {
            if (commander.FieldCorps != 0 || !commander.IsAlive
                || CampaignHandoff.ArmyOnSide(commander.Side) is not { } host) continue;
            int company = -1;
            float nearest = float.PositiveInfinity;
            Vector2 centre = ToPixels(commander.Position);
            foreach (Squad squad in World.Squads)
            {
                if (squad.Side != commander.Side || !squad.IsFighting || Unseen(squad)) continue;
                float distance = centre.DistanceSquaredTo(ToPixels(squad.Anchor));
                if (distance >= nearest) continue;
                nearest = distance;
                company = squad.Id;
            }
            if (company < 0) continue;
            Color realm = new(run.Content.GetCulture(host.Culture).Palette.Accent1);
            _marchStandards[company] = Heraldry.Shared.ArmyBanner(run.World, host, realm, 13, 15);
        }
    }

    // The flag sits above the bearer. Picking the ground there can give a
    // different formation in the rank behind, especially on a pitched view.
    private readonly List<(int Squad, Rect2 Cloth, Rect2 Pole, Rect2 Bars)> _drawnStandards = new();

    private void DrawStandardTarget(Squad squad, Vector2 standard, float grow, Texture2D cloth, int pole, bool toLeft)
    {
        if (!_commandMode || !squad.IsFighting) return;

        // DrawSquadBanner has already applied the relief projection, zoom
        // compensation and yaw. Record its upright shapes in view axes.
        Vector2 basePoint = ToViewAxes(standard.Round());
        Rect2 Box(float x, float y, float w, float h) =>
            new(basePoint + new Vector2(x, y) * grow, new Vector2(w, h) * grow);
        float width = cloth.GetWidth();
        float top = 2f - pole;
        _drawnStandards.Add((squad.Id,
            Box(toLeft ? -width : 0f, top - 2f, width, cloth.GetHeight() + 4f),
            Box(-2f, top - 6f, 5f, pole + 6f),
            Box(-8f, -pole - 11f, 17f, 5f)));

        if (squad.Side != LocalSide || !_selectedSquads.Contains(squad.Id)) return;
        // A gold ferrule in the gap between flag and status bars. It stays
        // on the same pole while the bearer turns or the wind changes.
        Vector2 tip = new(0f, top - 5f);
        DrawCircle(tip, 3f, UiPalette.Void);
        DrawCircle(tip, 2f, UiPalette.GoldHi);
        DrawCircle(tip, 1f, UiPalette.Void);
    }

    private Squad? StandardUnder(Vector2 at)
    {
        Vector2 point = ToViewAxes(at);
        // Last painted is foremost. A routed or newly hidden unit must not
        // accept a command between this frame's drawing and its next input.
        for (int i = _drawnStandards.Count - 1; i >= 0; i--)
        {
            var mark = _drawnStandards[i];
            if (!mark.Cloth.HasPoint(point) && !mark.Pole.HasPoint(point) && !mark.Bars.HasPoint(point))
                continue;
            Squad squad = World.Squads[mark.Squad];
            if (squad.IsFighting && !Unseen(squad)) return squad;
        }
        return null;
    }
}
