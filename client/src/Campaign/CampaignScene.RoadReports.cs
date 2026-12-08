using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private const float BanditReportSeconds = 2.4f;
    private (CampaignRun Run, JournalEntry Entry, ulong Started)? _banditReport;

    private void ShowBanditReport(JournalEntry entry, bool compare)
    {
        if (_run is not { Explorer: { } explorer } run || !explorer.Journal.Contains(entry)
            || ExplorePanel.ChartedBanditReport(run, entry) is not { } way)
        {
            return;
        }

        int destination = ExplorePanel.BanditReportDestination(run, way);
        OpenRoadMap(destination >= 0 ? way.Other(destination) : way.A);
        _pingRegion = -1;
        FrameRoadRegions(way.A, new[] { way.B });
        _banditReport = (run, entry, Time.GetTicksMsec());

        if (!compare || destination < 0)
            return;

        if (run.Hero is { } hero && World.RecentBanditRetreat(hero) == entry
            && _peoplePanel?.OpenPinnedRoadAfterRetreat(run, hero, destination) == true)
            return;

        if (_peoplePanel?.OpenRoadDestination(run, destination) != true)
        {
            run.Note(Loc.T("지도에 알려진 길로 목적지에 닿을 수 없다"));
        }
    }

    private void DrawBanditReport(CanvasItem canvas)
    {
        if (_banditReport is not { } report)
        {
            return;
        }

        float age = (Time.GetTicksMsec() - report.Started) / (1000f * BanditReportSeconds);
        if (!ReferenceEquals(_run, report.Run) || age >= 1f
            || ExplorePanel.ChartedBanditReport(report.Run, report.Entry) is not { } way)
        {
            _banditReport = null;
            return;
        }

        Color color = new(report.Entry.IsBanditClearance ? UiPalette.Jade : UiPalette.GoldHi, 0.9f * (1f - age));
        DrawMapRouteLeg(canvas, way.A, way.B, color, 2.5f, 0f, preview: true);
        Vector2 centre = Screen(MapTravelPoint(way.A, way.B, 0.5f));
        canvas.DrawArc(centre, 6f + (12f * age), 0f, Mathf.Tau, 24, color, 1.4f, antialiased: true);
    }
}
