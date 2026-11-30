using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The 4×4 material sheet is split into independently repeating textures when each material is used.</summary>
internal sealed class TerrainMaterialAtlas
{
    private const int Across = 4;
    private const int Cell = 128;
    private const string Path = "res://assets/travel-vistas/terrain-materials-4x4.jpg";
    private const string DetailPath = "res://assets/travel-vistas/terrain-detail-2x2.jpg";
    private const int DetailAcross = 2;
    private const int DetailCell = 256;
    private const int FirstDetail = (int)TerrainMaterial.HeadlandSoil;
    private readonly Image _source;
    private readonly Dictionary<TerrainMaterial, Texture2D> _tiles = new();
    private Image? _detailSource;
    private bool _detailLoaded;

    private TerrainMaterialAtlas(Image source) => _source = source;

    internal static TerrainMaterialAtlas? Load() => LoadGrid(Path, Across * Cell) is { } source
        ? new TerrainMaterialAtlas(source) : null;

    private static Image? LoadGrid(string path, int size)
    {
        Image source = new();
        if (Godot.FileAccess.FileExists(path) && source.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok
            && source.GetWidth() == size && source.GetHeight() == size)
        {
            return source;
        }

        source.Dispose();
        // Exported projects can expose the imported texture without keeping the loose JPEG.
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<Texture2D>(path) is { } texture)
        {
            Image image = texture.GetImage();
            if (image.GetWidth() == size && image.GetHeight() == size
                && (!image.IsCompressed() || image.Decompress() == Error.Ok))
            {
                return image;
            }
            image.Dispose();
        }
        return null;
    }

    internal Texture2D? Of(TerrainMaterial material)
    {
        if (!_tiles.TryGetValue(material, out Texture2D? tile))
        {
            int index = (int)material;
            bool detail = index >= FirstDetail;
            if (detail && !_detailLoaded)
            {
                _detailLoaded = true;
                _detailSource = LoadGrid(DetailPath, DetailAcross * DetailCell);
            }
            Image? sheet = detail ? _detailSource : _source;
            if (sheet is null)
            {
                return null;
            }
            int across = detail ? DetailAcross : Across;
            int pixels = detail ? DetailCell : Cell;
            int cellIndex = detail ? index - FirstDetail : index;
            using Image cell = sheet.GetRegion(new Rect2I(cellIndex % across * pixels, cellIndex / across * pixels, pixels, pixels));
            cell.GenerateMipmaps();
            tile = ImageTexture.CreateFromImage(cell);
            _tiles.Add(material, tile);
        }
        return tile;
    }

    internal static TerrainMaterial? GroundDetail(Terrain terrain) => terrain switch
    {
        Terrain.Coast => TerrainMaterial.HeadlandSoil,
        Terrain.Forest or Terrain.Jungle => TerrainMaterial.ForestFloor,
        Terrain.River => TerrainMaterial.RiverPebbles,
        _ => null,
    };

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
    HeadlandSoil, ForestFloor, MountainTrack, RiverPebbles,
}
