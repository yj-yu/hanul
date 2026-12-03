using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly (float Across, float Cover)[] RoadBands =
    {
        (-1f, 0f), (-0.82f, 0.17f), (-0.61f, 0.62f), (-0.36f, 0.91f),
        (0f, 0.77f),
        (0.36f, 0.91f), (0.61f, 0.62f), (0.82f, 0.17f), (1f, 0f),
    };

    private readonly Dictionary<Vector2[], FlatRoadSurface> _flatRoadSurfaces = new();
    private ImageTexture? _flatRoadGrain;
    private readonly record struct FlatRoadSurface(float Width, float Cover, bool Tracks, bool Sandy, ArrayMesh Mesh);

    private void DrawRoadSurface(Vector2[] road, Vector2 offset, float width, float cover, bool tracks, bool sandy = false)
    {
        if (road.Length < 2)
        {
            return;
        }
        if (!_flatRoadSurfaces.TryGetValue(road, out FlatRoadSurface surface)
            || surface.Width != width || surface.Cover != cover || surface.Tracks != tracks || surface.Sandy != sandy)
        {
            UpdateDecorationGround();
            _flatRoadGrain ??= LoadSurfaceGrain(_ground?.Tile("road"));
            Vector2 repeat = _flatRoadGrain?.GetSize() ?? new Vector2(128f, 128f);
            surface = new FlatRoadSurface(width, cover, tracks, sandy, BakeRoadSurface(road, width, cover, tracks, sandy, repeat));
            _flatRoadSurfaces[road] = surface;
        }

        DrawMesh(surface.Mesh, _flatRoadGrain, new Transform2D(0f, offset));
    }

    private ArrayMesh BakeRoadSurface(Vector2[] road, float width, float cover, bool tracks, bool sandy, Vector2 repeat)
    {
        var samples = new List<Vector2> { road[0] };
        // Way layouts already supply winding control points. Dense sampling is useful on mountain passes and local roads.
        float sampleSpacing = OnWay && !_wayCliffs ? 8f : 5f;
        for (int i = 1; i < road.Length; i++)
        {
            int steps = Mathf.CeilToInt(road[i - 1].DistanceTo(road[i]) / sampleSpacing);
            for (int step = 1; step <= steps; step++)
            {
                samples.Add(road[i - 1].Lerp(road[i], step / (float)steps));
            }
        }

        int rows = RoadBands.Length;
        var points = new Vector2[samples.Count * rows];
        var colors = new Color[points.Length];
        var uv = new Vector2[points.Length];
        var indices = new int[(samples.Count - 1) * (rows - 1) * 6];
        Color soil = sandy
            ? _decorationGround.Lerp(new Color("#b6a383"), 0.82f)
            : _decorationGround.Lerp(new Color("#978366"), tracks ? 0.69f : 0.59f);
        Color verge = _decorationGround.Lerp(soil, 0.52f).Darkened(0.08f);
        int index = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            Vector2 at = samples[i];
            Vector2 across = (samples[Math.Min(i + 1, samples.Count - 1)] - samples[Math.Max(0, i - 1)]).Normalized().Orthogonal();
            float drift = Mathf.Sin(at.X * 0.16f + at.Y * 0.11f) * 0.58f;
            float left = Mathf.Sin(at.X * 0.27f + at.Y * 0.2f);
            float right = Mathf.Sin(at.X * 0.24f - at.Y * 0.19f + 1.9f);
            float rut = Mathf.Sin(at.X * 0.093f + at.Y * 0.14f);
            for (int row = 0; row < rows; row++)
            {
                int v = i * rows + row;
                (float side, float weight) = RoadBands[row];
                float fringe = side < 0f ? left : right;
                float half = width * 0.5f + 3.4f + fringe * 1.6f * Mathf.Abs(side);
                points[v] = at + across * (side * half + drift);
                uv[v] = points[v] / repeat;
                float open = Mathf.SmoothStep(0.25f, 0.93f, Mathf.Abs(side));
                Color tint = soil.Lerp(verge, open * 0.79f);
                if (tracks && (row == 3 || row == 5))
                {
                    tint = tint.Darkened(0.13f + rut * 0.045f);
                }
                float alpha = cover * weight * (0.95f + rut * 0.06f - open * fringe * 0.17f);
                colors[v] = new Color(tint, Mathf.Clamp(alpha, 0f, 1f));

                if (i + 1 == samples.Count || row + 1 == rows)
                {
                    continue;
                }
                indices[index++] = v;
                indices[index++] = v + 1;
                indices[index++] = v + rows;
                indices[index++] = v + 1;
                indices[index++] = v + rows + 1;
                indices[index++] = v + rows;
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static ImageTexture? LoadSurfaceGrain(Texture2D? texture)
    {
        using Image? source = texture?.GetImage();
        if (source is null || source.IsEmpty() || (source.IsCompressed() && source.Decompress() != Error.Ok))
        {
            return null;
        }

        source.ClearMipmaps();
        source.Convert(Image.Format.Rgba8);
        byte[] data = source.GetData();
        for (int at = 0; at < data.Length; at += 4)
        {
            int luminance = (data[at] + data[at + 1] * 2 + data[at + 2]) / 4;
            byte value = (byte)Math.Clamp(225 + (luminance - 96) * 2, 0, 255);
            data[at] = data[at + 1] = data[at + 2] = value;
            data[at + 3] = 255;
        }

        using Image grain = Image.CreateFromData(source.GetWidth(), source.GetHeight(), false, Image.Format.Rgba8, data);
        return ImageTexture.CreateFromImage(grain);
    }
}
