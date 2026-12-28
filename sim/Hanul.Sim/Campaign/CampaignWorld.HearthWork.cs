using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // The same commoner lives on the street and tills the land. Retirement, promotion,
    // another flight or enlistment remove them from consideration.
    public Commoner? HearthResident(HearthJourney h)
    {
        if (h.Stage != HearthStage.Lit || h.Household < 0 || h.Returned != 1
            || ManorAt(h.Home)?.CommonerById(h.Household) is not { Job: not CommonerJob.Soldier } person
            || person.GivenName != HearthNeighbour(h, false) || person.FamilyName != HearthNeighbour(h, true))
            return null;
        return person;
    }

    // For a week after coming back, a family short on provisions will approach the
    // steward about the first new source of food they can work without imported inputs.
    // A proposal confers no right to a slot. Conditions may change before opening day.
    public ManorBuilding? HearthOpening(HearthJourney h)
    {
        if (HearthResident(h) is not { Job: CommonerJob.Idle, Home: >= 0 }
            || ManorAt(h.Home) is not { Steward: true, Ration: not Ration.None } manor
            || Day - h.Changed / TicksPerDay >= 7
            // Halving rations cannot persuade a hungry family that food is abundant.
            || FoodStoredOf(manor) >= 5 * Math.Max(FoodNeedOf(manor), (manor.People.Count * (int)Ration.Normal + 3) / 4)
            || CharacterById(h.Hero) is not { Faction: >= 0 } leader || _regions[h.Home].Owner != leader.Faction
            || _regions[h.Home].CapturingFaction >= 0 || _armies.Exists(a => a.IsAlive && a.Raiding && a.Node == h.Home))
            return null;

        ManorBuilding? first = null;
        foreach (var b in manor.Buildings)
        {
            if (b.Standing || Day + b.BuildDays - h.Changed / TicksPerDay > 7
                || (first is not null && (b.BuildDays, b.Id).CompareTo((first.BuildDays, first.Id)) >= 0))
                continue;
            var def = _estateDefs[b.Estate];
            if (def.Workers <= WorkersAt(manor, b.Id) || def.Recipe is not { Inputs.Count: 0 } recipe)
                continue;
            foreach (var output in recipe.Outputs)
                if (WareIndexOf(output.Ware) is >= 0 and var ware && _wareDefs[ware].Kind == WareKind.Food)
                {
                    first = b;
                    break;
                }
        }
        return first;
    }

    private void ApplyForHearthWork(Manor manor)
    {
        foreach (var story in _firesides)
        {
            var h = story.Trip;
            if (h.Home == manor.Region && h.Returned == 1 && HearthOpening(h) is { BuildDays: 1 } opening)
            {
                // Raise finishes this very building immediately afterwards. Work then
                // runs exactly once, including the normal seasonal yield and practice.
                SetJob(manor, manor.CommonerById(h.Household)!, CommonerJob.Worker, opening.Id, null);
            }
        }
    }
}
