using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Carries the campaign across scene changes: the map parks the run here, opens a battle for the player's army and,
/// when the battle scene reports the field, feeds the outcome back and the map resumes where it stopped.
/// </summary>
public static class CampaignHandoff
{
    private static CampaignRun? _run;
    public static CampaignRun? Run
    {
        get => _run;
        set
        {
            value?.ResumeInitialClaim();
            _run = value;
        }
    }

    /// <summary>Korean name of the scenario being played, for the map's heading after a scene change.</summary>
    public static string? ScenarioName { get; set; }

    /// <summary>The scenario word and seed the hero setup was opened for, and what it chose: a made person or one of the world's.</summary>
    public static string? Scenario { get; set; }

    public static ulong? Seed { get; set; }

    internal static CampaignMapArt.PreparedMap? PreparedMap { get; set; }

    public static ContentId? HeroCulture { get; set; }
    public static ContentId? HeroOrigin { get; set; }

    public static HeroSetup? HeroSetup { get; set; }
    internal static int DraftCourt { get; set; } = -1;

    public static int HeroPick { get; set; } = -1;

    /// <summary>The world setting chosen on the new-game card: the age and the tales switched off or on; taken by the next new war.</summary>
    public static SagaSetting? Saga { get; set; }

    /// <summary>Forgets the hero choice once the campaign has taken it.</summary>
    public static void ClearHeroChoice()
    {
        PreparedMap?.Dispose();
        PreparedMap = null;
        HeroSetup = null;
        DraftCourt = -1;
        HeroPick = -1;
        Scenario = null;
        Seed = null;
        HeroCulture = null;
        HeroOrigin = null;
    }

    public static PendingBattle? Battle { get; private set; }
    public static RallyOffer? Rally { get; private set; }
    private static int? _defensiveOpeningBattle;
    private static CampaignRun.GuardMemory? _guardMemory;

    public static BattleSetup? Setup { get; private set; }

    /// <summary>Maps the field's left side back to campaign army B when the layout is reversed.</summary>
    public static bool ArmyBOnLeft { get; private set; }

    public static int PlayerSide { get; private set; }

    /// <summary>The spirit the player's army brings to the field (shouted over the general as the battle opens).</summary>
    public static WarSpirit? Spirit { get; private set; }

    /// <summary>Hour of the campaign day the battle opened at; lights the field.</summary>
    public static int Hour { get; private set; } = 12;

    public static bool Active => Run is not null && (Battle is not null || Rally.HasValue) && Setup is not null;

    /// <summary>Play the town guard on the ordinary field without creating a campaign army.</summary>
    public static bool OpenRally(CampaignRun run, RallyOffer offer)
    {
        if (Active || !run.CanLeadRally(offer) || run.RallyField(offer) is not { } setup)
            return false;

        Abandon();
        Run = run;
        run.Time.Pause();
        run.ReturnFromRally = false;
        Rally = offer;
        Setup = setup;
        Hour = run.World.HourOfDay;
        ArmyBOnLeft = false;
        PlayerSide = 0;
        return true;
    }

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
        Rally = null;
        _guardMemory = null;
        Hour = run.World.HourOfDay;
        Army a = run.World.ArmyById(battle.ArmyA) ?? throw new InvalidOperationException($"Army {battle.ArmyA} is gone.");
        Assault? assault = CampaignBattles.AssaultOf(run.World, battle);
        bool playerIsB = PlayerArmyIsB(run, battle);
        _defensiveOpeningBattle = defensiveOpening && assault is null ? battle.Id : null;
        ArmyBOnLeft = assault is null ? playerIsB : assault.Attacker == battle.ArmyB;
        PlayerSide = playerIsB == ArmyBOnLeft ? 0 : 1;
        PledgeChoice? pledge = run.PledgeFor(battle);
        Setup = CampaignBattles.Setup(run.World, battle, CampaignBattles.SeedFor(run.World.Seed, battle), ArmyBOnLeft, technique, pledge);
        Army mine = playerIsB ? run.World.ArmyById(battle.ArmyB)! : a;
        Spirit = CampaignBattles.SpiritIn(run.World, battle, mine, pledge);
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
        Rally = null;
        Spirit = null;
        Setup = null;
        _defensiveOpeningBattle = null;
        _guardMemory = null;
    }

    /// <summary>The battle scene has witnessed a reunion. Only carry it home if this field is resolved.</summary>
    internal static void RememberGuard(BattleWorld field, int squadId, bool atWater, bool underAttack)
    {
        if (_guardMemory.HasValue || !field.IsOver || !ReferenceEquals(Setup?.Field, field.Field)
            || Battle is not { } battle || (uint)squadId >= (uint)field.Squads.Count
            || ArmyOnSide(PlayerSide) is not { General: >= 0 } army
            || Run?.World.CharacterById(army.General) is null)
            return;

        Squad guard = field.Squads[squadId];
        if (guard.Side != PlayerSide) return;
        _guardMemory = new CampaignRun.GuardMemory(battle.Id, battle.Region, army.Id, army.General,
            field.UnitTypeOf(guard).Id, guard.Survivors, field.SeverelyWounded(guard), atWater, underAttack);
    }

    /// <summary>Reads the fought field back into the campaign and clears the hand-off.</summary>
    public static void Finish(BattleWorld field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!Active)
        {
            throw new InvalidOperationException("No campaign battle is open.");
        }

        CampaignRun run = Run!;
        BattleSetup setup = Setup!;
        if (Rally is { } patrol)
        {
            if (!field.IsOver || !ReferenceEquals(setup.Field, field.Field))
                return;

            int returned = field.Squads.Where(squad => squad.Side == PlayerSide).Sum(squad => squad.Survivors);
            run.FinishRally(patrol, field.Winner == PlayerSide, Math.Clamp(patrol.Guards - returned, 0, patrol.Guards), field.CartDamage);
            Abandon();
            return;
        }
        BattleOutcome outcome = CampaignBattles.Outcome(field, setup.Armies[0].Squads.Count, ArmyBOnLeft);
        run.Resolve(Battle!, outcome);
        if (_guardMemory is { } memory && ReferenceEquals(setup.Field, field.Field))
            run.RecordGuardMemory(memory);
        Abandon();
    }
}

/// <summary>The world setting of a new war: the age it opens in (null for the default) and the story chains switched off or on.</summary>
public sealed record SagaSetting(ContentId? Era, IReadOnlyList<ContentId> Off, IReadOnlyList<ContentId> On);

public sealed partial class CampaignRun
{
    // A save made on the prologue's paused first frame contains the world but
    // not the initial queued ClaimHeroCommand. Requeue it before player input.
    // A new campaign already submitted it as sequence zero.
    internal bool AwaitingInitialClaim => HeroMode && World.Tick == 0 && !World.IsHero(HeroId);

    internal void ResumeInitialClaim()
    {
        if (!AwaitingInitialClaim || _sequence != 0) return;
        _simulation.Submit(new ClaimHeroCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
            CharacterId = HeroId, Needs = true,
        });
    }
}
