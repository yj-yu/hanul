using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int AbilityOutlineSegments = 64;
    private readonly Vector2[] _abilityOutline = new Vector2[AbilityOutlineSegments + 1];
    private int _pinnedAbilitySlot = -1;
    private readonly List<AbilityTargetMark> _abilityTargets = new();
    private readonly List<Rect2> _abilityMarkBounds = new();
    private (BattleWorld World, int Tick, int Slot, int Caster)? _abilityTargetsFor;
    private AbilityTargetCounts _abilityTargetCounts;
    private (AbilityTargetCounts Counts, int Slot, int Caster, GeneralAbilityBlocker Blocker, int Seconds, bool SelfRecovery, string Language)? _shownAbilityPreview;

    private readonly record struct AbilityPreview(General Caster, int Slot, GeneralSkill? Skill, Fix64 Radius, GeneralAbilityStatus Status)
    {
        public bool Hostile => Skill?.Kind is GeneralSkillKind.Sweep or GeneralSkillKind.Terror or GeneralSkillKind.Fog;
    }

    private enum AbilityMarkKind { Ally, Enemy, Recovering, Mastery, Strike, General }

    private readonly record struct AbilityTargetMark(AbilityMarkKind Kind, int Subject,
        Vector2 Previous, Vector2 Current, string Count = "", bool Mastered = false);

    private readonly record struct AbilityTargetCounts(int Allies, int Recovering, int EnemySquads, int Soldiers,
        int StruckSquads, int Generals, int Supported);

    private General? PreviewCaster() =>
        !_resultShown && _battleControls is not { Visible: true } && _overview is not { Visible: true }
        && _menu is not { IsOpen: true } && _session is { Ready: true, AcceptsInput: true }
        && LocalGeneralId >= 0 && LocalGeneralId < World.Generals.Count
        && World.Generals[LocalGeneralId] is { IsAlive: true } caster ? caster : null;

    private void CycleAbilityPreview()
    {
        if (PreviewCaster() is not { } caster)
        {
            return;
        }

        int next = _pinnedAbilitySlot + 1;
        PinAbilityPreview(next <= Math.Min(caster.Stats.Skills.Count, General.MaxSkills) ? next : -1);
    }

    private void PinAbilityPreview(int slot)
    {
        if (PreviewCaster() is not { } caster || slot > Math.Min(caster.Stats.Skills.Count, General.MaxSkills))
        {
            return;
        }

        _pinnedAbilitySlot = slot;
    }

    private AbilityPreview? PreviewedAbility()
    {
        if (PreviewCaster() is not { } caster)
        {
            return null;
        }

        int slot = _pinnedAbilitySlot >= 0 ? _pinnedAbilitySlot : _topHud?.HoveredAbilitySlot ?? -1;
        if (slot == 0)
        {
            return new AbilityPreview(caster, slot, null, BattleWorld.RallyShoutRadius, caster.RallyStatus);
        }

        int index = slot - 1;
        if ((uint)index >= (uint)Math.Min(caster.Stats.Skills.Count, General.MaxSkills))
        {
            return null;
        }

        GeneralSkill skill = caster.Stats.Skills[index];
        return new AbilityPreview(caster, slot, skill, skill.Radius, caster.SkillStatus(index));
    }

    private static Color AbilityTargetColor(bool hostile) =>
        hostile ? UiPalette.Vermilion.Lightened(0.3f) : UiPalette.Jade.Lightened(0.25f);

    private void DrawAbilityRangePreview()
    {
        if (PreviewedAbility() is not { } ability)
            return;

        float opacity = ability.Status.Ready ? 0.90f : 0.52f;
        float scale = 1f / _zoom;
        Vector2 centre = _fx.GeneralAt(ability.Caster.Id, _session!.TickFraction);
        DrawRange(ability.Radius, AbilityTargetColor(ability.Hostile));
        if (ability.Skill is { } skill)
        {
            if (skill.Flourish == SkillFlourish.Sting && BattleWorld.FlourishStingRadius != ability.Radius)
                DrawRange(BattleWorld.FlourishStingRadius, AbilityTargetColor(hostile: true), secondary: true);
        }

        void DrawRange(Fix64 radius, Color color, bool secondary = false)
        {
            BattleFx.TraceSkillRadius(_abilityOutline, centre, (float)radius.ToDouble() * PixelsPerTile, _groundLayer?.Relief);
            if (secondary)
            {
                for (int i = 0; i < AbilityOutlineSegments; i += 2)
                {
                    DrawLine(_abilityOutline[i], _abilityOutline[i + 1], new Color(UiPalette.Ink, opacity), 4f * scale, true);
                    DrawLine(_abilityOutline[i], _abilityOutline[i + 1], new Color(color, opacity), 2f * scale, true);
                }
            }
            else
            {
                DrawPolyline(_abilityOutline, new Color(UiPalette.Ink, opacity * 0.8f), 4f * scale, antialiased: true);
                DrawPolyline(_abilityOutline, new Color(color, opacity), 2f * scale, antialiased: true);
            }
        }
    }

    private void UpdateAbilityTargets(AbilityPreview ability)
    {
        var key = (World, World.Tick, ability.Slot, ability.Caster.Id);
        if (_abilityTargetsFor == key)
            return;

        _abilityTargetsFor = key;
        _abilityTargets.Clear();
        int allies = 0, recovering = 0, enemySquads = 0, soldiers = 0, struckSquads = 0, generals = 0, supported = 0;
        Fix64 strike = ability.Skill is { } damaging ? BattleWorld.GeneralSkillStrikeRadius(damaging) : Fix64.Zero;
        Fix64 strikeSquared = strike * strike;
        foreach (Squad squad in World.Squads)
        {
            if (Unseen(squad))
                continue;

            bool enemy = squad.Side != ability.Caster.Side;
            if (ability.Skill is not { } skill)
            {
                if (World.IsRallyShoutSquadTarget(ability.Caster, squad))
                {
                    bool routed = squad.State == SquadState.Routing;
                    if (routed) recovering++;
                    else allies++;
                    MarkSquad(squad, routed ? AbilityMarkKind.Recovering : AbilityMarkKind.Ally, World.RallyShoutAnchor(squad));
                }
                continue;
            }

            bool primary = World.IsGeneralSkillSquadTarget(ability.Caster, skill, squad);
            bool bonus = World.IsGeneralSkillFlourishSquadTarget(ability.Caster, skill, squad);
            if (primary && enemy) enemySquads++;
            if (primary && !enemy) allies++;
            if (bonus) supported++;
            if (primary || bonus)
            {
                AbilityMarkKind kind = !primary ? AbilityMarkKind.Mastery : enemy ? AbilityMarkKind.Enemy : AbilityMarkKind.Ally;
                MarkSquad(squad, kind, squad.Anchor, mastered: primary && bonus);
            }

            if (!enemy || strike <= Fix64.Zero || squad.Alive == 0)
                continue;

            int end = squad.FirstSoldier + squad.SoldierCount;
            Vector2 previous = Vector2.Zero;
            Vector2 current = Vector2.Zero;
            int struck = 0;
            for (int i = squad.FirstSoldier; i < end; i++)
            {
                ref readonly Soldier soldier = ref World.Soldiers[i];
                if (!BattleWorld.IsGeneralSkillSoldierTarget(ability.Caster, soldier, strikeSquared))
                    continue;

                previous += _fx.SoldierAt(i, 0f);
                current += _fx.SoldierAt(i, 1f);
                struck++;
            }
            if (struck > 0)
            {
                soldiers += struck;
                struckSquads++;
                _abilityTargets.Add(new AbilityTargetMark(AbilityMarkKind.Strike, squad.Id, previous / struck, current / struck,
                    struck.ToString(CultureInfo.InvariantCulture)));
            }
        }

        if (ability.Skill is { Kind: GeneralSkillKind.Sweep } sweep)
        {
            Fix64 radiusSquared = sweep.Radius * sweep.Radius;
            foreach (General other in World.Generals)
            {
                if (BattleWorld.IsSweepGeneralTarget(ability.Caster, other, radiusSquared))
                {
                    generals++;
                    _abilityTargets.Add(new AbilityTargetMark(AbilityMarkKind.General, other.Id, Vector2.Zero, Vector2.Zero));
                }
            }
        }

        _abilityTargetCounts = new AbilityTargetCounts(allies, recovering, enemySquads, soldiers, struckSquads, generals, supported);

        void MarkSquad(Squad squad, AbilityMarkKind kind, FixVec2 fallback, bool mastered = false)
        {
            Vector2 position = ToPixels(fallback);
            _abilityTargets.Add(new AbilityTargetMark(kind, squad.Id, position, position, Mastered: mastered));
        }
    }

    private void PresentAbilityPreview()
    {
        if (_topHud is null)
            return;

        if (PreviewedAbility() is not { } ability)
        {
            _abilityTargetsFor = null;
            _shownAbilityPreview = null;
            _topHud.PresentAbilityPreview(string.Empty, string.Empty);
            return;
        }

        UpdateAbilityTargets(ability);
        AbilityTargetCounts count = _abilityTargetCounts;
        int seconds = (ability.Status.CooldownTicks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;
        bool selfRecovery = ability.Skill?.Flourish == SkillFlourish.SecondWind;
        var display = (count, ability.Slot, ability.Caster.Id, ability.Status.Blocker, seconds, selfRecovery, Loc.Language);
        if (_shownAbilityPreview == display)
            return;

        _shownAbilityPreview = display;
        var targets = new List<string>(6);
        if (count.Allies > 0) targets.Add(Loc.F("아군 {0}개 부대", count.Allies));
        if (count.Recovering > 0) targets.Add(Loc.F("재집결 {0}개 부대", count.Recovering));
        if (count.EnemySquads > 0) targets.Add(Loc.F("적 {0}개 부대", count.EnemySquads));
        if (count.Soldiers > 0)
            targets.Add(count.StruckSquads > 1 ? Loc.F("적 {0}개 부대의 병사 {1}명", count.StruckSquads, count.Soldiers)
                : Loc.F("적 병사 {0}명", count.Soldiers));
        if (count.Generals > 0) targets.Add(Loc.F("적 장수 {0}명", count.Generals));
        if (count.Supported > 0) targets.Add(Loc.F("숙련 효과 {0}개 부대", count.Supported));
        if (selfRecovery)
            targets.Add(Loc.T("자신의 기력 회복"));
        if (targets.Count == 0)
            targets.Add(Loc.T("범위 안에 보이는 대상 없음"));

        string status = ability.Status.Blocker switch
        {
            GeneralAbilityBlocker.Cooldown => Loc.F("재사용까지 {0}초", seconds),
            GeneralAbilityBlocker.Stamina => Loc.T("기력 부족"),
            _ => string.Empty,
        };

        string name = ability.Skill is { } skill ? Loc.Of(skill.Names) : Loc.T("집결");
        _topHud.PresentAbilityPreview(status.Length > 0 ? $"{name}  |  {status}" : name, string.Join(", ", targets));
    }

    private void DrawAbilityTargetPreview(Rect2 view)
    {
        if (PreviewedAbility() is not { } ability)
            return;

        UpdateAbilityTargets(ability);
        float alpha = _session!.TickFraction;
        float opacity = ability.Status.Ready ? 0.96f : 0.62f;
        _abilityMarkBounds.Clear();
        foreach (AbilityTargetMark mark in _abilityTargets)
        {
            Vector2 ground = mark.Previous.Lerp(mark.Current, alpha);
            Vector2 anchor = PresentedBattleFoot(ground);
            Vector2 offset = new(0f, -12f);
            if (mark.Kind == AbilityMarkKind.General)
            {
                anchor = PresentedBattleFoot(_fx.GeneralAt(mark.Subject, alpha));
                offset = new Vector2(-13f, -14f);
            }
            else if (mark.Kind != AbilityMarkKind.Strike && TryStandardPosition(World.Squads[mark.Subject], out Vector2 standard, out float perspective))
            {
                anchor = standard;
                float bannerScale = Mathf.Max(1f, 0.9f / _zoom) * perspective * _zoom;
                offset = new Vector2(18f, -16f) * bannerScale;
            }

            if (view.HasPoint(anchor))
            {
                float width = mark.Kind == AbilityMarkKind.Strike ? Math.Max(16, mark.Count.Length * 6 + 7) : 14f;
                offset = PlaceAbilityMark(anchor, offset, width);
                DrawSetTransform(anchor, _viewYawRadians, Vector2.One / _zoom);
                DrawAbilityMark(mark, offset, width, opacity);
            }
        }
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private Vector2 PlaceAbilityMark(Vector2 anchor, Vector2 offset, float width)
    {
        // The camera translation is shared by every mark and does not affect which plates overlap.
        Vector2 screen = anchor.Rotated(-_viewYawRadians) * _zoom;
        var rect = new Rect2(screen + offset - new Vector2(width / 2f, 6f), new Vector2(width, 12f));
        for (int shift = 0; shift < 4; shift++)
        {
            bool overlaps = false;
            foreach (Rect2 used in _abilityMarkBounds)
            {
                if (used.Intersects(rect.Grow(2f)))
                {
                    overlaps = true;
                    break;
                }
            }
            if (!overlaps)
                break;

            rect.Position -= new Vector2(0f, 14f);
            offset.Y -= 14f;
        }
        _abilityMarkBounds.Add(rect);
        return offset;
    }

    private void DrawAbilityMark(AbilityTargetMark mark, Vector2 at, float width, float opacity)
    {
        Color accent = mark.Kind switch
        {
            AbilityMarkKind.General or AbilityMarkKind.Enemy or AbilityMarkKind.Strike => AbilityTargetColor(hostile: true),
            AbilityMarkKind.Mastery => UiPalette.GoldHi,
            _ => AbilityTargetColor(hostile: false),
        };
        Color ink = new(UiPalette.Ink, 0.93f);
        Color color = new(accent, opacity);
        Rect2 plate = new(at - new Vector2(width / 2f, 6f), new Vector2(width, 12f));
        DrawLine(Vector2.Zero, at, new Color(UiPalette.Ink, 0.72f), 3f, true);
        DrawLine(Vector2.Zero, at, new Color(accent, opacity * 0.72f), 1f, true);
        DrawRect(plate, ink);
        DrawRect(plate, color, filled: false);

        switch (mark.Kind)
        {
            case AbilityMarkKind.Ally:
                Stroke(-4, -3, 4, -3);
                Stroke(-4, -3, -3, 1);
                Stroke(4, -3, 3, 1);
                Stroke(-3, 1, 0, 4);
                Stroke(3, 1, 0, 4);
                break;
            case AbilityMarkKind.Enemy:
                Stroke(-4, -4, 4, 4);
                Stroke(4, -4, -4, 4);
                break;
            case AbilityMarkKind.Recovering:
                Stroke(-4, 1, 0, -3);
                Stroke(4, 1, 0, -3);
                Stroke(-4, 4, 0, 0);
                Stroke(4, 4, 0, 0);
                break;
            case AbilityMarkKind.Mastery:
                Stroke(-4, 0, 4, 0);
                Stroke(0, -4, 0, 4);
                break;
            case AbilityMarkKind.Strike:
                DrawString(PixelFont.Small, plate.Position + new Vector2(0, 9f), mark.Count,
                    HorizontalAlignment.Center, width, 9, new Color(UiPalette.Cream, opacity));
                break;
            case AbilityMarkKind.General:
                Stroke(-4, 0, 0, -4);
                Stroke(0, -4, 4, 0);
                Stroke(4, 0, 0, 4);
                Stroke(0, 4, -4, 0);
                break;
        }

        if (mark.Mastered)
        {
            Vector2 inset = plate.End - new Vector2(1f, 1f);
            DrawRect(new Rect2(inset - new Vector2(4f, 4f), new Vector2(7f, 7f)), ink);
            DrawLine(inset - new Vector2(2f, 0f), inset + new Vector2(2f, 0f), new Color(UiPalette.GoldHi, opacity), 1.3f);
            DrawLine(inset - new Vector2(0f, 2f), inset + new Vector2(0f, 2f), new Color(UiPalette.GoldHi, opacity), 1.3f);
        }

        void Stroke(float x, float y, float toX, float toY) =>
            DrawLine(at + new Vector2(x, y), at + new Vector2(toX, toY), color, 1.3f, true);
    }
}
