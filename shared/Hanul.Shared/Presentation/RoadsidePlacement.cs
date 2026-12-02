namespace Hanul.Shared.Presentation;

/// <summary>Presentation-only selection: prefer the intended placement but never relax safety.</summary>
public static class RoadsidePlacement
{
    public static bool TryChoose<T>(IEnumerable<T> candidates, Func<T, bool> safe, Func<T, bool> preferred, out T spot)
        where T : struct
    {
        spot = default;
        bool found = false;
        foreach (T candidate in candidates)
        {
            if (!safe(candidate))
            {
                continue;
            }

            if (preferred(candidate))
            {
                spot = candidate;
                return true;
            }

            if (!found)
            {
                spot = candidate;
                found = true;
            }
        }

        return found;
    }
}
