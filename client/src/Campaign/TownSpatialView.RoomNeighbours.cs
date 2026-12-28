using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The yard is already in room XZ. Keep the entire eave inside the surveyed
    // footprint, with local +Z pointing out of the neighbour's actual door.
    private static void AddRoomNeighbour(SurfaceTool batch, Rect2 footprint, StructureShape shape,
        Vector2 facing, TownStyleDef? style, int id, bool opposite, bool distant)
    {
        if (shape is StructureShape.Tree or StructureShape.Garden or StructureShape.Field or StructureShape.Pond
            or StructureShape.Statue or StructureShape.Yard or StructureShape.Dock) return;

        Vector2 centre = footprint.GetCenter();
        if (facing.IsZeroApprox()) facing = Vector2.Down;
        Vector2 right = new(facing.Y, -facing.X);
        float w = footprint.Size.Dot(right.Abs()) * .5f;
        float d = footprint.Size.Dot(facing.Abs()) * .5f;
        if (w < 4f || d < 4f) return;
        string roof = style?.Roof ?? "curved_tile";
        Building house = new(footprint, shape, default, roof);
        bool market = house.Open || shape is StructureShape.Tavern or StructureShape.Shop;
        bool curved = roof == "curved_tile";
        bool felt = roof == "felt" && shape is (StructureShape.House or StructureShape.Tavern or StructureShape.Shop);
        bool shell = roof == "shell";
        var family = SurfaceForRoof(roof).Family;
        bool glaze = family is RoofFamily.Tile or RoofFamily.Wood || roof == "slate";
        bool shutters = family is RoofFamily.Living or RoofFamily.Thatch;
        Color plaster = MaterialColor(shell ? "#aa9680" : style?.Colors.Wall ?? "#ad8b6b");
        Color stone = new Color("#857f7a").Lerp(plaster, .12f);
        Color wood = new Color("#8f4840").Lerp(MaterialColor(style?.Colors.Trim ?? "#8f4840"), .62f);
        Color accent = MaterialColor(shell ? "#aba487" : style?.Colors.Accent ?? "#a66b53");
        Color tile = MaterialColor(style?.Culture.Name == "haein_tidecourt" ? "#84918a" : style?.Colors.Roof ?? "#476b73");
        if (market && !felt)
        {
            tile = tile.Lerp(accent, shell ? .34f : glaze ? .53f : .47f);
            if (curved) tile = tile.Lerp(MaterialColor("#a1613c"), .62f);
            tile = tile.Darkened(glaze ? .06f : .11f);
        }
        else if (!house.Civic)
        {
            if (curved) tile = tile.Lerp(MaterialColor("#48596a"), .53f);
            tile = tile.Darkened(glaze ? .08f : .16f);
        }
        // Keep the grey-green cast of fired clay in the yard's cool daylight.
        // The shop roofs and vermilion beams pick up the warmer street colours.
        tile = RoofPigment(tile, family);
        if (curved)
        {
            if (!market) tile = tile.Lerp(new Color("#578278"), house.Civic ? .14f : .28f)
                * new Color(.97f, 1.03f, .94f);
            else tile = tile.Lerp(new Color("#966a46"), .36f);
            plaster = plaster.Lerp(new Color("#aaa49f"), .6f) * new Color(.88f, .91f, .9f);
            wood = wood.Lerp(new Color("#ac4236"), .46f);
        }
        tile = tile.Darkened(.014f * (id & 3));
        Color shade = tile.Darkened(.38f);
        Color rim = tile.Lerp(market ? new Color("#e5bd86") : new Color("#b3cbd0"), .34f);
        Color shadow = new Color("#343042").Lerp(wood, .19f);
        Color paper = new Color("#bfa684").Lerp(new Color(style?.Ambience?.Light ?? "#ffb860"), .16f);
        float eave = 3f + house.Eave * (felt ? .88f : 1f);
        float top = house.RoofHeight;
        float span = w * .74f, wall = d * .7f;

        // The outer bevel is in the lot. Its shaded foot stays on the paving
        // even when the unshadowed room sun strikes the top at a low angle.
        float baseSize = opposite ? .945f : .9f;
        float foot = opposite ? .998f : .97f;
        Deck(w * foot, d * foot, .16f, shadow.Darkened(.35f));
        Block(0, 0, w * baseSize, d * baseSize, 0f, 2.78f, stone.Darkened(.39f), lid: true);
        if (distant)
        {
            // Preserve the silhouette of the same lot with four wall faces
            // and a recessed door. The real roof remains pickable at any zoom.
            Block(0, 0, span, wall, 2.76f, eave, house.Open ? shadow : plaster);
            Pane(0, wall + .15f, Mathf.Min(w * .24f, 4f), 3f, Mathf.Min(15f, eave), wood);
            Block(0, 0, w * .91f, d * .91f, eave - 2f, eave, wood.Darkened(.22f));
        }
        else if (house.Open || felt)
            Deck(w * baseSize, d * baseSize, 3f, stone.Darkened(.14f));
        else
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Facade(side, endWall: false);
                Facade(side, endWall: true);
            }
        }
        if (felt)
        {
            Ring(.82f, .82f, 3f, eave, plaster);
            Ring(.84f, .84f, eave - 4f, eave - 2.5f, wood);
            wall = d * .83f;
        }
        else if (!distant)
        {
            float corner = opposite ? .84f : .81f;
            float post = Mathf.Min(1.52f, Mathf.Min(w, d) * (1f - corner));
            for (int side = -1; side <= 1; side += 2)
            for (int end = -1; end <= 1; end += 2)
                Block(side * w * corner, end * d * corner, post, post, 2.74f, eave, wood);
            Block(0, 0, w * .94f, d * .94f, eave - 3.6f, eave, wood.Darkened(.32f), lid: true);
        }

        if (!distant && !house.Open)
        {
            // The perpendicular side of a single-cell plot can be shorter
            // than the projecting name board, especially for a felt wall.
            float reach = Mathf.Min(1f, (d - wall) / 2.55f);
            float Front(float distance) => wall + distance * reach;
            float door = Mathf.Min(house.Civic ? 5f : 3.5f, w - 1.85f);
            Pane(0f, Front(.18f), door + 1.2f, 3f, 14.5f, wood);
            Pane(0f, Front(.35f), door, 3f, 13.3f, shadow);
            Pane(0f, Front(.54f), .46f, 3f, 13.3f, wood.Darkened(.23f));
            Pane(0f, Front(.62f), 1.12f, 7.6f, 8.8f, accent.Lightened(.33f));
            Pane(0f, Front(.62f), door + 1.3f, 3f, 4.2f, stone);
            if (felt)
                Pane(0f, Front(.5f), door + 1.8f, 14f, 15.5f, wood.Lightened(.09f));
            else
            {
                float lintel = Mathf.Min(eave - 4.4f, 16f);
                Block(0f, Front(1f), door + 1.8f, 1.08f * reach, lintel - 1.5f, lintel,
                    wood.Darkened(.11f), lid: true);
                if (house.Civic || market)
                {
                    Pane(0f, Front(2.23f), door, lintel - 2.7f, lintel + .3f, accent.Lightened(.20f));
                    Pane(0f, Front(2.38f), door - .38f, lintel - 2.35f, lintel, shadow);
                    Pane(0f, Front(2.50f), .72f, lintel - 1.9f, lintel - .45f, paper);
                }
            }
        }
        if (!distant && market && style?.Culture.Name == "amanagi")
        {
            float hanging = house.Open ? eave - 2f : 15.7f;
            float edge = house.Open ? .86f * d : Mathf.Min(wall + .9f, d);
            float strip = Mathf.Min(house.Open ? 6f : 2.4f, w * .19f);
            Color cloth = shape == StructureShape.Tavern ? new("#a95434") : new("#385780");
            for (int i = -1; i <= 1; ++i)
                Pane(i * strip * 2f, edge, strip - .26f, hanging - 6.6f, hanging, cloth);
        }
        if (!distant && opposite && !felt && (market || house.Civic))
        {
            // As in the street, the two suspended shades frame the front
            // of a public building. Keep their full depth inside the eave.
            float radius = Mathf.Min(1.48f, d * .11f);
            float front = d - radius - .14f;
            float y = eave - 7.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                float across = side * w * .58f;
                Block(across, front, .29f, .29f, y + 1.5f, eave - 2f, wood);
                Block(across, front, radius, radius, y - 2f, y + 2f, new Color("#ffbf65"));
                Block(across, front, radius + .08f, radius + .08f, y - 2.6f, y - 2f, wood);
            }
            if (house.Open)
            {
                // Open-sided booths have a low counter, with a break for
                // the vendor and daylight visible through the space above.
                Block(0, d * .47f, w * .61f, d * .18f, 3f, 7.3f, wood, lid: true);
                Block(0, d * .47f, w * .65f, d * .21f, 7.3f, 8.2f, accent, lid: true);
            }
        }

        if (roof == "flat")
        {
            Block(0, 0, w, d, eave - .3f, top - 1.4f, tile, lid: true);
            for (int side = -1; side <= 1; side += 2)
            {
                Block(side * (w - 1f), 0f, 1f, d, top - 1.4f, top, stone, lid: true);
                Block(0f, side * (d - 1f), w - 2f, 1f, top - 1.4f, top, stone, lid: true);
            }
        }
        else if (shell || roof is "felt" or "dome")
        {
            float bend = Mathf.Lerp(eave, top, felt ? .45f : .64f);
            Ring(1f, felt ? .72f : .78f, eave, bend, tile);
            Ring(felt ? .72f : .78f, .36f, bend, top - 1.2f, tile.Lightened(.06f));
            Ring(.36f, .1f, top - 1.2f, top, tile);
            Block(0f, 0f, w * .11f, d * .11f, top - .8f, top + .4f, shade, lid: true);
        }
        else
        {
            // Reserve half the surface budget for a second storey.
            int bays = distant || house.Gallery > 0f ? 2 : opposite
                ? Mathf.Clamp(Mathf.RoundToInt((w - 5f) * .43f), 4, 10)
                : Mathf.Clamp(Mathf.RoundToInt((w - 5f) * .33f), 4, 8);
            Pitch(w, d, eave, 3f + house.Ridge, bays);
            if (house.Gallery > 0f)
            {
                bool tower = shape == StructureShape.Temple;
                float x = w * (tower ? .52f : .76f), z = d * (tower ? .56f : .64f);
                float lip = top - 16f * (tower ? .76f : .59f);
                Block(0, 0, x - 2f, z - 2f, house.Ridge - 5f, lip, wood);
                Block(0, 0, x - 1.6f, z - 1.6f, lip - 5f, lip - 1.4f, tower ? paper : plaster);
                Pitch(x, z, lip, top, 2);
            }
        }

        Vector3 Point(float x, float y, float z) =>
            new(centre.X + right.X * x + facing.X * z, y, centre.Y + right.Y * x + facing.Y * z);

        // Each wall has its own local right and outward axes. Rotate the
        // masonry, window recesses and lintels together with the actual lot.
        void Facade(int side, bool endWall)
        {
            float length = endWall ? wall : span;
            float face = endWall ? span : wall;
            float outer = endWall ? d : w;
            float depth = endWall ? w : d;
            bool entrance = !endWall && side > 0;
            Vector3 At(float along, float y, float outwards) => endWall
                ? Point(side * outwards, y, -side * along)
                : Point(side * along, y, side * outwards);
            void Rail(float x, float r, float lo, float hi, float offset, Color stain)
            {
                float z = face + offset;
                ColoredQuad(batch, At(x - r, lo, z), At(x - r, hi, z),
                    At(x + r, lo, z), At(x + r, hi, z), stain);
            }

            // Mitre the four runs so the joints meet without overlapping.
            // Dark mortar is the visible top of the solid foundation below.
            int slabs = Mathf.Clamp(Mathf.RoundToInt(outer / 7f), 3, 6);
            for (int i = 0; i < slabs; i++)
            {
                float left = (2f * i / slabs) - 1f + .29f / outer;
                float right = (2f * (i + 1) / slabs) - 1f - .29f / outer;
                Color light = stone.Darkened(((i + id) & 3) * .045f);
                Color dark = light.Lerp(shadow, .56f);
                Gradient(At(left * length, 3f, face), At(right * length, 3f, face),
                    At(left * outer * baseSize, 2.78f, depth * baseSize), At(right * outer * baseSize, 2.78f, depth * baseSize),
                    dark, dark, light, light);
                if (opposite)
                {
                    float a = left * outer * baseSize, b = right * outer * baseSize;
                    float front = depth * baseSize + .1f;
                    Gradient(At(a, .55f, front), At(a, 2.78f, front), At(b, .55f, front), At(b, 2.78f, front),
                        dark, light, dark, light);
                }
            }

            Color lime = endWall ? plaster.Darkened(.10f) : plaster;
            Color shade = lime.Lerp(shadow, .60f);
            Gradient(At(-length, 2.7f, face), At(-length, eave, face),
                At(length, 2.7f, face), At(length, eave, face), lime, shade, lime, shade);
            Rail(0, length, 3f, 4.2f, .11f, stone.Darkened(.18f));

            // Opposite lots use the street's actual units. Match the two
            // front panes in AddBuilding and the repeated 24-unit bays on
            // the other walls, even on a two-tile cottage.
            float width;
            if (opposite && !entrance)
            {
                if (length < 6f) return;
                int count = Mathf.Clamp(Mathf.CeilToInt(length / 12f), 1, 3);
                float bay = 2f * length / count;
                width = Mathf.Min(5.8f, bay * .23f);
                for (int i = 0; i < count; ++i)
                {
                    float x = -length + bay * i;
                    if (i > 0) Rail(x, .73f, 3.2f, eave - 3f, .56f, wood);
                    Window(x + bay * .5f);
                }
            }
            else if (opposite)
            {
                if (w < 13.5f) return;
                float reserve = house.Civic ? 6.2f : 4.7f;
                width = Mathf.Min(house.Civic ? 3.75f : 2.9f, (length - reserve) * .5f - .85f);
                float reach = Mathf.Clamp(w * .46f, reserve + width + .8f, Mathf.Min(16f, length - width - .8f));
                Window(-reach);
                Window(reach);
            }
            else
            {
                bool pair = length > (entrance ? 12f : 14f);
                if (entrance && !pair) return;
                float reserve = entrance ? (house.Civic ? 6.8f : 5.3f) : 1.4f;
                width = pair ? Mathf.Min(6.3f, (length - reserve) * .5f - 1.4f)
                    : Mathf.Min(6.3f, length - 1.9f);
                if (pair)
                {
                    float reach = (length + reserve) * .5f;
                    Window(-reach);
                    Window(reach);
                    if (!entrance) Rail(0, .73f, 3.2f, eave - 3f, .56f, wood);
                }
                else Window(0);
            }

            void Window(float x)
            {
                float high = Mathf.Min(eave - 4.5f, 15.4f);
                float low = opposite ? high - (entrance ? 5.5f : 6.3f) : 7f;
                float mid = (low + high) * .5f;
                // The paper sits behind the projecting frame and crossbars.
                // A narrow stone sill turns the corner into the wall.
                Rail(x, width, low, high, .13f, paper.Darkened(opposite ? .02f : .16f));
                Rail(x, width + .8f, low - .85f, low + .4f, 1.08f, shadow);
                Rail(x, width + .8f, high - .96f, high + .33f, .88f, wood.Darkened(.27f));
                if (!shutters) Rail(x, width, mid - .39f, mid + .39f, .52f, wood.Darkened(.19f));
                for (int end = -1; end <= 1; end += 2)
                {
                    float edge = x + end * width;
                    // Chamfer the jamb back to the plaster in a single face.
                    float a = face + (end > 0 ? .78f : 0f), b = face + (end > 0 ? 0f : .78f);
                    Color dark = wood.Darkened(.34f);
                    Color left = end > 0 ? wood : dark, right = end > 0 ? dark : wood;
                    Gradient(At(edge - .72f, low + .2f, a), At(edge - .72f, high, a),
                        At(edge + .72f, low + .2f, b), At(edge + .72f, high, b), left, left, right, right);
                    if (shutters) Rail(x + end * width * .72f, width * .23f, low + .2f, high, .60f, wood.Darkened(.24f));
                    else if (curved && width >= (opposite ? 2.8f : 3.1f))
                        Rail(x + end * width * .32f, .39f, low, high, .60f, wood.Darkened(.30f));
                }
                if (!shutters && (!curved || width < (opposite ? 2.8f : 3.1f))) Rail(x, .32f, low, high, .60f, shadow);
                float r = width + .8f;
                ColoredQuad(batch, At(x - r, low + .4f, face), At(x + r, low + .4f, face),
                    At(x - r, low + .4f, face + 1.08f), At(x + r, low + .4f, face + 1.08f), stone.Darkened(.24f));
            }
        }

        void Gradient(Vector3 a, Vector3 b, Vector3 c, Vector3 f, Color ca, Color cb, Color cc, Color cf)
        {
            batch.SetColor(ca);
            batch.AddVertex(a);
            batch.SetColor(cb);
            batch.AddVertex(b);
            batch.SetColor(cc);
            batch.AddVertex(c);
            batch.AddVertex(c);
            batch.SetColor(cb);
            batch.AddVertex(b);
            batch.SetColor(cf);
            batch.AddVertex(f);
        }

        void Deck(float x, float z, float y, Color ink) =>
            ColoredQuad(batch, Point(-x, y, -z), Point(x, y, -z), Point(-x, y, z), Point(x, y, z), ink);

        void Pane(float x, float z, float half, float low, float high, Color ink, int normal = 1)
        {
            half *= normal;
            ColoredQuad(batch, Point(x - half, low, z), Point(x - half, high, z),
                Point(x + half, low, z), Point(x + half, high, z), ink);
        }

        // Skip buried faces. Exterior corners share a single vertex-colour batch.
        void Block(float x, float z, float rx, float rz, float low, float high, Color ink, bool lid = false)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Pane(x, z + side * rz, rx, low, high, ink, side);
                float edge = x + side * rx;
                ColoredQuad(batch, Point(edge, low, z + side * rz), Point(edge, high, z + side * rz),
                    Point(edge, low, z - side * rz), Point(edge, high, z - side * rz), ink.Darkened(.12f));
            }
            if (lid)
                ColoredQuad(batch, Point(x - rx, high, z - rz), Point(x + rx, high, z - rz),
                    Point(x - rx, high, z + rz), Point(x + rx, high, z + rz), ink.Lightened(.07f));
        }

        void Ring(float a, float b, float low, float high, Color ink)
        {
            int sides = shell ? 18 : 12;
            Vector3 bottom = Point(0, low, a * d), upper = Point(0, high, b * d);
            for (int i = 1; i <= sides; ++i)
            {
                float angle = i * Mathf.Tau / sides;
                float x = Mathf.Sin(angle) * w, z = Mathf.Cos(angle) * d;
                Vector3 next = Point(a * x, low, a * z), crown = Point(b * x, high, b * z);
                ColoredQuad(batch, bottom, upper, next, crown, (i & 1) == 0 ? ink : ink.Darkened(shell ? .15f : .06f));
                bottom = next;
                upper = crown;
            }
        }

        // GateRoof's seven rows. Interpolate the glaze on each run of tiles:
        // a little borrowed skylight at the lip, shade below the overlap.
        // No dark grid or coplanar strips to flicker during a camera turn.
        void Pitch(float x, float z, float low, float peak, int bays)
        {
            float rise = (peak - low) / 16f;
            float edge = Mathf.Min(6f, x * .3f);
            float span = x - edge;
            Vector3 Tile(float at, int row, int column = 0)
            {
                int r = Math.Abs(row);
                float along = r switch { 3 => 19f, 2 => 15f, 1 => 7f, _ => 0f };
                float height = r switch { 3 => curved ? 3.7f : 0f, 2 => curved ? 0f : 3f, 1 => curved ? 6f : 10f, _ => 16f };
                if (opposite && curved && r == 3) height = 3f;
                if (curved && Mathf.Abs(at) == x)
                    height += opposite ? 2f : r switch { 3 => 4.6f, 0 => 3.6f, _ => 1.9f };
                // A shallow flute between two caps. Leave the four outer
                // edges untouched so the lip and the upper ridge still meet.
                if (glaze && r is 1 or 2 && column > 1 && column <= bays && (column & 1) == 0)
                    height += .42f;
                return Point(at, low + height * rise, Math.Sign(row) * along * z / 19f);
            }
            float Column(int i) => i == 0 ? -x : i == bays + 2 ? x
                : Mathf.Lerp(-span, span, (i - 1f) / bays);
            for (int col = 0; col < bays + 2; ++col)
            {
                float left = Column(col), right = Column(col + 1);
                bool wing = col == 0 || col == bays + 1;
                Color course = wing ? tile.Darkened(.12f) : tile;
                Vector3 a = Tile(left, -3), b = Tile(right, -3);
                for (int row = -3; row < 3; ++row)
                {
                    Vector3 c = Tile(left, row + 1, col), f = Tile(right, row + 1, col + 1);
                    uint grain = TownGround.Hash(col, row, (uint)id);
                    float glint = .14f + (grain & 7) * .013f;
                    Color ink = course.Darkened(.06f + ((grain >> 4) & 7) * .011f);
                    Color light = ink.Lerp(rim, glint);
                    Color under = ink.Darkened(glaze ? .33f : .16f);
                    Color side = ink.Darkened(glaze ? .09f : .05f);
                    Color top = ink.Lerp(under, .65f);
                    // The overlap reverses on the far slope. The side receiving
                    // light stays the same so adjacent courses read as flutes.
                    if (opposite && glaze && !wing && bays > 2)
                    {
                        // A small raised cap running down each tile seam.
                        // Keep both boundaries flush where the roof curves
                        // up to its ridge or turns out at the gutter.
                        Vector3 u = a.Lerp(b, .21f), v = c.Lerp(f, .21f);
                        if (Math.Abs(row) is 1 or 2) u.Y += rise * .67f;
                        if (Math.Abs(row + 1) is 1 or 2) v.Y += rise * .67f;
                        Color sheen = light.Lerp(rim, .22f);
                        Color here = row < 0 ? sheen : ink, there = row < 0 ? ink : sheen;
                        Gradient(a, u, c, v, under, here, under, there);
                        Gradient(u, b, v, f, here, under, there, under);
                    }
                    else if (row < 0) Gradient(a, b, c, f, light, side, top, under);
                    else Gradient(a, b, c, f, top, under, light, side);
                    if (col == 0) Lip(a, c);
                    if (col == bays + 1) Lip(f, b);
                    a = c;
                    b = f;
                }
            }

            Vector3 cap = Point(0, 0, 1.55f) - Point(0, 0, 0);
            Vector3 high = Vector3.Up * 1.45f, baseLine = Vector3.Down * 1.2f;
            for (int part = 0; part < 3; ++part)
            {
                float left = part switch { 0 => -x, 1 => -span, _ => span };
                float right = part switch { 0 => -span, 1 => span, _ => x };
                Lip(Tile(right, -3), Tile(left, -3));
                Lip(Tile(left, 3), Tile(right, 3));
                Vector3 p = Tile(left, 0), q = Tile(right, 0);
                ColoredQuad(batch, p - cap + high, q - cap + high, p + cap + high, q + cap + high, rim);
                ColoredQuad(batch, p + cap + high, q + cap + high, p + cap + baseLine, q + cap + baseLine, shade);
                ColoredQuad(batch, q - cap + high, p - cap + high, q - cap + baseLine, p - cap + baseLine, shade);
                if (part == 0) ColoredQuad(batch, p - cap + high, p + cap + high, p - cap + baseLine, p + cap + baseLine, rim);
                if (part == 2) ColoredQuad(batch, q + cap + high, q - cap + high, q + cap + baseLine, q - cap + baseLine, rim);
            }

            void Lip(Vector3 a, Vector3 b)
            {
                Vector3 drop = Vector3.Down * (opposite ? Mathf.Max(1.3f, 1.75f * rise) : 2.85f);
                Gradient(a, b, a + drop, b + drop, rim, rim, shade, shade);
            }
        }
    }
}
