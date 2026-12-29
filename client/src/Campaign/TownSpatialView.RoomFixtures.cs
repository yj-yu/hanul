using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct RoomProp(string Name, Vector2 Feet, Vector2 SpriteSize);

    private const string VolcanoForgePath = "res://assets/town/interiors/volcanopeak-forge.glb";
    private const string HaeinCounterPath = "res://assets/town/interiors/haein-fish-counter.glb";
    private const string HaeinAltarPath = "res://assets/town/interiors/haein-tidal-shrine.glb";
    private const string HaeinStelePath = "res://assets/town/interiors/haein-tidal-stele.glb";
    private const string KaramsarCounterPath = "res://assets/town/interiors/karamsar-spice-counter.glb";
    private const string GreatwoodCounterPath = "res://assets/town/interiors/greatwood-herb-counter.glb";
    private const string CloudtowerAltarPath = "res://assets/town/interiors/cloudtower-altar.glb";
    private const string DeepgateAnvilPath = "res://assets/town/interiors/deepgate-anvil.glb";
    private const string AmanagiTeaCounterPath = "res://assets/town/interiors/amanagi-tea-counter.glb";
    private const string NorthernLanternPath = "res://assets/town/interiors/eldmark-lantern-stand.glb";

    private enum RoomModel
    {
        Sprite,
        Table,
        Storage,
        Shelf,
        WeaponRack,
        TrainingDummy,
        Crocks,
        Hearth,
        Light,
        Altar,
        Barrel,
        Sack,
        Plant,
        Screen,
        Hanging,
        Banner,
        Cushion,
    }

    internal static bool HasRoomModel(string piece) => RoomModelFor(piece) != RoomModel.Sprite;

    private static RoomModel RoomModelFor(string piece) => piece switch
    {
        "f_table" or "f_maptable" or "f_haein_chart" or "f_dice" or "f_counter" or "f_fish_counter" or "f_spice_counter"
            or "f_tea_counter" or "f_herb_counter" or "f_desk" or "f_stool" or "f_anvil" => RoomModel.Table,
        "f_crates" or "f_chest" or "f_bed" or "ir_chest_brass" => RoomModel.Storage,
        "f_shelf" or "ir_bookcase" or "ir_wine_shelf" => RoomModel.Shelf,
        "f_rack" or "f_hanmoe_training_rack" => RoomModel.WeaponRack,
        "f_dummy" => RoomModel.TrainingDummy,
        "f_jars" or "ir_pot" or "ir_vase" or "ir_tea" => RoomModel.Crocks,
        "f_hearth" or "f_forge" => RoomModel.Hearth,
        "f_lantern" or "ir_lantern_stand" or "f_cloudtower_market_lamp" => RoomModel.Light,
        "f_altar" or "f_idol" => RoomModel.Altar,
        "ir_kegs" => RoomModel.Barrel,
        "ir_sacks" => RoomModel.Sack,
        "ir_plant" => RoomModel.Plant,
        "ir_screen" => RoomModel.Screen,
        "ir_herbs" or "ir_spears" or "ir_birdcage" => RoomModel.Hanging,
        "f_banner" => RoomModel.Banner,
        "ir_cushions" => RoomModel.Cushion,
        "ir_incense" => RoomModel.Altar,
        _ => RoomModel.Sprite,
    };

    // Share the exact footprint between solid joinery and the floor contact map.
    private Vector2 FixtureCentre(RoomProp prop) =>
        new(prop.Feet.X, Mathf.Max(prop.Feet.Y - 3.8f, _roomBounds.Position.Y + 3.8f));

    private static float FixtureWidth(RoomProp prop) => Mathf.Clamp(prop.SpriteSize.X * .90f, 5.5f, 41f);
    internal const float DiningTop = 9f;
    private const float DishInset = 1.5f;
    internal static float PlateOffset => DishInset / DepthScale;
    private static float TableDepth(string name) => name == "f_stool" ? 5.8f : name == "f_counter" ? 9.7f : 12f;
    private static Vector2 TableFoot(Vector2 at, float width, float depth, int side, int edge) =>
        at + new Vector2(side * width * .34f, edge * depth * .22f);

    private readonly List<GeometryInstance3D> _wallFittings = new();
    private bool _wallFittingsCut;

    private void UpdateShelfCutaway()
    {
        if (_wallFittingsCut == _roomReverse || _wallFittings.Count == 0) return;
        _wallFittingsCut = _roomReverse;
        foreach (var batch in _wallFittings) batch.Visible = !_wallFittingsCut;
        // HallFurnitureInFront caches only the batches visible at first pick.
        _hallBlockers = null;
    }

    private void AddRoomFixtures(IReadOnlyList<RoomProp> fixtures, TownStyleDef? style, string? venue)
    {
        var colors = style?.Colors;
        var shader = RoomWallShader.Value;
        Color cedar = MaterialColor(colors?.Trim ?? "#84604c").Lerp(new Color("#b98054"), .39f);
        Material wood = WallMaterial(shader, cedar, new Vector2(5f, 17f), false, .31f);
        Color endGrain = new Color("#61392c").Lerp(cedar, .18f);
        Color recess = new Color("#34212a").Lerp(endGrain, .23f);
        // Keep the timber grain and shader shared. Only the indoor stain is
        // lighter so that the serving ledge reads separately from the legs.
        Material plank = wood;
        if (WeatheredTimber()?.Duplicate() is StandardMaterial3D tableWood)
        {
            tableWood.AlbedoColor = new Color("#f6ce9a");
            tableWood.Uv1Scale = Vector3.One / 19f;
            plank = tableWood;
        }
        Material stone = WallMaterial(shader, MaterialColor(colors?.Wall ?? "#807260"), new Vector2(6f, 3f), true, 0.47f);
        Color clay = new("#a16d54");
        Color blue = new("#536d79");
        Color fabric = MaterialColor(colors?.Accent ?? "#815349");
        Color oldPaper = new("#c6a980");
        Color iron = new("#525561");
        Color flax = new("#967655");
        Color flora = new("#65744b");
        Color bronze = new("#ac8658");
        Material ember = new StandardMaterial3D
        {
            AlbedoColor = new Color("#e79a45"),
            EmissionEnabled = true,
            Emission = new Color("#f4a058"),
            EmissionEnergyMultiplier = 0.67f,
        };
        var boxes = new RoomParts();
        var vessels = new RoomParts();
        var soft = new RoomParts();
        var shelves = new RoomParts();
        var bottles = new RoomParts();
        var herbs = new RoomParts();
        _diningPlaces.Clear();
        int occupied = 0;
        MisttowerMarketGoods? marketGoods = venue == "market" && style?.Culture.Name == "misttower" &&
            fixtures.Count(prop => prop.Name == "f_counter") == 2 ? new MisttowerMarketGoods(FieldMaterial(bronze), wood) : null;

        foreach (RoomProp prop in fixtures)
        {
            bool hung = prop.Feet.Y < _roomBounds.Position.Y;
            Vector2 at = FixtureCentre(prop);
            float width = FixtureWidth(prop);
            float tall = Mathf.Clamp(prop.SpriteSize.Y * 0.68f, 6f, 24f);
            switch (RoomModelFor(prop.Name))
            {
                case RoomModel.Table when prop.Name == "f_haein_chart":
                    if (!AddRoomMesh("res://assets/town/interiors/haein-harbour-chart.glb",
                            "HaeinHarbourChart", at, Vector3.One, vertexColors: true))
                    {
                        AddTable("f_maptable", at, width, tall);
                    }
                    break;
                case RoomModel.Table when prop.Name == "f_fish_counter":
                    if (!AddRoomMesh(HaeinCounterPath, "HaeinFishCounter", at, new Vector3(1.3f, 1f, 1f)))
                    {
                        AddTable("f_counter", at, width, tall);
                    }
                    break;
                case RoomModel.Table when prop.Name == "f_spice_counter":
                    if (!AddRoomMesh(KaramsarCounterPath, "KaramsarSpiceCounter", at, new Vector3(1.12f, 1f, 1f)))
                    {
                        AddTable("f_counter", at, width, tall);
                    }
                    break;
                case RoomModel.Table when prop.Name == "f_herb_counter":
                    if (!AddRoomMesh(GreatwoodCounterPath, "GreatwoodHerbCounter", at, new Vector3(1.15f, 1f, 1f), vertexColors: true))
                    {
                        AddTable("f_counter", at, width, tall);
                    }
                    break;
                case RoomModel.Table when prop.Name == "f_anvil" && style?.Culture.Name == "dolme_deephold"
                    && AddRoomMesh(DeepgateAnvilPath, "DeepgateAnvil", at, Vector3.One):
                    break;
                case RoomModel.Table when prop.Name == "f_anvil":
                    Box(at, 3f, new Vector3(width * 0.66f, 6f, 8.4f), plank);
                    Box(at, 6.8f, new Vector3(width * 0.62f, 1.8f, 5.6f), iron);
                    Box(at, 8.8f, new Vector3(width * 0.42f, 3.5f, 4.4f), iron);
                    Box(at, 11.1f, new Vector3(width * 0.79f, 1.55f, 5.8f), iron);
                    Box(at + Vector2.Right * width * 0.43f, 10.8f, new Vector3(width * 0.21f, 1.1f, 3.2f), iron);
                    break;
                case RoomModel.Table when prop.Name == "f_tea_counter":
                    if (AddRoomMesh(AmanagiTeaCounterPath, "AmanagiTeaCounter", at, Vector3.One))
                    {
                        // The kettle sits at -11 and the cups at +8. Leave the
                        // middle free for the exchange with the innkeeper.
                        OilDish(at + new Vector2(-16.5f, -1f), 9.8f, 1f);
                    }
                    else AddTable("f_counter", at, width, tall);
                    break;
                case RoomModel.Table when prop.Name is "f_table" or "f_stool":
                    // The two guests can arrive independently, with their own
                    // servings. Only the other patrons have a fixed meal.
                    int course = venue == "tavern" && prop.Name == "f_table"
                        && !prop.Feet.IsEqualApprox(TownView.SupperTableFoot) ? occupied++ : -1;
                    AddDiningJoinery(boxes, vessels, at, width, prop.Name, wood, fabric, course);
                    if (venue == "tavern" && prop.Name is "f_table" or "f_stool")
                    {
                        bool stool = prop.Name == "f_stool";
                        Vector3 size = new(width, stool ? 1.6f : 4.8f, TableDepth(prop.Name));
                        var centre = Spatial(at, stool ? 3.65f : DiningTop + .88f);
                        _diningPlaces.Add((prop.Feet, new Aabb(centre - size * .5f, size)));
                    }
                    if (prop.Name == "f_table")
                    {
                        TableShoes(at, width, TableDepth(prop.Name));
                        OilDish(at + Vector2.Up * (3.9f / DepthScale), DiningTop, .79f);
                    }
                    break;
                case RoomModel.Table:
                    AddTable(prop.Name, at, width, tall);
                    break;
                case RoomModel.Storage:
                    AddStorage(prop.Name, at, width, tall);
                    break;
                case RoomModel.WeaponRack when prop.Name == "f_hanmoe_training_rack"
                    && AddRoomMesh("res://assets/town/interiors/hanmoe-training-rack.glb", "HanmoeTrainingRack",
                        at, new Vector3(1.0f, 1.1f, 1.08f), vertexColors: true):
                    break;
                case RoomModel.WeaponRack:
                    AddWeaponRack(at, width, tall);
                    break;
                case RoomModel.TrainingDummy:
                    Box(at, 0.8f, new Vector3(width, 1.6f, 6.8f), wood);
                    Box(at, 7.7f, new Vector3(1.85f, 14.2f, 1.85f), plank);
                    Box(at, 12.2f, new Vector3(width, 1.9f, 2.1f), TrainingCourt.Straw);
                    Batch(soft, TrainingCourt.Straw, at, 12.5f, new Vector3(7.7f, 8.8f, 6.3f));
                    Pot(at, 10.1f, 7.65f, 1.8f, TrainingCourt.Sash);
                    Pot(at, 16.4f, 5.4f, 1f, wood);
                    Batch(soft, TrainingCourt.Straw, at, 18.65f, new Vector3(5.1f, 5.1f, 4.7f));
                    break;
                case RoomModel.Shelf:
                    float ledge = hung ? 10.5f : 0f;
                    bool books = prop.Name == "ir_bookcase";
                    // Slice only the cabinets against the removed wall. The
                    // floor still has a real, reachable shelf at its old feet.
                    bool againstWall = prop.Feet.Y <= _roomBounds.Position.Y + TownGround.Tile;
                    var rack = againstWall ? shelves : boxes;
                    var jars = againstWall ? bottles : vessels;
                    Vector2 shelf = at + Vector2.Down * 1.6f;
                    Vector3 board = new(width + 1f, .9f, 6.1f);
                    float cut = againstWall && !hung ? tall * .16f + board.Y * .5f : 0f;
                    Vector2 backing = at + Vector2.Up * 1.9f;
                    if (cut > 0f) Box(backing, cut * .5f, new(width, cut, 4.4f), wood);
                    Batch(rack, wood, backing, ledge + (tall + cut) * .5f, new(width, tall - cut, 4.4f));
                    for (int row = 0; row < 3; row++)
                    {
                        float top = ledge + tall * (0.16f + row * 0.32f);
                        // Only the bottom shelf survives the wall cut. Its feet stay with it.
                        bool floorShelf = row == 0 && !hung;
                        if (floorShelf) Sill(shelf, board.X, top - board.Y * .5f, board.Z);
                        Batch(floorShelf ? boxes : rack, plank, shelf, top, board);
                        if (books)
                        {
                            for (int book = 0; book < 5; book++)
                            {
                                float spine = 2.7f + (row + book) % 3 * 0.45f;
                                Batch(rack, book % 2 == 0 ? oldPaper : row % 2 == 0 ? fabric : blue,
                                    at + new Vector2(-width * .33f + book * width * .15f, 1.8f),
                                    top + spine * .5f + .42f, new(width * .096f, spine, 3.2f));
                            }
                        }
                        else
                        {
                            Batch(jars, row == 1 ? blue : clay, at + new Vector2(-width * .25f, 1.6f),
                                top + 2f, new(3.1f, 3.5f, 3.1f));
                            Batch(jars, oldPaper, at + new Vector2(width * .20f, 1.6f),
                                top + 1.4f, new(2.65f, 2.5f, 2.65f));
                            if (venue == "tavern" && width >= 20f)
                            {
                                // Keep the serving jars in the shelf's own
                                // batch so the entire setting cuts away.
                                Vector2 jar = at + new Vector2(-width * .25f, 1.6f);
                                Batch(jars, row == 1 ? oldPaper : bronze, jar, top + 3.98f, new(1.84f, .55f, 1.84f));
                                Vector2 stack = at + new Vector2(0, 1.6f);
                                for (int i = 0; i <= row + 1; ++i)
                                    Batch(jars, i % 2 == 0 ? blue : new Color("#c4ddc5"),
                                        stack, top + .94f + i * .83f, new(4.32f, .98f, 4.32f));
                            }
                        }
                    }
                    break;
                case RoomModel.Crocks when prop.Name == "ir_vase":
                    Pot(at, tall * 0.36f, 6.9f, tall * 0.72f, blue);
                    Pot(at, tall * 0.75f, 3.7f, tall * 0.19f, oldPaper);
                    Pot(at, tall * 0.85f, 4.5f, 0.9f, blue);
                    break;
                case RoomModel.Crocks:
                    Pot(at + Vector2.Left * width * 0.23f, 3f, 6f, 6f, clay);
                    Pot(at + Vector2.Right * (width * 0.19f), 2.3f, 4.6f, 4.6f, blue);
                    Pot(at + Vector2.Left * width * 0.23f, 6.6f, 3.7f, 0.9f, wood);
                    break;
                case RoomModel.Hearth when prop.Name == "f_forge" && style?.Culture.Name == "dueok_fireisles"
                    && AddRoomMesh(VolcanoForgePath, "VolcanoForge", at, Vector3.One):
                    AddRoomFixtureLight(at + Vector2.Left * 2.35f, 9.5f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Hearth when prop.Name == "f_forge":
                    Box(at, 2.6f, new Vector3(width, 5.2f, 12.5f), stone);
                    Box(at + Vector2.Up * 3.8f, 9.25f, new Vector3(width * 0.80f, 8.1f, 4.3f), stone);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Box(at + Vector2.Right * (side * width * 0.34f), 8.6f,
                            new Vector3(width * 0.18f, 7.2f, 11.1f), stone);
                    }
                    Box(at, 13.2f, new Vector3(width * 0.93f, 3.0f, 11.5f), stone);
                    Box(at + Vector2.Up * 2.7f, 18f, new Vector3(width * 0.40f, 7.5f, 6.2f), stone);
                    Box(at + Vector2.Down * 1.95f, 5.5f, new Vector3(width * 0.53f, 0.7f, 6.65f), iron);
                    Pot(at + Vector2.Down * 2.8f, 6.1f, 7.1f, 0.72f, ember);
                    AddRoomFixtureLight(at + Vector2.Down * 6f, 8.1f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Hearth:
                    Box(at, 3f, new Vector3(width, 6f, 11f), stone);
                    Box(at + Vector2.Up * 2.7f, 8f, new Vector3(width * 0.78f, 8f, 6f), stone);
                    Pot(at + Vector2.Down * 1.4f, 6.4f, 7f, 1.2f, ember);
                    if (venue == "tavern" && width >= 10f)
                    {
                        // A lidded pot above the coals. Open space under the
                        // trivet keeps the fire visible at a seated angle.
                        var fire = at + Vector2.Down * 1.4f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Box(fire + Vector2.Right * (side * 2.72f), 6.97f, new(.86f, 2.02f, 5.1f), iron);
                            Box(fire + Vector2.Right * (side * 3.41f), 10.32f, new(1.98f, .78f, 1.62f), bronze);
                        }
                        Pot(fire, 8.2f, 6.24f, .61f, iron);
                        Pot(fire, 9.57f, 6.36f, 2.3f, blue);
                        Pot(fire, 10.86f, 6.33f, .54f, bronze);
                        Pot(fire, 11.34f, 5.45f, .57f, iron);
                        Pot(fire, 11.91f, 1.64f, .69f, bronze);
                    }
                    AddRoomFixtureLight(at + Vector2.Down, 8f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Light when prop.Name == "ir_lantern_stand" && (style?.Culture.Name is "eldmark" or "seorihol")
                    && AddRoomMesh(NorthernLanternPath, "NorthernLanternStand", at, Vector3.One):
                    AddRoomFixtureLight(at, 16.6f, new Color("#f6bd77"), 56f, 0.72f);
                    break;
                case RoomModel.Light when prop.Name == "f_cloudtower_market_lamp" &&
                    AddRoomMesh("res://assets/town/interiors/cloudtower-market-lamp.glb", "CloudtowerMarketLamp",
                        new Vector2(at.X, _roomBounds.Position.Y + 0.8f), new Vector3(1.14f, 1.07f, 1f), vertexColors: true):
                    AddRoomFixtureLight(new Vector2(at.X, _roomBounds.Position.Y + 5.5f), 13.8f, new Color("#efb76f"), 51f, 0.68f);
                    break;
                case RoomModel.Light:
                    float lift = prop.Name == "ir_lantern_stand" ? 8.6f : 0f;
                    Box(at, 2.3f + lift * 0.5f, new Vector3(3f, 4.6f + lift, 3f), wood);
                    Pot(at, 6.5f + lift, 4.6f, 4.3f, ember);
                    Pot(at, 9.0f + lift, 5.0f, 1.3f, wood);
                    AddRoomFixtureLight(at, 8f + lift, new Color("#f6bd77"), 52f, 0.48f);
                    break;
                case RoomModel.Altar when prop.Name == "f_idol" && style?.Culture.Name == "haein_tidecourt"
                    && AddRoomMesh(HaeinStelePath, "HaeinTidalStele", at, Vector3.One, vertexColors: true):
                    break;
                case RoomModel.Altar when prop.Name == "f_altar" && style?.Culture.Name == "haein_tidecourt"
                    && AddRoomMesh(HaeinAltarPath, "HaeinTidalShrine", at, Vector3.One, vertexColors: true):
                    Color lampLight = new("#f2be85");
                    AddRoomFixtureLight(at + new Vector2(-10.7f, 0.8f), 11.3f, lampLight, 25f, 0.38f);
                    AddRoomFixtureLight(at + new Vector2(10.7f, 0.8f), 11.3f, lampLight, 25f, 0.38f);
                    break;
                case RoomModel.Altar when prop.Name == "f_altar" && style?.Culture.Name == "misttower"
                    && AddRoomMesh(CloudtowerAltarPath, "CloudtowerAltar", at, Vector3.One):
                    Color altarLight = new("#f1b573");
                    AddRoomFixtureLight(at + new Vector2(-9.5f, 0.35f), 13.1f, altarLight, 24f, 0.30f);
                    AddRoomFixtureLight(at + new Vector2(9.5f, 0.35f), 13.1f, altarLight, 24f, 0.30f);
                    break;
                case RoomModel.Altar when prop.Name == "ir_incense":
                    Pot(at, 1.3f, 7.0f, 2.6f, bronze);
                    Pot(at, 2.8f, 5.9f, 1.1f, clay);
                    for (int stick = -1; stick <= 1; stick++)
                    {
                        Vector2 wick = at + new Vector2(stick * 1.45f, stick * 0.75f);
                        Box(wick, 5.6f, new Vector3(0.44f, 5.5f, 0.44f), wood);
                        Box(wick, 8.3f, new Vector3(0.52f, 0.45f, 0.52f), ember);
                    }
                    break;
                case RoomModel.Altar:
                    Box(at, 2.5f, new Vector3(width, 5f, 9f), stone);
                    Pot(at, 7.3f, 7.2f, 5.4f, clay);
                    Pot(at, 11.4f, 4.6f, 3.5f, blue);
                    break;
                case RoomModel.Banner:
                    WallBox(at, 29.2f, new Vector3(width + 3.2f, 1.12f, 1.55f), wood);
                    WallBox(at, 21.0f, new Vector3(width, 15.3f, 0.88f), fabric);
                    WallBox(at + Vector2.Down * 0.45f, 14.4f, new Vector3(width, 0.85f, 0.72f), bronze);
                    for (int band = 0; band < 3; band++)
                    {
                        WallBox(at + Vector2.Down * 0.45f, 19.6f + band * 2.2f,
                            new Vector3(width * (band == 1 ? 0.52f : 0.36f), 0.72f, 0.73f), oldPaper);
                    }
                    break;
                case RoomModel.Barrel:
                    AddBarrel(at + Vector2.Left * width * 0.23f, 8.8f, 12.2f);
                    AddBarrel(at + new Vector2(width * 0.20f, 2.9f), 7.35f, 9.1f);
                    break;
                case RoomModel.Sack:
                    AddBag(at + Vector2.Left * width * 0.2f, 9.3f, 9.8f);
                    AddBag(at + new Vector2(width * 0.24f, 1.8f), 7.5f, 6.6f);
                    break;
                case RoomModel.Plant:
                    Pot(at, 2.5f, 7.5f, 5.0f, clay);
                    Pot(at, 5.45f, 8.1f, 1.2f, oldPaper);
                    for (int stem = 0; stem < 5; stem++)
                    {
                        Vector2 reach = Vector2.FromAngle(stem * 2.4f) * (1.8f + stem % 2 * 0.7f);
                        float top = 8.9f + (stem % 3) * 2.0f;
                        Box(at + reach * 0.44f, 5f + (top - 5f) * 0.5f,
                            new Vector3(0.8f, top - 5f, 0.84f), flora);
                        Batch(soft, flora, at + reach, top, new Vector3(3.5f, 1.8f, 3.8f));
                    }
                    break;
                case RoomModel.Screen:
                    float panel = Mathf.Max(4f, width / 3f);
                    for (int section = -1; section <= 1; section++)
                    {
                        Vector2 frame = at + new Vector2(section * panel, Math.Abs(section) * 1.35f);
                        Box(frame, tall * 0.51f, new Vector3(panel, tall, 1.9f), wood);
                        Box(frame + Vector2.Down * 0.84f, tall * 0.53f, new Vector3(panel - 2.1f, tall - 3.4f, 0.75f), oldPaper);
                        Box(frame + Vector2.Down, tall * 0.33f, new Vector3(panel - 2.15f, 1.3f, 0.94f), fabric);
                    }
                    break;
                case RoomModel.Hanging:
                    AddWallPiece(prop.Name, at, width);
                    break;
                case RoomModel.Cushion:
                    Batch(soft, fabric, at, 1.5f, new Vector3(width, 3.1f, 8.2f));
                    Batch(soft, oldPaper, at, 2.5f, new Vector3(width * 0.73f, 1.7f, 5.9f));
                    break;
            }
        }
        static PrimitiveMesh Board() => new BoxMesh { Size = Vector3.One };
        static PrimitiveMesh Vessel() => new CylinderMesh
            { TopRadius = 0.44f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 9 };
        static PrimitiveMesh Bundle() => new SphereMesh
            { Height = 1f, Radius = 0.5f, RadialSegments = 8, Rings = 4 };
        AddRoomParts(boxes, Board);
        AddRoomParts(vessels, Vessel);
        AddRoomParts(soft, Bundle);

        // Retain direct children so the same box and vessel tests handle
        // both directions, including a previously prepared room.
        _wallFittings.Clear();
        _wallFittingsCut = false;
        int first = _fortifications.GetChildCount();
        AddRoomParts(shelves, Board);
        AddRoomParts(bottles, Vessel);
        AddRoomParts(herbs, Bundle);
        int end = _fortifications.GetChildCount();
        for (int i = first; i < end; i++)
            if (_fortifications.GetChild(i) is GeometryInstance3D batch) _wallFittings.Add(batch);

        void AddBarrel(Vector2 baseAt, float diameter, float height)
        {
            Pot(baseAt, height * 0.5f, diameter, height, plank);
            Pot(baseAt, height - 0.64f, diameter * 0.80f, 0.9f, wood);
            foreach (float fraction in new[] { 0.21f, 0.73f })
            {
                Pot(baseAt, height * fraction, diameter * (1.04f - fraction * 0.10f), 1.03f, iron);
            }
        }

        void AddBag(Vector2 baseAt, float diameter, float height)
        {
            Batch(soft, flax, baseAt, height * 0.47f, new Vector3(diameter, height, diameter * 0.82f));
            Pot(baseAt, height * 0.90f, diameter * 0.24f, 1.38f, oldPaper);
        }

        // Banners, herb bundles and racks hang from the same wall as
        // the upper shelves. None has a freestanding support on the floor.
        void WallBox(Vector2 at, float y, Vector3 size, RoomFinish finish) => Batch(shelves, finish, at, y, size);
        void WallPot(Vector2 at, float y, float width, float height, RoomFinish finish) =>
            Batch(bottles, finish, at, y, new Vector3(width, height, width));

        void AddWallPiece(string name, Vector2 baseAt, float width)
        {
            WallBox(baseAt, 22f, new Vector3(width, 1.3f, 1.5f), wood);
            if (name == "ir_birdcage")
            {
                WallPot(baseAt, 10.3f, 8.7f, 1.3f, bronze);
                WallPot(baseAt, 18.2f, 7.7f, 0.8f, bronze);
                for (int rib = 0; rib < 7; rib++)
                {
                    Vector2 point = baseAt + Vector2.FromAngle(rib * Mathf.Tau / 7f) * 3.65f;
                    WallBox(point, 14.1f, new Vector3(0.53f, 8f, 0.55f), bronze);
                }
                WallBox(baseAt, 20.65f, new Vector3(0.8f, 4.1f, 0.8f), bronze);
                return;
            }

            for (int i = -1; i <= 1; i++)
            {
                var point = baseAt + new Vector2(i * width * 0.29f, 0f);
                if (name == "ir_spears")
                {
                    WallBox(point, 14.12f, new Vector3(0.8f, 14.8f, 0.8f), wood);
                    WallPot(point, 22.9f, 1.35f, 3.4f, iron);
                }
                else
                {
                    float length = 4.8f + Math.Abs(i) * 2.2f;
                    WallBox(point, 22f - length * 0.5f, new Vector3(0.49f, length, 0.65f), oldPaper);
                    Batch(herbs, flora, point, 22f - length, new Vector3(3.4f, 5.1f, 2.8f));
                }
            }
        }

        void OilDish(Vector2 place, float top, float size)
        {
            Pot(place, top + .38f * size, 4.3f * size, .76f * size, bronze);
            Pot(place, top + 1.12f * size, 3.1f * size, .84f * size, clay);
            Pot(place, top + 1.82f * size, 2.35f * size, .75f * size, ember);
            Pot(place, top + 2.68f * size, 1.14f * size, 1.02f * size, ember);
        }

        // The light map already darkens the floor at these four points.
        // Widen the end of each leg inside the overhang, below the stretchers.
        void TableShoes(Vector2 at, float width, float depth)
        {
            if (width < 8f) return;
            for (int side = -1; side <= 1; side += 2)
            for (int edge = -1; edge <= 1; edge += 2)
                Box(TableFoot(at, width, depth, side, edge), .86f, new(2.48f, 1.72f, 2.48f), endGrain);
        }

        // Two runners carry the case. The panel between them is set back on
        // both faces so the same lip reads from either side of a turned room.
        void Sill(Vector2 at, float width, float height, float depth)
        {
            float runner = Mathf.Min(2.7f, width * .13f);
            float inner = width - 1.5f - 2f * runner;
            Box(at, height * .5f, new(inner, height, depth - 2.4f), recess);
            Vector2 offset = Vector2.Right * ((inner + runner) * .5f);
            Vector3 shoe = new(runner, height, depth - .48f);
            Box(at - offset, height * .5f, shoe, endGrain);
            Box(at + offset, height * .5f, shoe, endGrain);
        }

        void FootedBox(Vector2 at, Vector3 size, RoomFinish finish)
        {
            float foot = Mathf.Min(1.85f, size.Y * .4f);
            Sill(at, size.X, foot, size.Z);
            Box(at, (size.Y + foot) * .5f, new(size.X, size.Y - foot, size.Z), finish);
        }

        void AddTable(string name, Vector2 at, float width, float height)
        {
            float top = Mathf.Clamp(height, 8f, 15f);
            float depth = TableDepth(name);
            bool solid = name == "f_counter";
            if (solid)
            {
                FootedBox(at, new(width * .86f, top, depth * .77f), wood);
            }
            else
            {
                TableShoes(at, width, depth);
                for (int side = -1; side <= 1; side += 2)
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Box(TableFoot(at, width, depth, side, edge), top / 2f,
                        new Vector3(1.6f, top, 1.65f), wood);
                }
            }
            Box(at, top - 1.08f, new Vector3(width * .82f, 1.74f, depth * .70f), wood);
            Box(at + Vector2.Down * ((depth * .5f - .20f) / DepthScale), top + 1.10f,
                new Vector3(width, .64f, .82f), bronze);
            Box(at, top + 0.6f, new Vector3(width, 1.9f, depth), plank);
            if (name is "f_maptable" or "f_desk" or "f_dice")
            {
                Box(at + new Vector2(width * 0.10f, 0f), top + 1.65f, new Vector3(width * 0.47f, 0.36f, depth * 0.58f), oldPaper);
            }
            if (name == "f_counter" && marketGoods is not null)
            {
                // Misttower passes its own dyes as materials, alongside the
                // patterned timber. Only the dyes can share an instance batch.
                marketGoods.Add(at, width, top + 1.55f, at.X < _roomBounds.GetCenter().X,
                    (p, y, size, paint) => Box(p, y, size, MarketFinish(paint)),
                    (p, y, w, h, paint) => Pot(p, y, w, h, MarketFinish(paint)));
            }
            else if (name == "f_counter" && venue == "market")
            {
                AddMarketDisplay(at, width, top + 1.55f);
            }
            else if (name == "f_counter")
            {
                OilDish(at + Vector2.Left * width * .36f, top + 1.55f, 1f);
                Pot(at + Vector2.Left * width * .18f, top + 2.8f, 3.1f, 2.8f, clay);
                Box(at + Vector2.Right * width * 0.29f, top + 1.65f, new Vector3(6f, 0.4f, 4.2f), oldPaper);
            }
        }

        void AddMarketDisplay(Vector2 at, float width, float top)
        {
            if (at.X < _roomBounds.GetCenter().X)
            {
                Vector2 tray = at + new Vector2(-width * 0.24f, 0.7f);
                Box(tray, top + 0.48f, new Vector3(width * 0.40f, 0.95f, 6.4f), wood);
                for (int row = 0; row < 2; row++)
                for (int item = 0; item < 4; item++)
                {
                    Vector2 fruit = tray + new Vector2((item - 1.5f) * width * 0.085f, (row - 0.5f) * 2.5f);
                    Batch(soft, row == 0 ? clay : flora, fruit, top + 1.85f, new Vector3(2.65f, 2.1f, 2.55f));
                }
                Pot(at + new Vector2(width * 0.27f, -0.6f), top + 2.15f, 4.5f, 4.3f, clay);
                Pot(at + new Vector2(width * 0.10f, 0.4f), top + 1.55f, 3.3f, 3.1f, blue);
                return;
            }

            foreach (int stack in new[] { -1, 0, 1 })
            {
                Vector2 bolts = at + new Vector2(stack * width * 0.25f, stack * 0.68f);
                Box(bolts, top + 0.65f, new Vector3(width * 0.20f, 1.3f, 7.1f), oldPaper);
                Box(bolts, top + 1.95f, new Vector3(width * 0.19f, 1.3f, 6.7f), stack == 0 ? flora : fabric);
                Box(bolts + Vector2.Up * 0.7f, top + 2.95f, new Vector3(width * 0.17f, 0.7f, 5.2f),
                    stack < 0 ? clay : blue);
            }
        }

        void AddStorage(string name, Vector2 at, float width, float height)
        {
            if (name == "f_bed")
            {
                FootedBox(at, new(width, 4.2f, 13.3f), plank);
                Box(at, 4.65f, new Vector3(width * 0.92f, 1.9f, 12.1f), oldPaper);
                Box(at + Vector2.Right * width * 0.13f, 5.75f, new Vector3(width * 0.65f, 1.1f, 12.3f), fabric);
                Box(at - Vector2.Right * width * 0.31f, 6.0f, new Vector3(width * 0.24f, 1.3f, 8.7f), oldPaper);
                const float headboard = 9.15f;
                Box(at - Vector2.Right * width * .45f, headboard * .5f, new(1.8f, headboard, 13.7f), wood);
                return;
            }

            float tall = Mathf.Clamp(height, 5f, 12f);
            FootedBox(at, new(width, tall, 9.8f), plank);
            Box(at, tall + 0.95f, new Vector3(width + 0.8f, 1.7f, 10.3f), wood);
            if (name is "f_chest" or "ir_chest_brass")
            {
                Box(at + Vector2.Down * 3.65f, tall * 0.67f, new Vector3(2f, 2.2f, 0.7f), name == "ir_chest_brass" ? bronze : iron);
            }
        }

        void AddWeaponRack(Vector2 at, float width, float height)
        {
            Box(at, 1.15f, new Vector3(width, 2.3f, 6.4f), plank);
            Box(at + Vector2.Up * 2.45f, height * 0.65f, new Vector3(width, 2.0f, 1.9f), wood);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 foot = at + new Vector2(side * width * 0.46f, -2.3f);
                Box(foot, height * 0.36f, new Vector3(1.65f, height * 0.74f, 1.8f), wood);
            }
            for (int weapon = 0; weapon < 4; weapon++)
            {
                Vector2 slot = at + Vector2.Right * ((weapon - 1.5f) * width * 0.20f);
                float shaft = height * (0.79f + weapon % 2 * 0.12f);
                Box(slot, 1.8f + shaft * 0.5f, new Vector3(0.80f, shaft, 0.8f), plank);
                Pot(slot, 2.3f + shaft, 1.9f, 3.1f, iron);
            }
        }

        static RoomFinish MarketFinish(Material paint)
        {
            if (paint is StandardMaterial3D { EmissionEnabled: false, AlbedoTexture: null } plain)
                return plain.AlbedoColor;
            return paint;
        }

        void Box(Vector2 at, float y, Vector3 size, RoomFinish finish) => Batch(boxes, finish, at, y, size);
        void Pot(Vector2 at, float y, float width, float height, RoomFinish finish) =>
            Batch(vessels, finish, at, y, new Vector3(width, height, width));

        static void Batch(RoomParts group, RoomFinish finish, Vector2 at, float y, Vector3 size) =>
            group.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(at, y)), finish);
    }

    private static ArrayMesh? LoadFixtureMesh(string path) => PropMeshes.LoadGlb(path);

    private bool AddRoomMesh(string path, string name, Vector2 at, Vector3 scale, bool vertexColors = false)
    {
        if (LoadFixtureMesh(path) is not { } mesh)
        {
            return false;
        }

        if (vertexColors && mesh.SurfaceGetMaterial(0) is BaseMaterial3D paint && !paint.VertexColorUseAsAlbedo)
        {
            paint.VertexColorUseAsAlbedo = true;
        }

        _fortifications.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = Spatial(at),
            Scale = scale,
        });
        return true;
    }

    private void AddRoomFixtureLight(Vector2 here, float height, Color color, float distance, float power)
    {
        var light = new OmniLight3D
        {
            Position = Spatial(here, height),
            LightColor = color,
            LightEnergy = power,
            OmniRange = distance,
            OmniAttenuation = 1.3f,
            ShadowEnabled = false,
        };
        _fortifications.AddChild(light);
        _roomLamps.Add((light, power));
    }
}
