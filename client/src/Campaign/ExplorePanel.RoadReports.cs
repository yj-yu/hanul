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
        if ((!entry.IsBanditReport && !entry.IsBanditClearance && entry.Kind != JournalKind.BanditReportRetreat) || run.Explorer is not { } explorer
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
        bool cleared = entry.Kind == JournalKind.BanditClearanceHeard;
        string line = cleared
            ? entry.Site >= 0
                ? Loc.F("{0} {1}의 산적 소굴을 토벌했다는 소식을 {2}에서 들었다.", PeopleText.Subject(run.PersonName(entry.Site)),
                    run.WayName(entry.Value), run.RegionName(entry.Region))
                : Loc.F("{0}의 산적 소굴이 사라져 현상금을 거뒀다는 소식을 {1}에서 들었다.",
                    run.WayName(entry.Value), run.RegionName(entry.Region))
            : entry.Kind == JournalKind.BanditReportRetreat
                ? way is null
                    ? Loc.T("산적 소식을 듣고 발길을 돌렸다.")
                    : Loc.F("산적 소식을 듣고 돌아온 길, {0}", run.WayName(entry.Value))
            : entry.Kind == JournalKind.BanditRetreat && way is not null
            ? Loc.F("길을 막은 산적을 피해 돌아왔다, {0}", run.WayName(entry.Value))
            : entry.Kind == JournalKind.BanditEncountered && way is not null
            ? Loc.F("길에서 직접 산적을 만났다, {0}", run.WayName(entry.Value))
            : entry.Kind == JournalKind.BanditWitnessReport && way is not null
            ? Loc.F("{0} {1}에서 산적을 봤다며 조심하라고 했다.",
                PeopleText.Subject(run.PersonName(entry.Site)), run.WayName(entry.Value))
            : entry.Kind == JournalKind.BanditRoadWarningRelayed && way is not null
            ? Loc.F("{0}에서 출발한 길손에게 {1}의 산적 제보를 들었다.", run.RegionName(entry.Region), run.WayName(entry.Value))
            : way is null
            ? Loc.T("산적 소굴 소식을 들었다. 양쪽 고을을 지도에서 확인하면 구간을 볼 수 있다.")
            : Loc.F("산적 소굴 소식, {0}", run.WayName(entry.Value));
        if (superseded && !cleared)
            line = Loc.F("{0}, 이후 소굴이 사라졌다", line);

        Color color = superseded ? UiPalette.Muted : cleared ? UiPalette.Jade : UiPalette.Sky;
        row.AddChild(Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {line}", color, wrap: true));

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
            AddAction(Loc.F(cleared ? "{0}까지 경로 다시 비교" : "{0}까지 경로 비교", run.RegionName(destination)),
                compare: true, offeredDestination: destination);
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

        if (entry.Kind is JournalKind.BanditEncountered or JournalKind.BanditRetreat or JournalKind.BanditWitnessReport
            && run.Hero is { } witness && run.World.QuoteBanditRoadNotice(witness, entry.Value) is { } notice
            && notice.Evidence == entry)
        {
            Button warn = HotkeyButtons.Make(Loc.T("길손에게 산적 소식 알리기"), "book");
            warn.TooltipText = Loc.F("한 시간 들여 알리면 {0}일 동안 이 고을에서 출발하는 길손의 약탈 위험이 줄어든다.",
                CampaignWorld.BanditRoadNoticeDays);
            warn.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            warn.Pressed += () =>
            {
                if (!BookOpen || !ReferenceEquals(_run, run) || run.HeroId != offeredHero)
                    return;
                Notice(run.PostBanditRoadNotice(notice));
                Rebuild();
            };
            row.AddChild(warn);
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
