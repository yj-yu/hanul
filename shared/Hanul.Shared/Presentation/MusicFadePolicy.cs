namespace Hanul.Shared.Presentation;

/// <summary>Music should only become quieter during a scene transition, even at muted settings.</summary>
public static class MusicFadePolicy
{
    public static float TargetDb(float currentDb) => Math.Min(currentDb, -80f);
}
