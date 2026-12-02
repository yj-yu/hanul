namespace Hanul.Shared.Presentation;

/// <summary>Prefer a coherent front/rear civilian costume before falling back to individual sheets.</summary>
public static class CivilianCostumePolicy
{
    public static (T? Front, T? Rear) Resolve<T>(string culture, string role, bool female,
        Func<string, string, bool, T?> load, Func<T, T, bool> compatible) where T : class
    {
        string common = role switch
        {
            "smith" => "smith",
            "merchant" or "scholar" or "elder" or "innkeeper" => "merchant",
            "monk" or "pilgrim" => "elder",
            "farmwife" or "lady" or "maid" => "farmwife",
            _ => female ? "farmwife" : "porter",
        };
        string gender = female ? "female" : "male";
        // Keep the existing local role, local common role, local species, shared role priority.
        var candidates = new (string Culture, string Role)[]
        {
            (culture, role), (culture, common), (culture, "commoner"),
            ("hanmoe", role), ("hanmoe", common),
        };
        T? firstFront = null;
        T? firstRear = null;
        foreach (var candidate in candidates.Distinct())
        {
            foreach (string costume in new[] { candidate.Role + "_" + gender, candidate.Role })
            {
                T? front = load(candidate.Culture, costume, false);
                T? rear = load(candidate.Culture, costume, true);
                firstFront ??= front;
                firstRear ??= rear;
                if (front is not null && rear is not null && compatible(front, rear))
                {
                    return (front, rear);
                }
            }
        }
        // Incomplete asset sets still render as before when no matching pair exists.
        return (firstFront, firstRear);
    }
}
