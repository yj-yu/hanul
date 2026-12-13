using Hanul.Sim.Campaign;

namespace Hanul.Shared.Presentation;

/// <summary>The exact family visit action shown in Next Up, including the pending sibling lesson.</summary>
public readonly record struct NextUpFamilyVisit(int Hero, int Person, int Here, int PlannedRegion, int Town,
    ChildhoodEpisode? ReunionLesson, bool CanSpeak, bool CanSeekCounsel)
{
    public bool Present => Here >= 0 && Town == Here;
    public bool OpensActionMenu => ReunionLesson is null && Present && CanSpeak;
    public bool ClearsVisit => ReunionLesson is null && Present;

    public string Identity => $"family-visit:{Hero}:{Person}:{Here}:{PlannedRegion}:{Town}:{CanSpeak}:{CanSeekCounsel}:"
        + (ReunionLesson is { } lesson
            ? $"{lesson.Child}:{lesson.Witness}:{lesson.Region}:{lesson.Day}:{lesson.Stage}:{(int)lesson.Example}:"
                + $"{(int)lesson.Response}:{lesson.Teacher}:{(int)lesson.Reunion}"
            : "none");
}
