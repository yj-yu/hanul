using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct CliffBand(float Distance, Color Tint);
    private static readonly CliffBand[] RavineProfile =
    {
        new(41f, Colors.Transparent),
        new(48f, new Color("#38393e", 0.20f)),
        new(53f, new Color("#373941", 0.86f)),
        new(63f, new Color("#494e52", 0.72f)),
        new(77f, new Color("#41494b", 0.84f)),
        new(92f, new Color("#596561", 0.76f)),
        new(132f, new Color("#424f50", 0.81f)),
        new(420f, new Color("#2b3742", 0.98f)),
    };
    private static readonly CliffBand[] RidgeProfile =
    {
        new(43f, Colors.Transparent),
        new(52f, new Color("#252936", 0.72f)),
        new(63f, new Color("#4a474e", 0.75f)),
        new(82f, new Color("#5f575b", 0.67f)),
        new(114f, new Color("#3a3d49", 0.88f)),
        new(420f, new Color("#29323e", 0.94f)),
    };
    private static readonly CliffBand[] FlatRiverProfile =
    {
        new(-1.80f, Colors.Transparent),
        new(-1.14f, new Color("#606d60", 0.59f)),
        new(-0.85f, new Color("#3f5557", 0.83f)),
        new(-0.32f, new Color("#64817a", 0.79f)),
        new(0.52f, new Color("#526e72", 0.86f)),
        new(1.00f, new Color("#405a5d", 0.68f)),
        new(1.60f, Colors.Transparent),
    };

    private ArrayMesh? _flatMountainScenery;

    private void DrawFlatMountain(Vector2 offset, FieldRelief relief)
    {
        _flatMountainScenery ??= BakeFlatMountain(relief);
        DrawMesh(_flatMountainScenery, texture: null, transform: new Transform2D(0f, offset));
    }

    private static ArrayMesh BakeFlatMountain(FieldRelief relief)
    {
        // Mountain geometry is fixed for this road. Bake one 2D mesh and translate it with the camera.
        const int stride = 12;
        int steps = (WayWidth + stride - 1) / stride;
        int rows = RavineProfile.Length + RidgeProfile.Length + FlatRiverProfile.Length;
        var points = new Vector2[(steps + 1) * rows];
        var pigments = new Color[points.Length];
        // The final row of each of the three strips starts no quads.
        var triangles = new int[steps * (rows - 3) * 6];
        int vertex = 0;
        int index = 0;
        float valleySide = relief.ValleySide;
        Strip(RavineProfile, (x, across) => Cliff(x, across, valleySide), (band, x) => Shade(band, x, valleySide));
        Strip(RidgeProfile, (x, across) => Cliff(x, across, -valleySide), (band, x) => Shade(band, x, -valleySide));
        Strip(FlatRiverProfile, River, static (band, x) => Shade(band, x, 0f));

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Color] = pigments;
        arrays[(int)Mesh.ArrayType.Index] = triangles;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;

        void Strip(CliffBand[] bands, Func<float, float, Vector2> project, Func<CliffBand, float, Color> tint)
        {
            int start = vertex;
            int width = bands.Length;
            for (int column = 0; column <= steps; column++)
            {
                float x = Math.Min(WayWidth, column * stride);
                for (int row = 0; row < width; row++)
                {
                    CliffBand band = bands[row];
                    points[vertex] = project(x, band.Distance);
                    pigments[vertex++] = tint(band, x);
                    if (column < steps && row + 1 < width)
                    {
                        int point = start + (column * width) + row;
                        triangles[index++] = point;
                        triangles[index++] = point + 1;
                        triangles[index++] = point + width;
                        triangles[index++] = point + 1;
                        triangles[index++] = point + width + 1;
                        triangles[index++] = point + width;
                    }
                }
            }
        }

        Vector2 Cliff(float x, float across, float side)
        {
            float facets = (Mathf.Sin(x * 0.031f) * 4f + Mathf.Cos(x * 0.073f) * 2f)
                * Mathf.SmoothStep(40f, 93f, across);
            return new Vector2(x, Mathf.Clamp(relief.TrailY(x) + side * (across + facets), 0f, WayHeight));
        }

        Vector2 River(float x, float across)
        {
            const float compression = 0.72f;
            float y = Mathf.Lerp(relief.TrailY(x), relief.ValleyStreamCentre(x).Y, compression);
            return new Vector2(x, Mathf.Clamp(y + across * FieldRelief.ValleyStreamHalfWidth(x) * compression, 0f, WayHeight));
        }

        static Color Shade(CliffBand band, float x, float side)
        {
            float shade = 0.95f + 0.12f * Mathf.Sin(x * 0.026f + band.Distance * 0.09f + side);
            return new Color(band.Tint.R * shade, band.Tint.G * shade, band.Tint.B * shade, band.Tint.A);
        }
    }
}
