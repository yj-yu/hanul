using System.Runtime.InteropServices;
using Godot;

namespace Hanul.Client;

/// <summary>
/// Draws a great host of soldiers in a handful of draw calls: one multimesh per sprite sheet, each soldier an
/// instance carrying its place, facing, tint and the frame of the sheet to show. The battle switches to it when the
/// field is zoomed out or crowded, which is what lets thousands of men march on a modest machine. It sits behind
/// the battle scene's own drawing, so banners, bars and orders stay on top.
/// </summary>
public sealed partial class CrowdLayer : Node2D
{
    // Each instance: a 2D transform (8 floats), a colour (4) and custom data (4: frame column, row, columns, rows).
    private const int Stride = 16;
    private const int InitialBatchSize = 16;

    private const string ShaderCode = @"
shader_type canvas_item;
varying vec4 cell;
varying vec4 tint;
void vertex() {
    cell = INSTANCE_CUSTOM;
    tint = COLOR;
}
void fragment() {
    vec2 uv = (cell.xy + UV) / max(cell.zw, vec2(1.0));
    COLOR = texture(TEXTURE, uv) * tint;
}";

    private readonly Dictionary<Texture2D, Batch> _batches = new();
    private readonly List<Batch> _order = new();
    private ArrayMesh? _quad;
    private int _frameSize;
    private Vector2 _billboardRight;

    /// <summary>Instances drawn last frame, for the HUD's count and the tests of the switch.</summary>
    public int Drawn { get; private set; }

    public override void _Ready()
    {
        Material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>Starts a frame: every sheet's list is emptied, nothing is drawn until <see cref="Commit"/>.</summary>
    public void Begin(int frameSize, Vector2 billboardRight)
    {
        _billboardRight = billboardRight;
        if (_quad is null || frameSize != _frameSize)
        {
            if (Drawn > 0)
            {
                QueueRedraw();
            }
            _frameSize = frameSize;
            _quad = BuildQuad(frameSize);
            _batches.Clear();
            _order.Clear();
        }

        foreach (Batch batch in _order)
        {
            batch.Count = 0;
        }
    }

    /// <summary>Adds one soldier with their frame and stable palette from the sheet already owned by this battle.</summary>
    public void Add(Texture2D sheet, Vector2 feet, int frame, int palette, bool faceRight, Color tint, float scale = 1f)
    {
        if (!_batches.TryGetValue(sheet, out Batch? batch))
        {
            batch = new Batch(sheet, _quad!, _frameSize);
            _batches[sheet] = batch;
            _order.Add(batch);
        }

        int at = batch.Count * Stride;
        if (at + Stride > batch.Data.Length)
        {
            // Grow the CPU buffer now and allocate the final GPU capacity once at commit.
            Array.Resize(ref batch.Data, batch.Data.Length * 2);
        }

        float[] d = batch.Data;
        float width = faceRight ? scale : -scale;
        d[at] = _billboardRight.X * width;
        d[at + 1] = -_billboardRight.Y * scale;
        d[at + 2] = 0f;
        d[at + 3] = feet.X;
        d[at + 4] = _billboardRight.Y * width;
        d[at + 5] = _billboardRight.X * scale;
        d[at + 6] = 0f;
        d[at + 7] = feet.Y;
        d[at + 8] = tint.R;
        d[at + 9] = tint.G;
        d[at + 10] = tint.B;
        d[at + 11] = tint.A;
        d[at + 12] = frame;
        d[at + 13] = UnitSprites.PaletteRow(palette, (int)batch.Rows);
        d[at + 14] = batch.Columns;
        d[at + 15] = batch.Rows;
        batch.Count++;
    }

    /// <summary>Uploads changed instances and updates the canvas when a sheet appears or disappears.</summary>
    public void Commit()
    {
        int drawn = 0;
        bool visibleSheetsChanged = false;
        foreach (Batch batch in _order)
        {
            drawn += batch.Count;
            batch.UploadIfChanged();
            visibleSheetsChanged |= batch.SetVisibleCount(batch.Count);
        }

        Drawn = drawn;
        // Canvas commands retain the MultiMesh by reference. New transforms and frames only update its buffer.
        if (visibleSheetsChanged)
        {
            QueueRedraw();
        }
    }

    /// <summary>Draws nothing next frame (the battle went back to single sprites).</summary>
    public void Clear()
    {
        foreach (Batch batch in _order)
        {
            batch.Count = 0;
            batch.SetVisibleCount(0);
        }

        Drawn = 0;
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (Batch batch in _order)
        {
            if (batch.Count > 0)
            {
                DrawMultimesh(batch.Mesh, batch.Sheet);
            }
        }
    }

    /// <summary>A frame-sized quad with its feet on the origin: x from -size/2 to size/2, y from -size+1 to 1.</summary>
    private static ArrayMesh BuildQuad(int size)
    {
        float half = size / 2f;
        var vertices = new Vector2[]
        {
            new(-half, -size + 1), new(half, -size + 1), new(half, 1), new(-half, 1),
        };
        var uvs = new Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
        var indices = new int[] { 0, 1, 2, 0, 2, 3 };
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private sealed class Batch
    {
        private int _visibleCount;
        private float[] _uploaded = Array.Empty<float>();

        public Batch(Texture2D sheet, Mesh quad, int frameSize)
        {
            Sheet = sheet;
            Columns = sheet.GetWidth() / (float)frameSize;
            Rows = sheet.GetHeight() / (float)frameSize;
            Mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
                UseColors = true,
                UseCustomData = true,
                Mesh = quad,
            };
        }

        public float Columns { get; }
        public float Rows { get; }

        public Texture2D Sheet { get; }
        public MultiMesh Mesh { get; }

        public float[] Data = new float[Stride * InitialBatchSize];

        public int Count;

        public void UploadIfChanged()
        {
            if (Count == 0)
            {
                return;
            }
            int used = Count * Stride;
            ReadOnlySpan<float> data = Data.AsSpan(0, used);
            if (Count == _visibleCount
                && MemoryMarshal.AsBytes(data).SequenceEqual(MemoryMarshal.AsBytes(_uploaded.AsSpan(0, used))))
            {
                return;
            }

            // Godot requires the full capacity on upload, but the unused tail can never be drawn.
            int capacity = Data.Length / Stride;
            if (Mesh.InstanceCount != capacity)
            {
                Mesh.InstanceCount = capacity;
            }
            Mesh.Buffer = Data;
            if (_uploaded.Length < used)
            {
                _uploaded = new float[Data.Length];
            }
            data.CopyTo(_uploaded);
        }

        public bool SetVisibleCount(int count)
        {
            if (_visibleCount == count)
            {
                return false;
            }

            bool presenceChanged = (_visibleCount > 0) != (count > 0);
            Mesh.VisibleInstanceCount = count;
            _visibleCount = count;
            return presenceChanged;
        }
    }
}
