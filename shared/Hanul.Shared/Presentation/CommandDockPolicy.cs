namespace Hanul.Shared.Presentation;

/// <summary>Use the same live availability rule for displaying and invoking a dock command.</summary>
public static class CommandDockPolicy
{
    public static bool IsAvailable(string? id, Func<string, bool>? applies) =>
        id is null || applies is null || applies(id);

    public static bool TryInvoke(string? id, Func<string, bool>? applies, Action invoke)
    {
        if (!IsAvailable(id, applies))
        {
            return false;
        }

        invoke();
        return true;
    }
}
