using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    internal sealed record FieldCommand(int Id, string Officer, Texture2D? Face, string Where, string Status,
        int Troops, int Maximum, int Rations, int Morale, int Fatigue, bool Moving, bool Delegated);

    internal sealed record MarchOrder(FieldCommand Army, MarchBriefing Plan, string Destination, string Path,
        string Duration, string At, string? Enemy, string? Shortfall, string Holder, bool Reverse);

    private FieldCommand? _phoneForce;
    private int _phoneForceTick = -1;
    internal MarchOrder? PhoneOrder { get; private set; }
    internal string PhoneHint { get; private set; } = "";
    internal int PhoneSelected => _selectedArmy;

    // Names and the painted portrait are resolved on a world step, never for each render frame.
    internal FieldCommand? PhoneSelectedForce()
    {
        if (_run == null || _selectedArmy < 0 || PhoneHero) return null;
        if (_phoneForceTick == World.Tick && _phoneForce?.Id == _selectedArmy) return _phoneForce;
        _phoneForceTick = World.Tick;
        return _phoneForce = World.ArmyById(_selectedArmy) is { } army && _run.Commands(army) ? FieldCard(army) : null;
    }

    private FieldCommand FieldCard(Army army)
    {
        var run = _run!;
        var officer = World.CharacterById(army.General);
        string location = army.Node >= 0 ? run.RegionName(army.Node)
            : $"{run.RegionName(army.EdgeFrom)} → {run.RegionName(army.EdgeTo)}";
        string status = army.Delegated ? Loc.T("위임") : StateName(army.State);
        if (army.Node >= 0 && World.Regions[army.Node].CapturingFaction == army.Faction) status = Loc.T("점령 중");
        return new(army.Id, officer?.Shown() ?? run.ArmyLabel(army.Id),
            PortraitArt.ForCharacter(World, officer, run.HeroId, 64) ?? PortraitArt.General(army.Culture, 64),
            location, status, army.Strength, army.FullStrength, army.Food.FloorToInt(),
            army.Morale.FloorToInt(), army.Fatigue.FloorToInt(), army.State == ArmyState.Marching, army.Delegated);
    }

    internal FieldCommand[] PhoneForces() =>
        _run == null ? [] : World.Armies.Where(_run.Commands).Select(FieldCard).ToArray();

    internal void PhoneSelectForce(int id)
    {
        if (_run is null || World.ArmyById(id) is not { } army || !_run.Commands(army)) return;
        CancelMarchTarget();
        CancelMarchWaypoint();
        _followedArmy = -1;
        _selectedArmy = id;
        PhoneCentre();
    }

    internal sealed record NearbyTown(int Region, string Town, string Side, string Duration,
        bool Hostile, bool Short, int Troops);

    internal NearbyTown[] PhoneRoads()
    {
        if (_run == null || PhoneHero || _run.Explorer != null || !PhoneCan("map.march_target")
            || World.ArmyById(_selectedArmy) is not { } army || !_run.Commands(army)) return [];
        int origin = army.Node >= 0 ? army.Node : army.EdgeTo;
        if ((uint)origin >= World.RegionCount) return [];

        return World.TravelLinksOf(origin)
            .Where(id => !World.IsSea(id) && MapKnowsRegion(id))
            .Select(id => World.PlanMarch(army, id, directReturn: true)).OfType<MarchBriefing>()
            .OrderByDescending(plan => plan.Hostile).ThenBy(plan => plan.Arrival)
            .Select(plan =>
            {
                int holder = World.Regions[plan.Region].Owner;
                return new NearbyTown(plan.Region, _run.RegionName(plan.Region),
                    holder < 0 ? Loc.T("중립") : _run.FactionName(holder),
                    TimeText.JourneyDuration(plan.Arrival - World.Tick), plan.Hostile || plan.Defenders > 0,
                    plan.Shortfall.HasValue, plan.Defenders + plan.Levy);
            }).ToArray();
    }

    internal bool PhonePlanFor(int region)
    {
        if (!PhoneCan("map.march_target")) return false;
        if (!PhoneMarch) PhoneCommand("map.march_target");
        bool ready = PhoneMarch && PickMarchTarget(region);
        CancelMarchTarget();
        return ready;
    }

    // The desktop and the phone confirm through OrderMapMarch. The phone has no pointer
    // hover, so tapping a destination first opens a frozen, cancellable forecast.
    private bool PickMarchTarget(int target)
    {
        if (!TouchDeck.Portrait || PhoneHero) return OrderMapMarch(_pickingMarchArmy, target);
        PhoneHint = Loc.T("닿을 수 있는 고을을 고르세요");
        if (_run == null || _run.Explorer != null || World.ArmyById(_pickingMarchArmy) is not { } army
            || !CanPreviewArmy(army) || (uint)target >= (uint)World.RegionCount || !MapKnowsRegion(target))
            return false;
        if (target == army.Node)
        {
            PhoneHint = Loc.T("이미 이 고을에 있어요");
            return false;
        }
        if (World.PlanMarch(army, target, directReturn: true) is not { } plan) return false;
        _run.Time.Pause();
        int holder = World.Regions[target].Owner;
        string path = string.Join(" → ", plan.Path.Prepend(army.Node >= 0 ? army.Node : army.EdgeFrom)
            .Distinct().Select(_run.RegionName));
        bool reverse = army.Node < 0 && plan.Path.Length == 1 && plan.Path[0] == army.EdgeFrom && World.CanTurnMarchBack(army);
        PhoneOrder = new(FieldCard(army), plan, _run.RegionName(target), reverse ? Loc.T("지나온 길로 회군") : path,
            TimeText.JourneyDuration(plan.Arrival - World.Tick), _run.Clock(plan.Arrival),
            plan.FirstEnemy >= 0 ? _run.RegionName(plan.FirstEnemy) : null,
            plan.Shortfall is int shortage ? _run.Clock(shortage) : null,
            holder >= 0 ? _run.FactionName(holder) : Loc.T("중립"), reverse);
        PhoneHint = "";
        return true;
    }

    internal void PhoneRejectOrder(bool pickAgain)
    {
        if (PhoneOrder is not { } order) return;
        PhoneOrder = null;
        if (pickAgain && order.Army.Id == _selectedArmy && PhoneCan("map.march_target")) _pickingMarchArmy = order.Army.Id;
    }

    internal bool PhoneCommitOrder(bool start)
    {
        if (PhoneOrder is not { } order || _run == null || !OrderMapMarch(order.Army.Id, order.Plan.Region)) return false;
        PhoneOrder = null;
        CancelMarchTarget();
        if (start)
        {
            _followedArmy = order.Army.Id;
            _run.Time.Resume();
        }
        return true;
    }
}
