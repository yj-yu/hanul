using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Generate doors, beams, galleries and roofs in the town's coordinate
    // system. Exchanging width and depth before construction changes the
    // ridge direction, window count, tree seeds and even the door position.
    private void AddGateWard(GateSurvey survey, Vector2 gate, Shader shader, TownStyleDef style)
    {
        var nearby = new List<Building>();
        var frontLots = new List<(TownLot? Lot, string? Venue)>();
        var distant = new List<Building>();
        var backLots = new List<(TownLot? Lot, string? Venue)>();
        _gateRoofs.Clear();
        _gateBuildings.Clear();
        var ward = survey.GateWard.Grow(-1f);
        Vector2 centre = survey.Front;
        float inside = centre.Y - ward.Position.Y;
        float reach = inside * 1.65f;
        for (int i = 0; i < survey.Buildings.Count; i++)
        {
            if (survey.Lots[i].Venue != "tavern") continue;
            // Fit the first street up to and including the inn. A large
            // settlement may have a second ward well beyond that street.
            Rect2 bounds = survey.Buildings[i].Bounds;
            float far = Mathf.Min(survey.ToField(bounds.Position).Y, survey.ToField(bounds.End).Y);
            reach = Mathf.Clamp(centre.Y - far + 8f, reach, inside * 3.1f);
            break;
        }
        float ratio = inside / reach;
        for (int i = 0; i < survey.Buildings.Count; i++)
        {
            var building = survey.Buildings[i];
            Rect2 bounds = building.Bounds;
            Vector2 foot = survey.ToField(bounds.GetCenter());
            Vector2 half = (foot - survey.ToField(bounds.Position)).Abs();
            var lot = new Rect2(foot - half, half * 2f);
            if (ward.Encloses(lot))
            {
                nearby.Add(building);
                frontLots.Add(survey.Lots[i]);
                continue;
            }
            if (building.Shape is StructureShape.Tree or StructureShape.Garden or StructureShape.Dock) continue;
            Vector2 rear = centre + (foot - centre) * ratio;
            var patch = new Rect2(rear - half * ratio, half * (2f * ratio));
            if (!ward.Encloses(patch) || centre.Y - patch.End.Y < 34f) continue;
            distant.Add(building);
            backLots.Add(survey.Lots[i]);
        }
        Basis turn = new(Vector3.Up, Mathf.Pi * .5f * survey.Inward.X);
        BuildRow(nearby, frontLots, turn);
        BuildRow(distant, backLots, turn.Scaled(new Vector3(ratio, Mathf.Sqrt(ratio), ratio)));

        void BuildRow(List<Building> row, List<(TownLot? Lot, string? Venue)> plots, Basis basis)
        {
            if (row.Count == 0) return;
            Transform3D frame = new(basis, Spatial(centre) - basis * Spatial(survey.Centre));
            AddGateRow(row, plots, gate, shader, style, survey, frame);
        }
    }

    private void AddGateRow(List<Building> buildings, List<(TownLot? Lot, string? Venue)> lots,
        Vector2 gate, Shader shader, TownStyleDef style, GateSurvey survey, Transform3D frame)
    {
        int start = _fortifications.GetChildCount();
        bool tide = style.Culture.Name == "haein_tidecourt";
        Color wall = tide ? MaterialColor("#788781")
            : new Color("#8a7180").Lerp(MaterialColor(style.Colors.Wall), .72f);
        var stone = WallMaterial(shader, wall, new Vector2(8f, 4f), stagger: true);
        PaintArchitecture(stone, TerrainMaterial.PaintedMasonry);
        var trim = new Color("#8f4840").Lerp(MaterialColor(style.Colors.Trim), .62f);
        var timber = WallMaterial(shader, trim, new Vector2(9f, 28f), stagger: false);
        PaintArchitecture(timber, TerrainMaterial.PaintedLacquer);
        Color pigment = MaterialColor(tide ? "#84918a" : style.Colors.Roof);
        if (_fieldBiome is Terrain.Forest or Terrain.Jungle)
            pigment = pigment.Lerp(new Color("#455746"), .35f).Darkened(.10f);
        var ceramic = RoofMaterial(shader, pigment, style.Roof);
        AddBuildings(buildings, shader, stone, timber, ceramic, pigment, style,
            point => NearTownWater(survey.Plan, TownGround.Tile, point), fieldTown: true);
        IndexGateRoofs(buildings, lots, gate, frame, start);
        int end = _fortifications.GetChildCount();
        for (int i = start; i < end; i++)
        {
            Node3D part = _fortifications.GetChild<Node3D>(i);
            part.Transform = frame * part.Transform;
        }
    }
}
