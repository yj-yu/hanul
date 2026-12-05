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
    private (BattleWorld World, int Tick, int Slot, int Caster)? _abilityTargetsFor;
    private AbilityTargetCounts _abilityTargetCounts;
    private (AbilityTargetCounts Counts, int Slot, int Caster, GeneralAbilityBlocker Blocker, int Seconds, bool SelfRecovery, string Language)? _shownAbilityPreview;

    private readonly record struct AbilityPreview(General Caster, int Slot, GeneralSkill? Skill, Fix64 Radius, GeneralAbilityStatus Status)
    {
        public bool Hostile => Skill?.Kind is GeneralSkillKind.Sweep or GeneralSkillKind.Terror or GeneralSkillKind.Fog;
    }

    private readonly record struct AbilityTargetMark(FixVec2 Position, bool Hostile, bool Secondary);
    private readonly record struct AbilityTargetCounts(int Allies, int Recovering, int EnemySquads, int Soldiers, int Generals, int Supported);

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
                DrawRange(BattleWorld.FlourishStingRadius, AbilityTargetColor(hostile: true));
        }

        void DrawRange(Fix64 radius, Color color)
        {
            BattleFx.TraceSkillRadius(_abilityOutline, centre, (float)radius.ToDouble() * PixelsPerTile, _groundLayer?.Relief);
            DrawPolyline(_abilityOutline, new Color(UiPalette.Ink, opacity * 0.8f), 4f * scale, antialiased: true);
            DrawPolyline(_abilityOutline, new Color(color, opacity), 2f * scale, antialiased: true);
        }
    }

    private void UpdateAbilityTargets(AbilityPreview ability)
    {
        var key = (World, World.Tick, ability.Slot, ability.Caster.Id);
        if (_abilityTargetsFor == key)
            return;

        _abilityTargetsFor = key;
        _abilityTargets.Clear();
        int allies = 0, recovering = 0, enemySquads = 0, soldiers = 0, generals = 0, supported = 0;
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
                    _abilityTargets.Add(new AbilityTargetMark(World.RallyShoutAnchor(squad), Hostile: false, Secondary: routed));
                }
                continue;
            }

            bool primary = World.IsGeneralSkillSquadTarget(ability.Caster, skill, squad);
            bool bonus = World.IsGeneralSkillFlourishSquadTarget(ability.Caster, skill, squad);
            if (primary && enemy) enemySquads++;
            if (primary && !enemy) allies++;
            if (bonus) supported++;
            if (primary || bonus)
                _abilityTargets.Add(new AbilityTargetMark(squad.Anchor, enemy, Secondary: !primary));

            if (!enemy || strike <= Fix64.Zero || squad.Alive == 0)
                continue;

            int end = squad.FirstSoldier + squad.SoldierCount;
            int before = soldiers;
            for (int i = squad.FirstSoldier; i < end; i++)
            {
                ref readonly Soldier soldier = ref World.Soldiers[i];
                if (!BattleWorld.IsGeneralSkillSoldierTarget(ability.Caster, soldier, strikeSquared))
                    continue;

                if (soldiers == before)
                    _abilityTargets.Add(new AbilityTargetMark(soldier.Position, Hostile: true, Secondary: false));
                soldiers++;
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
                    _abilityTargets.Add(new AbilityTargetMark(other.Position, Hostile: true, Secondary: true));
                }
            }
        }

        _abilityTargetCounts = new AbilityTargetCounts(allies, recovering, enemySquads, soldiers, generals, supported);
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
        if (count.Soldiers > 0) targets.Add(Loc.F("적 병사 {0}명", count.Soldiers));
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
        float scale = 1f / _zoom;
        float opacity = ability.Status.Ready ? 0.95f : 0.60f;
        foreach (AbilityTargetMark mark in _abilityTargets)
        {
            Vector2 anchor = PresentedBattleFoot(ToPixels(mark.Position));
            if (!view.HasPoint(anchor))
                continue;

            Color color = new(AbilityTargetColor(mark.Hostile), opacity);
            if (mark.Secondary)
            {
                Vector2 a = new(0, -6f * scale);
                Vector2 b = new(5f * scale, 0);
                DrawLine(anchor - b, anchor + a, UiPalette.Ink, 4f * scale, true);
                DrawLine(anchor + a, anchor + b, UiPalette.Ink, 4f * scale, true);
                DrawLine(anchor - b, anchor + a, color, 2f * scale, true);
                DrawLine(anchor + a, anchor + b, color, 2f * scale, true);
            }
            else
            {
                DrawCircle(anchor, 5f * scale, UiPalette.Ink, antialiased: true);
                DrawCircle(anchor, 3f * scale, color, antialiased: true);
            }
        }
    }
}
