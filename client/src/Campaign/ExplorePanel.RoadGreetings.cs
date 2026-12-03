using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    public event Action<int>? JournalMapRequested;
    public event Action<int>? JournalMarketRequested;
    public event Action<int>? JournalStoryRequested;

    private void BuildRoadJournalEntry(Explorer explorer, JournalEntry entry, bool latest)
    {
        CampaignRun run = _run!;
        string text = ExploreText.Journal(run.World, entry, run.RegionName);
        if (text.Length == 0)
        {
            return;
        }

        Label line = Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {text}", UiPalette.Sky, wrap: true);
        if (!latest || (uint)entry.Region >= (uint)explorer.Regions.Length
            || explorer.Regions[entry.Region] == RegionKnowledge.Unknown)
        {
            _rows!.AddChild(line);
            return;
        }

        var row = new VBoxContainer();
        _rows!.AddChild(row);
        row.AddChild(line);
        Button map = HotkeyButtons.Make(Loc.F("지도에서 {0} 찾기", run.RegionName(entry.Region)), "map");
        map.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        map.Pressed += () =>
        {
            Close();
            JournalMapRequested?.Invoke(entry.Region);
        };
        if (entry.Kind != JournalKind.MarketShortageReport || run.World.CityAt(entry.Region) is null)
        {
            row.AddChild(map);
            return;
        }

        var actions = new HBoxContainer();
        row.AddChild(actions);
        actions.AddChild(map);
        Button market = HotkeyButtons.Make(Loc.T("현재 장터 보기"), "coin");
        market.Pressed += () =>
        {
            Close();
            JournalMarketRequested?.Invoke(entry.Region);
        };
        actions.AddChild(market);
    }
}
