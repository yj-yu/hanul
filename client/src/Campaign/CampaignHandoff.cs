using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Carries the campaign across scene changes: the map parks the run here, opens a battle for the player's army and,
/// when the battle scene reports the field, feeds the outcome back and the map resumes where it stopped.
/// </summary>
public static class CampaignHandoff
{
    public static CampaignRun? Run { get; set; }

    /// <summary>Korean name of the scenario being played, for the map's heading after a scene change.</summary>
    public static string? ScenarioName { get; set; }

    /// <summary>The scenario word and seed the hero setup was opened for, and what it chose: a made person or one of the world's.</summary>
    public static string? Scenario { get; set; }

    public static ulong? Seed { get; set; }

    public static ContentId? HeroCulture { get; set; }

    public static HeroSetup? HeroSetup { get; set; }

    public static int HeroPick { get; set; } = -1;

    /// <summary>The world setting chosen on the new-game card: the age and the tales switched off or on; taken by the next new war.</summary>
    public static SagaSetting? Saga { get; set; }

    /// <summary>Forgets the hero choice once the campaign has taken it.</summary>
    public static void ClearHeroChoice()
    {
        HeroSetup = null;
        HeroPick = -1;
        Scenario = null;
        Seed = null;
        HeroCulture = null;
    }

    public static PendingBattle? Battle { get; private set; }
    private static int? _defensiveOpeningBattle;

    public static BattleSetup? Setup { get; private set; }

    /// <summary>Maps the field's left side back to campaign army B when the layout is reversed.</summary>
    public static bool ArmyBOnLeft { get; private set; }

    public static int PlayerSide { get; private set; }

    /// <summary>The spirit the player's army brings to the field (shouted over the general as the battle opens).</summary>
    public static WarSpirit? Spirit { get; private set; }

    /// <summary>Hour of the campaign day the battle opened at; lights the field.</summary>
    public static int Hour { get; private set; } = 12;

    public static bool Active => Run is not null && Battle is not null && Setup is not null;

    internal static Army? ArmyOnSide(int side)
    {
        if (!Active || Battle is not { } battle)
        {
            return null;
        }

        int armyId = (side == 0) == ArmyBOnLeft ? battle.ArmyB : battle.ArmyA;
        return Run!.World.ArmyById(armyId);
    }

    internal static bool PlayerArmyIsB(CampaignRun run, PendingBattle battle)
    {
        Army? a = run.World.ArmyById(battle.ArmyA);
        return run.HeroMode ? a?.General != run.HeroId : a?.Faction != run.PlayerFaction;
    }

    /// <summary>Lays out a waiting battle, keeping besiegers on the wall's outer side.</summary>
    public static BattleSetup Open(CampaignRun run, PendingBattle battle, bool defensiveOpening = false, BattleTechniqueChoice? technique = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(battle);
        Run = run;
        Battle = battle;
        Hour = run.World.HourOfDay;
        Army a = run.World.ArmyById(battle.ArmyA) ?? throw new InvalidOperationException($"Army {battle.ArmyA} is gone.");
        Assault? assault = CampaignBattles.AssaultOf(run.World, battle);
        bool playerIsB = PlayerArmyIsB(run, battle);
        _defensiveOpeningBattle = defensiveOpening && assault is null ? battle.Id : null;
        ArmyBOnLeft = assault is null ? playerIsB : assault.Attacker == battle.ArmyB;
        PlayerSide = playerIsB == ArmyBOnLeft ? 0 : 1;
        Setup = CampaignBattles.Setup(run.World, battle, CampaignBattles.SeedFor(run.World.Seed, battle), ArmyBOnLeft, technique);
        Army mine = playerIsB ? run.World.ArmyById(battle.ArmyB)! : a;
        Spirit = CampaignBattles.SpiritIn(run.World, battle, mine);
        return Setup;
    }

    internal static bool TakeDefensiveOpening()
    {
        if (!Active || _defensiveOpeningBattle is not int battleId || Battle!.Id != battleId)
        {
            return false;
        }
        _defensiveOpeningBattle = null;
        return true;
    }

    /// <summary>Drops a battle that will not be fought after all (a save was loaded, or the player left for the title).</summary>
    public static void Abandon()
    {
        Battle = null;
        Setup = null;
        _defensiveOpeningBattle = null;
    }

    /// <summary>Reads the fought field back into the campaign and clears the hand-off.</summary>
    public static void Finish(BattleWorld field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!Active)
        {
            throw new InvalidOperationException("No campaign battle is open.");
        }

        BattleOutcome outcome = CampaignBattles.Outcome(field, Setup!.Armies[0].Squads.Count, ArmyBOnLeft);
        Run!.Resolve(Battle!, outcome);
        Abandon();
    }
}

/// <summary>The world setting of a new war: the age it opens in (null for the default) and the story chains switched off or on.</summary>
public sealed record SagaSetting(ContentId? Era, IReadOnlyList<ContentId> Off, IReadOnlyList<ContentId> On);
