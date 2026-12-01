using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly Dictionary<int, Vector2> _spatialRoadCarts = new();

    private void StageFieldRoadCarts(TownSpatialView view, CampaignWorld world)
    {
        _spatialRoadCarts.Clear();
        view.BeginRoadTraffic();
        if (_way >= 0)
        {
            foreach (Passer passer in PassersHere(world))
            {
                if (world.PasserKindOf(passer).Role != "caravan")
                {
                    continue;
                }
                Vector2 feet = PasserPos(world, passer);
                if (!InView(feet, 76f))
                {
                    continue;
                }
                float travelled = world.PasserProgress(passer) / 1000f;
                bool inbound = passer.From != _wayFrom;
                float at = Mathf.Clamp(inbound ? 1f - travelled : travelled, FirstRoadPoint, LastRoadPoint);
                Vector2 heading = (RoadAt(at + 0.009f) - RoadAt(at - 0.009f)).Normalized();
                Vector2 forward = inbound ? -heading : heading;
                float distance = RoadDistance(at);
                float wheelTravel = inbound ? RoadDistance(LastRoadPoint) - distance : distance - RoadDistance(FirstRoadPoint);
                Vector2 cartFeet = RoadAt(at) - forward * 24f + Vector2.Down * 10f;
                view.PlaceRoadCart(cartFeet, forward, wheelTravel, passer.Id);
                _spatialRoadCarts.Add(passer.Id, cartFeet);
            }
        }
        view.EndRoadTraffic();
    }
}
