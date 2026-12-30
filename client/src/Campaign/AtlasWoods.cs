using Godot;

namespace Hanul.Client.Campaign;

/// <summary>A small grove at atlas scale. South faces the camera, with light from the northwest.</summary>
internal static class AtlasWoods
{
    internal enum Detail { Distant, Pair, Undergrowth }

    internal static Mesh Build(bool pine, bool autumn, bool winter, bool night, Detail detail)
    {
        using var grove = new StoryGeometry();
        Color ink = new("#16262c"), trunk = new("#50362b");
        Color shade = pine ? new("#203832") : autumn ? new("#63372a") : new("#2e4e36");
        Color leaves = pine ? new("#42643a") : autumn ? new("#a7522e") : new("#607c42");
        Color sun = pine ? new("#849454") : autumn ? new("#da913a") : new("#96a356");

        if (night)
        {
            // These meshes have no scene lights. Keep a cool lit edge when
            // the map beneath them goes from sunlight to moonlight.
            ink = new("#101a2b");
            trunk = new("#302e3c");
            shade = new("#132d41");
            leaves = pine ? new("#285365") : autumn ? new("#764960") : new("#326560");
            sun = pine ? new("#89c5cd") : autumn ? new("#d9997e") : new("#a2c985");
        }

        if (winter)
        {
            Color frost = night ? new("#9cc7dd") : new("#e2edea");
            leaves = leaves.Lerp(frost, pine ? .21f : .44f);
            shade = shade.Lerp(night ? new Color("#223354") : new Color("#455771"), .56f);
            sun = frost;
        }
        if (detail == Detail.Distant)
        {
            // A single crown and a lower west-facing shoulder, small enough to remain
            // inside the cleared fan at a bend. A pair of thin trunks flickers at this size.
            Vector3 a = new(-3.68f, -.17f, -.45f), b = new(.51f, -.14f, 2.82f), c = new(3.77f, 0, -.57f);
            Vector3 d = new(-.25f, 0, -2.55f);
            Vector3 top = new(-.43f, pine ? 7.6f : 5.2f, -.71f);
            Vector3 shoulder = new(pine ? -1.84f : -3.1f, 3.72f, .28f);
            Vector3 rim = new(-.23f, 4.08f, 1.77f);
            Vector3 side = new(pine ? 1.76f : 2.94f, pine ? 3.05f : 3.46f, .63f);
            grove.Face(a, b, c, d, ink);
            grove.Face(a, b, rim, shoulder, leaves.Lerp(shade, .10f));
            grove.Face(b, c, side, rim, shade);
            grove.Face(shoulder, rim, top, d, leaves.Lerp(sun, .46f));
            grove.Face(rim, side, d, top, leaves.Lerp(shade, .27f));
            grove.Face(d, side, c, d, leaves);
            grove.Face(a, shoulder, d, a, leaves.Lerp(sun, .32f));
            return grove.Finish();
        }

        // A low light-catching canopy distinct from the darker evergreen spires.
        Tree(-1.17f, -.52f, pine ? 7.7f : 6.3f, 2.68f, sun);
        Tree(1.51f, .78f, pine ? 5.6f : 4.73f, 2.32f, sun.Darkened(.13f));
        if (detail == Detail.Undergrowth) Tree(-.32f, 2.07f, 4.45f, 1.58f, sun.Lightened(.12f));
        return grove.Finish();

        void Tree(float x, float z, float height, float radius, Color lit)
        {
            Vector3 foot = new(x, .09f, z);
            Vector3 east = Vector3.Right * radius;
            Vector3 south = Vector3.Back * (radius * .91f);
            Vector3 shadow = foot + east * .26f + south * .16f;
            grove.Face(shadow - east, shadow - south * .74f, shadow + east, shadow + south * .74f, ink);
            Vector3 top = new(x, height, z);
            Vector3 bark = east * .23f;
            Vector3 stem = Vector3.Up * 1.6f;
            // The pair sits astride a sampled point on a slope. Sink the
            // lower end of each trunk so its foot meets the downhill side.
            Vector3 root = foot - Vector3.Up * 1.3f;
            grove.Face(root - bark, root + bark, foot + bark + stem, foot - bark + stem, trunk);

            if (GameOptions.LowGraphics)
                Crown(foot + Vector3.Up, top, east, south, pine ? .17f : .58f, lit);
            else if (pine)
            {
                Crown(foot + Vector3.Up, top - Vector3.Up * (height * .35f), east, south, .14f, leaves.Lerp(lit, .38f));
                Crown(foot + Vector3.Up * (height * .49f), top, east * .84f, south * .84f, .11f, lit);
            }
            else
            {
                // A low full skirt and a lit cap catch different amounts of
                // sky. Keep broadleaf stands distinct from the tiered pines.
                Vector3 rim = foot + Vector3.Up * (height * .54f);
                Crown(foot + Vector3.Up, rim, east * .64f, south * .64f, 1.5625f, shade);
                Crown(rim, top - east * .14f, east, south, .50f, lit);
            }
        }

        void Crown(Vector3 basePoint, Vector3 apex, Vector3 east, Vector3 south, float taper, Color lit)
        {
            Vector3 x = east * taper;
            Vector3 z = south * taper;
            grove.Face(basePoint - east, basePoint - south, apex - z, apex - x, lit);
            grove.Face(basePoint - south, basePoint + east, apex + x, apex - z, leaves);
            grove.Face(basePoint + east, basePoint + south, apex + z, apex + x, shade);
            grove.Face(basePoint + south, basePoint - east, apex - x, apex + z, leaves.Lerp(lit, .58f));
            grove.Face(apex - x, apex - z, apex + x, apex + z, lit);
        }
    }
}
