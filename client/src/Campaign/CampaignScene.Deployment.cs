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
        var learned = world.LearnedTechniquesOf(commander).ToArray();
        if (learned.Length == 0)
            return;

        BattleTechniqueChoice? current = CampaignBattles.DeploymentChoice(world, battle, army, run.TechniqueFor(battle));
        BattleTechniqueChoice? recommended = CampaignBattles.RecommendTechnique(world, battle, army);
        ContentId? active = current?.EquipSignature == false ? null
            : current?.SignaturePath ?? learned.Where(option => current?.EquipSignature == true || option.Training.Equipped)
                .Select(option => (ContentId?)option.Path).FirstOrDefault();
        var culture = world.GeneralStatsFor(army, equipSignature: false).Skills;
        var options = new List<DoorChoice>
        {
            new(Mark(Loc.T("기본 기술"), active is null, recommended is { EquipSignature: false }), null,
                () => SelectTechnique(new BattleTechniqueChoice(army.Id, false)),
                string.Join(", ", culture.Select(skill => skill.Names.Local()))),
        };
        foreach (var (path, training) in learned)
        {
            GeneralSkill skill = training.Signature;
            string label = Mark(skill.Names.Local(), active == path, recommended?.SignaturePath == path);
            string hint = $"{Loc.F("{0}번 칸", training.Slot + 1)}, {GeneralSkillText.Terms(skill)}\n{GeneralSkillText.Effect(skill)}";
            options.Add(new DoorChoice(label, null, () => SelectTechnique(new BattleTechniqueChoice(army.Id, true, path)), hint));
        }

        Army? opponent = world.ArmyById(ownIsB ? battle.ArmyA : battle.ArmyB);
        string[] troops = opponent?.Squads.Where(squad => squad.Count > 0).GroupBy(squad => squad.Unit)
            .Select(group => (Unit: group.Key, Count: group.Sum(squad => squad.Count)))
            .OrderByDescending(group => group.Count).ThenBy(group => group.Unit.Value, StringComparer.Ordinal)
            .Take(3).Select(group => Loc.F("{0} {1}명", world.Content.GetUnit(group.Unit).Names.Local(), group.Count))
            .ToArray() ?? [];
        string terrain = TerrainName(world.RegionData(battle.Region).Terrain);
        if (CampaignBattles.AssaultOf(world, battle) is { } assault)
            terrain = Loc.F("{0}, {1}", terrain, assault.Defender == army.Id ? Loc.T("공성 방어") : Loc.T("성 공격"));
        string enemy = troops.Length > 0 ? string.Join(", ", troops) : Loc.T("확인된 병종 없음");
        string briefing = Loc.F("지형 {0}\n확인된 적 병종 {1}", terrain, enemy);
        const int pageSize = DoorCard.MaxChoices - 2;
        int selected = active is { } equipped ? Array.FindIndex(learned, option => option.Path == equipped) + 1 : 0;
        int page = selected / pageSize;
        _hudView!.ShowDeployment(() =>
        {
            var rows = options.Skip(page * pageSize).Take(pageSize).ToList();
            if (page > 0)
                rows.Add(new DoorChoice(Loc.T("이전 기술"), null, () => page--, KeepOpen: true));
            if ((page + 1) * pageSize < options.Count)
                rows.Add(new DoorChoice(Loc.T("다음 기술"), null, () => page++, KeepOpen: true));
            return (Loc.T("출전 기술 고르기"), briefing, rows);
        }, selected % pageSize);

        void SelectTechnique(BattleTechniqueChoice choice)
        {
            if (_run != run || run.AwaitingBattle?.Id != battle.Id || army.General != commander.Id || !commander.IsAlive)
                return;
            run.ChooseTechnique(battle, choice);
            UpdateWaitingBattleSkills(run, battle, army);
            UpdatePrompt();
        }
    }

    private static string Mark(string name, bool active, bool recommended)
    {
        if (active)
            name = Loc.F("{0} (장착 중)", name);
        if (recommended)
            name = Loc.F("{0} (추천)", name);
        return name;
    }
}
