using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Splits terrain atlases into independent textures when each material is used.</summary>
internal sealed class TerrainMaterialAtlas
{
    private const int Across = 4;
    private const int Cell = 128;
    private const string Path = "res://assets/travel-vistas/terrain-materials-4x4.jpg";
    private const string DetailPath = "res://assets/travel-vistas/terrain-detail-2x2.jpg";
    private const string OpenLandPath = "res://assets/travel-vistas/terrain-open-land-2x2.jpg";
    private const string WaterlinePath = "res://assets/travel-vistas/terrain-waterline-2x2.jpg";
    private const string CavePath = "res://assets/travel-vistas/terrain-cave-stone-2x2.jpg";
    private const string VergePath = "res://assets/travel-vistas/terrain-painted-verges-2x2.jpg";
    private const string IllustratedPath = "res://assets/travel-vistas/terrain-illustrated-ground-2x2.jpg";
    private const string ArchitecturePath = "res://assets/travel-vistas/architecture-painted-materials-2x2.jpg";
    private const string PaintedCoastPath = "res://assets/travel-vistas/terrain-painted-coast-2x2.jpg";
    private const int DetailAcross = 2;
    private const int DetailCell = 256;
    private const int FirstDetail = (int)TerrainMaterial.HeadlandSoil;
    private const int FirstOpenLand = (int)TerrainMaterial.AlpineScree;
    private const int FirstWaterline = (int)TerrainMaterial.CoastalShingle;
    private const int FirstCave = (int)TerrainMaterial.CaveLimestone;
    private const int FirstVerge = (int)TerrainMaterial.PaintedFoothill;
    private const int FirstIllustrated = (int)TerrainMaterial.IllustratedRiverGrass;
    private const int FirstArchitecture = (int)TerrainMaterial.PaintedPlaster;
    private const int FirstPaintedCoast = (int)TerrainMaterial.PaintedCoastalSand;
    // Textures are immutable after upload. Towns, fields, and room previews can share them.
    private static readonly Lazy<TerrainMaterialAtlas?> Shared = new(Load);

    private Image? _source;
    private readonly Dictionary<TerrainMaterial, Texture2D> _tiles = new();
    private readonly Dictionary<int, Image?> _detailSheets = new();

    private TerrainMaterialAtlas(Image source) => _source = source;

    internal static Texture2D? Tile(TerrainMaterial material) => Shared.Value?.Of(material);

    private static TerrainMaterialAtlas? Load() => LoadGrid(Path, Across * Cell) is { } source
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

    private Texture2D? Of(TerrainMaterial material)
    {
        if (!_tiles.TryGetValue(material, out Texture2D? tile))
        {
            int index = (int)material;
            int first = index switch
            {
                >= FirstPaintedCoast => FirstPaintedCoast,
                >= FirstArchitecture => FirstArchitecture,
                >= FirstIllustrated => FirstIllustrated,
                >= FirstVerge => FirstVerge,
                >= FirstCave => FirstCave,
                >= FirstWaterline => FirstWaterline,
                >= FirstOpenLand => FirstOpenLand,
                >= FirstDetail => FirstDetail,
                _ => 0,
            };
            int across = first == 0 ? Across : DetailAcross;
            int cellIndex = index - first;
            if ((uint)cellIndex >= (uint)(across * across))
            {
                return null;
            }

            Image? sheet = first == 0 ? _source : DetailSheet(first);
            if (sheet is null)
            {
                return material switch
                {
                    TerrainMaterial.CoastalShingle => Of(TerrainMaterial.CoolGravel),
                    TerrainMaterial.RiverbankSilt => Of(TerrainMaterial.RiverPebbles),
                    TerrainMaterial.ForestDuff => Of(TerrainMaterial.ForestFloor),
                    TerrainMaterial.PaintedFoothill => Of(TerrainMaterial.MeadowEarth),
                    TerrainMaterial.PaintedRiverbank => Of(TerrainMaterial.RiverPebbles),
                    TerrainMaterial.PaintedShingle => Of(TerrainMaterial.CoastalShingle),
                    TerrainMaterial.IllustratedRiverGrass => Of(TerrainMaterial.Silt),
                    TerrainMaterial.IllustratedRiverGravel => Of(TerrainMaterial.CoolGravel),
                    TerrainMaterial.IllustratedForestDuff => Of(TerrainMaterial.ForestDuff),
                    TerrainMaterial.IllustratedMeadow => Of(TerrainMaterial.MeadowEarth),
                    TerrainMaterial.PaintedCoastalSand => Of(TerrainMaterial.TidalSand),
                    TerrainMaterial.PaintedCoastalGrass => Of(TerrainMaterial.HeadlandSoil),
                    TerrainMaterial.PaintedCoastalGravel => Of(TerrainMaterial.OchreGravel),
                    TerrainMaterial.PaintedCoastalSchist => Of(TerrainMaterial.Sandstone),
                    _ => null,
                };
            }
            int pixels = TileSize(first);
            using Image cell = sheet.GetRegion(new Rect2I(cellIndex % across * pixels, cellIndex / across * pixels, pixels, pixels));
            cell.GenerateMipmaps();
            tile = ImageTexture.CreateFromImage(cell);
            _tiles.Add(material, tile);
            ReleaseCompletedSheet(first, across, sheet);
        }
        return tile;
    }

    private void ReleaseCompletedSheet(int first, int across, Image sheet)
    {
        // Each Tile owns its mipmapped GPU data. Once all cells are uploaded the decoded atlas is redundant.
        for (int index = first; index < first + across * across; index++)
        {
            if (!_tiles.ContainsKey((TerrainMaterial)index))
            {
                return;
            }
        }

        if (first == 0)
        {
            _source = null;
        }
        else
        {
            _detailSheets.Remove(first);
        }
        sheet.Dispose();
    }

    private Image? DetailSheet(int first)
    {
        if (!_detailSheets.TryGetValue(first, out Image? sheet))
        {
            string path = first switch
            {
                FirstPaintedCoast => PaintedCoastPath,
                FirstArchitecture => ArchitecturePath,
                FirstIllustrated => IllustratedPath,
                FirstVerge => VergePath,
                FirstCave => CavePath,
                FirstWaterline => WaterlinePath,
                FirstOpenLand => OpenLandPath,
                _ => DetailPath,
            };
            int pixels = TileSize(first);
            sheet = LoadGrid(path, DetailAcross * pixels);
            _detailSheets.Add(first, sheet);
        }
        return sheet;
    }

    private static int TileSize(int first) => first is 0 or FirstIllustrated or FirstPaintedCoast ? Cell : DetailCell;

    internal static TerrainMaterial? GroundDetail(Terrain terrain) => terrain switch
    {
        Terrain.Coast => TerrainMaterial.PaintedCoastalGrass,
        Terrain.Forest => TerrainMaterial.IllustratedForestDuff,
        Terrain.Jungle => TerrainMaterial.ForestFloor,
        Terrain.River => TerrainMaterial.PaintedRiverbank,
        Terrain.Hills => TerrainMaterial.PaintedFoothill,
        Terrain.Mountain => TerrainMaterial.AlpineScree,
        Terrain.Desert => TerrainMaterial.WindblownSand,
        Terrain.Steppe => TerrainMaterial.SteppeStubble,
        Terrain.Plain => TerrainMaterial.IllustratedMeadow,
        _ => null,
    };

    internal static (TerrainMaterial Ground, TerrainMaterial Road, TerrainMaterial Rock) Palette(Terrain terrain) => terrain switch
    {
        Terrain.Mountain => (TerrainMaterial.Slate, TerrainMaterial.CoolGravel, TerrainMaterial.Slate),
        Terrain.Hills => (TerrainMaterial.Moss, TerrainMaterial.CoolGravel, TerrainMaterial.Granite),
        Terrain.River => (TerrainMaterial.IllustratedRiverGrass, TerrainMaterial.IllustratedRiverGravel, TerrainMaterial.Granite),
        Terrain.Coast => (TerrainMaterial.PaintedCoastalSand, TerrainMaterial.PaintedCoastalGravel,
            TerrainMaterial.PaintedCoastalSchist),
        Terrain.Forest => (TerrainMaterial.Moss, TerrainMaterial.PackedEarth, TerrainMaterial.Granite),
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
    AlpineScree, WindblownSand, SteppeStubble, MeadowEarth,
    CoastalShingle, ShorebedSand, RiverbankSilt, ForestDuff,
    CaveLimestone, CaveTidalBasalt, CaveMossyLimestone, CaveCalcite,
    PaintedFoothill, PaintedLayers, PaintedRiverbank, PaintedShingle,
    IllustratedRiverGrass, IllustratedRiverGravel, IllustratedForestDuff, IllustratedMeadow,
    PaintedPlaster, PaintedLacquer, PaintedPine, PaintedMasonry,
    PaintedCoastalSand, PaintedCoastalGrass, PaintedCoastalGravel, PaintedCoastalSchist,
}
