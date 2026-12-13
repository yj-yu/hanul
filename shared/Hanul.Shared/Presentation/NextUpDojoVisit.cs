using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>The exact local school visit offered by Next Up.</summary>
public readonly record struct NextUpDojoVisit(SavedDojoVisit Visit, int SchoolIndex)
{
    public static bool CanOffer(SavedDojoVisit? visit, int hero, int town, bool localInteraction,
        bool battlePending, bool autoResolving, bool hasCourse) =>
        localInteraction && !battlePending && !autoResolving && !hasCourse
        && town >= 0 && visit is { } plan && plan.Hero == hero && plan.Region == town;

    public static NextUpDojoVisit? Available(SavedDojoVisit? visit, int localSchool) =>
        visit is { } plan && localSchool >= 0 ? new NextUpDojoVisit(plan, localSchool) : null;

    public string Identity =>
        $"dojo:{Visit.Hero}:{Visit.Region}:{Visit.School}:{(Visit.Technique is null ? "none" : $"technique:{Visit.Technique}")}";
}
