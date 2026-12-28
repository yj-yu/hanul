using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private StoryStage? _storyStage;
    private ArrayMesh? _hearthCourt;
    private static readonly int[] CourtSides = [-1, 1];

    // Both paths begin at the kitchen. They curve into the foreground, then
    // back to the tent and cot. The lit stones survive closing and reopening:
    // their source is the actual receipt, never a separate visual save flag.
    private static Vector3 YardPath(int side, float u)
    {
        Vector3 threshold = StoryStage.Floor(Width / 2, 173);
        var stop = side < 0 ? TentFoot : CotFoot;
        return threshold.Lerp(StoryStage.Floor(stop.X, stop.Y), u)
            + Vector3.Back * (14 * Mathf.Sin(u * Mathf.Pi));
    }

    private static Vector3 StoneLantern(int side) =>
        StoryStage.Floor(Width / 2 + side * 203, 176);

    private static ArrayMesh BuildHearthCourt()
    {
        using var set = new StoryGeometry();
        Color wall = new("#392b41"), dusk = new("#241e32"), top = new("#a47668");
        Color moss = new("#405154"), jade = new("#437977"), edge = new("#d99d72");
        Color tile = new("#345463"), wine = new("#713c38");
        // Foundation, sill, then a shallow fan of individual paving stones.
        var sill = StoryStage.Floor(Width / 2, 169);
        set.Cap(sill, 148, 26, 6, wall, wine, dusk);
        set.Cap(sill + Vector3.Up * 2, 152, 23, 4, top, dusk, wall);
        for (int x = -3; x <= 3; x++)
            set.Cap(sill + new Vector3(13 * x, 0, 17), 12, 10, 3, top, wall, dusk);

        foreach (int side in CourtSides)
        {
            for (int i = 1; i < 13; i++)
            {
                var p = YardPath(side, i / 12f);
                var rim = p + Vector3.Back * 5;
                set.Cap(p, 9, 8 + (i % 3), 2, i % 3 == 1 ? top : new Color("#896057"), wall, dusk);
                set.Cap(rim + new Vector3(1, .5f, 2), 3 + i % 4, 2, 1, moss, wall, dusk);
                if (i % 2 == 1) set.Cap(rim + new Vector3(-3, .75f, 1), 2, 2, 1, edge, wine, dusk);
            }

            var basePoint = StoneLantern(side);
            void Tier(int y, int w, int d, int h, Color roof, Color face) =>
                set.Cap(basePoint + Vector3.Up * y, w, d, h, roof, face, dusk);
            Tier(1, 17, 14, 4, moss, dusk);
            Tier(4, 12, 10, 4, top, wall);
            Tier(14, 6, 6, 11, top, wall);
            Tier(16, 12, 10, 3, edge, dusk);
            Tier(25, 9, 8, 9, top, wine);
            Tier(27, 17, 14, 3, jade, dusk);
            Tier(30, 12, 10, 3, tile, moss);
            Tier(32, 8, 6, 2, jade, tile);
            Tier(35, 3, 3, 3, edge, wine);
        }
        return set.Finish();
    }

    private Vector2 YardScreen(Vector2 floor) =>
        _storyStage?.At(StoryStage.Floor(floor.X, floor.Y)) ?? floor;

    private void DrawHearthCourt(bool? choice, bool still, float settled)
    {
        if (!_spatialSupported) return;
        var stage = _storyStage ??= new StoryStage(this);
        int side = choice == null ? 0 : choice.Value ? 1 : -1;
        var frame = stage.Render(_hearthCourt ??= BuildHearthCourt(), still ? 0 : side * 45);
        DrawTexture(frame, Vector2.Zero);
        foreach (int direction in CourtSides)
        {
            Vector2 lamp = stage.At(StoneLantern(direction) + new Vector3(0, 20, 4));
            Color colour = direction == 1 ? new("#73ffdc") : new("#ffb354");
            bool lit = side == direction;
            DrawRect(new Rect2(lamp - new Vector2(4, 4), new Vector2(8, 8)), new Color("#2a1e31"));
            if (!lit) continue;
            DrawRect(new Rect2(lamp - new Vector2(3, 3), new Vector2(6, 6)), colour);
            DrawRect(new Rect2(lamp - new Vector2(1, 3), new Vector2(2, 6)), new Color("#fff7bf"));
            DrawFieldGlow(lamp, 18, new Color(colour, .68f));
            for (int i = 2; i < 12; i++)
            {
                if (i / 12f > settled) break;
                Vector2 stone = stage.At(YardPath(side, i / 12f));
                float pulse = still ? .4f : .44f + .22f * Mathf.Sin(_time * 4 - i);
                DrawRect(new Rect2(stone - new Vector2(2, 0), new Vector2(4, 1)), new Color(colour, pulse));
                if (i % 3 == 0) DrawFieldGlow(stone, 8, new Color(colour, pulse * .5f));
            }
        }
    }
}
