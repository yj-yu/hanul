using Hanul.Client.Ui;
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
        ContentId? active = current?.EquipSignature == false ? null
            : current?.SignaturePath ?? assessment.Signatures.Where(option => current?.EquipSignature == true || option.Training.Equipped)
                .Select(option => (ContentId?)option.Path).FirstOrDefault();
        string culture = string.Join('\n', assessment.CultureSkills.Select(skill =>
            $"{skill.Names.Local()} / {GeneralSkillText.Effect(skill)}"));
        string cultureFit = TechniqueFitText(assessment.CultureFit);
        var options = new List<DoorChoice>
        {
            new(Mark(Loc.T("기본 기술"), active is null, !recommended.EquipSignature), null,
                () => SelectTechnique(new BattleTechniqueChoice(army.Id, false)), JoinHint(culture, cultureFit)),
        };
        SignatureDeployment? editing = null;
        foreach (SignatureDeployment option in assessment.Signatures)
        {
            GeneralSkill skill = option.Training.Signature;
            string label = Mark(skill.Names.Local(), active == option.Path, recommended.SignaturePath == option.Path);
            bool chooseSlot = option.Placements.Count > 1;
            string hint = chooseSlot
                ? JoinHint(GeneralSkillText.Effect(skill), TechniqueFitText(option.Fit),
                    Loc.T("어느 기본 기술을 바꿀지 고른다."), GeneralSkillText.Terms(skill), GeneralSkillText.BattlePracticeGoal(option.Training))
                : PlacementHint(option, option.Placements[0]);
            options.Add(new DoorChoice(label, null, () =>
            {
                if (chooseSlot)
                    editing = option;
                else
                    SelectTechnique(new BattleTechniqueChoice(army.Id, true, option.Path));
            }, hint, KeepOpen: chooseSlot));
        }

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
        const int pageSize = 4;
        int selected = active is { } equipped ? assessment.Signatures.TakeWhile(option => option.Path != equipped).Count() + 1 : 0;
        int page = selected / pageSize;
        _hudView!.ShowDeployment(() =>
        {
            if (editing is { } option)
            {
                int activeSlot = current?.SignatureSlot ?? option.Training.Slot;
                int recommendedSlot = recommended.SignatureSlot ?? option.Training.Slot;
                var placements = new List<DoorChoice>();
                foreach (SignaturePlacement placement in option.Placements.OrderBy(item => item.Slot))
                {
                    int slot = placement.Slot;
                    string label = Loc.F("{0} 대신 장착", assessment.CultureSkills[slot].Names.Local());
                    label = Mark(label, active == option.Path && activeSlot == slot,
                        recommended.SignaturePath == option.Path && recommendedSlot == slot);
                    placements.Add(new DoorChoice(label, null,
                        () => SelectTechnique(new BattleTechniqueChoice(army.Id, true, option.Path, slot == option.Training.Slot ? null : slot)),
                        PlacementHint(option, placement)));
                }
                placements.Add(new DoorChoice(Loc.T("기술 목록으로"), null, () => editing = null, KeepOpen: true));
                return (option.Training.Signature.Names.Local(), briefing, placements);
            }

            var rows = options.Skip(page * pageSize).Take(pageSize).ToList();
            if (page > 0)
                rows.Add(new DoorChoice(Loc.T("이전 기술"), null, () => page--, KeepOpen: true));
            if ((page + 1) * pageSize < options.Count)
                rows.Add(new DoorChoice(Loc.T("다음 기술"), null, () => page++, KeepOpen: true));
            return (Loc.T("출전 기술 고르기"), briefing, rows);
        }, selected % pageSize);

        string PlacementHint(SignatureDeployment option, SignaturePlacement placement)
        {
            GeneralSkill skill = option.Training.Signature;
            GeneralSkill? replaced = placement.Slot < assessment.CultureSkills.Count
                ? assessment.CultureSkills[placement.Slot] : null;
            string swap = replaced is not null
                ? Loc.F("{0} 대신 장착. 빠지는 효과는 {1}", replaced.Names.Local(), GeneralSkillText.Effect(replaced))
                : Loc.T("빈 기술 칸에 장착");
            return JoinHint(GeneralSkillText.Effect(skill), TechniqueFitText(option.Fit), swap,
                ReplacedTechniqueFitText(placement.ReplacedFit), GeneralSkillText.Terms(skill), GeneralSkillText.BattlePracticeGoal(option.Training));
        }

        void SelectTechnique(BattleTechniqueChoice choice)
        {
            if (_run != run || run.AwaitingBattle?.Id != battle.Id || army.General != commander.Id || !commander.IsAlive)
                return;
            run.ChooseTechnique(battle, choice);
            UpdateWaitingBattleSkills(run, battle, army);
            UpdatePrompt();
        }
    }

    private static string JoinHint(params string[] lines) => string.Join('\n', lines.Where(line => line.Length > 0));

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
        TechniqueFit.NoCavalry => Loc.T("확인된 적 기병이 없어 쓸 기회가 적다."),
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
