using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly List<MeshInstance3D> _errandBaskets = [];
    private ArrayMesh? _errandBasketMesh;
    private int _errandBasketsUsed;

    private void BeginErrandBaskets() => _errandBasketsUsed = 0;

    // Called directly after StageSpatialPerson. Use the carrier's actual atlas
    // scale so the grip follows the same sleeve through the room cutaway.
    internal Rect2 PlaceErrandBasket(Vector2 feet, bool left, bool rear, float stride, bool moving)
    {
        Vector3 origin = SpriteOrigin(feet);
        if (_used == 0 || _billboards[_used - 1].Feet != origin) return default;
        float scale = _billboards[_used - 1].PixelSize / UnitSprites.PersonDisplayScale;
        if (_errandBasketsUsed == _errandBaskets.Count)
        {
            var basket = new MeshInstance3D
            {
                Mesh = _errandBasketMesh ??= BuildErrandBasket(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _viewport.AddChild(basket);
            _errandBaskets.Add(basket);
        }

        float swing = moving && !UiFx.Still && !GameOptions.LowGraphics
            ? Mathf.Sin(stride * Mathf.Tau / 24f) : 0f;
        Basis camera = _camera.GlobalTransform.Basis;
        Vector3 side = left ? -camera.X : camera.X;
        Vector3 grip = origin + scale * (side * 4.4f
            + camera.Y * (9.6f + .4f * Mathf.Abs(swing)) + camera.Z * (rear ? -.25f : .48f));

        // Compress the relief in camera depth so the handle can tuck behind a
        // rear sleeve without poking through a nearer walker or the door frame.
        Basis pose = new Basis(side * scale, camera.Y * scale, camera.Z * (.16f * scale))
            * new Basis(Vector3.Back, swing * .10f) * new Basis(Vector3.Right, .38f);
        MeshInstance3D held = _errandBaskets[_errandBasketsUsed++];
        held.Transform = new Transform3D(pose, grip);
        held.Show();

        Vector2 across = new(side.X, side.Z / DepthScale);
        AddContact(feet + across * ((6.4f + .7f * swing) * scale), scale: .41f * scale);
        // Project the bow and wicker separately from the carrier's body.
        Vector2 a = ProjectToView(grip + pose * new Vector3(-1.5f, .7f, 0));
        Vector2 b = ProjectToView(grip + pose * new Vector3(8f, -9f, 0));
        return new Rect2(a, b - a).Abs();
    }

    internal float BasketDepth(Vector2 feet)
    {
        var camera = _camera.GlobalTransform;
        return (camera.Origin - SpriteOrigin(feet)).Dot(camera.Basis.Z);
    }

    private void EndErrandBaskets()
    {
        for (int i = _errandBasketsUsed; i < _errandBaskets.Count; i++)
            _errandBaskets[i].Hide();
    }

    private static ArrayMesh BuildErrandBasket()
    {
        using var mesh = FieldSurface();
        void Piece(float x, float y, float z, float w, float h, float d, Color colour, float turn = 0f) =>
            RackBox(mesh, new(x, y, z), new(w, h, d), colour, turn);

        Color ink = new("#352333"), bark = new("#88452d"), cane = new("#dc8738"), straw = new("#ffda77");
        // A bent willow handle with the pivot at the wrapped grip.
        Piece(1.4f, 0, 0, 4.5f, 1.2f, 1.2f, bark);
        Piece(1.4f, .24f, 0, 4.2f, .73f, 1.3f, straw);
        Piece(-.9f, -2.2f, 0, 1.1f, 4.7f, 1.1f, cane, -.23f);
        Piece(4.4f, -2.2f, 0, 1.1f, 5.4f, 1.1f, cane, .48f);

        // Dark hollow, rolled lip and two offset courses of split willow.
        Piece(2, -6.15f, 0, 7.4f, 3.6f, 3.6f, bark);
        Piece(2, -7.95f, 0, 6.4f, .75f, 3.1f, ink);
        Piece(2, -4.2f, 0, 8.6f, 1.1f, 4.7f, straw);
        Piece(2, -3.65f, 0, 6.7f, .16f, 3.1f, ink);
        for (int row = 0; row < 2; row++)
        for (int i = 0; i < 4; i++)
        {
            float pitch = 1.85f - row * .2f;
            Piece(2 + (i - 1.5f) * pitch, -5.45f - row * 1.4f, 1.85f,
                pitch, 1.35f, .45f, ((i + row) & 1) == 0 ? straw : cane);
        }

        // A turquoise cloth tied to the outside rim, with two unequal tails.
        Color fold = new("#075361"), silk = new("#12dac8"), glint = new("#a3fff0");
        Piece(5.2f, -5.5f, 2.4f, 1.4f, 4f, .9f, fold, -.24f);
        Piece(6.5f, -5.2f, 2.55f, 1.4f, 3.2f, .9f, silk, .49f);
        Piece(4.4f, -3.15f, 2.4f, 2.8f, 1.95f, 1.25f, silk, -.46f);
        Piece(6.8f, -2.85f, 2.4f, 2f, 2.5f, 1.25f, silk, -.56f);
        Piece(5.6f, -3.9f, 2.9f, 1.8f, 1.7f, 1.2f, glint);
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(.43f));
    }
}
