using System.Globalization;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int AbilityOutlineSegments = 64;
    private const double AbilityImpactSeconds = 2.5;
    private readonly Vector2[] _abilityOutline = new Vector2[AbilityOutlineSegments + 1];
    private (BattleWorld World, int Tick, int Caster)? _abilityWindowsFor;
    private BattleAbilityWindows _abilityWindows;
    private int _pinnedAbilitySlot = -1;
    private int _abilityFocusSlot = -1;
    private BattleAbilityImpact? _latestAbilityImpact;
    private double _abilityImpactAge;
    private readonly List<AbilityTargetMark> _abilityTargets = new();
    private readonly List<Rect2> _abilityMarkBounds = new();
    private (BattleWorld World, int Tick, int Slot, int Caster)? _abilityTargetsFor;
    private AbilityTargetCounts _abilityTargetCounts;
    private readonly List<AbilityTargetMark> _abilityImpactMarks = new();
    private BattleAbilityImpact? _preparedAbilityImpact;
    private AbilityTargetCounts _preparedImpactCounts;
    private (BattleAbilityImpact Impact, int PracticeEarned, string Language)? _shownAbilityImpact;
    private (AbilityTargetCounts Counts, int Slot, int Caster, GeneralAbilityBlocker Blocker, int Seconds, int Shortfall,
        bool SelfRecovery, int PracticePoints, AbilityStaminaPreview? Stamina, string Language)? _shownAbilityPreview;
    private (BattleWorld World, int Caster, int Slot, (GeneralTraining Training, int Points)? Quote)? _abilityPracticeQuote;

    private readonly record struct AbilityPreview(General Caster, int Slot, GeneralSkill? Skill, Fix64 Radius, GeneralAbilityStatus Status)
    {
        public bool Hostile => Skill?.Kind is GeneralSkillKind.Sweep or GeneralSkillKind.Terror or GeneralSkillKind.Fog or GeneralSkillKind.BreakCharge;
    }

    private readonly record struct AbilityStaminaPreview(int Remaining, int RallySeconds, int FirstSeconds, int SecondSeconds,
        int UrgentSlots, int? FirstMissedDeadlineSeconds, int? SecondMissedDeadlineSeconds)
    {
        public int WaitSeconds(int slot) => slot switch { 0 => RallySeconds, 1 => FirstSeconds, _ => SecondSeconds };
        public int? MissedDeadlineSeconds(int slot) => slot switch { 1 => FirstMissedDeadlineSeconds, 2 => SecondMissedDeadlineSeconds, _ => null };
    }

    private enum AbilityMarkKind { Ally, Enemy, Recovering, Mastery, Strike, General, Unchanged, Treatment, ImmediateThreat, RoutPrevention, EnemyRout, SevereTreatment, WardVolley }

    private readonly record struct AbilityTargetMark(AbilityMarkKind Kind, int Subject,
        Vector2 Previous, Vector2 Current, string Count = "", bool Mastered = false);

    private readonly record struct AbilityTargetCounts(int Allies, int Recovering, int EnemySquads, int Soldiers,
        int StruckSquads, int Generals, int Supported, int Unchanged = 0, int Treated = 0, int HealthRestored = 0,
        AbilityMoraleCounts Morale = default, int SevereWoundsCleared = 0, int ImmediateThreats = 0, int RoutPreventions = 0,
        int EnemyRouts = 0, int WardVolleyTargets = 0, int? FogShotSeconds = null, int? ChargeSeconds = null);

    private readonly record struct AbilityMoraleCounts(int Steadied, int Wavering, int Rout)
    {
        public AbilityMoraleCounts Include(FormationMoraleEffect change) =>
            new(Steadied + (change.Steadied ? 1 : 0), Wavering + (change.CrossedWaveringLine ? 1 : 0),
                Rout + (change.CrossedRoutLine ? 1 : 0));
    }

    private General? PreviewCaster() =>
        !_resultShown && _battleControls is not { Visible: true } && _overview is not { Visible: true }
        && _menu is not { IsOpen: true } && _session is { Ready: true, AcceptsInput: true }
        && LocalGeneralId >= 0 && LocalGeneralId < World.Generals.Count
        && World.Generals[LocalGeneralId] is { IsAlive: true } caster ? caster : null;

    private BattleAbilityWindows TacticalAbilityWindows()
    {
        if (PreviewCaster() is not { } caster)
            return default;

        var key = (World, World.Tick, caster.Id);
        if (_abilityWindowsFor == key)
            return _abilityWindows;

        _abilityWindowsFor = key;
        int rallyPreventions = 0, rallyRecoveries = 0;
        if (caster.RallyStatus.Ready)
        {
            foreach (Squad squad in World.Squads)
            {
                if (squad.State == SquadState.Routing && World.IsRallyShoutSquadTarget(caster, squad))
                    rallyRecoveries++;
                else if (World.PreventsRoutAtNextCheck(caster, null, squad))
                    rallyPreventions++;
            }
        }

        int techniqueSlots = 0;
        int? firstDeadline = null, secondDeadline = null;
        for (int slot = 0; slot < Math.Min(caster.Stats.Skills.Count, General.MaxSkills); slot++)
        {
            GeneralSkill skill = caster.Stats.Skills[slot];
            if (!caster.SkillStatus(slot).Ready)
                continue;

            if (skill.Kind is GeneralSkillKind.Fog or GeneralSkillKind.Bulwark or GeneralSkillKind.BreakCharge)
            {
                int? deadline = null;
                foreach (Squad squad in World.Squads)
                {
                    if (skill.Kind == GeneralSkillKind.Fog)
                    {
                        if (World.PreviewFogShot(caster, skill, squad) is not { } shot)
                            continue;
                        deadline = Math.Min(deadline ?? int.MaxValue, shot.TicksUntilShot);
                        if (shot.Immediate)
                            techniqueSlots |= 1 << (slot + 1);
                    }
                    else if (World.WardVolleyTicks(caster, skill, squad) is int impact)
                    {
                        deadline = Math.Min(deadline ?? int.MaxValue, impact);
                        techniqueSlots |= 1 << (slot + 1);
                    }
                    else if (skill.Kind == GeneralSkillKind.BreakCharge && World.PreviewChargeImpact(caster, skill, squad) is { } charge)
                    {
                        deadline = Math.Min(deadline ?? int.MaxValue, charge.TicksUntilImpact);
                        if (charge.Immediate)
                            techniqueSlots |= 1 << (slot + 1);
                    }

                    if (deadline == 0 && (techniqueSlots & (1 << (slot + 1))) != 0)
                        break;
                }
                if (slot == 0)
                    firstDeadline = deadline;
                else
                    secondDeadline = deadline;
                continue;
            }

            bool opportunity = skill.Kind switch
            {
                GeneralSkillKind.Bind or GeneralSkillKind.Fervour
                    => World.Squads.Any(squad => World.PreventsRoutAtNextCheck(caster, skill, squad)),
                GeneralSkillKind.Terror => World.Squads.Any(squad => World.CanForceRoutAtNextCheck(caster, skill, squad)),
                GeneralSkillKind.FieldAid => World.CanTriageSevereWounds(caster, skill),
                _ => false,
            };
            if (opportunity)
                techniqueSlots |= 1 << (slot + 1);
        }

        _abilityWindows = new BattleAbilityWindows(techniqueSlots, rallyPreventions, rallyRecoveries, firstDeadline, secondDeadline);
        return _abilityWindows;
    }

    private static int BattleSeconds(int ticks) =>
        (ticks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;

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
        _abilityImpactAge = AbilityImpactSeconds;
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
        if (PreviewedAbility() is not { } ability || VisibleAbilityImpact() is not null)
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
        int unchanged = 0, treated = 0, health = 0, severeWoundsCleared = 0, immediateThreats = 0, routPreventions = 0;
        int enemyRouts = 0, wardVolleyTargets = 0;
        int? fogShotSeconds = null, chargeSeconds = null;
        AbilityMoraleCounts morale = default;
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
                    if (routed)
                    {
                        recovering++;
                        MarkSquad(squad, AbilityMarkKind.Recovering, World.RallyShoutAnchor(squad));
                    }
                    else if (World.RallyShoutChangesFormation(squad))
                    {
                        allies++;
                        MarkSquad(squad, AbilityMarkKind.Ally, squad.Anchor);
                    }
                    else
                    {
                        unchanged++;
                        MarkSquad(squad, AbilityMarkKind.Unchanged, squad.Anchor);
                    }
                }
                continue;
            }

            var (primary, bonus, eligible) = World.PreviewFormationSkill(ability.Caster, skill, squad);
            if (primary && enemy) enemySquads++;
            if (primary && !enemy) allies++;
            if (bonus) supported++;
            if (primary || bonus)
            {
                bool immediate = false;
                if (primary && enemy)
                {
                    if (skill.Kind == GeneralSkillKind.Fog && World.PreviewFogShot(ability.Caster, skill, squad) is { } forecast)
                    {
                        immediate = forecast.Immediate;
                        if (!immediate && forecast.TicksUntilShot > 0)
                            fogShotSeconds = Math.Min(fogShotSeconds ?? int.MaxValue, BattleSeconds(forecast.TicksUntilShot));
                    }
                    else if (skill.Kind == GeneralSkillKind.BreakCharge && World.PreviewChargeImpact(ability.Caster, skill, squad) is { } charge)
                    {
                        immediate = charge.Immediate;
                        chargeSeconds = Math.Min(chargeSeconds ?? int.MaxValue, BattleSeconds(charge.TicksUntilImpact));
                    }
                }
                if (immediate) immediateThreats++;
                AbilityMarkKind kind = immediate ? AbilityMarkKind.ImmediateThreat
                    : !primary ? AbilityMarkKind.Mastery : enemy ? AbilityMarkKind.Enemy : AbilityMarkKind.Ally;
                if (primary && skill.Kind == GeneralSkillKind.FieldAid)
                {
                    var recovery = World.PreviewFieldAid(ability.Caster, skill, squad);
                    treated += recovery.Soldiers;
                    health += recovery.Health;
                    severeWoundsCleared += recovery.SevereWoundsCleared;
                    bool severe = recovery.SevereWoundsCleared > 0;
                    MarkSquad(squad, severe ? AbilityMarkKind.SevereTreatment : AbilityMarkKind.Treatment, squad.Anchor, primary && bonus,
                        "+" + (severe ? recovery.SevereWoundsCleared : recovery.Soldiers).ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    bool volley = primary && skill.Kind == GeneralSkillKind.Bulwark && World.WouldWardIncomingVolley(ability.Caster, skill, squad);
                    if (volley)
                        wardVolleyTargets++;
                    MarkSquad(squad, volley ? AbilityMarkKind.WardVolley : kind, squad.Anchor,
                        mastered: primary && bonus, count: immediate || volley ? "!" : string.Empty);
                }
            }

            else if (eligible)
            {
                unchanged++;
                MarkSquad(squad, AbilityMarkKind.Unchanged, squad.Anchor);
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

        _abilityTargetCounts = new AbilityTargetCounts(allies, recovering, enemySquads, soldiers, struckSquads, generals, supported,
            unchanged, treated, health, morale, severeWoundsCleared, immediateThreats, routPreventions, enemyRouts, wardVolleyTargets,
            fogShotSeconds, chargeSeconds);

        void MarkSquad(Squad squad, AbilityMarkKind kind, FixVec2 fallback, bool mastered = false, string count = "")
        {
            if (kind != AbilityMarkKind.Unchanged)
            {
                FormationMoraleEffect change = World.PreviewFormationMorale(ability.Caster, ability.Skill, squad);
                if (kind == AbilityMarkKind.Ally && World.PreventsRoutAtNextCheck(ability.Caster, ability.Skill, squad))
                {
                    routPreventions++;
                    kind = AbilityMarkKind.RoutPrevention;
                    count = "!";
                }
                if (kind == AbilityMarkKind.Enemy && ability.Skill is { Kind: GeneralSkillKind.Terror } terror
                    && World.CanForceRoutAtNextCheck(ability.Caster, terror, squad))
                {
                    enemyRouts++;
                    kind = AbilityMarkKind.EnemyRout;
                    count = "!";
                }
                else
                {
                    morale = morale.Include(change);
                }
                if (count.Length == 0 && kind != AbilityMarkKind.Recovering)
                    count = MoraleMark(change.Points);
            }
            Vector2 position = ToPixels(fallback);
            _abilityTargets.Add(new AbilityTargetMark(kind, squad.Id, position, position, count, mastered));
        }
    }

    private void ResetAbilityFeedback()
    {
        _pinnedAbilitySlot = -1;
        _abilityFocusSlot = -1;
        _latestAbilityImpact = null;
        _abilityImpactAge = 0;
        _abilityPracticeQuote = null;
    }

    private void UpdateAbilityFeedback(AbilityPreview? preview, double elapsed)
    {
        int focus = preview?.Slot ?? -1;
        if (focus != _abilityFocusSlot && focus >= 0)
            _abilityImpactAge = AbilityImpactSeconds;
        _abilityFocusSlot = focus;

        BattleAbilityImpact? latest = _latestAbilityImpact;
        if (_session is { AcceptsInput: true } && LivingPlayerCommander() is { } caster)
        {
            for (int slot = 0; slot <= General.MaxSkills; slot++)
            {
                BattleAbilityImpact? impact = caster.AbilityImpactAt(slot);
                if (impact is not null && impact.Tick < World.Tick && (latest is null || impact.Tick >= latest.Tick))
                    latest = impact;
            }
        }

        if (_latestAbilityImpact != latest)
        {
            _latestAbilityImpact = latest;
            _abilityImpactAge = 0;
        }
        else if (_session is { Paused: false })
        {
            _abilityImpactAge = Math.Min(AbilityImpactSeconds, _abilityImpactAge + elapsed);
        }
    }

    private BattleAbilityImpact? VisibleAbilityImpact() =>
        _abilityImpactAge < AbilityImpactSeconds && PreviewCaster() is not null ? _latestAbilityImpact : null;

    private void PrepareAbilityImpact(BattleAbilityImpact impact)
    {
        if (_preparedAbilityImpact == impact)
            return;

        _preparedAbilityImpact = impact;
        _abilityImpactMarks.Clear();
        int allies = 0, recovering = 0, enemySquads = 0, soldiers = 0, struckSquads = 0, generals = 0, supported = 0;
        AbilityMoraleCounts morale = default;
        foreach (BattleAbilityTarget target in impact.Targets)
        {
            BattleAbilityEffect effect = target.Effect;
            bool mastered = effect.HasFlag(BattleAbilityEffect.Mastery);
            if (mastered) supported++;
            AbilityMarkKind kind;
            switch (effect)
            {
                case BattleAbilityEffect.Recover:
                    recovering++;
                    kind = AbilityMarkKind.Recovering;
                    break;
                case BattleAbilityEffect.Disrupt:
                    enemySquads++;
                    kind = AbilityMarkKind.Enemy;
                    break;
                case BattleAbilityEffect.Strike:
                    soldiers += target.Soldiers;
                    struckSquads++;
                    kind = AbilityMarkKind.Strike;
                    break;
                case BattleAbilityEffect.Commander:
                    generals++;
                    kind = AbilityMarkKind.General;
                    break;
                case BattleAbilityEffect.Mastery:
                    kind = AbilityMarkKind.Mastery;
                    break;
                default:
                    allies++;
                    kind = AbilityMarkKind.Ally;
                    break;
            }

            Vector2 position = ToPixels(target.Position);
            morale = morale.Include(target.Morale);
            string count = kind == AbilityMarkKind.Strike ? target.Soldiers.ToString(CultureInfo.InvariantCulture) : MoraleMark(target.Morale.Points);
            _abilityImpactMarks.Add(new AbilityTargetMark(kind, target.Subject, position, position, count, mastered && kind == AbilityMarkKind.Ally));
        }
        _preparedImpactCounts = new AbilityTargetCounts(allies, recovering, enemySquads, soldiers, struckSquads, generals, supported,
            Treated: impact.SoldiersTreated, HealthRestored: impact.RestoredHealth, Morale: morale,
            SevereWoundsCleared: impact.SevereWoundsCleared);
    }

    private static string MoraleMark(int points) => points switch
    {
        > 0 => "+" + points.ToString(CultureInfo.InvariantCulture),
        < 0 => "−" + (-points).ToString(CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    private (GeneralTraining Training, int Points)? AbilityPracticeQuote(General caster, int slot)
    {
        if (caster.FieldCorps != 0 || caster.Side != LocalSide || (uint)slot >= (uint)caster.Stats.Skills.Count
            || CampaignHandoff.Run is not { } campaign || !CampaignHandoff.Active)
            return null;

        if (_abilityPracticeQuote is { } cached && cached.World == World && cached.Caster == caster.Id && cached.Slot == slot)
            return cached.Quote;

        var quote = CampaignHandoff.ArmyOnSide(caster.Side) is { } army
            ? campaign.World.BattleTechniqueGain(army.General, army.Culture,
                new BattleTechniquePractice(caster.Side, caster.Stats.Skills[slot].Id, BattleTechniquePractice.MaxPoints))
            : null;
        _abilityPracticeQuote = (World, caster.Id, slot, quote);
        return quote;
    }

    private (GeneralTraining Training, int Earned, int Maximum)? AbilityImpactPractice(BattleAbilityImpact impact)
    {
        if (impact.Skill is not { } skill || LivingPlayerCommander() is not { } caster)
            return null;

        for (int slot = 0; slot < caster.Stats.Skills.Count; slot++)
        {
            if (caster.AbilityImpactAt(slot + 1) == impact && AbilityPracticeQuote(caster, slot) is { } quote)
            {
                int earned = Math.Min(quote.Points, CampaignBattles.TechniquePracticePoints(skill.Kind, caster.TechniqueTallyAt(slot)));
                return (quote.Training, earned, quote.Points);
            }
        }
        return null;
    }

    private void PresentAbilityPreview(double elapsed)
    {
        if (_topHud is null)
            return;

        AbilityPreview? preview = PreviewedAbility();
        UpdateAbilityFeedback(preview, elapsed);
        if (VisibleAbilityImpact() is { } impact)
        {
            var impactPractice = AbilityImpactPractice(impact);
            var displayImpact = (impact, impactPractice?.Earned ?? -1, Loc.Language);
            if (_shownAbilityImpact != displayImpact)
            {
                _shownAbilityImpact = displayImpact;
                _shownAbilityPreview = null;
                PrepareAbilityImpact(impact);
                string technique = impact.Skill is { } fired ? Loc.Of(fired.Names) : Loc.T("집결");
                string details = AbilityTargetsText(_preparedImpactCounts, impact.RecoveredStamina, resolved: true);
                _topHud.PresentAbilityPreview(Loc.F("{0} 발동 결과", technique),
                    details.Length > 0 ? details : Loc.T("확인된 효과 없음"),
                    practice: impactPractice is { } progress
                        ? GeneralSkillText.FieldPracticeProgress(progress.Training, progress.Earned, progress.Maximum) : string.Empty);
            }
            return;
        }

        _shownAbilityImpact = null;
        if (preview is not { } ability)
        {
            _abilityTargetsFor = null;
            _shownAbilityPreview = null;
            _topHud.PresentAbilityPreview(string.Empty, string.Empty);
            return;
        }

        UpdateAbilityTargets(ability);
        AbilityTargetCounts count = _abilityTargetCounts;
        int seconds = (ability.Status.CooldownTicks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;
        int stamina = ability.Caster.Stamina.FloorToInt();
        int shortfall = GeneralSkillText.StaminaShortfall(ability.Status, stamina);
        bool selfRecovery = ability.Skill?.Flourish == SkillFlourish.SecondWind;
        int skillSlot = ability.Slot - 1;
        var practice = AbilityPracticeQuote(ability.Caster, skillSlot);
        int earned = practice is { } active ? Math.Min(active.Points,
            CampaignBattles.TechniquePracticePoints(ability.Caster.Stats.Skills[skillSlot].Kind,
                ability.Caster.TechniqueTallyAt(skillSlot))) : -1;
        AbilityStaminaPreview? staminaPreview = PreviewAbilityFollowUps(ability.Caster, ability.Slot, TacticalAbilityWindows());
        var display = (count, ability.Slot, ability.Caster.Id, ability.Status.Blocker, seconds, shortfall, selfRecovery, earned, staminaPreview, Loc.Language);
        if (_shownAbilityPreview == display)
            return;

        _shownAbilityPreview = display;
        string status = ability.Status.Ready ? string.Empty : GeneralSkillText.Readiness(ability.Status, stamina);

        string name = ability.Skill is { } skill ? Loc.Of(skill.Names) : Loc.T("집결");
        string targets;
        if (count.ImmediateThreats > 0)
        {
            string threat = ability.Skill?.Kind == GeneralSkillKind.Fog
                ? Loc.F("적 {0}개 부대 중 사격 위협 {1}개", count.EnemySquads, count.ImmediateThreats)
                : Loc.F("적 {0}개 부대 중 돌격 위협 {1}개", count.EnemySquads, count.ImmediateThreats);
            string otherEffects = AbilityTargetsText(count with { EnemySquads = 0 }, selfRecovery);
            targets = otherEffects.Length > 0 ? $"! {threat}, {otherEffects}" : $"! {threat}";
        }
        else
        {
            targets = AbilityTargetsText(count, selfRecovery);
            if (count.FogShotSeconds is int reload)
            {
                string reloadHint = GeneralSkillText.FogReload(reload);
                targets = targets.Length == 0 ? reloadHint : $"{reloadHint}\n{targets}";
            }
        }
        if (ability.Skill?.Kind == GeneralSkillKind.FieldAid && count.Treated == 0)
        {
            string noWounds = Loc.T("범위 안에 치료할 부상병 없음");
            targets = targets.Length > 0 && (count.Supported > 0 || selfRecovery) ? $"{noWounds}, {targets}" : noWounds;
        }
        if (count.ChargeSeconds is int charge)
            targets += "\n" + (charge == 0 ? Loc.T("적의 돌격이 곧 닿을 전망") : Loc.F("첫 돌격까지 약 {0}초", charge));
        string practiceText = practice is { } quote ? GeneralSkillText.FieldPracticeProgress(quote.Training, earned, quote.Points) : string.Empty;
        _topHud.PresentAbilityPreview(status.Length > 0 ? $"{name}  |  {status}" : name,
            targets.Length > 0 ? targets : Loc.T("범위 안에 보이는 대상 없음"), ability.Status, stamina, ability.Caster.Stats.MaxStamina,
            practiceText, staminaPreview is { } forecast ? AbilityFollowUpText(ability.Caster, forecast) : string.Empty);
    }

    private static AbilityStaminaPreview? PreviewAbilityFollowUps(General caster, int selected, BattleAbilityWindows windows)
    {
        if (BattleWorld.PreviewAbilityStamina(caster, selected) is not { } remaining)
            return null;

        int urgent = windows.TechniqueSlots;
        // A timed counter only warns if spending stamina would miss the attack.
        if (windows.FirstCounterDeadline.HasValue)
            urgent &= ~(1 << 1);
        if (windows.SecondCounterDeadline.HasValue)
            urgent &= ~(1 << 2);
        if (windows.RallyPreventions > 0 || windows.RallyRecoveries > 0)
            urgent |= 1;
        int firstWait = Wait(1), secondWait = Wait(2);
        return new AbilityStaminaPreview(remaining.FloorToInt(), BattleSeconds(Wait(0)), BattleSeconds(firstWait), BattleSeconds(secondWait),
            urgent, MissedDeadline(1, firstWait), MissedDeadline(2, secondWait));

        int Wait(int slot) => slot == selected ? 0
            : BattleWorld.PreviewDelayedAbilityTicks(caster, slot, remaining);

        // Generals act before soldiers and projectiles, so a tie still leaves time to cast.
        int? MissedDeadline(int slot, int wait) =>
            windows.CounterDeadline(slot) is int attack && wait > attack ? BattleSeconds(attack) : null;
    }

    private static string AbilityFollowUpText(General caster, AbilityStaminaPreview forecast)
    {
        string text = Loc.F("발동 직후 기력 {0}", forecast.Remaining);
        var urgent = new List<string>(General.MaxSkills);
        var later = new List<string>(General.MaxSkills);
        for (int slot = 0; slot <= Math.Min(caster.Stats.Skills.Count, General.MaxSkills); slot++)
        {
            int seconds = forecast.WaitSeconds(slot);
            if (seconds == 0)
                continue;

            string name = slot == 0 ? Loc.T("집결") : Loc.Of(caster.Stats.Skills[slot - 1].Names);
            if (forecast.MissedDeadlineSeconds(slot) is int shot)
            {
                GeneralSkillKind kind = caster.Stats.Skills[slot - 1].Kind;
                if (kind == GeneralSkillKind.BreakCharge)
                {
                    text += "\n! " + Loc.F("적의 돌격이 먼저 닿습니다. {0} 준비까지 약 {1}초", name, seconds);
                    continue;
                }
                if (kind == GeneralSkillKind.Bulwark)
                {
                    text += "\n! " + Loc.F("화살이 먼저 닿습니다. {0} 준비까지 약 {1}초", name, seconds);
                    continue;
                }

                text += "\n! " + (shot == 0
                    ? Loc.F("적이 곧 사격합니다. {0} 준비까지 약 {1}초", name, seconds)
                    : Loc.F("적이 먼저 사격합니다. 약 {0}초 뒤 사격, {1} 준비까지 약 {2}초", shot, name, seconds));
                continue;
            }

            List<string> group = (forecast.UrgentSlots & (1 << slot)) != 0 ? urgent : later;
            group.Add(Loc.F("{0} (약 {1}초)", name, seconds));
        }
        if (urgent.Count > 0)
            text += "\n! " + Loc.F("지금 필요한 기술이 늦어짐, {0}", string.Join(", ", urgent));
        if (later.Count > 0)
            text += "\n" + Loc.F("발동 뒤 사용 대기, {0}", string.Join(", ", later));
        return text;
    }

    private void PlaceAbilityPreview()
    {
        if (_topHud is not { AbilityPreviewVisible: true } hud)
            return;

        Span<Rect2> blocked = stackalloc Rect2[8];
        int count = 0;
        AddVisible(_siegePanel, blocked, ref count);
        AddVisible(_enginePanel, blocked, ref count);
        AddVisible(_commandPlate, blocked, ref count);
        AddVisible(_cameraAngles, blocked, ref count);
        AddVisible(_plansFlyout, blocked, ref count);
        AddVisible(_orderPlate, blocked, ref count);
        AddVisible(_orderReviewPlate, blocked, ref count);
        if (_squadHud?.VisibleRosterRect is { } roster && roster.HasArea())
            blocked[count++] = roster.Grow(4f);

        hud.PlaceAbilityPreview(blocked[..count]);

        static void AddVisible(Control? panel, Span<Rect2> blocked, ref int count)
        {
            if (panel is not null && panel.IsVisibleInTree())
                blocked[count++] = panel.GetGlobalRect().Grow(4f);
        }
    }

    private static string AbilityTargetsText(AbilityTargetCounts count, bool selfRecovery, bool resolved = false)
    {
        var targets = new List<string>(8);
        if (count.Treated > 0)
            targets.Add(resolved ? Loc.F("부상병 {0}명 치료, 체력 {1} 회복", count.Treated, count.HealthRestored)
                : Loc.F("치료 예상, 부상병 {0}명, 체력 {1} 회복", count.Treated, count.HealthRestored));
        else if (count.RoutPreventions > 0)
            targets.Add("! " + Loc.F("아군 {0}개 부대 중 패주 방지 예상 {1}개", count.Allies, count.RoutPreventions));
        else if (count.Allies > Math.Max(count.Morale.Steadied, count.WardVolleyTargets))
            targets.Add(resolved ? Loc.F("지원받은 아군 {0}개 부대", count.Allies) : Loc.F("아군 {0}개 부대", count.Allies));
        if (count.WardVolleyTargets > 0)
            targets.Add("! " + Loc.F("곧 화살이 닿을 아군 {0}개 부대", count.WardVolleyTargets));
        if (count.SevereWoundsCleared > 0)
            targets.Add(resolved ? Loc.F("중상에서 벗어난 병사 {0}명", count.SevereWoundsCleared)
                : Loc.F("중상에서 벗어날 병사 {0}명", count.SevereWoundsCleared));
        if (count.Recovering > 0)
            targets.Add(resolved ? Loc.F("재집결한 부대 {0}개", count.Recovering) : Loc.F("재집결 {0}개 부대", count.Recovering));
        if (count.EnemySquads > count.Morale.Wavering + count.Morale.Rout + count.EnemyRouts)
            targets.Add(resolved ? Loc.F("약화된 적 {0}개 부대", count.EnemySquads) : Loc.F("적 {0}개 부대", count.EnemySquads));
        if (count.Morale.Steadied > 0)
            targets.Add(resolved ? Loc.F("동요를 멈춘 아군 {0}개 부대", count.Morale.Steadied)
                : Loc.F("동요를 멈출 아군 {0}개 부대", count.Morale.Steadied));
        if (count.Morale.Wavering > 0)
            targets.Add(resolved ? Loc.F("적 {0}개 부대의 사기가 동요 기준 아래로 떨어짐", count.Morale.Wavering)
                : Loc.F("적 {0}개 부대의 사기가 동요 기준 아래로 떨어질 전망", count.Morale.Wavering));
        if (count.EnemyRouts > 0)
            targets.Add("! " + Loc.F("다음 사기 판정에서 적 {0}개 부대 패주 예상", count.EnemyRouts));
        if (count.Morale.Rout > 0)
            targets.Add(resolved ? Loc.F("적 {0}개 부대의 사기가 패주 기준 아래로 떨어짐", count.Morale.Rout)
                : Loc.F("적 {0}개 부대의 사기가 패주 기준 아래로 떨어질 전망", count.Morale.Rout));
        if (count.Soldiers > 0)
            targets.Add(count.StruckSquads > 1 ? Loc.F("적 {0}개 부대의 병사 {1}명", count.StruckSquads, count.Soldiers)
                : Loc.F("적 병사 {0}명", count.Soldiers));
        if (count.Generals > 0) targets.Add(Loc.F("적 장수 {0}명", count.Generals));
        if (count.Supported > 0)
            targets.Add(resolved ? Loc.F("숙련 효과를 받은 부대 {0}개", count.Supported) : Loc.F("숙련 효과 {0}개 부대", count.Supported));
        if (count.Unchanged > 0)
            targets.Add(Loc.F("추가 효과 없는 부대 {0}개", count.Unchanged));
        if (selfRecovery)
            targets.Add(resolved ? Loc.T("장수의 기력이 회복됨") : Loc.T("자신의 기력 회복"));
        return string.Join(", ", targets);
    }

    private void DrawAbilityTargetPreview(Rect2 view)
    {
        AbilityPreview? preview = PreviewedAbility();
        IReadOnlyList<AbilityTargetMark> marks;
        float opacity;
        if (VisibleAbilityImpact() is { } impact)
        {
            PrepareAbilityImpact(impact);
            marks = _abilityImpactMarks;
            opacity = Mathf.Clamp((float)((AbilityImpactSeconds - _abilityImpactAge) / 0.5), 0.4f, 1f);
        }
        else if (preview is { } ability)
        {
            UpdateAbilityTargets(ability);
            marks = _abilityTargets;
            opacity = ability.Status.Ready ? 0.96f : 0.62f;
        }
        else
        {
            return;
        }

        float alpha = _session!.TickFraction;
        _abilityMarkBounds.Clear();
        foreach (AbilityTargetMark mark in marks)
        {
            if (mark.Kind != AbilityMarkKind.General && Unseen(World.Squads[mark.Subject]))
                continue;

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
                float width = mark.Count.Length > 0 ? Math.Max(16, mark.Count.Length * 6 + 7) : 14f;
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
            AbilityMarkKind.Mastery or AbilityMarkKind.ImmediateThreat or AbilityMarkKind.RoutPrevention
                or AbilityMarkKind.EnemyRout or AbilityMarkKind.SevereTreatment or AbilityMarkKind.WardVolley => UiPalette.GoldHi,
            AbilityMarkKind.Unchanged => UiPalette.CreamLo,
            _ => AbilityTargetColor(hostile: false),
        };
        Color ink = new(UiPalette.Ink, 0.93f);
        Color color = new(accent, opacity);
        Rect2 plate = new(at - new Vector2(width / 2f, 6f), new Vector2(width, 12f));
        DrawLine(Vector2.Zero, at, new Color(UiPalette.Ink, 0.72f), 3f, true);
        DrawLine(Vector2.Zero, at, new Color(accent, opacity * 0.72f), 1f, true);
        DrawRect(plate, ink);
        DrawRect(plate, color, filled: false);

        if (mark.Count.Length > 0)
        {
            DrawString(PixelFont.Small, plate.Position + new Vector2(0, 9f), mark.Count,
                HorizontalAlignment.Center, width, 9, new Color(UiPalette.Cream, opacity));
        }
        else switch (mark.Kind)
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
            case AbilityMarkKind.Unchanged:
                Stroke(-4, 0, 4, 0);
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
