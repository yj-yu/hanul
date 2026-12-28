using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float MooringHeight = 20f;
    private static float MooringScale(bool home) => home ? 1.4f : 1f;
    private ArrayMesh? _seaBuoy, _portBuoy, _homePennant, _buoyWash;
    private BoxMesh? _buoyLantern;

    internal Vector2 MooringTop(Vector2 at, bool home) =>
        ProjectToView(Spatial(at, MooringHeight * MooringScale(home)));

    // One batch per shape across the anchorage. The field clears these with the
    // shore, leaving the meshes ready for the next voyage. No collision bodies.
    internal void BuildMoorings(IEnumerable<(Vector2 At, bool ToSea, bool Home)> marks)
    {
        var sea = new List<Transform3D>();
        var ports = new List<Transform3D>();
        var home = new List<Transform3D>();
        var lamps = new List<Transform3D>();
        var wash = new List<Transform3D>();
        foreach (var mark in marks)
        {
            var scale = Basis.Identity.ScaledLocal(Vector3.One * MooringScale(mark.Home));
            var buoy = new Transform3D(scale, Spatial(mark.At));
            (mark.ToSea ? sea : ports).Add(buoy);
            wash.Add(buoy);
            if (mark.Home) home.Add(buoy);
            // The last anchorage can itself be at sea. Keep its pointed top
            // and hang the return light below it, in place of a harbour roof.
            if (!mark.ToSea || mark.Home)
                lamps.Add(buoy.TranslatedLocal(Vector3.Up * (mark.ToSea ? 8.5f : 13.2f)));
        }
        if (wash.Count == 0) return;
        if (sea.Count > 0) AddFieldInstances(_seaBuoy ??= MakeBuoy(true), sea, castShadows: false);
        if (ports.Count > 0) AddFieldInstances(_portBuoy ??= MakeBuoy(false), ports, castShadows: false);
        if (home.Count > 0) AddFieldInstances(_homePennant ??= HomePennant(), home, castShadows: false);
        if (lamps.Count > 0)
        {
            // BeginFrame lights the same paper as the bridge lamps at night.
            _buoyLantern ??= new BoxMesh { Size = new(4.4f, 4.6f, 4.4f), Material = _lanternPaper };
            AddFieldInstances(_buoyLantern, lamps, castShadows: false);
        }
        AddFieldInstances(_buoyWash ??= BuoyWash(), wash, castShadows: false);
    }

    private static ArrayMesh MakeBuoy(bool sea)
    {
        using var frame = FieldSurface();
        Color ink = new("#34252b"), wood = new("#955533"), rope = new("#edba71");
        Color colour = new(sea ? "#19c5b6" : "#f05922");
        void Block(float y, float width, float height, Color tint) =>
            RackBox(frame, Vector3.Up * y, new(width, height, width), tint);

        // Two lashed floats, a cross board, and a painted spar.
        foreach (int side in new[] { -1, 1 })
        {
            RackBox(frame, new(0, .7f, side * 2.7f), new(10f, 2.7f, 3.3f), wood);
            RackBox(frame, new(side * 3.15f, 2.2f, 0), new(1.1f, 1.3f, 9.3f), rope);
        }
        Block(2.8f, 5.7f, 1.55f, ink);
        Block(7.2f, 2.35f, 9f, wood);
        Block(4.2f, 3.3f, 1.4f, colour);
        Block(5.4f, 2.95f, .9f, rope);
        Block(10.7f, 5.8f, 1.05f, ink);
        if (sea)
        {
            // A diamond and a pale belt read the same way from either side.
            Block(12.1f, 4.1f, 2f, new("#175467"));
            Block(14.3f, 6.6f, 2.6f, colour);
            Block(16f, 7.5f, 1.1f, new("#c8fff0"));
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = new Basis(Vector3.Up, i * Mathf.Pi / 2f) * new Vector3(-3.7f, 16.5f, 3.7f);
                Vector3 b = new(a.Z, a.Y, -a.X);
                frame.SetColor(i % 2 == 0 ? colour : new Color("#198a93"));
                frame.AddVertex(a);
                frame.AddVertex(b);
                frame.AddVertex(Vector3.Up * MooringHeight);
            }
        }
        else
        {
            // A low tiled lantern roof and orange braces mark a landing.
            foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
                RackBox(frame, new(x * 2.27f, 13.2f, z * 2.27f), new(.95f, 5f, .95f), colour);
            Block(15.9f, 8.6f, 1.15f, ink);
            Block(17.2f, 7.1f, 1.6f, colour);
            Block(18.5f, 4.8f, 1f, new("#a83224"));
            Block(MooringHeight - .5f, 2.4f, 1f, rope);
        }
        frame.GenerateNormals();
        return FinishFieldSurface(frame, RackMaterial(.32f));
    }

    private static ArrayMesh HomePennant()
    {
        using var flags = FieldSurface();
        Color red = new("#e04426"), gold = new("#ffcf55");
        // The same split pennant as the traveller's mast, bent around the
        // staff so one fold stays visible even when the tails are edge-on.
        Vector3 root = new(0f, 17f, 0f), turn = new(-4.8f, 16.7f, -3.6f);
        Vector3 notch = new(-7.4f, 17.2f, -2.7f);
        Vector3 edge = Vector3.Up * 2.35f;
        ColoredQuad(flags, root - edge, turn - edge, root + edge, turn + edge, red);
        ColoredQuad(flags, turn, notch, turn + edge, notch + new Vector3(-3.2f, 2.6f, 1.6f), gold);
        ColoredQuad(flags, turn - edge, notch + new Vector3(-3.2f, -2.1f, 1.6f), turn, notch, red);
        flags.GenerateNormals();
        return FinishFieldSurface(flags, RackMaterial(.43f));
    }

    private static ArrayMesh BuoyWash()
    {
        using var water = FieldSurface();
        Color shade = new("#0b3044", .49f), foam = new(BoatWakeFoam, .68f);
        const int sides = 16;
        for (int i = 0; i < sides; i++)
        {
            Vector3 a = Rim(i), b = Rim(i + 1);
            Vector3 origin = Vector3.Up * .12f;
            water.SetColor(shade);
            water.AddVertex(origin);
            water.AddVertex(origin + a * 6f);
            water.AddVertex(origin + b * 6f);
            if (i % 4 != 1)
                ColoredQuad(water, origin + a * 6f, origin + b * 6f, origin + a * 7.2f, origin + b * 7.2f, foam);
        }
        return FinishFieldSurface(water, RippleMaterial(Colors.White));

        static Vector3 Rim(int i)
        {
            float angle = Mathf.Tau * i / sides;
            return new(Mathf.Cos(angle), 0f, Mathf.Sin(angle) * .92f);
        }
    }
}
