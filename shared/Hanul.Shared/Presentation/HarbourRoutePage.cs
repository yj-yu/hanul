namespace Hanul.Shared.Presentation;

/// <summary>Keep two harbour actions visible and reserve navigation rows only when destinations overflow.</summary>
public readonly record struct HarbourRoutePage(int Index, int PageCount, int Start, int Length)
{
    public static HarbourRoutePage For(int routeCount, int requestedPage, int maxChoices)
    {
        // Two permanent actions plus, on multi-page lists, up to two navigation actions.
        int singlePageCapacity = maxChoices - 2;
        int pageSize = routeCount <= singlePageCapacity ? singlePageCapacity : maxChoices - 4;
        int pageCount = routeCount == 0 ? 1 : 1 + (routeCount - 1) / pageSize;
        int index = Math.Clamp(requestedPage, 0, pageCount - 1);
        int start = index * pageSize;
        return new HarbourRoutePage(index, pageCount, start, Math.Min(pageSize, routeCount - start));
    }
}
