using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The 4×4 material sheet is split into independently repeating textures when each material is used.</summary>
internal sealed class TerrainMaterialAtlas
{
    private const int Across = 4;
    private const int Cell = 128;
    private const string Path = "res://assets/travel-vistas/terrain-materials-4x4.jpg";
    private readonly Image _source;
    private readonly Dictionary<TerrainMaterial, Texture2D> _tiles = new();

    private TerrainMaterialAtlas(Image source) => _source = source;

    internal static TerrainMaterialAtlas? Load()
    {
        Image source = new();
        if (Godot.FileAccess.FileExists(Path) && source.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(Path)) == Error.Ok
            && source.GetWidth() == Across * Cell && source.GetHeight() == Across * Cell)
        {
            return new TerrainMaterialAtlas(source);
        }

        source.Dispose();
        // Exported projects can expose the imported texture without keeping the loose JPEG.
        if (ResourceLoader.Exists(Path) && ResourceLoader.Load<Texture2D>(Path) is { } texture)
        {
            Image image = texture.GetImage();
            if (image.GetWidth() == Across * Cell && image.GetHeight() == Across * Cell
                && (!image.IsCompressed() || image.Decompress() == Error.Ok))
            {
                return new TerrainMaterialAtlas(image);
            }
            image.Dispose();
        }
        return null;
    }

    internal Texture2D Of(TerrainMaterial material)
    {
        if (!_tiles.TryGetValue(material, out Texture2D? tile))
        {
            int index = (int)material;
            using Image cell = _source.GetRegion(new Rect2I(index % Across * Cell, index / Across * Cell, Cell, Cell));
            cell.GenerateMipmaps();
            tile = ImageTexture.CreateFromImage(cell);
            _tiles.Add(material, tile);
        }
        return tile;
    }

    internal static (TerrainMaterial Ground, TerrainMaterial Road, TerrainMaterial Rock) Palette(Terrain terrain) => terrain switch
    {
        Terrain.Mountain => (TerrainMaterial.Slate, TerrainMaterial.CoolGravel, TerrainMaterial.Slate),
        Terrain.Hills => (TerrainMaterial.Moss, TerrainMaterial.CoolGravel, TerrainMaterial.Granite),
        Terrain.River => (TerrainMaterial.Silt, TerrainMaterial.CoolGravel, TerrainMaterial.Granite),
        Terrain.Coast => (TerrainMaterial.TidalSand, TerrainMaterial.OchreGravel, TerrainMaterial.Sandstone),
        Terrain.Forest => (TerrainMaterial.Woodland, TerrainMaterial.PackedEarth, TerrainMaterial.Granite),
        Terrain.Jungle => (TerrainMaterial.Humus, TerrainMaterial.PackedEarth, TerrainMaterial.Basalt),
        Terrain.Desert => (TerrainMaterial.Dune, TerrainMaterial.OchreGravel, TerrainMaterial.Sandstone),
        Terrain.Steppe => (TerrainMaterial.Steppe, TerrainMaterial.OchreGravel, TerrainMaterial.Basalt),
        _ => (TerrainMaterial.AutumnGrass, TerrainMaterial.PackedEarth, TerrainMaterial.Granite),
    };
}

internal enum TerrainMaterial
{
    Slate, Granite, Sandstone, Basalt,
    PackedEarth, CoolGravel, Paving, OchreGravel,
    Moss, Woodland, Humus, AutumnGrass,
    TidalSand, Silt, Dune, Steppe,
}
