using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int AbilityOutlineSegments = 64;
    private readonly Vector2[] _abilityOutline = new Vector2[AbilityOutlineSegments + 1];

    private (General Caster, GeneralSkill? Skill, float Radius, bool Ready)? HoveredAbility()
    {
        if (_resultShown || _battleControls is { Visible: true } || _session is not { Ready: true, AcceptsInput: true }
            || LocalGeneralId < 0 || LocalGeneralId >= World.Generals.Count
            || World.Generals[LocalGeneralId] is not { IsAlive: true } caster)
        {
            return null;
        }

        int slot = _topHud?.HoveredAbilitySlot ?? -1;
        if (slot == 0)
        {
            return (caster, null, (float)BattleWorld.RallyShoutRadius.ToDouble(), caster.RallyStatus.Ready);
        }

        int index = slot - 1;
        if ((uint)index >= (uint)Math.Min(caster.Stats.Skills.Count, General.MaxSkills))
        {
            return null;
        }

        GeneralSkill skill = caster.Stats.Skills[index];
        return (caster, skill, (float)skill.Radius.ToDouble(), caster.SkillStatus(index).Ready);
    }

    private void DrawAbilityRangePreview(Rect2 view)
    {
        if (HoveredAbility() is not { } ability)
        {
            return;
        }

        bool hostile = ability.Skill?.Kind is GeneralSkillKind.Sweep or GeneralSkillKind.Terror or GeneralSkillKind.Fog;
        Color color = hostile ? UiPalette.Vermilion.Lightened(0.3f) : UiPalette.Jade.Lightened(0.25f);
        float opacity = ability.Ready ? 0.90f : 0.47f;
        float scale = 1f / _zoom;
        float radius = ability.Radius * PixelsPerTile;
        Vector2 centre = _fx.GeneralAt(ability.Caster.Id, _session!.TickFraction);
        BattleFx.TraceSkillRadius(_abilityOutline, centre, radius, _groundLayer?.Relief);
        DrawPolyline(_abilityOutline, new Color(UiPalette.Ink, opacity * 0.8f), 4f * scale, antialiased: true);
        DrawPolyline(_abilityOutline, new Color(color, opacity), 2f * scale, antialiased: true);

        if (ability.Skill is not { } skill || skill.Kind == GeneralSkillKind.Sweep)
        {
            return;
        }

        foreach (Squad squad in World.Squads)
        {
            if (Unseen(squad) || !World.IsGeneralSkillSquadTarget(ability.Caster, skill, squad))
            {
                continue;
            }
            Vector2 anchor = PresentedBattleFoot(new Vector2((float)squad.Anchor.X.ToDouble(), (float)squad.Anchor.Y.ToDouble()) * PixelsPerTile);
            if (view.HasPoint(anchor))
            {
                DrawCircle(anchor, 4f * scale, new Color(UiPalette.Ink, opacity), antialiased: true);
                DrawCircle(anchor, 2.5f * scale, new Color(color, opacity), antialiased: true);
            }
        }
    }
}
