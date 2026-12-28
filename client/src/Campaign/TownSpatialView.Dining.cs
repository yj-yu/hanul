using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<(Vector2 Feet, Aabb Surface)> _diningPlaces = new(12);

    // A place setting belongs to whoever actually came to the table.
    // Clip the pick to the top, its place settings or the stool pad. A
    // gap above the runner must still lead to the floor beyond the table.
    internal bool AtDiningPlace(Vector2 point, Vector2 table, Vector2 seat)
    {
        var sample = SamplePointer(point);
        var ray = new FieldPickRay(sample.Eye, sample.Ray, _camera.Far);
        foreach (var (feet, surface) in _diningPlaces)
        {
            if (feet != table && feet != seat) continue;
            float near = ray.Far;
            if (!ray.Nearer(surface, ref near)) continue;
            Vector3 back = ray.Origin + ray.Direction * ray.Far;
            float reverse = ray.Far;
            if (!new FieldPickRay(back, -ray.Direction, ray.Far).Nearer(surface, ref reverse)) continue;
            Vector3 start = ray.Origin + ray.Direction * (near - .025f);
            Vector3 end = back - ray.Direction * (reverse - .025f);
            if (CoversDelivery(ray.Origin, ray.Direction, near) || RoomWallInFront(ray.Origin, start)
                || HallFurnitureInFront(ray.Origin, start)) return false;
            if (HallFurnitureInFront(start, end)) return true;
        }
        return false;
    }

    // Keep the mortised frame, textile and crockery in the room's existing
    // box and vessel batches. The same instances block a pick from either
    // side of the room. All offsets here are in physical timber lengths.
    private static void AddDiningJoinery(RoomParts boxes, RoomParts vessels, Vector2 at, float width,
        string name, Material wood, Color accent, int course)
    {
        bool stool = name == "f_stool";
        float top = stool ? 4.4f : DiningTop;
        float depth = TableDepth(name);
        Vector3 origin = Spatial(at);
        Color umber = new("#502b31"), copper = new("#e3a55f"), lacquer = new("#ac5333");
        Color indigo = new Color("#356282").Lerp(accent, .23f);
        Color seam = new Color("#8dcbc1").Lerp(accent, .16f);
        Color reed = new("#e7bd7c");
        float leg = stool ? 1.28f : 1.78f;
        float support = top - (stool ? 1.49f : 1.42f);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int edge = -1; edge <= 1; edge += 2)
            {
                Vector2 foot = TableFoot(at, width, depth, side, edge);
                boxes.Add(new(Basis.Identity.ScaledLocal(new(leg, support, leg)), Spatial(foot, support * .5f)), wood);
            }
            // A rail between each pair of feet, tenoned into the long span.
            Box(side * width * .34f, stool ? 1.3f : 2.3f, 0, leg * .77f, .86f, depth * .46f, lacquer);
        }
        if (stool)
        {
            // Lacquered seat with a bound, woven pad. The welt remains
            // visible under a seated patron without a tall back in the aisle.
            Box(0, top - 1.11f, 0, width, .78f, depth, umber);
            Box(0, top - .63f, 0, width * .96f, .22f, depth * .97f, copper);
            Box(0, top - .29f, 0, width * .91f, .46f, depth * .9f, indigo);
            Box(0, top - .29f, 0, width * .18f, .58f, depth * .93f, seam);
            return;
        }

        Box(0, 2.3f, 0, width * .69f, .94f, 1.27f, umber);
        Box(0, support - .77f, 0, width * .83f, 1.64f, depth * .69f, lacquer);
        Box(0, top - 1.02f, 0, width, .9f, depth * .95f, umber);
        Box(0, top - .41f, 0, width * .985f, .42f, depth * .94f, copper);
        Box(0, top - .1f, -3.92f, width * .935f, .2f, 3.57f, lacquer);
        // The runner wraps over both lips. Leave the lamp on its wooden
        // ledge. The paired reed mats finish at the precise serving plane.
        Box(0, top - .145f, DishInset, width * .95f, .19f, 8.36f, indigo);
        for (int side = -1; side <= 1; side += 2)
        {
            float place = side * width * .24f;
            Box(place, top - .05f, DishInset, width * .39f, .10f, 6.78f, reed);
            Box(place, top - .68f, 5.79f, width * .39f, 1.19f, .33f, indigo);
            Box(place, top - 1.18f, 5.86f, width * .38f, .25f, .28f, seam);
        }
        if (course < 0) return;

        // Other patrons sit at the left-hand stool. A footed bowl and
        // a small cup stay within reach, with a pair of sticks laid across
        // the other mat. The free table is set by the actual supper action.
        float x = -width * .24f;
        Color porcelain = new("#a9d8cd"), rim = new("#ffebc6");
        Color glaze = course % 3 == 1 ? lacquer : indigo;
        Color filling = (course % 3) switch
        {
            1 => new Color("#f8dd9f"),
            2 => new Color("#e58b3b"),
            _ => new Color("#b85b2e"),
        };
        Ring(x, .38f, DishInset, 3.58f, .76f, glaze);
        Ring(x, 1.19f, DishInset, 5.16f, .98f, porcelain);
        Ring(x, 2.02f, DishInset, 6.21f, .84f, glaze);
        Ring(x, 2.57f, DishInset, 6.38f, .38f, rim);
        Ring(x, 2.8f, DishInset, 4.92f, .18f, filling);
        float cup = width * .176f;
        Ring(cup, 1.19f, .47f, 3.42f, 2.38f, porcelain);
        Ring(cup, 2.38f, .47f, 2.63f, .16f, umber);
        for (int i = 0; i < 2; ++i)
            Box(-x, top + .22f, 3.14f + i * .91f, 6.26f, .44f, .45f, umber);

        void Box(float dx, float y, float z, float w, float h, float d, Color colour) =>
            boxes.Add(new(Basis.Identity.ScaledLocal(new(w, h, d)), origin + new Vector3(dx, y, z)), colour);

        void Ring(float dx, float lift, float z, float diameter, float h, Color colour) =>
            vessels.Add(new(Basis.Identity.ScaledLocal(new(diameter, h, diameter)),
                origin + new Vector3(dx, top + lift, z)), colour);
    }
}
