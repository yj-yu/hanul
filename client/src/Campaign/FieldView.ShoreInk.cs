using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly (float Depth, Color Pigment)[] TidalBeach =
    {
        (-19f, Colors.Transparent),
        (-12f, new Color("#b8a279", 0.50f)),
        (-6f, new Color("#a69170", 0.84f)),
        (0f, new Color("#788d7c", 0.87f)),
        (7f, new Color("#69a195", 0.75f)),
        (19f, new Color("#4a928f", 0.57f)),
        (36f, new Color("#327c85", 0.34f)),
        (61f, Colors.Transparent),
    };

    private static readonly (float Depth, Color Pigment)[] Breakers =
    {
        (-0.5f, Colors.Transparent),
        (0.6f, new Color("#e3e8ca", 0.73f)),
        (1.9f, new Color("#c7dfd3", 0.53f)),
        (4.2f, Colors.Transparent),
        (9f, Colors.Transparent),
        (11f, new Color("#afcdc5", 0.36f)),
        (14f, Colors.Transparent),
    };

    private static readonly (float Depth, Color Pigment)[] SeaMist =
    {
        (-120f, Colors.Transparent),
        (-92f, new Color("#aebfbb", 0.06f)),
        (-63f, new Color("#aebfbb", 0.14f)),
        (-39f, new Color("#b5c6c1", 0.24f)),
        (-11f, new Color("#bacbc8", 0.37f)),
        (16f, new Color("#b9cbca", 0.46f)),
        (38f, new Color("#acc2c2", 0.37f)),
        (62f, new Color("#a2babc", 0.18f)),
        (90f, Colors.Transparent),
    };

    private (ArrayMesh Sand, ArrayMesh Beach, ArrayMesh Foam)? _flatShore;
    private (Vector2 Centre, Texture2D? Tile, int Draws, ArrayMesh? Mesh)? _flatShoreWater;
    private ArrayMesh? _flatSeaMist;
    private ArrayMesh? _flatSeaArch;
    private static readonly Lazy<Texture2D?> SeaArchGrain =
        new(() => LoadSurfaceGrain(TerrainMaterialAtlas.Load()?.Of(TerrainMaterial.Sandstone)));

    private void DrawFlatShore(Vector2 centre, Vector2 radii, Vector2 offset)
    {
        _flatShore ??= (BakeShoreFill(EllipseOutline, Vector2.Zero, radii + new Vector2(8f, 6f), texture: null),
            BakeShoreStrip(centre.X, radii, TidalBeach, foam: false),
            BakeShoreStrip(centre.X, radii, Breakers, foam: true));
        var shore = _flatShore.Value;
        if (_flatShoreWater is not { } water || water.Centre != centre || water.Tile != _waterTile)
        {
            water = (centre, _waterTile, 0, null);
        }
        // Keep the water texture in world space. Avoid mesh uploads while the tide is changing every few draws.
        if (water.Mesh is null && ++water.Draws == 4)
        {
            Vector2[] outline = water.Tile is null ? EllipseOutline : TexturedEllipseOutline;
            water.Mesh = BakeShoreFill(outline, centre, radii, water.Tile);
        }
        _flatShoreWater = water;

        var transform = new Transform2D(0f, offset + centre);
        DrawMesh(shore.Sand, texture: null, transform: transform, modulate: new Color("#aa9b78"));
        if (water.Mesh is { } surface)
        {
            DrawMesh(surface, water.Tile, transform, water.Tile is null ? new Color("#477f86") : new Color("#9dd7cf"));
        }
        else if (water.Tile is { } tile)
        {
            DrawTexturedEllipse(centre + offset, radii, tile, new Color("#9dd7cf"));
        }
        else
        {
            DrawEllipse(centre + offset, radii, new Color("#477f86"));
        }

        Vector2 at = offset + new Vector2(0f, centre.Y);
        DrawMesh(shore.Beach, texture: null, transform: new Transform2D(0f, at));
        float swell = GameOptions.LowGraphics || UiFx.Still ? 0f : Mathf.Sin(_time * 0.79f) * 1.8f;
        DrawMesh(shore.Foam, texture: null, transform: new Transform2D(0f, at + new Vector2(0f, swell)));
    }

    private static ArrayMesh BakeShoreFill(Vector2[] outline, Vector2 centre, Vector2 radii, Texture2D? texture)
    {
        var points = new Vector2[outline.Length];
        Vector2[]? uv = texture is null ? null : new Vector2[outline.Length];
        Vector2 textureSize = texture?.GetSize() ?? Vector2.One;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = outline[i] * radii;
            if (uv is not null)
            {
                uv[i] = (centre + points[i]) / textureSize;
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Index] = Geometry2D.TriangulatePolygon(points);
        if (uv is not null)
        {
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
        }
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void DrawFlatSeaMist(Vector2 offset)
    {
        if (_seaMist <= 0f || !_waySea || _seas.Count == 0)
        {
            return;
        }

        (Vector2 centre, Vector2 radii) = _seas[0];
        ArrayMesh mesh = _flatSeaMist ??= BakeShoreStrip(centre.X, radii, SeaMist, foam: false, mist: true);
        float drift = GameOptions.LowGraphics || UiFx.Still ? 0f : Mathf.Sin(_time * 0.34f) * 5f;
        Vector2 at = offset + new Vector2(0f, centre.Y + drift);
        DrawMesh(mesh, texture: null, transform: new Transform2D(0f, at), modulate: new Color(1f, 1f, 1f, _seaMist));
    }

    private void OrderFlatShoreArches(List<(float Y, Action Draw)> order, Vector2 offset)
    {
        if (SpatialActive || !_waySea || _seas.Count == 0)
        {
            return;
        }

        (Vector2 centre, Vector2 radii) = _seas[0];
        Place(TownSpatialView.CoastalWestArchBend, 1f);
        Place(TownSpatialView.CoastalEastArchBend, 0.86f);

        void Place(float bend, float scale)
        {
            // Keep both silhouettes on the same rock feet at high and low tide.
            Vector2 foot = centre + Vector2.FromAngle(-Mathf.Pi / 2f + bend) * radii * TownSpatialView.CoastalArchWaterline;
            if (!InView(foot, 60f))
            {
                return;
            }

            ArrayMesh arch = _flatSeaArch ??= BakeFlatSeaArch();
            Texture2D? grain = SeaArchGrain.Value;
            var transform = new Transform2D(0f, Vector2.One * scale, 0f, (foot + offset).Round());
            order.Add((FieldDepth(foot), () => DrawMesh(arch, grain, transform)));
        }
    }

    private static ArrayMesh BakeFlatSeaArch()
    {
        const int slices = 24;
        const int bands = 5;
        const int faces = slices * (bands - 1);
        const int contactSteps = 12;
        const int contactVertices = (contactSteps + 1) * 2;
        var points = new Vector2[contactVertices + faces * 4];
        var colors = new Color[points.Length];
        var uv = new Vector2[points.Length];
        var indices = new int[contactSteps * 6 + faces * 6];
        Color[] stone = { new("#524a4b"), new("#837267"), new("#b3a084"), new("#baa88d") };
        var wetStone = new Color("#425a55");
        var waterMarks = new Color("#7a8768");
        PutFootContact(0, 0f);
        PutFootContact(1, Mathf.Pi);
        int face = 0;
        for (int slice = 0; slice < slices; slice++)
        {
            float first = Mathf.Pi * slice / slices;
            float next = Mathf.Pi * (slice + 1) / slices;
            float angle = (first + next) * 0.5f;
            float light = 0.86f + 0.12f * Mathf.Sin(angle) - 0.09f * Mathf.Cos(angle);
            for (int band = 0; band < bands - 1; band++, face++)
            {
                int v = contactVertices + face * 4;
                points[v] = Rim(first, band);
                points[v + 1] = Rim(next, band);
                points[v + 2] = Rim(first, band + 1);
                points[v + 3] = Rim(next, band + 1);
                float grain = ((slice * 7 + band * 13) % 11 - 5) * 0.012f;
                Color lit = stone[band].Darkened(Mathf.Max(0f, 1f - light));
                Color tint = grain >= 0f ? lit.Lightened(grain) : lit.Darkened(-grain);
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector2 point = points[v + corner];
                    // Project the 3D coast's sandstone grain through the arch in a single draw.
                    uv[v + corner] = (point + new Vector2(42f, 54f)) / new Vector2(84f, 60f);
                    float dry = Mathf.SmoothStep(1f, 15f, -point.Y);
                    float streak = 1f - Mathf.SmoothStep(1.6f, 5.8f, Mathf.Abs(point.Y + 9f));
                    colors[v + corner] = wetStone.Lerp(tint, 0.18f + dry * 0.82f).Lerp(waterMarks, streak * 0.27f);
                }
                int index = contactSteps * 6 + face * 6;
                indices[index] = v;
                indices[index + 1] = v + 1;
                indices[index + 2] = v + 2;
                indices[index + 3] = v + 2;
                indices[index + 4] = v + 1;
                indices[index + 5] = v + 3;
            }
        }
        return ShoreMesh(points, colors, indices, uv);

        void PutFootContact(int foot, float angle)
        {
            int v = foot * (contactSteps + 1);
            Vector2 centre = (Rim(angle, 0) + Rim(angle, bands - 1)) * 0.5f + Vector2.Down;
            var shadow = new Color("#173f49", 0.58f);
            points[v] = centre;
            colors[v] = shadow;
            for (int i = 0; i < contactSteps; i++)
            {
                int next = v + 1 + i;
                points[next] = centre + Vector2.FromAngle(i * Mathf.Tau / contactSteps) * new Vector2(16f, 5f);
                colors[next] = new Color(shadow, 0f);
                int triangle = (foot * contactSteps + i) * 3;
                indices[triangle] = v;
                indices[triangle + 1] = next;
                indices[triangle + 2] = v + 1 + (i + 1) % contactSteps;
            }
        }

        static Vector2 Rim(float angle, int band)
        {
            float rough = Mathf.Sin(angle * 6.3f) * 0.043f + Mathf.Sin(angle * 12.7f) * 0.012f;
            float radius = Mathf.Lerp(0.57f, 1f, band / (bands - 1f)) + rough;
            float x = 37f * (Mathf.Cos(angle) * radius + Mathf.Sin(angle) * 0.10f);
            float y = -49f * Mathf.Sin(angle) * radius;
            return new Vector2(x, y).Round();
        }
    }
    private static ArrayMesh BakeShoreStrip(float centre, Vector2 radii, (float Depth, Color Pigment)[] bands, bool foam, bool mist = false)
    {
        // The ground and foam share the gameplay ellipse. Tint the shallow water without moving the path or the bank.
        const int step = 15;
        int columns = (WayWidth + step - 1) / step + 1;
        int rows = bands.Length;
        var points = new Vector2[columns * rows];
        var colors = new Color[points.Length];
        var indices = new int[(columns - 1) * (rows - 1) * 6];
        int index = 0;
        for (int column = 0; column < columns; column++)
        {
            float x = Math.Min(WayWidth, column * step);
            float u = (x - centre) / radii.X;
            float edge = -radii.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
            float drift = 1.3f * Mathf.Sin(x * 0.037f) + 0.7f * Mathf.Sin(x * 0.119f);
            float breakup = Mathf.Sin(x * 0.055f) * Mathf.Cos(x * 0.019f);
            float density = 0.87f + breakup * 0.13f;
            float secondBreak = 0f;
            float secondDrift = 0f;
            if (foam)
            {
                // The next breaker crests in different places from the foam already washing ashore.
                density = Mathf.SmoothStep(-0.36f, 0.61f, breakup);
                float offshore = Mathf.Sin(x * 0.039f + 1.3f) * Mathf.Cos(x * 0.016f - 0.8f);
                secondBreak = Mathf.SmoothStep(-0.49f, 0.55f, offshore);
                secondDrift = 1.2f * Mathf.Sin(x * 0.061f - 0.9f);
            }
            if (mist)
            {
                // Long banks break into gaps and drift inland at different points along the shore.
                float bank = Mathf.Sin(x * 0.017f + 0.4f) * Mathf.Cos(x * 0.008f);
                drift += bank * 14f + Mathf.Sin(x * 0.031f) * 5f;
                density = 0.43f + Mathf.SmoothStep(-0.65f, 0.68f, bank * 0.80f + breakup * 0.2f) * 0.57f;
            }
            for (int row = 0; row < rows; row++)
            {
                int v = column * rows + row;
                (float depth, Color tint) = bands[row];
                bool outerFoam = foam && depth >= 9f;
                points[v] = new Vector2(x, edge + depth + drift + (outerFoam ? secondDrift : 0f));
                colors[v] = new Color(tint, tint.A * (outerFoam ? secondBreak : density));
                if (column < columns - 1 && row < rows - 1)
                {
                    indices[index++] = v;
                    indices[index++] = v + 1;
                    indices[index++] = v + rows;
                    indices[index++] = v + rows;
                    indices[index++] = v + 1;
                    indices[index++] = v + rows + 1;
                }
            }
        }

        return ShoreMesh(points, colors, indices);
    }

    private static ArrayMesh ShoreMesh(Vector2[] points, Color[] colors, int[] indices, Vector2[]? uv = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        if (uv is not null)
        {
            arrays[(int)Mesh.ArrayType.TexUV] = uv;
        }
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
