using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>The exact planned lesson offered by Next Up, unless a ready appointment supersedes it.</summary>
public readonly record struct NextUpTrainingVisit(SavedTrainingVisit Visit, int Lesson)
{
    public static NextUpTrainingVisit? Available(SavedTrainingVisit? visit, int localLesson, int? readyLesson) =>
        visit is { } plan && localLesson >= 0 && readyLesson != localLesson
            ? new NextUpTrainingVisit(plan, localLesson) : null;

    public string Identity =>
        $"training-visit:{Visit.Hero}:{Visit.Region}:{Visit.Activity}:{(Visit.Technique is null ? "none" : $"technique:{Visit.Technique}")}";
}
