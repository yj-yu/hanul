using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class ManorView
{
    private ConfirmationDialog? _consignmentDialog;

    private void OpenConsignment(Manor manor, int ware)
    {
        if (_run is not { } run || _consignmentDialog is not null)
        {
            return;
        }
        CampaignWorld world = run.World;
        IReadOnlyList<ManorConsignmentQuote> routes = world.ConsignmentQuotes(manor, ware, 5);
        if (routes.Count == 0)
        {
            Notice(Loc.T("이웃 장터로 이어지는 육로가 없다"), bad: true);
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = Loc.F("{0} 위탁 판매", world.WareList[ware].Names.Local()),
            OkButtonText = Loc.T("발송"),
            CancelButtonText = Loc.T("닫기"),
            DialogHideOnOk = false,
            Transient = true,
            Exclusive = true,
        };
        _consignmentDialog = dialog;
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 7);
        var destination = new OptionButton();
        int preferred = 0;
        long bestMargin = long.MinValue;
        for (int i = 0; i < routes.Count; i++)
        {
            ManorConsignmentQuote route = routes[i];
            string name = run.RegionName(route.Destination);
            destination.AddItem(route.Open ? name : Loc.F("{0} · 길 닫힘", name));
            long margin = (long)route.UnitPrice * 5 - route.Fee;
            if (route.Open && route.Capacity >= 5 && margin > bestMargin)
            {
                preferred = i;
                bestMargin = margin;
            }
        }
        destination.Select(preferred);

        var quantity = new OptionButton();
        quantity.AddItem(Loc.F("{0}개", 5), 5);
        quantity.AddItem(Loc.F("{0}개", 10), 10);
        quantity.Select(0);

        int localPrice = world.SellPrice(manor, ware);
        var minimum = new SpinBox { MinValue = 1, MaxValue = Math.Min(int.MaxValue, world.SellPrice(ware) * 2L), Step = 1, Value = localPrice };
        var overview = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, Vector2.Zero, UiPalette.Cream);
        overview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        overview.CustomMinimumSize = new Vector2(308, 67);
        var construction = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, Vector2.Zero, UiPalette.Cream);
        construction.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        construction.CustomMinimumSize = new Vector2(308, 32);
        var reason = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, Vector2.Zero, UiPalette.Gold);
        reason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        reason.CustomMinimumSize = new Vector2(308, 23);

        Row(Loc.T("목적지 장터"), destination);
        Row(Loc.T("보낼 수량"), quantity);
        Row(Loc.T("최저 단가 (은)"), minimum);
        body.AddChild(overview);
        body.AddChild(construction);
        body.AddChild(reason);
        dialog.AddChild(body);
        AddChild(dialog);

        destination.ItemSelected += _ => Refresh();
        quantity.ItemSelected += _ => Refresh();
        minimum.ValueChanged += _ => Refresh();
        dialog.Confirmed += () =>
        {
            if (!Refresh())
            {
                return;
            }
            run.DispatchManorConsignment(manor, ware, routes[destination.Selected].Destination, Quantity(), (int)minimum.Value);
            CloseConsignment();
        };
        dialog.Canceled += CloseConsignment;
        Refresh();
        dialog.PopupCentered(new Vector2I(358, 244));

        int Quantity() => quantity.GetSelectedId();

        void Row(string title, Control control)
        {
            var row = new HBoxContainer();
            Label label = Widgets.Text(title, TextStyle.Small, Vector2.Zero, Vector2.Zero, UiPalette.CreamLo);
            label.CustomMinimumSize = new Vector2(105, 15);
            row.AddChild(label);
            control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(control);
            body.AddChild(row);
        }

        bool Refresh()
        {
            int amount = Quantity();
            int region = routes[destination.Selected].Destination;
            ManorConsignmentQuote quote = world.ConsignmentQuotes(manor, ware, amount).First(item => item.Destination == region);
            int minimumPrice = (int)minimum.Value;
            string? obstacle = !ReferenceEquals(manor, _manor) || !world.MayManage(run.PlayerId, manor)
                ? "authority" : world.ConsignmentObstacle(manor, ware, region, amount, minimumPrice);
            long net = (long)quote.UnitPrice * amount - quote.Fee;
            overview.Text = Loc.F("여기 단가 {0} · 현지 단가 {1} · 예상 수입 {2}\n재고 {3} / 필요 {4} · 운임 {5} · {6}일 · 길 수송 {7}%\n도착 때 최저 단가나 수요를 못 맞추면 반송됩니다. 운임은 돌려받지 못합니다.",
                world.SellPrice(manor, ware), quote.UnitPrice, net, quote.DestinationStock / 1000, quote.DestinationDemand / 1000,
                quote.Fee, quote.ArrivalDay - world.Day, quote.RoadPercent);
            construction.Text = ConsignmentWork(world, region, ware);
            reason.Text = obstacle is not null ? ConsignmentObstacleText(obstacle)
                : quote.UnitPrice < minimumPrice || quote.DestinationDemand - quote.DestinationStock < amount * 1000L
                    ? Loc.T("지금 시세로는 팔리지 않습니다. 도착일 시세와 수요를 다시 확인합니다.") : string.Empty;
            dialog.GetOkButton().Disabled = obstacle is not null;
            return obstacle is null;
        }
    }

    private void CloseConsignment()
    {
        if (_consignmentDialog is { } dialog)
        {
            _consignmentDialog = null;
            dialog.Hide();
            dialog.QueueFree();
        }
    }

    private string ConsignmentSummary(CampaignWorld world, Manor manor)
    {
        if (world.ConsignmentOf(manor) is not { } order)
        {
            return string.Empty;
        }

        string goods = world.WareList[order.Ware].Names.Local();
        string town = _run!.RegionName(order.Destination);
        int days = Math.Max(0, order.DueDay - world.Day);
        return order.Status switch
        {
            ConsignmentStatus.Outbound => Loc.F("\n{0} {1}개 → {2} · {3}일 뒤 도착", goods, order.Quantity, town, days),
            ConsignmentStatus.Returning => Loc.F("\n{0} {1}개 반송 · {2}일 뒤 도착\n{3}", goods, order.Quantity, days, ReturnText(order.Reason)),
            ConsignmentStatus.AwaitingCollection => Loc.F("\n{0} {1}개가 돌아왔다 · 창고에서 수령\n{2}", goods, order.Quantity, ReturnText(order.Reason)),
            ConsignmentStatus.Sold => Loc.F("\n{0}에서 {1} {2}개 판매 · 은 {3}\n운임을 뺀 수입 · 은 {4}",
                town, goods, order.Quantity, (long)order.SoldUnitPrice * order.Quantity, (long)order.SoldUnitPrice * order.Quantity - order.Fee)
                + "\n" + ConsignmentWork(world, order.Destination, order.Ware),
            ConsignmentStatus.Reclaimed => Loc.F("\n{0} {1}개를 창고로 되찾았다", goods, order.Quantity),
            _ => string.Empty,
        };
    }

    private static string ConsignmentObstacleText(string reason) => reason switch
    {
        "authority" => Loc.T("이 장원을 관리할 수 없다"),
        "pending" => Loc.T("먼저 보낸 위탁품이 아직 남아 있다"),
        "route" => Loc.T("그 장터로 이어지는 길이 닫혀 있다"),
        "capacity" => Loc.T("길의 수송량이 이 화물보다 적다"),
        _ => ManorText.Obstacle(reason),
    };

    private static string ReturnText(ConsignmentReturn reason) => reason switch
    {
        ConsignmentReturn.RouteClosed => Loc.T("길이 막혀 돌아왔다"),
        ConsignmentReturn.PriceBelowLimit => Loc.T("현지 단가가 최저 단가보다 낮았다"),
        ConsignmentReturn.BuyerFull => Loc.T("현지 수요가 물량보다 적었다"),
        ConsignmentReturn.ControlChanged => Loc.T("장원의 관리권이 바뀌었다"),
        ConsignmentReturn.PurseFull => Loc.T("장원에서 대금을 받을 수 없었다"),
        _ => string.Empty,
    };
}
