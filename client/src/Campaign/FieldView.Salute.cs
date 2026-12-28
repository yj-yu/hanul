using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A road can keep its own posts if the approach on regional ground is
    // blocked. The destination must still be this gate, even after a recall.
    private bool RoyalArrival(int town)
    {
        if (_march is { } leg)
            return leg.To == town && (OnWay ? leg.Progress >= .8f : GateDistance <= 160f)
                && leg.Army is { State: ArmyState.Marching, Strength: > 0 } && HasRoyalStandard(leg.Army);

        // An army just raised here can occupy the same ranks as a returning
        // column. Only a completed land leg leaves a road back to its origin.
        return !OnWay && !FromBarracks && _hero.DistanceSquaredTo(_gate) <= 42f * 42f
            && GateCompany is { Strength: > 0 } company && HasRoyalStandard(company)
            && ArmyRoad.ReturnFrom(_run!.World, company) >= 0;
    }

    // Restrict the salute to the final paces. Each sentry raises the lamp
    // as the commander reaches that post, independent of the clock or zoom.
    private static int SalutePose(float distance) => distance > 116f ? 0
        : UiFx.Still || distance <= 56f ? 3 : distance <= 86f ? 2 : 1;

    private const int SaluteWidth = 18, SaluteHeight = 32;
    private static ImageTexture? _saluteSheet;

    private void DrawSalute(TownSpatialView? view, List<(float Y, Action Draw)>? order,
        Vector2 feet, bool left, int pose)
    {
        var silk = _saluteSheet ??= PaintSalute();
        Rect2 frame = new((pose - 1) * SaluteWidth, 0, SaluteWidth, SaluteHeight);
        Vector2 offset = new(left ? -9 : 9, -16);
        if (view != null)
        {
            view.ShowSalute(silk, frame, feet, offset, left);
            return;
        }
        if (left) frame = new Rect2(frame.End.X, 0, -SaluteWidth, SaluteHeight);
        order!.Add((FieldDepth(feet) + .01f, () =>
        {
            var corner = (feet - _camera + offset - frame.Size.Abs() / 2f).Round();
            DrawTextureRectRegion(silk, new Rect2(corner, frame.Size.Abs()), frame);
        }));
    }

    // One atlas for the whole watch. The arm pivots at the elbow, the
    // lantern stays upright, and the two red cords hang below the cage.
    private static ImageTexture PaintSalute()
    {
        using var sheet = Image.CreateEmpty(3 * SaluteWidth, SaluteHeight, false, Image.Format.Rgba8);
        const string ink = "kbwrgaf";
        Color[] colours = [new("#22192c"), new("#703736"), new("#c07a40"), new("#ef4232"),
            new("#ffae38"), new("#ffdf79"), new("#ffffd4")];
        string[] lantern =
        [
            "....a....",
            "...kfk...",
            "...kak...",
            "..kgagk..",
            "...kwk...",
            ".kkgagkk.",
            "kbrgggrbk",
            ".kgafagk.",
            ".kgfffgk.",
            ".kgafagk.",
            "kbrgggrbk",
            ".kkgagkk.",
            "..r...r..",
            ".rb...br.",
            ".b.....r.",
        ];
        for (int i = 0; i < 3; i++)
        {
            int lean = 2 - i, top = lean * 3, grip = top + 18;
            int hand = i * SaluteWidth + 7, tip = hand + lean * 3;
            for (int y = top + 12; y <= grip + 6; y++)
            {
                int x = hand + Mathf.RoundToInt((grip - y) * lean / 2f);
                Box(x - 1, y, 3, 1, 'k');
                Box(x, y, 1, 1, 'w');
            }
            for (int y = 0; y < lantern.Length; y++)
            for (int x = 0; x < lantern[y].Length; x++)
                if (lantern[y][x] != '.') Box(tip + x - 4, top + y, 1, 1, lantern[y][x]);

            for (int dx = 5; dx >= 0; dx--)
            {
                int y = grip + Mathf.RoundToInt((22 - grip) * dx / 5f);
                Box(hand - dx, y - 1, 1, 4, 'k');
                Box(hand - dx, y, 1, 2, 'b');
            }
            Box(hand - 2, grip - 1, 4, 4, 'k');
            Box(hand - 1, grip, 3, 2, 'w');
            Box(hand - 1, grip, 2, 1, 'a');
            Box(hand - 3, grip + 1, 1, 2, 'r');
        }
        return ImageTexture.CreateFromImage(sheet);

        void Box(int x, int y, int width, int height, char c) =>
            sheet.FillRect(new Rect2I(x, y, width, height), colours[ink.IndexOf(c)]);
    }
}

internal sealed partial class TownSpatialView
{
    internal void ShowSalute(Texture2D sheet, Rect2 source, Vector2 feet, Vector2 offset, bool left)
    {
        // As with porter loads, keep the hand just in front of the coat.
        var hand = SpriteOrigin(feet) + _camera.GlobalTransform.Basis.Z * .25f;
        AddBillboard(sheet, source, hand, offset, Colors.White, left, false);
    }
}
