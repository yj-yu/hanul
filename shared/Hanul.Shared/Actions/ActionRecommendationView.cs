namespace Hanul.Shared.Actions;

/// <summary>Project the advisor's choices onto actions currently offered by the UI, without inventing advice.</summary>
public static class ActionRecommendationView
{
    public static List<ActionOption> Visible(IEnumerable<ActionOption> recommended, IReadOnlyCollection<ActionOption> offered, int limit)
        => recommended.Where(offered.Contains).Take(limit).ToList();
}
