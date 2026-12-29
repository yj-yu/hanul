using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // The outer map has no free space for a nameplate or an offset standard.
    // Keep the original projected centres: the 10 x 10 cutouts fit the radius-6
    // personal pick, and each unit fits its existing 5 x 5 ArmyTokenHit.
    private enum JourneyPose { Stand, Stride, North, South, Sail, Moor }
    private enum CompanyPose { Fort, East, South, West, North, Passing, Sail, Moor, Clash }

    private ImageTexture? _wayfarerSheet;
    private readonly Dictionary<Color, int> _companyRows = new();

    private void DrawDistantTraveller(CanvasItem canvas, Character hero, int at, Vector2 feet, bool riding, float progress)
    {
        if (!MapFrame.Grow(6).HasPoint(feet)) return;
        Vector2 direction = riding ? MapTangent(at, hero.TravelTo, progress) : Vector2.Zero;
        bool halted = riding && (World.IsHalted(hero) || World.WaitingForTide(hero));
        // Sea rules also apply to some walkable tidal flats. A sleeper on a
        // crossing is still sailing; it is the vessel's movement that matters.
        bool afloat = World.IsSea(at) || riding && (World.IsSea(hero.TravelTo)
            || World.IsAfloat(hero) && _run is not { OnPersonalRoad: true });
        bool moving = riding && !halted;
        JourneyPose pose;
        if (afloat) pose = moving ? JourneyPose.Sail : JourneyPose.Moor;
        else if (!MapWalkDistance.ShouldWalkOnLand(riding, halted,
                     riding && (World.RoadRestUntil(hero).HasValue || World.SeaRestUntil(hero).HasValue)))
            pose = JourneyPose.Stand;
        else if (Mathf.Abs(direction.Y) > Mathf.Abs(direction.X) * 2f)
            pose = direction.Y < 0 ? JourneyPose.North : JourneyPose.South;
        else pose = JourneyPose.Stride;

        // Use recorded progress, never a wall clock. Panning, pausing, hovering
        // or switching graphics modes cannot move the anchor by a pixel.
        bool mirror = direction.X < 0 && pose is JourneyPose.Stride or JourneyPose.Sail;
        bool stepping = pose is JourneyPose.Stride or JourneyPose.North or JourneyPose.South;
        bool stride = stepping && !UiFx.Still && !GameOptions.ReduceCameraMotion && !GameOptions.LowGraphics
            && (Mathf.FloorToInt(progress * 12f) & 1) != 0;
        Rect2 cell = new((int)pose * 20 + (mirror ? 10 : 0), stride ? 10 : 0, 10, 10);
        // The parent clip already tints every sprite. Preserve most of the
        // warm shoulder light in moonlight, with no change at noon.
        Color sun = Daylight.MapTint(MapHour);
        Color lamp = new(1f / sun.R, 1f / sun.G, 1f / sun.B);
        canvas.DrawTextureRectRegion(WayfarerSheet(), new Rect2(feet.X - 5, feet.Y - 5, 10, 10),
            cell, Colors.White.Lerp(lamp, .84f));
    }

    private Vector2 MapTangent(int from, int to, float t)
    {
        Vector2 a = _regionPixels[from], b = _regionPixels[to];
        if (_wayMarks?.BendOf(from, to) is not { } bend) return b - a;
        Vector2 tangent = (bend - a).Lerp(b - bend, t);
        return tangent.IsZeroApprox() ? b - a : tangent;
    }

    private void DrawDistantArmy(CanvasItem canvas, Army army, Vector2 at, Color color)
    {
        bool marching = army.State == ArmyState.Marching && (army.Node < 0 || army.Path.Count > 0);
        CompanyPose pose;
        if (army.State == ArmyState.InBattle) pose = CompanyPose.Clash;
        else if (ArmyAfloat(army)) pose = marching ? CompanyPose.Sail : CompanyPose.Moor;
        else if (!marching) pose = CompanyPose.Fort;
        else
        {
            // A through stop still carries the edge just completed. Do not
            // point towards the unrevealed town on the next leg.
            Vector2 bearing = army.Node < 0
                ? MapTangent(army.EdgeFrom, army.EdgeTo, ArmyLinkProgress(army)) : Vector2.Zero;
            pose = bearing == Vector2.Zero ? CompanyPose.Passing : Mathf.Abs(bearing.Y) > Mathf.Abs(bearing.X)
                ? bearing.Y < 0 ? CompanyPose.North : CompanyPose.South
                : bearing.X < 0 ? CompanyPose.West : CompanyPose.East;
        }

        ImageTexture sheet = WayfarerSheet();
        bool bearer = _run is { HeroMode: true, Hero: { IsAlive: true } rider } && rider.Army == army.Id;
        int y = _companyRows.GetValueOrDefault(color, _companyRows[Neutral]) + (bearer ? 5 : 0);
        canvas.DrawTextureRectRegion(sheet, new Rect2(at.X - 2, at.Y - 2, 5, 5),
            new Rect2((int)pose * 5, y, 5, 5));
        // Keep the selection/command ring separate from the body, as before.
        // Only one company carries the player's shoulder knot.
        if (army.Id == _selectedArmy || bearer || _run!.Commands(army))
        {
            Color rim = army.Id == _selectedArmy ? Selection : bearer ? HeroColor : Ink;
            canvas.DrawTextureRectRegion(sheet, new Rect2(at.X - 5, at.Y - 5, 11, 11),
                new Rect2(0, 20, 11, 11), rim);
        }
    }

    private void DropWayfarerSheet()
    {
        TreeExiting -= DropWayfarerSheet;
        _wayfarerSheet?.Dispose();
        _wayfarerSheet = null;
        _companyRows.Clear();
    }

    private ImageTexture WayfarerSheet()
    {
        if (_wayfarerSheet != null) return _wayfarerSheet;
        // All factions share one nearest-filtered texture. Rasterize these
        // original cutouts once on the first distant view, not on every zoom.
        const int width = 120, start = 32;
        void AddDye(Color dye) => _companyRows.TryAdd(dye, start + _companyRows.Count * 10);
        AddDye(Neutral);
        AddDye(OutlawColor);
        AddDye(BandColor);
        AddDye(HeroColor);
        foreach (Color dye in _factionColor.Values) AddDye(dye);
        int height = start + _companyRows.Count * 10;
        var pixels = new byte[width * height * 4];

        void Dot(int x, int y, Color paint)
        {
            int i = (x + width * y) * 4;
            pixels[i] = (byte)paint.R8;
            pixels[i + 1] = (byte)paint.G8;
            pixels[i + 2] = (byte)paint.B8;
            pixels[i + 3] = (byte)paint.A8;
        }

        Color ink = UiPalette.Void, shadow = new(ink, .72f), hair = new("#613746");
        Color cheek = new("#ffb174"), scarf = new("#fff8ce"), gold = new("#ffce36");
        Color fold = new("#e76726"), lining = new("#902f32"), wake = new("#7be0ed");
        void Person(JourneyPose pose, params string[] rows)
        {
            for (int frame = 0; frame < 2; frame++)
            for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
            {
                // Only the boots exchange places. A still profile keeps the
                // long hem on the trailing side and the lit hand in front.
                char code = rows[y][x];
                if (frame == 1 && y == 8 && pose is JourneyPose.Stride or JourneyPose.North or JourneyPose.South)
                    code = "...#G#G#.."[x];
                if (code == '.') continue;
                Color paint = code switch
                {
                    '#' => ink, ':' => shadow, 'H' => hair, 'F' => cheek, 'W' => scarf,
                    'G' => gold, 'O' => fold, 'R' => lining, '~' => wake,
                    _ => throw new InvalidOperationException("Unexpected traveller pixel"),
                };
                int col = (int)pose * 20;
                Dot(col + x, frame * 10 + y, paint);
                Dot(col + 19 - x, frame * 10 + y, paint);
            }
        }
        Person(JourneyPose.Stand,
            "...####...", "..#HHHH#..", "..#WGGG#..", "..#F#FF#..", ".#WWWWGG#.",
            ".#GO#OGF#.", ".#GORROG#.", ".#OG##GO#.", "..:##:##:.", "...::::...");
        Person(JourneyPose.Stride,
            "....###...", "...#HHH#..", "..#HWGGG#.", "...#FF#F#.", ".#GWWWW#..",
            "#GGOOGGF#.", "#ORRO#G#..", ".#GG###G#.", ".:##::#G#.", "...::::...");
        Person(JourneyPose.North,
            "...####...", "..#HHHH#..", "..#GGGG#..", "..#HHHH#..", ".#WWWWWW#.",
            ".#FGOGGF#.", ".#GOOGOG#.", ".#GOOROG#.", ".:##::##:.", "...::::...");
        Person(JourneyPose.South,
            "...####...", "..#HHHH#..", "..#WGGG#..", "..#F#F##..", ".#WFFFFW#.",
            ".#GOWWOG#.", ".#FOROGF#.", "..#G##G#..", ".:##::##:.", "...::::...");
        Person(JourneyPose.Sail,
            "...###....", "..#OGW#...", "...#GWW#..", "..#OGWWW#.", "..#OGWWG#.",
            ".#OR#GG#..", "#WWWWWWWW#", ".#ROOOGG#.", ".~######~.", "...~~~~...");
        Person(JourneyPose.Moor,
            "....##....", "..#OG#....", "...#W#....", "....G#....", "..#WWWW#..",
            "..#GOGG#..", "#WWWWWWWW#", ".#ROOOGG#.", "..######..", "...~..~...");

        // Leave air between the rim and the symbol, especially on the sea.
        for (int y = -5; y <= 5; y++)
        for (int x = -5; x <= 5; x++)
            if (x * x + y * y is >= 21 and <= 29) Dot(5 + x, 25 + y, Colors.White);

        string[] fort = { "#.#.#", "#WCC#", "#CCC#", "#C#C#", "##.##" };
        string[] march = { ".##..", "#WC#.", "#CCC#", "#CC#.", ".##.." };
        string[] passing = { "..#..", ".#W#.", "#CCC#", ".#C#.", "..#.." };
        string[] sail = { "..#..", ".#W#.", ".CCW#", "#CCC#", ".###." };
        string[] moor = { "..#..", "..W..", "#####", "#CCC#", ".###." };
        string[] clash = { "W#.#W", "#C#C#", ".#O#.", "#C#C#", "W#.#W" };
        foreach (var (dye, top) in _companyRows)
        {
            Color cloth = dye.Lerp(Colors.White, .10f);
            Color edge = cloth.Lerp(Colors.White, .49f);
            for (int state = 0; state <= (int)CompanyPose.Clash; state++)
            {
                CompanyPose pose = (CompanyPose)state;
                string[] body = pose switch
                {
                    CompanyPose.Fort => fort, CompanyPose.Sail => sail, CompanyPose.Moor => moor,
                    CompanyPose.Clash => clash, CompanyPose.Passing => passing, _ => march,
                };
                for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                {
                    char code = body[y][x];
                    if (code == '.') continue;
                    Color paint = code switch { '#' => ink, 'W' => edge, 'O' => fold, _ => cloth };
                    (int u, int v) = pose switch
                    {
                        CompanyPose.South => (4 - y, x), CompanyPose.West => (4 - x, y),
                        CompanyPose.North => (y, 4 - x), _ => (x, y),
                    };
                    Dot(state * 5 + u, top + v, paint);
                    Dot(state * 5 + u, top + 5 + v, code == 'W' ? scarf : x == 2 && (y == 2 || y == 3) ? gold : paint);
                }
            }
        }
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        _wayfarerSheet = ImageTexture.CreateFromImage(image);
        TreeExiting += DropWayfarerSheet;
        return _wayfarerSheet;
    }
}
