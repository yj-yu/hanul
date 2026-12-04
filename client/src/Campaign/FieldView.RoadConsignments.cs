using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private StyleBoxFlat? _consignmentTagSurface;

    private readonly record struct ConsignmentCart(int Manor, ManorConsignment Order, Vector2 Feet, RoadPose Pose);

    private ConsignmentCart? ConsignmentCartOnWay(CampaignWorld world, int source, int destination)
    {
        if (_run is not { } run || _way < 0 || _waySea || world.ManorAt(source) is not { } manor
            || world.ConsignmentOf(manor) is not { Status: ConsignmentStatus.Outbound or ConsignmentStatus.Returning } order
            || order.Destination != destination || order.Player != run.PlayerId || order.TravelDays <= 0)
        {
            return null;
        }

        // The storehouse already knows the departure day implicit in the dated delivery terms. On the due day
        // the wagon waits by its gate until the existing daily settlement changes the receipt.
        long travelTicks = (long)order.TravelDays * CampaignWorld.TicksPerDay;
        long started = (long)order.DueDay * CampaignWorld.TicksPerDay - travelTicks;
        if (world.Tick < started)
        {
            return null;
        }

        float progress = Mathf.Clamp((world.Tick - started) / (float)travelTicks, 0f, 1f);
        bool returning = (source != _wayFrom) != (order.Status == ConsignmentStatus.Returning);
        float roadPosition = Mathf.Lerp(FirstRoadPoint, LastRoadPoint, returning ? 1f - progress : progress);
        RoadPose pose = RoadTravellerPose(returning, roadPosition);
        Vector2 feet = RoadAt(roadPosition) + pose.Heading.Orthogonal() * 10f;
        return new ConsignmentCart(manor.Id, order, feet, pose);
    }

    private void AddConsignmentCartDrawables(List<(float Y, Action Draw)> order, Vector2 offset, CampaignWorld world)
    {
        Add(ConsignmentCartOnWay(world, _wayFrom, _wayTo));
        Add(ConsignmentCartOnWay(world, _wayTo, _wayFrom));

        void Add(ConsignmentCart? candidate)
        {
            if (candidate is not { } cart || !InView(cart.Feet, 68))
            {
                return;
            }

            Vector2 feet = FieldPoint(cart.Feet, offset);
            if (!SpatialActive && RoadCart() is { } wagon)
            {
                order.Add((feet.Y, () => DrawCart(wagon, feet, cart.Pose.Left)));
            }
            if (cart.Feet.DistanceSquaredTo(_hero) <= 112f * 112f)
            {
                StageConsignmentCartCaption(world, cart, feet);
            }
        }
    }

    private void StageConsignmentCarts(TownSpatialView view, CampaignWorld world)
    {
        Stage(ConsignmentCartOnWay(world, _wayFrom, _wayTo));
        Stage(ConsignmentCartOnWay(world, _wayTo, _wayFrom));

        void Stage(ConsignmentCart? candidate)
        {
            if (candidate is { } cart && InView(cart.Feet, 68))
            {
                view.PlaceRoadCart(cart.Feet, cart.Pose.Heading, cart.Pose.Walked, cart.Manor,
                    TownSpatialView.RoadCargo.Crates, cart.Order.Quantity);
            }
        }
    }

    private void StageConsignmentCartCaption(CampaignWorld world, ConsignmentCart cart, Vector2 at)
    {
        string ware = world.WareList[cart.Order.Ware].Names.Local();
        string label = Loc.F(cart.Order.Status == ConsignmentStatus.Returning
            ? "돌아오는 위탁 수레, {0} {1}" : "위탁 수레, {0} {1}", ware, cart.Order.Quantity);
        _consignmentTagSurface ??= UiTheme.Flat(UiTheme.JourneyInk, UiTheme.JourneyBrass, UiTheme.RadiusSmall);
        StageRoadsideCaption(label, at - new Vector2(0f, 13f), UiPalette.Cream,
            RoadsideCaptionPriority.Consignment, _consignmentTagSurface);
    }
}
