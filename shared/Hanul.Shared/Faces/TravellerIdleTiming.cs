namespace Hanul.Shared.Faces;

/// <summary>Presentation-only timing for the four quiet traveller poses.</summary>
public static class TravellerIdleTiming
{
    public static int Frame(double seconds, int personId, bool still)
    {
        if (still || !double.IsFinite(seconds) || seconds < 0 || personId < 0)
        {
            return 0;
        }

        // Reduce elapsed time before adding the per-person offset, so a long-running
        // session cannot round different travellers to the same animation phase.
        double offset = (personId % 31) * 0.29;
        double blink = (seconds % 10.6 + offset) % 10.6;
        double breath = (seconds % 3.3 + offset) % 3.3;
        bool closed = blink is (>= 3.12 and < 3.23) or (>= 8.35 and < 8.46);
        bool breathing = breath is >= 1.25 and < 2.1;
        return (breathing ? 2 : 0) + (closed ? 1 : 0);
    }
}
