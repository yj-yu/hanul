using System.Runtime.InteropServices.JavaScript;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;

internal record PledgeView(int Kind, string Witness, int Deployed, int Required, int Bonus,
    int Trust, bool Repeat, bool House, int Base, int Limit,
    int Credit, int Debit, int FameRisk, int WitnessGain, int WitnessLoss);
internal record PledgeResult(PledgeView Terms, bool Kept, int Returned, int Change, int Regard);

internal static partial class Program
{
    private static PledgeChoice? _fieldPledge;
    private static CampaignEvent? _settled;

    // The offer is a query. Opening a sheet, comparing promises, saving and
    // returning to the map must not consume a random draw or grant a bonus.
    private static PledgeView? Terms(PendingBattle p, Army ally, BattlePledge kind)
    {
        if (ally.Faction != _ruler) return null;
        var choice = new PledgeChoice(ally.Id,kind);
        if (Land.PledgeFor(p,choice) is not { } offer) return null;
        int baseline = CampaignBattles.SpiritIn(Land,p,ally).Total;
        int bonus = CampaignBattles.SpiritIn(Land,p,ally,choice).Total - baseline;
        // Quote bounded changes, exactly as SettlePledge does. A local
        // gratitude or prestige of zero cannot be debited below zero.
        var commander = Land.CharacterById(offer.Commander)!;
        var witness = Land.CharacterById(offer.Witness);
        var house = Land.HouseOf(commander);
        int relation = witness?.RelationWith(commander.Id) ?? 0;
        bool home = kind == BattlePledge.Homecoming;
        bool repeat = home && Land.HasRecentHomecoming(offer.Commander,p.Region);
        int value = home ? Land.GratitudeOf(offer.Commander,p.Region) : house?.Prestige ?? commander.Fame;
        return new PledgeView((int)kind,witness?.Name ?? "",
            offer.Deployed,offer.Required,bonus,offer.Trust,
            repeat,house != null,baseline,CampaignWorld.MaxSpirit,
            repeat ? 0 : home ? Math.Min(4,CampaignWorld.MaxGratitude-value) : 3,
            -Math.Min(value,home?6:5),!home && house != null ? -Math.Min(4,commander.Fame) : 0,
            witness==null || repeat ? 0 : Math.Min(4,100-relation),
            witness==null ? 0 : -Math.Min(8,100+relation));
    }

    private static PledgeView[] Offers(PendingBattle p, Army ally)
    {
        if (ally.Militia || ally.Faction != _ruler) return [];
        var offers = new List<PledgeView>(2);
        if (Terms(p,ally,BattlePledge.Homecoming) is { } home) offers.Add(home);
        if (Terms(p,ally,BattlePledge.Victory) is { } win) offers.Add(win);
        return offers.ToArray();
    }

    private static PledgeChoice? SelectedPledge(PendingBattle p, int kind)
    {
        if (kind == 0) return null;
        if (kind is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(kind));
        Army? a = Land.ArmyById(p.ArmyA);
        var ally = a?.Faction == _ruler ? a : Land.ArmyById(p.ArmyB);
        if (ally is null || Terms(p,ally,(BattlePledge)kind) is null)
            throw new InvalidOperationException("Pledge unavailable in this engagement.");
        return new PledgeChoice(ally.Id,(BattlePledge)kind);
    }

    [JSImport("update","combat")]
    internal static partial void ReportBattle(int ticks,int remainingA,int remainingB,int armyA);

    private static BattleResultCommand ResolveAutomatic(PendingBattle p,PledgeChoice? choice,bool observe)
    {
        // Preserve the scale of the regular phone autoresolver. A promise
        // should never switch the algorithm or remove siege gates from play.
        int scale = Land.ManorSiegeOf(p) is null ? 5 : 1;
        ulong seed = CampaignBattles.SeedFor(Land.Seed,p);
        bool swap = CampaignBattles.AssaultFromB(Land,p);
        var setup = scale == 1 ? CampaignBattles.Setup(Land,p,seed,swap,pledge:choice)
            : CampaignBattles.ScaledSetup(Land,p,seed,scale,swap);
        if(scale!=1 && choice!=null)
        {
            int Shift(int id) => CampaignBattles.SpiritIn(Land,p,Land.ArmyById(id)!,choice).Total;
            setup=setup.WithSpirit(Shift(swap ? p.ArmyB : p.ArmyA),Shift(swap ? p.ArmyA : p.ArmyB));
        }
        void Observe(int ticks,BattleWorld field)
        {
            var state=CampaignBattles.Outcome(field,setup.Armies[0].Squads.Count,swap);
            var full=CampaignBattles.Unscaled(Land,p,state,scale);
            ReportBattle(ticks,full.SurvivorsA.Sum(),full.SurvivorsB.Sum(),p.ArmyA);
        }
        var small = CampaignBattles.Fight(setup,seed,6000,swap,observe?Observe:null);
        var outcome = CampaignBattles.Unscaled(Land,p,small,scale) with { Pledge=choice };
        return CampaignBattles.ResultCommand(Land,p,outcome,-1,_id++);
    }
}
