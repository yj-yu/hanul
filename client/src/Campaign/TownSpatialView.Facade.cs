using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Work in the same XZ space as the plaster box. Local +Z is always out
    // from the wall. The door, step and front windows keep their own face.
    private static void PlaceWallBays(List<Transform3D> bays, Vector3 floor, Vector2 front,
        float width, float depth, float soffit)
    {
        float height = soffit - floor.Y + .05f;
        if (height < 10f) return;
        var outward = new Vector3(front.X, 0f, front.Y);
        Vector3 side = Vector3.Up.Cross(outward);
        Wall(-outward);
        Wall(side);
        Wall(-side);

        void Wall(Vector3 normal)
        {
            float span = normal.X == 0f ? width : depth;
            if (span < 12f) return;
            float reach = normal.X == 0f ? depth : width;
            Vector3 centre = floor + normal * (reach * .5f);
            int count = Mathf.CeilToInt(span / 24f);
            Vector3 along = Vector3.Up.Cross(normal) * (span / count);
            var axes = new Basis(along, Vector3.Up * height, normal);
            for (int i = 0; i < count; i++)
                bays.Add(new Transform3D(axes, centre + along * (i + .5f - count * .5f)));
        }
    }

    private void AddFacadeDetails(List<Transform3D> bays, TownStyleDef? style, Color plaster, bool street)
    {
        if (bays.Count == 0) return;
        bool tiled = style?.Roof == "curved_tile";
        bool stone = !tiled && style?.Wall is "mud" or "rock" or "brick" or "lava" or "coral";
        Color trim = MaterialColor(style?.Colors.Trim ?? "#785341");
        Color wood = tiled ? new Color("#8f4840").Lerp(trim, .62f) : new Color("#684533").Lerp(trim, .44f);
        Color footing = new Color("#776d6a").Lerp(plaster, .44f);
        Color joint = footing.Darkened(.31f);
        Color recess = wood.Darkened(.51f);
        Color paper = _windowTone.Lerp(new Color("#907460"), .50f);

        // One small painted bay per town. The unpainted parts are open mesh,
        // so the original plaster and its weathering still show through.
        const int w = 32, h = 28;
        using var art = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        Color beam = stone ? footing.Darkened(.20f) : wood;
        Rect(0, 0, w, 4, beam);
        Rect(0, 0, w, 1, beam.Darkened(.25f));
        Rect(0, 2, w, 1, beam.Lightened(.09f));
        Rect(0, 3, w, 1, beam.Darkened(.34f));
        for (int y = 4; y < 8; y++)
            Rect(0, y, w, 1, plaster.Darkened(.39f - (y - 4) * .092f));
        Strip(0, 0, w, 3, .89f, .89f);
        Strip(0, 3, w, 4, .89f, .10f);
        Strip(0, 4, w, 8, .10f, .10f);
        if (!stone)
        {
            // Each edge is half of the post shared by the neighbouring bays.
            Rect(0, 3, 2, 20, wood);
            Rect(30, 3, 2, 20, wood.Darkened(.12f));
            Rect(1, 3, 1, 20, wood.Lightened(.08f));
            Rect(30, 3, 1, 20, recess);
            Strip(0, 3, 2, 23, .61f, .61f);
            Strip(30, 3, 32, 23, .61f, .61f);
        }

        // A high, shallow opening leaves a solid wall below, distinct from a door.
        // These are shaded screens and vents. Only front rooms have luminous paper.
        int left = stone ? 10 : 7;
        Rect(left, 8, w - left * 2, 12, recess);
        Rect(left + 1, 9, w - left * 2 - 2, 10, beam);
        if (tiled)
        {
            Rect(9, 10, 14, 8, paper);
            Rect(9, 10, 14, 1, paper.Darkened(.23f));
            // Two-pixel rails stay legible at the low-resolution street zoom.
            Color rail = wood.Darkened(.14f);
            Rect(12, 10, 2, 8, rail);
            Rect(18, 10, 2, 8, rail);
            Rect(9, 13, 14, 2, rail);
        }
        else if (stone)
        {
            for (int x = 12; x <= 18; x += 6)
            {
                Rect(x, 11, 2, 6, recess);
                Rect(x + 2, 11, 1, 6, footing.Lightened(.17f));
            }
        }
        else
        {
            Rect(9, 10, 14, 8, recess);
            for (int y = 11; y < 18; y += 2) Rect(9, y, 14, 1, wood.Lightened(.12f));
            Rect(15, 10, 2, 8, wood);
        }
        Strip(left, 8, w - left, 9, .88f, .88f);
        Strip(left, 9, w - left, 10, .88f, .33f);
        Strip(left, 10, w - left, 20, .33f, .33f);
        Rect(left - 1, 20, w - left * 2 + 2, 1, footing.Lightened(.20f));
        Rect(left - 1, 21, w - left * 2 + 2, 1, joint);
        Strip(left - 1, 20, w - left + 1, 21, .30f, 1.28f);
        Strip(left - 1, 21, w - left + 1, 22, 1.28f, 1.28f);

        Rect(0, 23, w, 5, footing);
        Rect(0, 23, w, 1, footing.Lightened(.16f));
        Rect(0, 27, w, 1, joint);
        Rect(0, 24, 1, 3, joint);
        Rect(14, 24, 1, 3, joint);
        Rect(15, 24, 17, 3, footing.Darkened(.085f));
        Strip(0, 23, w, 24, .09f, .92f);
        Strip(0, 24, w, 28, .92f, .92f);

        mesh.SetMaterial(StreetFitting(Colors.White, ImageTexture.CreateFromImage(art), street));
        mesh.Index();
        ArrayMesh panel = mesh.Commit();
        if (street) AddStreetBatch(panel, bays, casts: false, wind: 0f, pickable: true);
        else AddFieldInstances(panel, bays, castShadows: false);

        void Rect(int x, int y, int width, int height, Color colour) =>
            art.FillRect(new Rect2I(x, y, width, height), colour);

        // Y runs down the paint. Z stays in world units, independent of bay size.
        void Strip(int x, int top, int end, int bottom, float nearTop, float nearBottom)
        {
            Vector3 a = Point(x, bottom, nearBottom), b = Point(x, top, nearTop);
            Vector3 c = Point(end, bottom, nearBottom), d = Point(end, top, nearTop);
            mesh.SetNormal((c - a).Cross(b - a).Normalized());
            Vertex(a); Vertex(b); Vertex(c);
            Vertex(c); Vertex(b); Vertex(d);
        }

        static Vector3 Point(int x, int y, float z) => new((float)x / w - .5f, 1f - (float)y / h, z);

        void Vertex(Vector3 p)
        {
            mesh.SetUV(new Vector2(.5f + p.X, 1f - p.Y));
            mesh.AddVertex(p);
        }
    }
}
