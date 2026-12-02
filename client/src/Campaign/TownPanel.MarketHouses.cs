using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownPanel
{
    private readonly List<int> _marketHouseIds = new(CampaignWorld.HousesPerTown + 1);
    private readonly List<Button> _marketHouseRows = new(CampaignWorld.HousesPerTown + 1);
    private (CampaignWorld World, int Hero, int Region, int Tick)? _marketHouseRead;
    private Button? _openMarketLedger;
    private Panel? _marketLedger;
    private Label? _marketLedgerName;
    private Label? _marketLedgerThen;
    private Label? _marketLedgerNow;
    private Button? _recordMarketLedger;
    private int _marketHouseId = -1;

    internal void OpenMarketNews(CampaignRun run)
    {
        VenueFilter = "market";
        Open(run, (int)Page.News);
    }

    private void BuildMarketLedgers()
    {
        _openMarketLedger = HotkeyButtons.Make(Loc.T("상단 장부"), keyCaption: "L");
        _openMarketLedger.Position = new Vector2(370, PanelHeight - 27);
        _openMarketLedger.Size = new Vector2(130, 16);
        _openMarketLedger.Hide();
        _openMarketLedger.Pressed += OpenMarketLedger;
        AddChild(_openMarketLedger);

        _marketLedger = Widgets.Panel("panel_title", new Vector2(11, 32), new Vector2(590, 255));
        _marketLedger.MouseFilter = MouseFilterEnum.Stop;
        _marketLedger.Hide();
        AddChild(_marketLedger);

        _marketLedger.AddChild(Widgets.Text(Loc.T("상단 장부"), TextStyle.Heading, new Vector2(14, 11), new Vector2(225, 17), UiPalette.GoldHi));
        for (int i = 0; i <= CampaignWorld.HousesPerTown; i++)
        {
            int row = i;
            var button = Widgets.Button(string.Empty, new Vector2(14, 40 + i * 35), new Vector2(214, 28), small: true);
            button.ToggleMode = true;
            button.ClipText = true;
            button.Pressed += () => PickMarketLedger(row);
            _marketHouseRows.Add(button);
            _marketLedger.AddChild(button);
        }

        _marketLedgerName = LedgerLabel(TextStyle.Heading, 40, 22);
        _marketLedgerThen = LedgerLabel(TextStyle.Small, 75, 61);
        _marketLedgerNow = LedgerLabel(TextStyle.Small, 141, 62);
        _recordMarketLedger = Widgets.Button(Loc.T("이 상단을 기록"), new Vector2(249, 217), new Vector2(151, 23), primary: true, small: true);
        _recordMarketLedger.Pressed += RecordMarketLedger;
        _marketLedger.AddChild(_recordMarketLedger);

        var close = Widgets.Button(Loc.T("닫기"), new Vector2(459, 217), new Vector2(113, 23), small: true);
        close.Pressed += _marketLedger.Hide;
        _marketLedger.AddChild(close);

        Label LedgerLabel(TextStyle style, float y, float height)
        {
            var label = Widgets.Text(string.Empty, style, new Vector2(249, y), new Vector2(320, height));
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _marketLedger.AddChild(label);
            return label;
        }
    }

    private void OpenMarketLedger()
    {
        if (_openMarketLedger is not { Visible: true } || _marketLedger is null || _marketHouseIds.Count == 0)
        {
            return;
        }

        _marketLedger.Show();
        if (_run!.Hero is { } hero)
        {
            MarketHouseLedger? watch = _run.World.MarketHouseWatchOf(hero.Id);
            _marketHouseId = watch is { } found && _marketHouseIds.Contains(found.House) ? found.House : _marketHouseIds[0];
            FillMarketLedger(_run.World, hero);
        }
    }

    private void RefreshMarketLedgers(CampaignWorld world, Character hero)
    {
        if (_page != Page.News)
        {
            _openMarketLedger!.Hide();
            _marketLedger!.Hide();
            return;
        }

        int here = hero.Region;
        if (!world.CanReadMarketHouseLedger(hero, here))
        {
            _marketHouseRead = null;
            _openMarketLedger!.Hide();
            _marketLedger!.Hide();
            return;
        }

        if (_marketHouseRead == (world, hero.Id, here, world.Tick))
        {
            _openMarketLedger!.Visible = _marketHouseIds.Count > 0;
            return;
        }

        _marketHouseRead = (world, hero.Id, here, world.Tick);
        _marketHouseIds.Clear();
        foreach (MerchantHouse house in world.HousesAt(here))
        {
            int row = _marketHouseIds.Count;
            if (row >= CampaignWorld.HousesPerTown)
            {
                break;
            }

            _marketHouseIds.Add(house.Id);
            _marketHouseRows[row].Text = Loc.F("{0} · 창립 {1}", Loc.Name(house.Family), _run!.DayText(house.FoundedDay));
        }

        if (world.MarketHouseWatchOf(hero.Id) is { } watch && watch.Region == here && world.MerchantHouseById(watch.House) is null)
        {
            int row = _marketHouseIds.Count;
            _marketHouseIds.Add(watch.House);
            _marketHouseRows[row].Text = Loc.F("{0} · 폐업", Loc.Name(watch.Family));
        }

        _openMarketLedger!.Visible = _marketHouseIds.Count > 0;
        if (!_openMarketLedger.Visible)
        {
            _marketLedger!.Hide();
        }
        else if (_marketLedger is { Visible: true })
        {
            if (!_marketHouseIds.Contains(_marketHouseId))
            {
                _marketHouseId = _marketHouseIds[0];
            }

            FillMarketLedger(world, hero);
        }
    }

    private void PickMarketLedger(int row)
    {
        if (_marketLedger is not { Visible: true } || (uint)row >= (uint)_marketHouseIds.Count
            || _run?.Hero is not { } hero)
        {
            return;
        }

        _marketHouseId = _marketHouseIds[row];
        FillMarketLedger(_run.World, hero);
    }

    private void FillMarketLedger(CampaignWorld world, Character hero)
    {
        int here = hero.Region;
        MarketHouseLedger? prior = world.MarketHouseWatchOf(hero.Id);
        MarketHouseLedger? recorded = prior is { } watch && watch.Region == here && watch.House == _marketHouseId ? watch : null;
        MarketHouseLedger? now = world.ReadLocalMarketHouseLedger(hero, here, _marketHouseId);
        for (int i = 0; i < _marketHouseRows.Count; i++)
        {
            var row = _marketHouseRows[i];
            row.Visible = i < _marketHouseIds.Count;
            row.SetPressedNoSignal(row.Visible && _marketHouseIds[i] == _marketHouseId);
        }

        _marketLedgerName!.Text = Loc.Name((now ?? recorded)?.Family);
        _marketLedgerThen!.Text = recorded is { } earlier
            ? Loc.F("기록 당시 · {0}", _run!.DayText(earlier.Tick / CampaignWorld.TicksPerDay)) + "\n" + MarketLedgerNumbers(earlier)
            : prior is not null
                ? Loc.T("이 상단을 기록하면 이전 상단 기록을 바꾼다.")
                : Loc.T("이 상단을 기록해 두면 나중에 이 고을에서 비교할 수 있다.");
        _marketLedgerNow!.Text = now is { } current
            ? Loc.F("현재 장부 · {0}", _run!.DayText(world.Day)) + "\n" + MarketLedgerNumbers(current)
            : Loc.T("이 상단은 폐업했다.");
        _recordMarketLedger!.Visible = recorded is null && now is not null;
    }

    private static string MarketLedgerNumbers(MarketHouseLedger ledger) =>
        Loc.F("수레 {0}대 · 자본 {1:N0}푼\n누적 교역수입 {2:N0}푼", ledger.Carts, ledger.Capital, ledger.TradeIncome);

    private void RecordMarketLedger()
    {
        if (_marketLedger is not { Visible: true } || _recordMarketLedger is not { Visible: true }
            || _run?.Hero is not { } hero || _run.World.ReadLocalMarketHouseLedger(hero, hero.Region, _marketHouseId) is not { } current)
        {
            return;
        }

        Act(() => _run.RecordMarketHouse(current.Region, current.House));
        Refresh();
    }

    private bool HandleMarketLedgerKey(InputEventKey key)
    {
        if (key.Keycode == Key.L && _openMarketLedger is { Visible: true })
        {
            if (_marketLedger is { Visible: true }) _marketLedger.Hide();
            else OpenMarketLedger();
            return true;
        }

        if (_marketLedger is not { Visible: true })
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Escape or Key.Backspace:
                _marketLedger.Hide();
                return true;
            case Key.Up or Key.Down:
                int row = _marketHouseIds.IndexOf(_marketHouseId);
                PickMarketLedger(Math.Clamp(row + (key.Keycode == Key.Up ? -1 : 1), 0, _marketHouseIds.Count - 1));
                return true;
            case Key.Enter or Key.KpEnter or Key.E:
                RecordMarketLedger();
                return true;
            default:
                return false;
        }
    }
}
