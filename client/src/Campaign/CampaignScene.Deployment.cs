using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private void OpenTechniqueDeployment()
    {
        if (SceneFade.Busy || CampaignHandoff.Active || CampaignOverlayOpen || _confirmAutoBattle.HasValue
            || _run is not { AwaitingBattle: { } battle } run || _encounterBriefSource != (run, battle))
            return;

        bool ownIsB = CampaignHandoff.PlayerArmyIsB(run, battle);
        CampaignWorld world = run.World;
        Army? army = world.ArmyById(ownIsB ? battle.ArmyB : battle.ArmyA);
        if (army is not { IsAlive: true } || world.CharacterById(army.General) is not { IsAlive: true } commander)
            return;
        if (CampaignBattles.BriefTechniques(world, battle, army) is not { } assessment)
            return;

        BattleTechniqueChoice? current = CampaignBattles.DeploymentChoice(world, battle, army, run.TechniqueFor(battle));
        BattleTechniqueChoice recommended = assessment.Recommended;
        ContentId?[] equipped = PathsOf(current);
        ContentId?[] suggested = PathsOf(recommended);
        ContentId?[] rallySuggested = PathsOf(assessment.RallyRecommended);
        var byPath = assessment.Signatures.ToDictionary(option => option.Path);
        int editingSlot = -1;
        int historyIndex = -1;
        var history = run.PreviousTechniqueReviews(commander.Id)
            .Select(report => (Report: report, Loadout: world.RecallTechniqueChoice(army, report))).ToArray();
        int page = 0;
        bool previewRally = false;

        DeploymentForce force = assessment.Enemy;
        string[] troops = force.Units.Where(unit => unit.Count > 0).GroupBy(unit => unit.Unit)
            .Select(group => (Unit: group.Key, Count: group.Sum(squad => squad.Count)))
            .OrderByDescending(group => group.Count).ThenBy(group => group.Unit.Value, StringComparer.Ordinal)
            .Take(3).Select(group => Loc.F("{0} {1}명", world.Content.GetUnit(group.Unit).Names.Local(), group.Count))
            .ToArray();
        string terrain = TerrainName(world.RegionData(battle.Region).Terrain);
        if (CampaignBattles.AssaultOf(world, battle) is { } assault)
            terrain = Loc.F("{0}, {1}", terrain, assault.Defender == army.Id ? Loc.T("공성 방어") : Loc.T("성 공격"));
        string enemy = troops.Length > 0 ? string.Join(", ", troops) : Loc.T("확인된 병종 없음");
        string threat = Loc.F("적 {0}명, 원거리 {1}명, 돌격 {2}명", force.Total, force.Ranged, force.Charging);
        if (force.Garrison > 0)
            threat += "  " + Loc.F("수비대 {0}명 포함", force.Garrison);
        string briefing = string.Join('\n', Loc.F("지형 {0}, 날씨 {1}", terrain, BattleWeatherFx.NameOf(assessment.Weather)),
            threat, Loc.F("주력 병종 {0}", enemy));
        const int pageSize = 3;
        _hudView!.ShowDeployment(() =>
        {
            if (historyIndex >= 0)
                return HistoryChoices();

            if (editingSlot < 0)
            {
                var slots = new List<DoorChoice>();
                for (int i = 0; i < equipped.Length; i++)
                {
                    int slot = i;
                    if (!assessment.Signatures.Any(option => equipped[slot] != option.Path && ChoiceFor(slot, option.Path).HasValue)
                        && !(equipped[slot].HasValue && ChoiceFor(slot, null).HasValue))
                        continue;

                    string name = SkillName(SkillAt(slot));
                    string label = slot == 0 ? Loc.F("첫째 기술 바꾸기 ({0})", name) : Loc.F("둘째 기술 바꾸기 ({0})", name);
                    slots.Add(new DoorChoice(label, null, () => { editingSlot = slot; page = 0; },
                        SlotHint(slot), KeepOpen: true));
                }
                if (equipped[0] is { } first && equipped[1] is { } second && ChoiceFor(0, second) is { } swap)
                    slots.Add(new DoorChoice(Loc.T("두 기술의 자리 바꾸기"), null, () => Apply(swap),
                        Loc.F("첫째 {0}, 둘째 {1}", SkillName(SkillFor(second, 0)), SkillName(SkillFor(first, 1))), KeepOpen: true));
                if (!SameSkills(equipped, suggested))
                {
                    string hint = JoinHint(LoadoutNames(suggested), PairHint(suggested));
                    slots.Add(new DoorChoice(Loc.T("추천 편성 적용"), null, () => Apply(recommended), hint, KeepOpen: true));
                }
                TechniqueOpeningBudget usual = BudgetOf(suggested);
                TechniqueOpeningBudget afterRally = BudgetOf(rallySuggested);
                TechniqueOpeningReadiness regularReadiness = RallyReadiness(suggested);
                TechniqueOpeningReadiness rallyReadiness = RallyReadiness(rallySuggested);
                const OpeningPressure enemyPressures = OpeningPressure.EnemyFire | OpeningPressure.CavalryCharge;
                if (afterRally.CanRally && !SameSkills(equipped, rallySuggested)
                    && (afterRally.Shortfall(withRally: true) < usual.Shortfall(withRally: true)
                        || rallyReadiness.ImmediateEnemyCounters > regularReadiness.ImmediateEnemyCounters
                        || (rallyReadiness.Available & ~regularReadiness.Available) != OpeningPressure.None
                        || (rallyReadiness.Delayed & ~regularReadiness.Delayed & enemyPressures) != OpeningPressure.None))
                {
                    slots.Add(new DoorChoice(Loc.T("집결부터 쓰는 편성"), null, () => Apply(assessment.RallyRecommended),
                        JoinHint(LoadoutNames(rallySuggested), PairHint(rallySuggested, withRally: true)), KeepOpen: true));
                }
                if (equipped.Any(path => path.HasValue) && suggested.Any(path => path.HasValue))
                {
                    slots.Add(new DoorChoice(Loc.T("기본 기술로 되돌리기"), null,
                        () => Apply(new BattleTechniqueChoice(army.Id, false)), KeepOpen: true));
                }
                if (history.Length > 0)
                    slots.Add(new DoorChoice(Loc.T("지난 전투 기술 기록"), null,
                        () => historyIndex = 0, KeepOpen: true));

                GeneralSkill? firstSkill = SkillAt(0), secondSkill = SkillAt(1);
                if (assessment.MaxStamina >= General.RallyStaminaCost)
                    slots.Add(new DoorChoice(previewRally ? Loc.T("기술부터 쓸 때 보기") : Loc.T("집결부터 쓸 때 보기"), null,
                        () => previewRally = !previewRally,
                        OpeningPressureHint(firstSkill, secondSkill, compare: false, withRally: !previewRally), KeepOpen: true));
                string opening = OpeningPressureHint(firstSkill, secondSkill, compare: false, withRally: previewRally, compact: true);
                if (opening.Length == 0)
                    opening = TechniquePairFitText(assessment.PairFitOf(firstSkill, secondSkill));
                return (previewRally ? Loc.T("집결 직후 예상") : Loc.T("출전 기술 고르기"),
                    JoinHint(briefing, Loc.F("장착한 기술 {0}", LoadoutNames(equipped)), opening,
                        StaminaHint(firstSkill, secondSkill, compact: true, withRally: previewRally)), slots);
            }

            int target = editingSlot;
            var choices = new List<DoorChoice>();
            foreach (SignatureDeployment option in assessment.Signatures)
            {
                if (ChoiceFor(target, option.Path) is not { } candidate)
                    continue;

                GeneralSkill skill = option.Training.Signature;
                bool movesFromOtherSlot = equipped[1 - target] == option.Path;
                string label = movesFromOtherSlot ? Loc.F("{0} 자리 옮기기", skill.Names.Local())
                    : Mark(skill.Names.Local(), equipped[target] == option.Path, suggested[target] == option.Path);
                ContentId?[] candidatePaths = PathsOf(candidate);
                OpeningPressure lost = LostOpeningPressure(assessment.OpeningCoverageOf(
                    SkillFor(candidatePaths[0], 0), SkillFor(candidatePaths[1], 1), previewRally), previewRally);
                string hint = JoinHint(GeneralSkillText.Effect(skill), TechniqueFitText(option.Fit), LastUse(skill),
                    PairHint(candidatePaths, compare: true, withRally: previewRally),
                    movesFromOtherSlot && equipped[target].HasValue
                        ? Loc.F("{0} 기술과 자리를 바꾼다.", SkillName(SkillAt(target))) : ReplacementHint(target, option, lost),
                    GeneralSkillText.Terms(skill), GeneralSkillText.BattlePracticeGoal(option.Training));
                choices.Add(new DoorChoice(label, null, () => Apply(candidate), hint, KeepOpen: true));
            }

            page = Math.Min(page, Math.Max(0, (choices.Count - 1) / pageSize));
            var rows = choices.Skip(page * pageSize).Take(pageSize).ToList();
            if (page > 0)
                rows.Add(new DoorChoice(Loc.T("이전 기술"), null, () => page--, KeepOpen: true));
            if ((page + 1) * pageSize < choices.Count)
                rows.Add(new DoorChoice(Loc.T("다음 기술"), null, () => page++, KeepOpen: true));
            if (equipped[target].HasValue && ChoiceFor(target, null) is { } cultureChoice)
            {
                string label = CultureAt(target) is { } standard ? Loc.F("{0} 복원", standard.Names.Local()) : Loc.T("이 기술 칸 비우기");
                rows.Add(new DoorChoice(label, null, () => Apply(cultureChoice),
                    PairHint(PathsOf(cultureChoice), compare: true, withRally: previewRally), KeepOpen: true));
            }
            rows.Add(new DoorChoice(Loc.T("출전 편성으로"), null, () => editingSlot = -1, KeepOpen: true));
            return (target == 0 ? Loc.T("첫째 기술 고르기") : Loc.T("둘째 기술 고르기"), briefing, rows);
        }, 0);

        (string, string, IReadOnlyList<DoorChoice>) HistoryChoices()
        {
            var (report, loadout) = history[historyIndex];
            var rows = new List<DoorChoice>();
            if (loadout is { } choice)
            {
                ContentId?[] paths = PathsOf(choice);
                if (!equipped.SequenceEqual(paths))
                {
                    string[] changes = report.TechniqueUses.Select((use, slot) =>
                        use.Profile is { } profile && SkillFor(paths[slot], slot) is { } skill
                            && GeneralSkillText.BattleProfileChanges(profile, skill) is { Length: > 0 } change
                            ? Loc.F("{0}, {1}", skill.Names.Local(), change) : string.Empty).ToArray();
                    string hint = JoinHint(LoadoutNames(paths), PairHint(paths, compare: true, withRally: previewRally), JoinHint(changes));
                    rows.Add(new DoorChoice(Loc.T("이때의 기술 편성 적용"), null, () => Apply(choice), hint, KeepOpen: true));
                }
            }

            if (historyIndex + 1 < history.Length)
                rows.Add(new DoorChoice(Loc.T("더 오래된 기록"), null, () => historyIndex++, KeepOpen: true));
            if (historyIndex > 0)
                rows.Add(new DoorChoice(Loc.T("더 최근 기록"), null, () => historyIndex--, KeepOpen: true));
            rows.Add(new DoorChoice(Loc.T("출전 편성으로"), null, () => historyIndex = -1, KeepOpen: true));

            string place = Loc.F("{0}, {1}", run.DayOf(report.Tick), run.RegionName(report.Region));
            return (Loc.T("지난 전투 기술 기록"), JoinHint(place, TechniqueReviewText(report)), rows);
        }

        ContentId?[] PathsOf(BattleTechniqueChoice? choice)
        {
            var paths = new ContentId?[GeneralArchetype.MaxSkills];
            if (choice?.EquipSignature == false)
                return paths;

            foreach (SignatureDeployment option in assessment.Signatures)
            {
                bool active = choice?.SignaturePath is { } path ? path == option.Path
                    : choice?.EquipSignature == true || option.Training.Equipped;
                if (!active)
                    continue;

                int slot = choice?.SignatureSlot ?? option.Training.Slot;
                paths[slot] = option.Path;
                paths[1 - slot] = choice?.SecondSignaturePath;
                break;
            }
            return paths;
        }

        BattleTechniqueChoice? ChoiceFor(int slot, ContentId? path) =>
            world.ChooseDeploymentSlot(army, slot, path, equipped[slot], equipped[1 - slot]);

        static bool SameSkills(ContentId?[] first, ContentId?[] second) => first.SequenceEqual(second)
            || first[0].HasValue && first[1].HasValue && first[0] == second[1] && first[1] == second[0];

        TechniqueOpeningBudget BudgetOf(ContentId?[] paths) =>
            assessment.OpeningBudgetOf(SkillFor(paths[0], 0), SkillFor(paths[1], 1));

        TechniqueOpeningReadiness RallyReadiness(ContentId?[] paths) =>
            assessment.OpeningReadinessOf(SkillFor(paths[0], 0), SkillFor(paths[1], 1), withRally: true);

        string LoadoutNames(ContentId?[] paths) =>
            string.Join(" / ", paths.Select((path, slot) => SkillName(SkillFor(path, slot))));

        GeneralSkill? CultureAt(int slot) => slot < assessment.CultureSkills.Count ? assessment.CultureSkills[slot] : null;

        GeneralSkill? SkillFor(ContentId? path, int slot) =>
            path is { } id ? byPath[id].Training.Signature : CultureAt(slot);

        GeneralSkill? SkillAt(int slot) => SkillFor(equipped[slot], slot);

        string PairHint(ContentId?[] paths, bool compare = false, bool withRally = false)
        {
            GeneralSkill? first = SkillFor(paths[0], 0);
            GeneralSkill? second = SkillFor(paths[1], 1);
            TechniquePairFit fit = assessment.PairFitOf(first, second);
            OpeningPressure lost = compare ? LostOpeningPressure(assessment.OpeningCoverageOf(first, second, withRally), withRally)
                : OpeningPressure.None;
            string advice = TechniquePairFitText(fit);
            if (compare && lost == OpeningPressure.None && fit == TechniquePairFit.Independent
                && assessment.PairFitOf(SkillAt(0), SkillAt(1)) is not (TechniquePairFit.Independent or TechniquePairFit.OverlappingRallies))
                advice = Loc.T("바꾸면 현재 기술 조합의 이점이 사라진다.");

            return JoinHint(advice, OpeningPressureHint(first, second, compare, withRally),
                StaminaHint(first, second, compact: lost != OpeningPressure.None, withRally: withRally));
        }

        OpeningPressure LostOpeningPressure(TechniqueOpeningCoverage coverage, bool withRally) =>
            assessment.OpeningCoverageOf(SkillAt(0), SkillAt(1), withRally).Covered & coverage.Uncovered;

        string OpeningPressureHint(GeneralSkill? first, GeneralSkill? second, bool compare, bool withRally, bool compact = false)
        {
            TechniqueOpeningCoverage coverage = assessment.OpeningCoverageOf(first, second, withRally);
            if (coverage.Pressures == OpeningPressure.None)
                return string.Empty;

            OpeningPressure lost = compare ? LostOpeningPressure(coverage, withRally) : OpeningPressure.None;
            TechniqueOpeningReadiness readiness = assessment.OpeningReadinessOf(first, second, withRally);
            TechniqueOpeningRecovery recovery = assessment.OpeningRecoveryOf(first, second, withRally);
            const OpeningPressure enemy = OpeningPressure.EnemyFire | OpeningPressure.CavalryCharge;
            string covered = (readiness.Available & enemy) == enemy && recovery.BothEnemyCounters is > 0 and int bothDelay
                ? Loc.F("사격과 돌격 중 하나에 먼저 대응하고, 약 {0}초 뒤 나머지에 대응할 수 있다.", bothDelay)
                : readiness.Available == OpeningPressure.None ? string.Empty
                : Loc.F("초반 대응, {0}", OpeningPressureNames(readiness.Available));
            string delayed = JoinHint(DelayedCounter(OpeningPressure.EnemyFire, recovery.EnemyFire),
                DelayedCounter(OpeningPressure.CavalryCharge, recovery.CavalryCharge),
                DelayedCounter(OpeningPressure.ShakenAllies, recovery.ShakenAllies));
            if ((readiness.Available & enemy) != enemy && recovery.BothEnemyCounters is > 0 and int combinedDelay)
                delayed = JoinHint(delayed, Loc.F("두 위협에 모두 대응하려면 기력이 차기까지 약 {0}초가 필요하다.", combinedDelay));
            string uncovered = lost != OpeningPressure.None
                ? Loc.F("이렇게 바꾸면 {0}에 쓸 기술이 빠진다.", OpeningPressureNames(lost))
                : coverage.Uncovered != OpeningPressure.None
                    ? Loc.F("별도 대비 필요, {0}", OpeningPressureNames(coverage.Uncovered)) : string.Empty;
            string rally = coverage.Uncovered.HasFlag(OpeningPressure.ShakenAllies) && assessment.MaxStamina >= General.RallyStaminaCost
                ? Loc.T("흔들리는 전열에는 기본 집결을 남겨 둘 수 있다.") : string.Empty;
            if (compact)
                return string.Join("  /  ", new[] { covered, delayed.Replace("\n", "  /  "), uncovered }.Where(line => line.Length > 0));
            return JoinHint(uncovered, covered, delayed, rally);

            static string DelayedCounter(OpeningPressure pressure, int? seconds) => seconds is > 0 and int delay
                ? Loc.F("{0} 대응까지 약 {1}초", OpeningPressureNames(pressure), delay) : string.Empty;
        }

        string StaminaHint(GeneralSkill? first, GeneralSkill? second, bool compact = false, bool withRally = false)
        {
            if (first is null || second is null)
                return string.Empty;

            TechniqueOpeningBudget budget = assessment.OpeningBudgetOf(first, second);
            if (!budget.CanCastEach)
                return Loc.T("이 편성에는 최대 기력으로도 쓸 수 없는 기술이 있다.");

            string cost = Loc.F("두 기술에 기력 {0} 필요 (최대 {1})", budget.Cost, budget.Capacity);
            if (compact && !withRally)
                return cost;
            if (budget.Shortfall(withRally: false) > 0)
                cost += "  " + Loc.F("두 기술 사이에 기력 회복 약 {0}초", budget.RecoverySeconds(withRally: false));
            if (!budget.CanRally)
                return cost;
            string opening = budget.Shortfall(withRally: true) switch
            {
                0 => Loc.T("집결 직후 두 기술을 이어 쓸 수 있다."),
                _ => Loc.F("집결부터 쓰면 기력 회복 약 {0}초", budget.RecoverySeconds(withRally: true)),
            };
            return compact ? opening : JoinHint(opening, cost);
        }

        static string SkillName(GeneralSkill? skill) => skill is null ? Loc.T("빈 기술 칸") : skill.Names.Local();

        string SlotHint(int slot)
        {
            if (SkillAt(slot) is not { } skill)
                return string.Empty;

            TechniqueFit fit = equipped[slot] is { } path ? byPath[path].Fit : assessment.CultureFits[slot];
            return JoinHint(GeneralSkillText.Effect(skill), TechniqueFitText(fit), PairHint(equipped),
                GeneralSkillText.Terms(skill), LastUse(skill));
        }

        string LastUse(GeneralSkill skill)
        {
            if (run.PreviousTechniqueUse(commander.Id, skill.Id) is not { } last)
                return string.Empty;

            string changes = last.Use.Profile is { } profile ? GeneralSkillText.BattleProfileChanges(profile, skill) : string.Empty;
            string latest = TechniqueUseText(last.Use);
            bool recordedImpact = last.Use.HasRecordedImpact(skill.Kind);
            if (!recordedImpact && skill.Kind == GeneralSkillKind.BreakCharge && last.Use.Casts > 0)
                latest += "\n" + Loc.T("돌격 피해를 줄였다는 기록 없음");

            string earlier = string.Empty;
            if (!recordedImpact && run.PreviousTechniqueUse(commander.Id, skill.Id, withImpact: skill.Kind) is { } proven)
            {
                string impact = skill.Kind == GeneralSkillKind.BreakCharge
                    ? Loc.F("돌격 {0}회 약화, 피해 {1} 감소", proven.Use.Effects.ChargeHitsWeakened, proven.Use.Effects.ChargeDamagePrevented)
                    : Loc.F("유효 {0}/{1}회", proven.Use.EffectiveCasts, proven.Use.Casts);
                earlier = Loc.F("그보다 앞선 성과, {0}에서 {1}", run.RegionName(proven.Review.Region), impact);
            }

            return JoinHint(changes, Loc.F("지난 기록, {0}에서 {1}", run.RegionName(last.Review.Region), latest), earlier);
        }

        string ReplacementHint(int slot, SignatureDeployment option, OpeningPressure lost)
        {
            if (equipped[slot] == option.Path || SkillAt(slot) is not { } replaced)
                return string.Empty;

            TechniqueFit fit = equipped[slot] is { } prior ? byPath[prior].Fit
                : assessment.CultureFits[slot];
            return JoinHint(Loc.F("{0} 대신 장착. 빠지는 효과는 {1}", replaced.Names.Local(), GeneralSkillText.Effect(replaced)),
                lost == OpeningPressure.None ? ReplacedTechniqueFitText(fit) : string.Empty);
        }

        void Apply(BattleTechniqueChoice choice)
        {
            if (_run != run || run.AwaitingBattle?.Id != battle.Id || army.General != commander.Id || !commander.IsAlive
                || !world.FitsTechniqueChoice(army, choice))
                return;

            run.ChooseTechnique(battle, choice);
            equipped = PathsOf(choice);
            editingSlot = -1;
            historyIndex = -1;
            UpdateWaitingBattleSkills(run, battle, army);
            UpdatePrompt();
        }
    }

    private static string JoinHint(params string[] lines) => string.Join('\n', lines.Where(line => line.Length > 0));

    private static string OpeningPressureNames(OpeningPressure pressures)
    {
        var names = new List<string>(3);
        if (pressures.HasFlag(OpeningPressure.EnemyFire))
            names.Add(Loc.T("적 사격"));
        if (pressures.HasFlag(OpeningPressure.CavalryCharge))
            names.Add(Loc.T("적 돌격"));
        if (pressures.HasFlag(OpeningPressure.ShakenAllies))
            names.Add(Loc.T("아군의 낮은 사기"));
        return string.Join(", ", names);
    }

    private static string TechniquePairFitText(TechniquePairFit fit) => fit switch
    {
        TechniquePairFit.CoverShotsAndCharges => Loc.T("안개로 적 사격을 흐리고, 돌격이 다가오면 따로 끊을 수 있다."),
        TechniquePairFit.WardAndObscure => Loc.T("방호로 이미 날아오는 화살의 피해를 줄이고, 안개로 적의 다음 사격을 방해할 수 있다."),
        TechniquePairFit.ProtectAndTreat => Loc.T("전열을 먼저 보호하고, 다친 병사는 회복 기술로 돌볼 수 있다."),
        TechniquePairFit.OverlappingRallies => Loc.T("두 기술 모두 사기를 올린다. 전열이 안정적이면 쓸 때가 겹친다."),
        TechniquePairFit.BreakAndPress => Loc.T("함성으로 동요하는 적을 흔들고, 아군의 다음 공격으로 압박할 수 있다."),
        _ => string.Empty,
    };

    private static string TechniqueFitText(TechniqueFit fit) => fit switch
    {
        TechniqueFit.RallyShakenTroops => Loc.T("아군 사기가 낮아 전열을 붙들어 줄 기술이 필요하다."),
        TechniqueFit.BreakUnsteadyLine => Loc.T("사기가 낮은 적 부대가 많아, 함성으로 전열을 흔들기 좋다."),
        TechniqueFit.FollowThroughBreach => Loc.T("돌파구가 열렸을 때 아군의 후속 공격을 앞당긴다."),
        TechniqueFit.CrowdedGround => Loc.T("좁은 곳에서 적이 뭉치면 한 번에 여럿을 벨 수 있다."),
        TechniqueFit.ExposedArchers => Loc.T("적 원거리 부대가 사격할 때 효과가 크다."),
        TechniqueFit.NoArchers => Loc.T("확인된 적 원거리 부대가 없어 쓸 기회가 적다."),
        TechniqueFit.PoorVisibility => Loc.T("날씨 때문에 사격이 이미 어려워 이 기술의 이점이 줄어든다."),
        TechniqueFit.ProtectSiegeLine => Loc.T("공성 중 적의 공격에 노출되는 아군 전열을 보호한다."),
        TechniqueFit.TreatDefenders => Loc.T("성에서 버티는 부상병을 치료해 전열을 유지한다."),
        TechniqueFit.OpenGroundCavalry => Loc.T("탁 트인 곳에서 적 기병의 돌격을 끊기 좋다."),
        TechniqueFit.NoCavalry => Loc.T("초반에 적 돌격대를 상대할 일은 적다."),
        TechniqueFit.WeatherDampenedCharge => Loc.T("진흙이나 눈 때문에 적의 돌격 위력이 줄어든다."),
        TechniqueFit.ProtectArchersFromCharge => Loc.T("탁 트인 곳에서 적의 돌격을 끊어 아군 사격선을 지킨다."),
        TechniqueFit.RestrictedCavalry => Loc.T("이곳에서는 적 기병도 돌격할 공간을 잡기 어렵다."),
        _ => string.Empty,
    };

    private static string ReplacedTechniqueFitText(TechniqueFit fit) => fit switch
    {
        TechniqueFit.RallyShakenTroops => Loc.T("사기가 낮은 아군을 붙들 수단 하나를 잃는다."),
        TechniqueFit.BreakUnsteadyLine => Loc.T("사기가 낮은 적의 전열을 흔들 수단 하나를 잃는다."),
        TechniqueFit.ExposedArchers => Loc.T("이번 전투에서 위협적인 적의 사격을 막을 수단 하나를 잃는다."),
        TechniqueFit.OpenGroundCavalry or TechniqueFit.ProtectArchersFromCharge
            => Loc.T("적 기병의 돌격을 끊을 수단 하나를 잃는다."),
        _ => string.Empty,
    };

    private static string Mark(string name, bool active, bool recommended)
    {
        if (active)
            name = Loc.F("{0} (장착 중)", name);
        if (recommended)
            name = Loc.F("{0} (추천)", name);
        return name;
    }
}
