using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Presentation;

/// <summary>The road-school row the player saw, shared by mouse and keyboard activation.</summary>
public readonly record struct DojoRoadSelection(int Hero, Ability Ability, DojoJourney Journey)
{
    public bool MatchesContext(int hero, Ability ability) => Hero == hero && Ability == ability;

    /// <summary>Accept an updated ETA, but not a different region or school.</summary>
    public bool IsOffered(IReadOnlyList<DojoJourney> offers)
    {
        foreach (DojoJourney offer in offers)
        {
            if (offer.Region == Journey.Region && offer.Dojo == Journey.Dojo)
            {
                return true;
            }
        }

        return false;
    }
}
