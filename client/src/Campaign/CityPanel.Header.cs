using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CityPanel
{
    private const int HeaderInset = 10;
    private const int HeaderFactsY = 22;
    private const int HeaderLineHeight = 13;

    private Label? _headerFacts;
    private Label? _marketFacts;
    private Color _marketFactsTint = UiPalette.Jade;

    private void FitCityHeaderTabs()
    {
        float width = _tabs!.GetCombinedMinimumSize().X;
        _tabs.Position = new Vector2(PanelWidth - 28 - width, 5);
        _title!.Size = new Vector2(Mathf.Max(0, _tabs.Position.X - _title.Position.X - 8), 14);
    }

    private void BuildCityHeaderFacts()
    {
        _title!.MouseFilter = MouseFilterEnum.Pass;
        _headerFacts = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(HeaderInset, HeaderFactsY),
            new Vector2(PanelWidth - 2 * HeaderInset, HeaderLineHeight), UiPalette.CreamLo);
        _headerFacts.ClipText = true;
        _headerFacts.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_headerFacts);

        _marketFacts = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(HeaderInset, HeaderFactsY),
            new Vector2(0, HeaderLineHeight), _marketFactsTint);
        _marketFacts.Name = "MarketSupply";
        _marketFacts.ClipText = true;
        _marketFacts.MouseFilter = MouseFilterEnum.Pass;
        _marketFacts.Hide();
        AddChild(_marketFacts);

        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(HeaderInset, HeaderFactsY),
            new Vector2(0, HeaderLineHeight), UiPalette.Gold, HorizontalAlignment.Right);
        _notice.ClipText = true;
        _notice.MouseFilter = MouseFilterEnum.Pass;
        _notice.Hide();
        AddChild(_notice);
    }

    private void PaintCityHeader(string title, string facts, MarketFoodStatus? market = null)
    {
        if (_title!.Text != title)
        {
            _title.Text = title;
            _title.TooltipText = HeaderTextWidth(_title) > _title.Size.X ? title : string.Empty;
        }

        string supply = market is { Demand: > 0 } status
            ? Loc.F("식량 재고 {0}%, 전쟁으로 막힌 교역로 {1}곳", status.Coverage, status.BlockedRoads)
            : string.Empty;
        Color tint = market is { InCrisis: true } ? UiPalette.Vermilion.Lerp(UiPalette.Cream, 0.32f)
            : market is { HasRoomToFeedReturnees: false } ? UiPalette.Gold
            : UiPalette.Jade;
        if (_marketFactsTint != tint)
        {
            _marketFactsTint = tint;
            _marketFacts!.AddThemeColorOverride("font_color", tint);
        }
        if (_headerFacts!.Text != facts || _marketFacts!.Text != supply)
        {
            _headerFacts.Text = facts;
            _marketFacts!.Text = supply;
            FitCityHeaderFacts();
        }
    }

    private void SetCityNotice(string text)
    {
        if (_notice!.Text != text)
        {
            _notice.Text = text;
            FitCityHeaderFacts();
        }
    }

    private void FitCityHeaderFacts()
    {
        const int width = PanelWidth - 2 * HeaderInset;
        const int gap = 8;
        float facts = HeaderTextWidth(_headerFacts!);
        float notice = HeaderTextWidth(_notice!);
        bool hasNotice = _notice!.Text.Length > 0;
        bool hasMarket = _marketFacts!.Text.Length > 0;
        float market = hasMarket ? HeaderTextWidth(_marketFacts) : 0f;
        float marketWidth = Mathf.Min(234, market);
        float reservedMarket = hasMarket ? marketWidth + gap : 0f;
        float reservedNotice = hasNotice ? Mathf.Min(100, notice) + gap : 0f;
        float factsWidth = Mathf.Min(facts, width - reservedMarket - reservedNotice);
        _headerFacts!.Size = new Vector2(factsWidth, HeaderLineHeight);
        _headerFacts.TooltipText = facts > factsWidth ? _headerFacts.Text : string.Empty;

        _marketFacts.Visible = hasMarket;
        _marketFacts.Position = new Vector2(HeaderInset + factsWidth + gap, HeaderFactsY);
        _marketFacts.Size = new Vector2(marketWidth, HeaderLineHeight);
        _marketFacts.TooltipText = market > marketWidth ? _marketFacts.Text : string.Empty;

        float noticeStart = HeaderInset + factsWidth + reservedMarket + gap;
        _notice.Visible = hasNotice;
        _notice.Position = new Vector2(noticeStart, HeaderFactsY);
        _notice.Size = new Vector2(Mathf.Max(0, PanelWidth - HeaderInset - noticeStart), HeaderLineHeight);
        _notice.TooltipText = notice > _notice.Size.X ? _notice.Text : string.Empty;
    }

    private static float HeaderTextWidth(Label label) =>
        Mathf.Ceil(label.GetThemeFont("font").GetStringSize(label.Text, HorizontalAlignment.Left, -1,
            label.GetThemeFontSize("font_size")).X) + 1;
}
