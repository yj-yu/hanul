namespace Hanul.Shared.Presentation;

/// <summary>Keep two harbour actions visible and reserve navigation rows only when destinations overflow.</summary>
public readonly record struct HarbourRoutePage(int Index, int PageCount, int Start, int Length)
{
    public static HarbourRoutePage For(int routeCount, int requestedPage, int maxChoices)
    {
        // Two permanent actions. First and last pages need only one navigation row.
        int singlePageCapacity = maxChoices - 2;
        if (routeCount <= singlePageCapacity)
        {
            return new HarbourRoutePage(0, 1, 0, routeCount);
        }

        int middleCapacity = maxChoices - 4;
        // Across multiple pages, the two edge pages fit one additional route each.
        int pageCount = Math.Max(2, 1 + (routeCount - 3) / middleCapacity);
        int index = Math.Clamp(requestedPage, 0, pageCount - 1);
        int start = index == 0 ? 0 : index * middleCapacity + 1;
        int capacity = middleCapacity + (index == 0 || index == pageCount - 1 ? 1 : 0);
        return new HarbourRoutePage(index, pageCount, start, Math.Min(capacity, routeCount - start));
    }
}
