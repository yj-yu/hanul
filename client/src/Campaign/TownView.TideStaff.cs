using Godot;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static readonly Vector2I[] QuayNeighbours = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
    private (Vector2 Foot, Vector2 Approach)? _tideStaff;
    private Texture2D? _flatTideStaff;
    private bool _flatTideStaffLoaded;
    private bool _atTideStaff;
    private bool _pendingTideStaff;

    private void PlaceTideStaff(TownPlan plan, Region region)
    {
        _tideStaff = null;
        if (region.Culture.Name != "haein_tidecourt" || region.Terrain != Terrain.Coast ||
            _placed.Find(place => place.Venue == "harbour")?.Door is not { } door)
        {
            return;
        }

        Vector2 dock = TileCentre(door);
        float best = 104f * 104f;
        for (int y = 2; y < plan.Height - 2; y++)
        {
            for (int x = 2; x < plan.Width - 2; x++)
            {
                if (plan[x, y] is not (TownTile.Road or TownTile.Plaza) || _blocked[y * plan.Width + x])
                {
                    continue;
                }

                var street = new Vector2I(x, y);
                Vector2 approach = TileCentre(street);
                float distance = approach.DistanceSquaredTo(dock);
                if (distance < 22f * 22f || distance >= best)
                {
                    continue;
                }

                foreach (Vector2I normal in QuayNeighbours)
                {
                    if (plan[x + normal.X, y + normal.Y] != TownTile.Water)
                    {
                        continue;
                    }

                    Vector2 centre = new((x + 0.5f) * Tile, (y + 0.5f) * Tile);
                    Vector2 edge = centre + (Vector2)normal * (Tile * 0.5f - 1f);
                    Vector2 reading = centre - (Vector2)normal * 5f + ((Vector2)normal).Orthogonal() * 4f;
                    _tideStaff = (edge, reading);
                    best = distance;
                    break;
                }
            }
        }
    }

    private bool TideStaffAtPointer(Vector2 pointer)
    {
        if (_tideStaff is not { } staff)
        {
            return false;
        }

        Vector2 size = new(16f, 34f);
        return CameraView is { } view
            ? view.TrySpritePixel(pointer, staff.Foot, size, new Vector2(0f, -size.Y / 2f), out _, out _)
            : new Rect2(staff.Foot - new Vector2(size.X / 2f, size.Y), size).HasPoint(ToWorld(pointer));
    }

    private void PaintTideStaff(Node2D canvas, Rect2 visible)
    {
        if (_tideStaff is not { } staff || !visible.HasPoint(staff.Foot))
        {
            return;
        }
        if (!_flatTideStaffLoaded)
        {
            _flatTideStaffLoaded = true;
            using var image = new Image();
            byte[] png = Godot.FileAccess.GetFileAsBytes("res://assets/town/outdoors/haein-tide-staff.png");
            if (png.Length > 0 && image.LoadPngFromBuffer(png) == Error.Ok)
            {
                _flatTideStaff = ImageTexture.CreateFromImage(image);
            }
        }
        if (_flatTideStaff is { } texture)
        {
            canvas.DrawTexture(texture, (staff.Foot - new Vector2(7f, 33f)).Round());
            float height = Mathf.Round(TownSpatialView.TideStaffRise(_run!.World.Tide));
            Vector2 point = (staff.Foot - new Vector2(4f, height)).Round();
            canvas.DrawRect(new Rect2(point, new Vector2(8f, 3f)), new Color("#44302a"));
            canvas.DrawRect(new Rect2(point + Vector2.One, new Vector2(6f, 1f)), new Color("#e2a25c"));
        }
    }

    private void ReadTideStaff()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        int change = world.NextLowTideChange(world.Tick);
        Card.Open(() =>
        {
            if (world.Tick >= change)
            {
                change = world.NextLowTideChange(world.Tick);
            }

            bool low = world.IsLowTide(world.Tick);
            string stage = low ? Loc.T("썰물") : world.IsHighTide(world.Tick) ? Loc.T("밀물")
                : world.TideAt(world.Tick + 7) > world.Tide ? Loc.T("물이 차오른다") : Loc.T("물이 빠진다");
            string current = Loc.F("{0} · 수위 {1}%", stage, (world.Tide + 5) / 10);
            WorldDate date = WorldDate.Of(world, change);
            string time = $"{run.DayOf(change)} {date.Hour:00}:{date.Minute:00}";
            string forecast = low ? Loc.F("썰물이 끝나는 때 · {0}", time)
                : Loc.F("다음 썰물 · {0}", time);
            return (Loc.T("나루 물때표"), $"{current}\n{forecast}",
                (IReadOnlyList<DoorChoice>)new[] { new DoorChoice(Loc.T("닫기"), null, Card.Close) });
        });
    }
}
