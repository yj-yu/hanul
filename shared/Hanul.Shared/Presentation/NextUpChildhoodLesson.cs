using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>Exact episode and action displayed by a childhood lesson recommendation.</summary>
public readonly record struct NextUpChildhoodLesson(int Parent, int Origin, ChildhoodEpisode Episode, int Town)
{
    public bool TeachNow => Town < 0;

    public static NextUpChildhoodLesson? Resolve(int parent, int origin, ChildhoodEpisode episode,
        string? obstacle, int travelTown, bool reroute)
    {
        if (episode.Response != ChildhoodResponse.Unresolved)
            return null;
        if (obstacle is null)
            return new NextUpChildhoodLesson(parent, origin, episode, -1);
        if (obstacle == "family_apart" && travelTown >= 0 && !reroute)
            return new NextUpChildhoodLesson(parent, origin, episode, travelTown);
        return null;
    }

    public string Identity => $"childhood:{Parent}:{Origin}:{Town}:{Episode.Child}:{Episode.Witness}:"
        + $"{Episode.Region}:{Episode.Day}:{Episode.Stage}:{(int)Episode.Example}:"
        + $"{(int)Episode.Response}:{Episode.Teacher}:{(int)Episode.Reunion}";
}
