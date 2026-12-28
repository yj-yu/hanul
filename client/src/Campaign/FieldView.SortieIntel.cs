using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private (Army Army, int Tick)? _sortieReportStamp;
    private readonly Dictionary<int, (string? Korean, string? English, int Priority)> _sortieReports = new();

    // The road signs populate the reports before a route is highlighted.
    private int SortiePriority(int destination) =>
        _sortieReportStamp is { } stamp && stamp.Army == _sortieCompany && stamp.Tick == _run?.World.Tick
        && _sortieReports.TryGetValue(destination, out var report) ? report.Priority : 0;

    private string? SortieReport(int destination)
    {
        if (_run is not { } run || GateCompany is not { } own) return null;
        CampaignWorld world = run.World;
        if ((uint)destination >= (uint)world.RegionCount || destination == _region || world.IsSea(destination)
            || run.Explorer?.Regions[_region] == RegionKnowledge.Unknown
            || run.Explorer?.Regions[destination] == RegionKnowledge.Unknown
            || !world.TravelLinksOf(_region).Contains(destination)) return null;

        if (_sortieReportStamp != (own, world.Tick))
        {
            _sortieReports.Clear();
            _sortieReportStamp = (own, world.Tick);
        }
        if (!_sortieReports.TryGetValue(destination, out var report))
        {
            int side = world.SideOf(own);
            int hostile = 0, friendly = 0, neutral = 0;
            foreach (Army other in world.Armies)
            {
                if (!other.IsAlive || other.Id == own.Id || other.AtSea) continue;
                // A flag on another road may be headed for the same gate through the fog.
                // Count only troops already there or on this exact revealed link.
                bool here = other.Node >= 0 ? other.Node == destination
                    : other.EdgeFrom == _region && other.EdgeTo == destination
                    || other.EdgeFrom == destination && other.EdgeTo == _region;
                if (!here) continue;
                if (world.Hostile(own, other)) hostile += other.Strength;
                else if (side >= 0 && world.SideOf(other) == side) friendly += other.Strength;
                else neutral += other.Strength;
            }

            // A sign has room for one group. Presence alone does not guarantee contact.
            report = hostile > 0 ? ($"적군 {hostile}명", $"Enemy {hostile}", 1)
                : friendly > 0 ? ($"아군 {friendly}명", $"Allies {friendly}", 2)
                : neutral > 0 ? ($"중립 {neutral}명", $"Neutral {neutral}", 0)
                : default;
            _sortieReports[destination] = report;
        }
        return Loc.IsEnglish ? report.English : report.Korean;
    }
}
