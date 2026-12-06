using Hanul.Sim.Battle;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public static partial class CampaignBattles
{
    public static IReadOnlyList<BattleTechniquePractice> TechniquePracticeOf(BattleWorld field, bool armyBOnLeft)
    {
        var practice = new List<BattleTechniquePractice>();
        foreach (General commander in field.Generals)
        {
            if (!commander.IsAlive || commander.FieldCorps != 0)
                continue;
            int army = armyBOnLeft ? 1 - commander.Side : commander.Side;
            for (int slot = 0; slot < commander.Stats.Skills.Count; slot++)
            {
                int effective = commander.TechniqueTallyAt(slot).EffectiveCasts;
                if (effective > 0)
                    practice.Add(new BattleTechniquePractice(army, commander.Stats.Skills[slot].Id,
                        effective >= 3 ? BattleTechniquePractice.MaxPoints : 1));
            }
        }
        return practice;
    }

    /// <summary>Ranks the commander's learned signatures against their culture loadout for this encounter.</summary>
    public static BattleTechniqueChoice? RecommendTechnique(CampaignWorld world, PendingBattle battle, Army army)
    {
        if (world.CharacterById(army.General) is not { IsAlive: true } general
            || world.ArmyById(army.Id == battle.ArmyA ? battle.ArmyB : battle.ArmyA) is not { } enemy)
            return null;

        var learned = world.LearnedTechniquesOf(general).ToArray();
        if (learned.Length == 0)
            return null;

        Assault? assault = AssaultOf(world, battle);
        var context = new TechniqueContext(world.RegionData(battle.Region).Terrain,
            WeatherRules.Draw(SeedFor(world.Seed, battle), world.CurrentSeason?.Weather),
            assault is not null, assault?.Defender == army.Id, army.Morale.FloorToInt(),
            FormationMixOf(world, army, assault), FormationMixOf(world, enemy, assault));
        int best = world.GeneralStatsFor(army, equipSignature: false).Skills.Sum(skill => TechniqueValue(skill, context));
        BattleTechniqueChoice choice = new(army.Id, false);
        foreach (var (path, _) in learned)
        {
            int score = world.GeneralStatsFor(army, equipSignature: true, signaturePath: path).Skills.Sum(skill => TechniqueValue(skill, context));
            if (score > best)
            {
                best = score;
                choice = new BattleTechniqueChoice(army.Id, true, path);
            }
        }
        return choice;
    }

    private readonly record struct FormationMix(int Ranged, int Mounted);
    private readonly record struct TechniqueContext(Terrain Terrain, BattleWeather Weather, bool Siege, bool Defending,
        int Morale, FormationMix Ally, FormationMix Enemy);

    private static FormationMix FormationMixOf(CampaignWorld world, Army army, Assault? assault)
    {
        IEnumerable<(ContentId Unit, int Count)> blocks = army.Squads.Select(squad => (squad.Unit, squad.Count));
        if (assault?.Defender == army.Id && assault.Manor is int manorId && world.ManorById(manorId) is { } manor)
            blocks = blocks.Concat(world.GarrisonBlocks(manor, army.Culture));
        int total = 0;
        int ranged = 0;
        int mounted = 0;
        foreach (var (id, count) in blocks)
        {
            if (count <= 0)
                continue;
            UnitType unit = world.Content.GetUnit(id);
            total += count;
            if (unit.Stats.IsRanged)
                ranged += count;
            if (unit.Stats.Charge > 0)
                mounted += count;
        }
        return total == 0 ? default : new FormationMix(ranged * 100 / total, mounted * 100 / total);
    }

    private static int TechniqueValue(GeneralSkill skill, TechniqueContext context)
    {
        bool brokenGround = context.Terrain is Terrain.Forest or Terrain.Jungle or Terrain.Mountain or Terrain.River or Terrain.Coast;
        int archers = context.Enemy.Ranged;
        int cavalry = context.Enemy.Mounted;
        int weight = skill.Kind switch
        {
            GeneralSkillKind.Bind => 12 + Math.Max(0, 62 - context.Morale) + (context.Defending ? 8 : 0),
            GeneralSkillKind.Fervour => 18 + (100 - context.Ally.Ranged) / 7 + (context.Siege && !context.Defending ? 5 : 0),
            GeneralSkillKind.Terror => 23 + (context.Siege && context.Defending ? 7 : 0),
            GeneralSkillKind.Sweep => 26 + (brokenGround || context.Siege ? 12 : 0) - archers / 6,
            GeneralSkillKind.Fog => archers == 0 ? -18 : 9 + archers * 2 / 3 + (context.Siege ? 9 : 0)
                - (context.Weather is BattleWeather.Fog or BattleWeather.Rain ? 5 : 0),
            GeneralSkillKind.Bulwark => 20 + archers / 3 + (context.Siege ? 18 : 0),
            GeneralSkillKind.FieldAid => 23 + (100 - context.Ally.Ranged) / 6 + (context.Defending ? 10 : 0),
            GeneralSkillKind.BreakCharge => cavalry == 0 ? -20 : 6 + cavalry * 4 / 5
                - (context.Siege ? 31 : brokenGround ? 19 : 0),
            _ => 0,
        };
        return weight + skill.Rank * 3 + skill.Radius.FloorToInt() / 2 - skill.Stamina / 9 - skill.Cooldown / 12;
    }
}
