using System.Text.Json;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The painted picture of a scenario's map (made by tools/mappaint) and the region-id picture that lets a shader
/// colour each region's territory by its owner. Found by matching the picture's region list to the world's regions.
/// </summary>
public sealed class CampaignMapArt
{
    private const string Root = "res://assets/maps/";
    private const string OverlayShader = """
        shader_type canvas_item;
        uniform sampler2D owners : filter_nearest, repeat_disable;
        uniform vec2 texel;
        uniform float fill_alpha : hint_range(0.0, 1.0) = 0.24;
        uniform vec4 border : source_color = vec4(0.17, 0.13, 0.09, 0.9);

        int id_at(sampler2D ids, vec2 uv) {
            return int(texture(ids, uv).r * 255.0 + 0.5);
        }

        vec4 owner_of(int id) {
            return texelFetch(owners, ivec2(id, 0), 0);
        }

        void fragment() {
            int id = id_at(TEXTURE, UV);
            vec4 own = owner_of(id);
            vec4 col = vec4(own.rgb, own.a * fill_alpha);
            if (id != 0) {
                int l = id_at(TEXTURE, UV - vec2(texel.x, 0.0));
                int u = id_at(TEXTURE, UV - vec2(0.0, texel.y));
                int r = id_at(TEXTURE, UV + vec2(texel.x, 0.0));
                int d = id_at(TEXTURE, UV + vec2(0.0, texel.y));
                bool edge = (l != 0 && l != id && owner_of(l) != own)
                    || (u != 0 && u != id && owner_of(u) != own)
                    || (r != 0 && r != id && owner_of(r) != own)
                    || (d != 0 && d != id && owner_of(d) != own);
                if (edge) {
                    col = border;
                }
            }
            COLOR = col;
        }
        """;

    private readonly int[] _regionOfId;
    private readonly Image _owners;
    private readonly ImageTexture _ownersTexture;
    private readonly Color[] _lastColors = new Color[256];

    private CampaignMapArt(Sidecar side, ImageTexture picture, ImageTexture ids, int[] regionOfId)
    {
        Picture = picture;
        Ids = ids;
        _regionOfId = regionOfId;
        Scale = (float)side.Scale;
        PixelsPerUnit = (float)side.PixelsPerUnit;
        OriginUnits = new Vector2((float)side.OriginX, (float)side.OriginY);
        Size = new Vector2I(side.Width, side.Height);
        _owners = Image.CreateEmpty(256, 1, false, Image.Format.Rgba8);
        _owners.Fill(Colors.Transparent);
        _ownersTexture = ImageTexture.CreateFromImage(_owners);
        var material = new ShaderMaterial { Shader = new Shader { Code = OverlayShader } };
        material.SetShaderParameter("owners", _ownersTexture);
        material.SetShaderParameter("texel", new Vector2(1f / side.Width, 1f / side.Height));
        Overlay = material;
    }

    /// <summary>The terrain picture.</summary>
    public ImageTexture Picture { get; }

    /// <summary>One texel per picture texel: 0 at sea, otherwise the region's id in the sidecar order plus one.</summary>
    public ImageTexture Ids { get; }

    /// <summary>Draws <see cref="Ids"/> as owner colours with a dark line between different owners.</summary>
    public ShaderMaterial Overlay { get; }

    /// <summary>Fitted picture pixels per map unit at zoom 1, which the scene must use for region points.</summary>
    public float Scale { get; }

    /// <summary>Texels of the picture per map unit.</summary>
    public float PixelsPerUnit { get; }

    /// <summary>Map-unit position of the picture's top-left texel.</summary>
    public Vector2 OriginUnits { get; }

    public Vector2I Size { get; }

    /// <summary>The picture whose regions are exactly the world's, or null when none was painted for them.</summary>
    public static CampaignMapArt? Find(CampaignWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        using DirAccess? dir = DirAccess.Open(Root);
        if (dir is null)
        {
            return null;
        }

        var wanted = new Dictionary<ContentId, int>();
        for (int r = 0; r < world.RegionCount; r++)
        {
            wanted[world.RegionData(r).Id] = r;
        }

        foreach (string file in dir.GetFiles())
        {
            if (!file.EndsWith(".json", StringComparison.Ordinal))
            {
                continue;
            }

            Sidecar? side = ReadSidecar(Root + file);
            if (side is null || side.Regions.Length != wanted.Count)
            {
                continue;
            }

            var regionOfId = new int[side.Regions.Length];
            bool match = true;
            for (int i = 0; i < side.Regions.Length && match; i++)
            {
                match = wanted.TryGetValue(ContentId.Parse(side.Regions[i]), out regionOfId[i]);
            }

            if (!match)
            {
                continue;
            }

            string name = file[..^".json".Length];
            ImageTexture? picture = LoadPng(Root + name + ".png");
            ImageTexture? ids = LoadPng(Root + name + "_ids.png");
            if (picture is null || ids is null)
            {
                continue;
            }

            return new CampaignMapArt(side, picture, ids, regionOfId);
        }

        return null;
    }

    /// <summary>Recolours the owner table; <paramref name="colourOf"/> maps a world region index to its owner's colour.</summary>
    public void SetOwners(Func<int, Color?> colourOf)
    {
        ArgumentNullException.ThrowIfNull(colourOf);
        bool changed = false;
        for (int i = 0; i < _regionOfId.Length && i < 255; i++)
        {
            Color colour = colourOf(_regionOfId[i]) ?? Colors.Transparent;
            if (colour == _lastColors[i + 1])
            {
                continue;
            }

            _lastColors[i + 1] = colour;
            _owners.SetPixel(i + 1, 0, colour);
            changed = true;
        }

        if (changed)
        {
            _ownersTexture.Update(_owners);
        }
    }

    private static Sidecar? ReadSidecar(string path)
    {
        string json = Godot.FileAccess.GetFileAsString(path);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Sidecar>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad map sidecar {path}: {error.Message}");
            return null;
        }
    }

    private static ImageTexture? LoadPng(string path)
    {
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            return null;
        }

        var image = new Image();
        Error error = image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not decode map picture {path}: {error}");
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }

    private sealed record Sidecar(int Version, string Scenario, double OriginX, double OriginY, double PixelsPerUnit, double Scale, int Width, int Height, string[] Regions);
}
