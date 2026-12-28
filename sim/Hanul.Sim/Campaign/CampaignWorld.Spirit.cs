using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// What an army's men bring to the field besides their arms, in morale points: the spirit it kept on the march (fed,
/// rested, winning or not), the fame of the general who leads it, the zeal of a holy war, a storied relic carried at its
/// head, the soil it stands on, the general's own nerve and an old grudge against the general across the field. The parts are small so that the culture balance of the battlefield still holds.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Most morale an army's spirit can add to its squads.</summary>
    public const int MaxSpirit = 10;

    /// <summary>Most morale an army's spirit can take from its squads.</summary>
    public const int MinSpirit = -12;

    /// <summary>Fame for each point of morale a general's name is worth (up to two).</summary>
    public const int FamePerSpirit = 40;

    /// <summary>Courage, of -100 to 100, from which a general's nerve lifts (or at its negative, shakes) the men by one.</summary>
    public const int NerveCourage = 50;

    /// <summary>Morale a general's men take from facing the general's sworn nemesis.</summary>
    public const int GrudgeSpirit = 2;

    /// <summary>
    /// The parts of an army's spirit as it faces the given court in the given region; with <paramref name="foe"/> the
    /// army across the field, whose general may be this general's nemesis and whose wits are weighed against this general's.
    /// </summary>
    public WarSpirit SpiritOf(Army army, int enemy, int region, Army? foe = null)
    {
        ArgumentNullException.ThrowIfNull(army);
        int march = Math.Clamp((army.Morale.FloorToInt() - 70) / 4, MinSpirit, 6);
        if (army.Free || army.Militia || !ValidFaction(army.Faction))
        {
            return new WarSpirit(march, 0, 0, 0, 0);
        }

        int leader = 0;
        int relic = 0;
        int nerve = 0;
        int grudge = 0;
        if (CharacterById(army.General) is { IsAlive: true } general)
        {
            leader = Math.Clamp(general.Fame / FamePerSpirit, 0, 2);
            if (TopArtifactOf(general) is { } piece)
            {
                relic = Math.Max(0, StageOf(piece) - 1);
            }

            if (SoulOf(general.Id) is { Tempered: true } soul)
            {
                int courage = soul.FacetOf(Facet.Courage);
                nerve = courage >= NerveCourage ? 1 : courage <= -NerveCourage ? -1 : 0;
            }

            grudge = foe is not null && foe.General >= 0 && general.Nemesis == foe.General ? GrudgeSpirit : 0;
        }

        int faith = HolyWarZeal(army.Faction, enemy);
        int home = region >= 0 && region < _regions.Length && _regions[region].Owner == army.Faction ? 1 : 0;
        return new WarSpirit(march, leader, faith, relic, home, nerve, grudge, WilesSpirit(army, enemy, region, foe));
    }

    /// <summary>Zeal of a court in a holy war against the other: two for the one who called it, one for the faithful defending.</summary>
    private int HolyWarZeal(int faction, int enemy)
    {
        if (!ValidFaction(enemy))
        {
            return 0;
        }

        int zeal = 0;
        for (int i = 0; i < _claimWars.Count; i++)
        {
            ClaimWar war = _claimWars[i];
            if (war.Attacker == faction && war.Defender == enemy && HasHolyClaim(faction, war.Region))
            {
                return 2;
            }

            if (war.Attacker == enemy && war.Defender == faction && HasHolyClaim(enemy, war.Region))
            {
                zeal = 1;
            }
        }

        return zeal;
    }
}

/// <summary>
/// The parts of the morale an army brings to a battle; <see cref="Total"/> is what its squads start with on top of their
/// own. <see cref="Wiles"/> is what stratagems add: an ambush laid or walked into, a sharper general.
/// </summary>
public sealed record WarSpirit(int March, int Leader, int Faith, int Relic, int Home, int Nerve = 0, int Grudge = 0, int Wiles = 0)
{
    public int Pledge { get; init; }

    /// <summary>The whole shift, held between <see cref="CampaignWorld.MinSpirit"/> and <see cref="CampaignWorld.MaxSpirit"/>.</summary>
    public int Total => Math.Min(CampaignWorld.MaxSpirit, Pledge +
        Math.Clamp(March + Leader + Faith + Relic + Home + Nerve + Grudge + Wiles, CampaignWorld.MinSpirit, CampaignWorld.MaxSpirit));
}
