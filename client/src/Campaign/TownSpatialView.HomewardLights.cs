using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The ward hangs one paper lamp for each shift. Unclaimed lamps stay folded.
    // The five tassels follow the wooden tally rack from left to right.
    private Node3D? _wardLights;
    private Node3D? _wardTable;
    private MultiMeshInstance3D? _wardHalos;

    internal void ShowWardLights(Testimony? shift, IReadOnlyDictionary<int, Building> houses,
        bool layoutChanged, bool lit, bool building)
    {
        if (shift is not { } account || _letterTable is not { } table)
        {
            // The table owns all the lights, so no stale callbacks or orphan meshes survive it.
            _wardTable = _wardLights = null;
            _wardHalos = null;
            return;
        }

        if (!ReferenceEquals(_wardTable, table) || layoutChanged)
        {
            if (ReferenceEquals(_wardTable, table) && _wardLights is { } old)
            {
                table.RemoveChild(old);
                old.QueueFree();
            }
            _wardTable = table;
            _wardLights = new Node3D { Name = "HomewardLights" };
            table.AddChild(_wardLights);
            _wardHalos = StringWardLights(_wardLights, account, houses);
        }
        if (_wardLights is { } lights && lights.Visible == building)
            lights.Visible = !building;
        if (_wardHalos is { } halos && halos.Visible != lit)
            halos.Visible = lit;
    }

    private MultiMeshInstance3D? StringWardLights(Node3D parent, Testimony shift, IReadOnlyDictionary<int, Building> houses)
    {
        using var surface = FieldSurface();
        surface.SetNormal(Vector3.Up);
        var amber = new Color("#ffc56b");
        var gold = new Color("#d99244");
        var ink = new Color("#2b1d39");
        var timber = new Color("#633535");
        var jade = new Color("#55cebc");
        var red = new Color("#ee5444");
        var pin = new Color("#ffedb1");
        Color[] silk = [red, gold, pin, jade, new Color("#8385e0")];
        var glow = new List<Transform3D> { new(Basis.Identity, new Vector3(-28, 22, -7)) };

        // Keep the middle of the lane clear. Both feet sit just behind the existing stands.
        Vector3 west = new(-36, 61, -11), east = new(35, 61, -11);
        // Use the same contact texture and paving plane as the townsfolk, batched once per gate.
        AddFieldInstances(_contactMesh, [
            Footprint(-28, -7, 2.45f, 1.8f), Footprint(27, -7, 2.2f, 2.15f),
            Footprint(west.X, west.Z, 1, 1), Footprint(east.X, east.Z, 1, 1),
        ], parent, castShadows: false);
        Cable(west, east, 7f, 14);
        for (int i = 0; i < CampaignWorld.ReliefPlaces; i++)
        {
            float t = (i + 1f) / (CampaignWorld.ReliefPlaces + 1);
            var ring = Hang(west, east, 7f, t);
            bool burning = i >= shift.Hands || (shift.Stage == TestimonyStage.Mustered && i < shift.Diverted);
            Lamp(ring, 1f, burning, silk[i]);
        }

        foreach (int side in new[] { -1, 1 })
        {
            var top = side == -1 ? west : east;
            var foot = new Vector3(top.X, 0, top.Z);
            Band(foot, Deck, 3.9f, 1.2f, 3.5f, new Color("#333044"));
            Band(foot, 1.2f, 3.4f, 3.1f, 2.4f, new Color("#716476"));
            Band(foot, 3.1f, 2.1f, 4, 1.8f, ink);
            Band(foot, 4, 1.7f, 5, 1.6f, gold);
            Band(foot, 5, 1.2f, 63, 0.76f, timber);
            for (int k = 0; k < 4; k++)
                Band(foot, 10 + k * 16, 1.26f, 11 + k * 16, 1.26f, gold);

            // The carved birds face home. Two-colour silk hangs below each wing.
            var head = top + Vector3.Up * 3f;
            Rod(top, head, 0.8f, amber);
            Rod(head, head + new Vector3(side * 5f, 2, 0), 0.7f, pin);
            Rod(head, head + new Vector3(-side * 4f, 4, 0), 0.8f, amber);
            Rod(head + new Vector3(-side * 4f, 4, 0), head + new Vector3(-side * 7f, 3.6f, 0), .38f, pin);
            var wing = top + new Vector3(side * 7, -3, 0);
            Rod(top - Vector3.Up * 3f, wing, .6f, gold);
            for (int i = 0; i < 3; i++)
            {
                var start = wing - Vector3.Right * (side * 1.8f * i);
                var end = start + new Vector3(side * 3f, -17 + i * 3, 1);
                Rod(start, end, 0.72f, silk[(side + 1 + i) % silk.Length]);
                Rod(end, end + new Vector3(side * 1.2f, -2, 0), 0.66f, pin);
            }

            // Only lead a string to an actual house on that side of the street.
            // A short reach keeps it behind the speakers, above head height.
            float best = 204f;
            Vector3? house = null;
            foreach (var b in houses.Values)
            {
                if (b.Shape is not (StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion))
                    continue;
                var ridge = parent.ToLocal(Spatial(b.Bounds.GetCenter(), b.RoofHeight));
                if ((ridge.X - top.X) * side < 26f || ridge.Z > 16f) continue;
                float span = ridge.DistanceTo(top);
                if (span >= best) continue;
                best = span;
                house = ridge;
            }

            if (house is { } eave)
            {
                int steps = Mathf.Clamp((int)(Mathf.Abs(eave.X - top.X) / 12f), 2, 10);
                Cable(top, eave, 9f, steps * 2);
                for (int i = 1; i < steps; ++i)
                    Lamp(Hang(top, eave, 9f, i / (float)steps), .58f, true, i % 2 == 0 ? red : jade);
            }
        }

        var paper = FabricMaterial();
        paper.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        AddFieldSurface(surface, paper, parent);
        return LampHalos(glow, parent);

        static Transform3D Footprint(float x, float z, float width, float depth) =>
            new(Basis.Identity.ScaledLocal(new Vector3(width, 1, depth)), new Vector3(x, -.12f, z));

        static Vector3 Hang(Vector3 a, Vector3 b, float sag, float t) =>
            a.Lerp(b, t) + Vector3.Down * (sag * 4f * t * (1f - t));

        void Cable(Vector3 from, Vector3 to, float sag, int steps)
        {
            Vector3 last = from;
            for (int i = 1; i <= steps; i++)
            {
                var next = Hang(from, to, sag, i / (float)steps);
                Rod(last, next, .24f, gold);
                last = next;
            }
        }

        void Lamp(Vector3 at, float size, bool burning, Color knot)
        {
            float scale = burning ? size : size * .62f;
            var p = at + Vector3.Down * (8f * size);
            Rod(at, p, .18f * size, gold);
            var light = burning ? pin : new Color("#7794b4");
            var edge = burning ? new Color("#ff6436") : new Color("#3c456b");
            Band(p, -5 * scale, 2 * scale, -4 * scale, 2 * scale, ink);
            Band(p, -4 * scale, 2 * scale, -2 * scale, 3.65f * scale, edge);
            Band(p, -2 * scale, 3.65f * scale, 1.6f * scale, 3.65f * scale, light);
            Band(p, 1.6f * scale, 3.65f * scale, 4 * scale, 2 * scale, burning ? amber : edge);
            Band(p, 4 * scale, 2.25f * scale, 5 * scale, 1.1f * scale, ink);
            Band(p, 5 * scale, 1.1f * scale, 5.7f * scale, 1.1f * scale, gold);
            if (burning)
            {
                glow.Add(new Transform3D(Basis.Identity, p));
                Band(p, -6.7f * size, .55f * size, -5 * size, .5f * size, gold);
                Band(p, -10 * size, 1.1f * size, -6.7f * size, .45f * size, knot);
            }
            else
            {
                // A double diagonal and no tassel distinguish the unlit lamps without hue.
                var face = p + Vector3.Back * (3.8f * scale);
                for (int j = -1; j <= 1; j += 2)
                    Rod(face + new Vector3(-1.6f, j * 1.5f, 0), face + new Vector3(1.6f, -j * 1.5f, 0), .33f, ink);
            }
        }

        void Rod(Vector3 a, Vector3 b, float radius, Color colour)
        {
            var axis = (b - a).Normalized();
            var side = axis.Cross(Vector3.Back).Normalized() * radius;
            var up = axis.Cross(side);
            ColoredQuad(surface, a - side, a + side, b - side, b + side, colour);
            ColoredQuad(surface, a - up, a + up, b - up, b + up, colour.Darkened(.22f));
        }

        void Band(Vector3 p, float y, float bottom, float top, float width, Color paint)
        {
            for (int i = 0; i < 8; ++i)
            {
                float f = (i - .5f) * Mathf.Tau / 8f;
                var a = Vector3.Back.Rotated(Vector3.Up, f);
                var b = Vector3.Back.Rotated(Vector3.Up, f + Mathf.Tau / 8f);
                var shade = paint.Darkened((i % 2) * .12f + .09f * (1 - a.Z));
                var lo = p + Vector3.Up * y;
                var hi = p + Vector3.Up * top;
                ColoredQuad(surface, lo + a * bottom, lo + b * bottom, hi + a * width, hi + b * width, shade);
                surface.SetColor(shade);
                surface.AddVertex(hi);
                surface.AddVertex(hi + a * width);
                surface.AddVertex(hi + b * width);
            }
        }
    }
}
