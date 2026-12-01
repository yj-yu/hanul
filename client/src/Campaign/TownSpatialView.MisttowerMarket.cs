using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed class MisttowerMarketGoods(Material bronze, Material timber)
    {
        private readonly Material _indigo = FieldMaterial(new Color("#487e8c"));
        private readonly Material _madder = FieldMaterial(new Color("#ad6069"));
        private readonly Material _ivory = FieldMaterial(new Color("#dec49b"));
        private readonly Material _celadon = FieldMaterial(new Color("#91ae94"));

        internal void Add(Vector2 at, float width, float top, bool textiles,
            Action<Vector2, float, Vector3, Material> box, Action<Vector2, float, float, float, Material> pot)
        {
            if (textiles)
            {
                // The front edge is visible from the entrance even when the clerk stands behind the counter.
                float runner = -width * 0.21f;
                Box(runner, 0.4f, 0.30f, width * 0.36f, 0.60f, 8.3f, _indigo);
                Box(runner, 3.43f, -2.30f, width * 0.36f, 5.5f, 0.74f, _indigo);
                Box(runner, 3.72f, -3.92f, width * 0.36f, 0.76f, 0.36f, _ivory);
                for (int thread = -1; thread <= 1; thread++)
                {
                    float x = runner + thread * width * 0.10f;
                    Box(x, 3.76f, -1.54f, 0.60f, 1.8f, 0.29f, bronze);
                    Box(x, 3.76f, -2.25f, 1.73f, 0.64f, 0.29f, bronze);
                }

                // Stagger the folded bolts so each dyed edge catches the window light.
                Box(runner - 0.3f, -0.8f, 1.72f, width * 0.31f, 2.3f, 5.4f, _madder);
                Box(runner + 0.6f, -1.1f, 3.24f, width * 0.25f, 1.4f, 4.6f, _ivory);
                Box(runner + 0.6f, 0.49f, 3.40f, width * 0.18f, 0.68f, 0.26f, _madder);

                // Paper leaves between capped wooden dowels read as scrolls from above.
                for (int scroll = 0; scroll < 2; scroll++)
                {
                    float x = width * 0.19f + scroll * 4.35f;
                    float y = 0.34f - scroll * 0.9f;
                    Box(x, y, 0.71f, 2.60f, 1.42f, 5.0f, _ivory);
                    Box(x, y, 1.45f, 2.70f, 0.25f, 0.70f, _madder);
                    Box(x, y + 1.88f, 0.86f, 3.36f, 1.00f, 0.63f, timber);
                }
            }
            else
            {
                // A dark tray separates the glazed vessels and tasting cups from the counter grain.
                Box(-width * 0.03f, 0f, 0.35f, width * 0.69f, 0.70f, 8.1f, timber);
                Box(-width * 0.03f, 2.68f, 0.81f, width * 0.69f, 0.59f, 0.7f, bronze);
                float kettle = -width * 0.22f;
                Pot(kettle, -0.52f, 2.68f, 7.2f, 3.96f, _celadon);
                Pot(kettle, -0.52f, 4.88f, 5.34f, 0.79f, _ivory);
                Pot(kettle, -0.52f, 5.46f, 1.5f, 0.66f, _celadon);
                Box(kettle + 3.14f, -0.58f, 3.20f, 3.2f, 1.49f, 1.30f, _celadon);
                Pot(kettle + 4.38f, -0.58f, 4.05f, 1.56f, 1.12f, _celadon);

                float jar = width * 0.22f;
                Pot(jar, -0.43f, 3.10f, 6.0f, 4.8f, _madder);
                Pot(jar, -0.43f, 4.20f, 6.17f, 0.66f, _ivory);
                Pot(jar, -0.43f, 5.72f, 4.1f, 0.92f, _ivory);
                Pot(jar, -0.43f, 6.54f, 1.6f, 0.73f, _madder);

                for (int cup = -1; cup <= 1; cup++)
                {
                    float x = width * 0.025f + cup * 3.45f;
                    Pot(x, 1.55f, 1.49f, 2.69f, 1.58f, _celadon);
                    Pot(x, 1.55f, 2.26f, 2.56f, 0.42f, _ivory);
                    Pot(x, 1.55f, 2.51f, 1.76f, 0.16f, timber);
                }
            }

            void Box(float x, float y, float lift, float w, float h, float d, Material surface) =>
                box(at + new Vector2(x, y), top + lift, new Vector3(w, h, d), surface);

            void Pot(float x, float y, float lift, float diameter, float height, Material surface) =>
                pot(at + new Vector2(x, y), top + lift, diameter, height, surface);
        }
    }
}
