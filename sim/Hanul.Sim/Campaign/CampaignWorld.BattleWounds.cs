using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    /// <summary>Returning wounded cost an army up to six morale and sixteen fatigue points.</summary>
    public static (int MoraleLoss, int FatigueGain) BattleWoundBurden(int wounded, int returned)
    {
        if (wounded <= 0 || returned <= 0)
            return default;

        long severe = Math.Min(wounded, returned);
        return ((int)(6 * severe / returned), (int)(16 * severe / returned));
    }

    private static int ReturningArmyWounds(Army army, IReadOnlyList<int> survivors, IReadOnlyList<int> wounds)
    {
        if (wounds.Count != survivors.Count || wounds.Count == 0)
            return 0;

        int total = 0;
        // Garrison blocks are appended at a manor siege but never return with the field army.
        for (int i = 0; i < army.Squads.Count && i < wounds.Count; i++)
        {
            int returned = Math.Clamp(survivors[i], 0, army.Squads[i].Count);
            total += Math.Clamp(wounds[i], 0, returned);
        }
        return total;
    }

    private static BattleWoundImpact? ApplyBattleWoundBurden(Army army, int wounded)
    {
        if (!army.IsAlive || wounded <= 0)
            return null;

        var (moraleLoss, fatigueGain) = BattleWoundBurden(wounded, army.Strength);
        int previousMorale = army.Morale.FloorToInt();
        int previousFatigue = army.Fatigue.FloorToInt();
        army.Morale = Fix64.Max(Fix64.Zero, army.Morale - Fix64.FromInt(moraleLoss));
        army.Fatigue = Fix64.Min(Fix64.FromInt(MaxFatigue), army.Fatigue + Fix64.FromInt(fatigueGain));
        return new BattleWoundImpact(wounded, previousMorale - army.Morale.FloorToInt(),
            army.Fatigue.FloorToInt() - previousFatigue, previousFatigue);
    }

    private void RecordBattleWoundBurden(Army army, int commander, int region, BattleWoundImpact? impact)
    {
        if (impact is { } wounds)
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.BattleWoundBurden, region, army.Id, -1, army.Faction,
                commander, People: wounds.Wounded, Value: wounds.MoraleLoss, Amount: wounds.FatigueGain));
    }
}
