using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly Dictionary<(string Color, TerrainMaterial Texture), ArrayMesh> _caveRockTextures = new();

    private ArrayMesh PreviewCaveRock(string tone, TerrainMaterial tile)
    {
        var key = (tone, tile);
        if (_caveRockTextures.TryGetValue(key, out ArrayMesh? dressed))
        {
            return dressed;
        }

        ArrayMesh original = CliffRock(tone);
        if (MaterialTile(tile) is not { } texture || original.SurfaceGetMaterial(0) is not ShaderMaterial surface)
        {
            return original;
        }

        dressed = (ArrayMesh)original.Duplicate();
        var material = (ShaderMaterial)surface.Duplicate();
        material.SetShaderParameter("rock_albedo", texture);
        material.SetShaderParameter("textured", true);
        material.SetShaderParameter("texture_weight", 0.86f);
        dressed.SurfaceSetMaterial(0, material);
        _caveRockTextures.Add(key, dressed);
        return dressed;
    }
}
