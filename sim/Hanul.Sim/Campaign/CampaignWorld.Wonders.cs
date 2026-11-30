using Hanul.Sim.Core;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Wonders on campaign: a court can take its culture's sorcery circle and its beasts into a field army. A circle answers
/// the ruler's piety, the beasts the fame of the general who would lead them; both cost silver, draw a heavier wage than
/// common soldiers and are never made up from the region's recruits, only hired again.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Men in a sorcery circle that joins an army.</summary>
    public const int CircleMen = 10;

    /// <summary>Beasts in a pack that joins an army.</summary>
    public const int BeastCount = 3;

    /// <summary>Piety the ruler spends to call a circle to the colours.</summary>
    public const int CirclePiety = 40;

    /// <summary>Fame the general needs before beast-tamers will follow them (it is not spent).</summary>
    public const int BeastFame = 30;

    /// <summary>Price divisor: a wonder costs its units' cost over this.</summary>
    public const int WonderPriceDivisor = 3;

    /// <summary>A day's wage of a wonder is its units' upkeep over this, on top of the common wage.</summary>
    public const int WonderWageDivisor = 4;

    private HashSet<ContentId>? _wonderUnits;

    /// <summary>Whether the unit is a sorcery circle or a monster: hired, never made up from recruits.</summary>
    public bool IsWonder(ContentId unit)
    {
        if (_wonderUnits is null)
        {
            _wonderUnits = new HashSet<ContentId>();
            foreach (UnitType type in _content.Units)
            {
                if (type.Role is UnitRole.Support or UnitRole.Unique)
                {
                    _wonderUnits.Add(type.Id);
                }
            }
        }

        return _wonderUnits.Contains(unit);
    }

    /// <summary>The culture's circle (or with <paramref name="beasts"/> its monster), or null when it has none.</summary>
    public UnitType? WonderUnitOf(int faction, bool beasts)
    {
        if (!ValidFaction(faction))
        {
            return null;
        }

        IReadOnlyList<UnitType> units = _content.UnitsOf(_factions[faction].Culture);
        UnitRole role = beasts ? UnitRole.Unique : UnitRole.Support;
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i].Role == role)
            {
                return units[i];
            }
        }

        return null;
    }

    /// <summary>Men or beasts the army is short of a full circle or pack: all of it when it has none.</summary>
    public int WondersWanting(Army army, bool beasts)
    {
        ArgumentNullException.ThrowIfNull(army);
        UnitType? unit = WonderUnitOf(army.Faction, beasts);
        if (unit is null)
        {
            return 0;
        }

        int full = beasts ? BeastCount : CircleMen;
        for (int s = 0; s < army.Squads.Count; s++)
        {
            if (army.Squads[s].Unit == unit.Id)
            {
                return Math.Max(0, full - army.Squads[s].Count);
            }
        }

        return full;
    }

    /// <summary>Silver to bring the army's circle or pack up to strength.</summary>
    public int WonderPrice(Army army, bool beasts)
    {
        ArgumentNullException.ThrowIfNull(army);
        UnitType? unit = WonderUnitOf(army.Faction, beasts);
        return unit is null ? 0 : WondersWanting(army, beasts) * unit.Stats.Cost / WonderPriceDivisor;
    }

    /// <summary>Why the army cannot take on its circle or beasts now, or null when it can.</summary>
    public WonderObstacle? WonderObstacleOf(Army army, bool beasts)
    {
        ArgumentNullException.ThrowIfNull(army);
        int f = army.Faction;
        if (!army.IsAlive || army.Militia || army.Free || !ValidFaction(f) || WonderUnitOf(f, beasts) is null)
        {
            return WonderObstacle.NoWonder;
        }

        if (army.State == ArmyState.InBattle || army.Node < 0 || army.State == ArmyState.Marching || _regions[army.Node].Owner != f)
        {
            return WonderObstacle.NotAtHome;
        }

        if (WondersWanting(army, beasts) <= 0)
        {
            return WonderObstacle.AlreadyFull;
        }

        if (_factions[f].Silver < WonderPrice(army, beasts))
        {
            return WonderObstacle.Silver;
        }

        if (beasts)
        {
            Character? general = CharacterById(army.General);
            if (general is null || !general.IsAlive || general.Fame < BeastFame)
            {
                return WonderObstacle.Fame;
            }
        }
        else if (RulerOf(f) is not { } ruler || PietyOf(ruler) < CirclePiety)
        {
            return WonderObstacle.Piety;
        }

        return null;
    }

    private void HireWonders(HireWondersCommand command)
    {
        Army? army = ArmyById(command.ArmyId);
        if (army is null || army.Faction != command.PlayerId || WonderObstacleOf(army, command.Beasts) is not null)
        {
            return;
        }

        int f = army.Faction;
        UnitType unit = WonderUnitOf(f, command.Beasts)!;
        int price = WonderPrice(army, command.Beasts);
        int wanting = WondersWanting(army, command.Beasts);
        _factions[f].Silver -= price;
        if (!command.Beasts)
        {
            AddPiety(RulerOf(f), -CirclePiety);
        }

        bool joined = false;
        for (int s = 0; s < army.Squads.Count; s++)
        {
            ArmySquad squad = army.Squads[s];
            if (squad.Unit == unit.Id)
            {
                army.Squads[s] = squad with { Count = squad.Count + wanting, Full = squad.Count + wanting };
                joined = true;
                break;
            }
        }

        if (!joined)
        {
            army.Squads.Add(new ArmySquad(unit.Id, wanting));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WondersHired, army.Node, army.Id, -1, f, army.General, Value: command.Beasts ? 1 : 0, Amount: price));
    }

    /// <summary>The extra daily wage of the court's circles and beasts.</summary>
    public int WonderWagesOf(int faction)
    {
        int wage = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (!army.IsAlive || army.Militia || army.Free || army.Faction != faction)
            {
                continue;
            }

            for (int s = 0; s < army.Squads.Count; s++)
            {
                ArmySquad squad = army.Squads[s];
                if (!squad.Mercenary && IsWonder(squad.Unit))
                {
                    wage += squad.Count * _content.GetUnit(squad.Unit).Stats.Upkeep;
                }
            }
        }

        return wage / WonderWageDivisor;
    }
}

/// <summary>Why an army cannot take on its culture's circle or beasts.</summary>
public enum WonderObstacle
{
    /// <summary>The army cannot have them (a militia, a free band, a culture with none).</summary>
    NoWonder,

    /// <summary>The army must stand still in a region its court holds.</summary>
    NotAtHome,

    /// <summary>The army already has them at full strength.</summary>
    AlreadyFull,

    /// <summary>The treasury cannot pay.</summary>
    Silver,

    /// <summary>The ruler's piety is too low to call a circle.</summary>
    Piety,

    /// <summary>The general is not famous enough for beast-tamers to follow.</summary>
    Fame,
}

/// <summary>Bring the army's sorcery circle (or with <see cref="Beasts"/> its monsters) up to strength.</summary>
public sealed record HireWondersCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public bool Beasts { get; init; }
}
