using Godot;

namespace Hanul.Client.Campaign;

internal static class JourneyCaravan
{
    internal static readonly Vector3 Lamp = new(-4, 5.75f, -6.4f);

    internal static Mesh Build(bool port, bool dry)
    {
        using var convoy = new StoryGeometry();
        Color ink = new("#241d2a"), wood = new("#773d29"), cane = new("#d29350");
        Color straw = new("#ffe199"), lamp = new("#fff8b8"), flame = new("#ff952d");
        Color cloak = new("#c13c2a"), chestnut = new("#a75330");
        Color cloth = port ? new("#3fc9c7") : dry ? new("#dc6729") : new("#617ac5");
        Color load = port ? new("#edd8ac") : dry ? new("#eca33f") : new("#a8b763");

        // 길손이 말의 왼편에서 길을 밝힌다. 뒤에서 봐도 삿갓과 등불이 따로 읽힌다.
        foreach (int side in new[] { -1, 1 })
            Box(-1.9f + side * .8f, 3, -8 + side * .55f, .95f, 1, 3, wood, ink);
        Box(-1.9f, 5.4f, -8, 3.3f, 2.4f, 3.3f, cloak, cloak);
        Box(-1.9f, 7.3f, -8, 2.8f, 2, 2.4f, straw, ink);
        Box(-1.9f, 8.2f, -8, 4.9f, 4.6f, .8f, cane, wood);
        Box(-1.9f, 9.2f, -8, 3.2f, 3, 1, straw, cane);
        Box(-1.9f, 10, -8, 1.5f, 1.4f, .8f, lamp, straw);
        Box(-3.2f, 6, -6.9f, 2.3f, 1, 1.1f, cane, cloak);
        Box(Lamp.X, Lamp.Y + 1.25f, Lamp.Z, 1.8f, 1.8f, 2.5f, new Color(flame, .5f), new Color(lamp, .5f));

        // 짐말과 양쪽 멍에, 낮은 수레. 높은 짐은 양옆으로 갈라 말 목을 드러낸다.
        const float x = 1.75f;
        Box(x, 6.1f, -.5f, 3.4f, 6, 3.1f, chestnut, wood);
        Box(x, 8.8f, -3.1f, 2.2f, 2.2f, 3, chestnut, ink);
        Box(x, 8.5f, -4.7f, 2, 1.4f, 1.6f, cane, chestnut);
        Box(x, 7.1f, -.5f, 4.5f, 3.5f, 1, straw, cloth);
        Box(x, 5.3f, 2.7f, 1, .9f, 3.9f, ink, ink);
        foreach (int side in new[] { -1, 1 })
        {
            Box(x + side * .75f, 9.9f, -3, .75f, .7f, 1.1f, cane, ink);
            Box(x + side * 1.05f, 3.2f, -2.4f, 1, 1, 3.2f, wood, ink);
            Box(x + side * 1.05f, 3.2f, 1.6f, 1, 1, 3.2f, wood, ink);
            Box(x + side * 2, 4, 3.3f, .6f, 8, .8f, cane, wood);
            Box(x + side * 2, 6.4f, -.6f, 1.8f, 3, 2.3f, load, cloth);
            float wheel = x + side * 2.6f;
            Box(wheel, 4.6f, 8, 1, 3.2f, 4.6f, cane, ink);
            Box(wheel, 3.5f, 8, 1, 5, 2.4f, wood, ink);
        }
        Box(x, 3.3f, 8, 4.4f, 5.7f, 1.5f, cane, wood);
        Box(x, 5.6f, 8, 4, 4.5f, 2.3f, load, cloth);
        Box(x, 5.8f, 8, .9f, 4.7f, 2.5f, straw, cane);
        return convoy.Finish();

        void Box(float cx, float y, float z, float width, float depth, float height, Color top, Color back)
            => convoy.Cap(new(cx, y, z), width, depth, height, top, back, back.Darkened(.25f));
    }
}
