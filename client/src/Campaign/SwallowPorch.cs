using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The landing continues straight through the doorway at deck level.
/// Only the steps on the river side descend towards the camera.</summary>
internal static class SwallowPorch
{
    public static void Build(StoryGeometry set, SwallowSpan span, bool tower)
    {
        Color ink = new("#201c30"), slate = new("#47405b"), joint = new("#31253a");
        Color beam = new("#77373a"), oak = new("#a95d42"), trim = new("#df975b");
        Color stone = new("#826981"), cap = new("#be9187");
        // The nearer house is larger in projection. Keep the back edge below
        // its low paper window and the front steps inside the painted bank.
        float back = tower ? -9 : -2, front = tower ? 7 : 4;
        void Slab(float left, float right, float near, float far, float y, float h, Color top, Color face)
        {
            float z = (near + far) * .5f;
            set.Beam(span.Point(left, z, y), span.Point(right, z, y), near - far, h, top, face, ink);
        }

        // Tuck the ends of the old stone quay under the timber frame.
        Slab(378, 438, front, back, 0, 3, tower ? beam : oak, beam);
        Slab(378, 438, front, back, -3, 7, slate, joint);
        for (int x = 378; x < 438; x += 10)
        {
            Slab(x, x + 1, front, back, .15f, .25f, joint, ink);
            Slab(x, x + 9, front + .7f, front - 1, -4, 4, tower ? stone : beam, tower ? slate : ink);
        }
        Slab(378, 438, front + 1, front - 1, .2f, 1, trim, oak);
        Slab(390, 416, back + 2, back, .8f, 1, tower ? trim : cap, beam);

        // The higher hall has wide stone treads, the cottage has split planks.
        float tread = tower ? 4 : 2.6f;
        for (int i = 0; i < 3; ++i)
        {
            float z = front + i * tread;
            float top = -1.5f - i * 2;
            Slab(389 - i * 2, 416 + i * 2, z + tread, z, top, 3, tower ? stone : oak, joint);
            Slab(390 - i * 2, 415 + i * 2, z + tread, z + tread - 1.2f, top + .15f, .6f,
                tower ? cap : trim, slate);
        }

        // A single capped stop at the outer end leaves the approach clear.
        var stop = span.Point(433, front - 2);
        set.Cap(stop + Vector3.Up * 5, 4, 4, 5, stone, tower ? slate : beam, ink);
        set.Cap(stop + Vector3.Up * 6, 6, 6, 1, tower ? cap : trim, joint, ink);
    }
}
