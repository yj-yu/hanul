using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A neighbour lending a hand keeps their street outfit and never takes
    // a regular employee's post. Use the free side of the same furnishings.
    // These are the five public destinations in ResidentVenues.
    private const float VisitorAisleSeconds = 4.5f;
    private static readonly Dictionary<string, WorkAisle> GuestAisles = new()
    {
        // Enter left of the player and go around the shared supper table.
        ["tavern"] = new((280, 12), (103, 135), (89, 92), (132, 87), (238, 85), (242, 45), (246, 28)),
        ["market"] = new((256, 40), (203, 135), (263, 132), (283, 100), (294, 94), (289, 43)),
        ["office"] = new((280, 14), (226, 110), (276, 82), (281, 35)),
        ["school"] = new((36, 14), (97, 136), (40, 134), (36, 40)),
        ["temple"] = new((90, 40), (102, 124), (67, 78), (50, 54)),
    };

    private RoomHand VisitingHand(Npc npc, string trade, WorkAisle aisle)
    {
        // Read the visitor's clock once. The steps, the floor and the work
        // animation continue from that clock even when the room is reopened.
        float time = VisitorWorkTime;
        if (time >= VisitorAisleSeconds)
            return WorkAtTool(npc, aisle, time - VisitorAisleSeconds, trade) with { GuestTrade = trade };

        float stairs = _spatialDetails == null ? 0f : TownSpatialView.LastRoomStep;
        float stride = (stairs + aisle.Length) * (time / VisitorAisleSeconds);
        if (stride < stairs)
        {
            var feet = aisle.Start + Vector2.Down * (stairs - stride);
            return new(npc, feet, Vector2.Up, npc.Walked + stride, !UiFx.Still, -1, GuestTrade: trade);
        }

        var hand = WalkAisle(npc, aisle, stride - stairs, stride, leaving: false)
            ?? WorkAtTool(npc, aisle, 0f, trade);
        return hand with { GuestTrade = trade };
    }
}
