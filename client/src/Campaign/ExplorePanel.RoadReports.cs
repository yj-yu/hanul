using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    public event Action<JournalEntry, bool>? BanditReportRequested;

    internal static Way? ChartedBanditReport(CampaignRun run, JournalEntry entry)
    {
        if (!entry.IsBanditReport || run.Explorer is not { } explorer
            || (uint)entry.Value >= (uint)run.World.Ways.Count)
        {
            return null;
        }

        Way way = run.World.Ways[entry.Value];
        return explorer.Regions[way.A] != RegionKnowledge.Unknown && explorer.Regions[way.B] != RegionKnowledge.Unknown
            ? way : null;
    }

    internal static int BanditReportDestination(CampaignRun run, Way way)
    {
        if (run.Hero is not { IsAlive: true, TravelTo: < 0 } hero || !run.World.MayTravel(hero))
        {
            return -1;
        }

        int here = run.World.LocationOf(hero);
        return way.A == here || way.B == here ? way.Other(here) : -1;
    }

    private void BuildBanditReport(JournalEntry entry, bool superseded, HashSet<int> complaints)
    {
        CampaignRun run = _run!;
        var row = new VBoxContainer();
        _rows!.AddChild(row);
        Way? way = ChartedBanditReport(run, entry);
        string line = entry.Kind == JournalKind.BanditRetreat && way is not null
            ? Loc.F("길을 막은 산적을 피해 돌아왔다, {0}", run.WayName(entry.Value))
            : entry.Kind == JournalKind.BanditEncountered && way is not null
            ? Loc.F("길에서 직접 산적을 만났다, {0}", run.WayName(entry.Value))
            : way is null
            ? Loc.T("산적 소굴 소식을 들었다. 양쪽 고을을 지도에서 확인하면 구간을 볼 수 있다.")
            : Loc.F("산적 소굴 소식, {0}", run.WayName(entry.Value));
        if (superseded)
        {
            line = Loc.F("{0}, 이후 직접 토벌했다", line);
        }
        row.AddChild(Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {line}", superseded ? UiPalette.Muted : UiPalette.Sky, wrap: true));

        if (way is null || superseded)
        {
            return;
        }

        var actions = new HBoxContainer();
        row.AddChild(actions);
        int offeredHero = run.HeroId;
        AddAction(Loc.T("지도에 표시"), compare: false);
        int destination = BanditReportDestination(run, way);
        if (destination >= 0)
        {
            AddAction(Loc.F("{0}까지 경로 비교", run.RegionName(destination)), compare: true, offeredDestination: destination);
        }

        if (entry.Kind is JournalKind.BanditEncountered or JournalKind.BanditRetreat
            && run.Hero is { } hero && run.World.QuoteBanditComplaint(hero, entry.Value) is { } offer
            && offer.EvidenceDay == entry.Day && complaints.Add(entry.Value))
        {
            Button complaint = HotkeyButtons.Make(Loc.T("고을에 산적 제보"), "book");
            complaint.TooltipText = Loc.F("이 고을이 토벌 현상금으로 은 {0}을 겁니다.", offer.Silver);
            complaint.Pressed += () =>
            {
                if (!BookOpen || !ReferenceEquals(_run, run) || run.HeroId != offeredHero)
                    return;

                Notice(run.RequestBanditBounty(offer));
                Rebuild();
            };
            actions.AddChild(complaint);
        }

        void AddAction(string label, bool compare, int offeredDestination = -1)
        {
            Button button = HotkeyButtons.Make(label, "map");
            button.Pressed += () =>
            {
                if (!BookOpen || !ReferenceEquals(_run, run))
                {
                    return;
                }

                if (ChartedBanditReport(run, entry) is { } current
                    && (!compare || RoadReportSelection.CanCompare(offeredHero, run.HeroId,
                        offeredDestination, BanditReportDestination(run, current))))
                {
                    Close();
                    BanditReportRequested?.Invoke(entry, compare);
                }
                else
                {
                    Rebuild();
                }
            };
            actions.AddChild(button);
        }
    }
}
