using Godot;
using Hanul.Sim.Battle;

namespace Hanul.Client;

/// <summary>
/// Draws a siege field's town wall in pixel art: a stone walkway with merlons on its outer edge, a shadow on the
/// ground before it, watchtowers with tiled roofs along it, and the gate's two oak leaves in the middle, cracking as
/// they are battered and lying in splinters once they fall. Presentation only; the wall's rules live in the sim.
/// </summary>
public sealed class BattleWalls
{
    private const int Tile = BattleScene.PixelsPerTile;
    private const int TowerEvery = 32;

    private static readonly Color Shadow = new(0f, 0f, 0f, 0.28f);
    private static readonly Color Stone = new("#8d8576");
    private static readonly Color StoneDark = new("#6b6458");
    private static readonly Color StoneLight = new("#b9b09e");
    private static readonly Color Mortar = new("#5a5449");
    private static readonly Color Walk = new("#a29a88");
    private static readonly Color Roof = new("#a8443a");
    private static readonly Color RoofDark = new("#7a2d28");
    private static readonly Color RoofLight = new("#cf6a52");
    private static readonly Color Oak = new("#7a5230");
    private static readonly Color OakDark = new("#553820");
    private static readonly Color Iron = new("#3b3a3f");
    private static readonly Color Rubble = new("#7d6f5c");
    private static readonly Color Splinter = new("#9a6b3e");
    private static readonly Color BarBack = new(0f, 0f, 0f, 0.6f);
    private static readonly Color BarFill = new("#e0b63c");

    /// <summary>The painted siege engines; the engines fall back to plain shapes without them.</summary>
    public FxArt? Engines { get; set; }

    /// <summary>The battle effects, for the flames on a burning engine.</summary>
    public FxArt? Fx { get; set; }

    /// <summary>Draws the wall within the camera's view; does nothing on a field without walls.</summary>
    public void Draw(CanvasItem canvas, BattleWorld world, Camera2D camera)
    {
        if (!world.IsSiege)
        {
            return;
        }

        DrawWall(canvas, world, camera);
        foreach (SiegeEngine engine in world.Engines)
        {
            DrawEngine(canvas, world, engine);
        }
    }

    private void DrawWall(CanvasItem canvas, BattleWorld world, Camera2D camera)
    {
        Battlefield field = world.Field;
        int size = field.Size;
        int wallX = -1;
        for (int x = 0; x < size && wallX < 0; x++)
        {
            if (field.At(x, 0) is Ground.Wall or Ground.Gate)
            {
                wallX = x;
            }
        }

        if (wallX < 0)
        {
            return;
        }

        Rect2 view = camera.GetViewportRect();
        Vector2 centre = camera.GetScreenCenterPosition();
        Vector2 half = view.Size / (2f * camera.Zoom);
        int top = Math.Max(0, (int)((centre.Y - half.Y) / Tile) - 3);
        int bottom = Math.Min(size, (int)((centre.Y + half.Y) / Tile) + 4);
        float left = wallX * Tile;
        if (left + 2 * Tile < centre.X - half.X - 64 || left > centre.X + half.X + 64)
        {
            return;
        }

        int gateTop = -1;
        int gateBottom = -1;
        for (int y = 0; y < size; y++)
        {
            if (field.At(wallX, y) == Ground.Gate)
            {
                gateTop = gateTop < 0 ? y : gateTop;
                gateBottom = y + 1;
            }
        }

        for (int y = top; y < bottom; y++)
        {
            if (field.At(wallX, y) == Ground.Gate)
            {
                continue;
            }

            DrawWallRow(canvas, left, y);
        }

        if (gateTop >= 0)
        {
            DrawGate(canvas, world, left, gateTop, gateBottom);
        }

        for (int y = TowerEvery / 2; y < size; y += TowerEvery)
        {
            if (y >= top - 2 && y < bottom + 2 && (gateTop < 0 || y < gateTop - 3 || y > gateBottom + 2))
            {
                DrawTower(canvas, left, y);
            }
        }

        if (gateTop >= 0)
        {
            DrawTower(canvas, left, gateTop - 2);
            DrawTower(canvas, left, gateBottom + 1);
            if (world.GateStands && world.GateHp < BattleWorld.GateMaxHp)
            {
                float t = (float)world.GateHp / BattleWorld.GateMaxHp;
                Vector2 at = new(left - 8, gateTop * Tile - 3 * Tile - 10);
                canvas.DrawRect(new Rect2(at, new Vector2(48, 5)), BarBack);
                canvas.DrawRect(new Rect2(at + new Vector2(1, 1), new Vector2(MathF.Round(46 * t), 3)), BarFill);
            }
        }
    }

    private static readonly Color Hide = new("#8a6a48");
    private static readonly Color HideDark = new("#5e4630");
    private static readonly Color Plank = new("#a07448");
    private static readonly Color PlankDark = new("#6e4c2c");
    private static readonly Color Char = new("#2c2622");
    private static readonly Color Ember = new("#e8742c");

    /// <summary>
    /// A siege engine in pixel art: the ram a hide-roofed shed on wheels with its iron-capped beam swinging at the gate,
    /// the tower a plank tower with hide panels that drops its bridge onto the wall, a ladder two rails and rungs laid
    /// against the stones. A destroyed engine is a charred heap; a hurt one glows with embers.
    /// </summary>
    private void DrawEngine(CanvasItem canvas, BattleWorld world, SiegeEngine engine)
    {
        float x = (float)engine.Position.X.ToDouble() * Tile;
        float y = (float)engine.Position.Y.ToDouble() * Tile;
        if (Engines is { } art && DrawPainted(canvas, art, world, engine, x, y))
        {
            return;
        }

        if (!engine.Stands)
        {
            canvas.DrawRect(new Rect2(x - 18, y - 6, 36, 12), Char);
            for (int i = 0; i < 8; i++)
            {
                int h = (engine.Id * 31 + i * 7919) % 997;
                canvas.DrawRect(new Rect2(x - 16 + h % 32, y - 6 + (h / 32) % 10, 3, 1), i % 3 == 0 ? Ember : PlankDark);
            }

            return;
        }

        bool hurt = engine.Hp * 2 < SiegeRules.MaxHp(engine.Kind);
        switch (engine.Kind)
        {
            case SiegeEngineKind.Ram:
            {
                canvas.DrawRect(new Rect2(x - 22, y + 8, 44, 6), Shadow);
                foreach (float wx in new[] { x - 16f, x + 10f })
                {
                    canvas.DrawRect(new Rect2(wx, y + 6, 7, 7), Iron);
                    canvas.DrawRect(new Rect2(wx + 2, y + 8, 3, 3), PlankDark);
                }

                // The beam swings once a second while it works at the gate.
                float swing = engine.State == SiegeEngineState.Docked && world.GateStands
                    ? 4f * MathF.Sin(world.Tick * MathF.Tau / SimClockTicks)
                    : 0f;
                canvas.DrawRect(new Rect2(x - 20 + swing, y - 2, 46, 5), Oak);
                canvas.DrawRect(new Rect2(x + 24 + swing, y - 3, 6, 7), Iron);

                // Hide roof in two slopes.
                canvas.DrawRect(new Rect2(x - 22, y - 14, 44, 8), Hide);
                canvas.DrawRect(new Rect2(x - 18, y - 18, 36, 4), HideDark);
                canvas.DrawRect(new Rect2(x - 22, y - 7, 44, 1), HideDark);
                canvas.DrawRect(new Rect2(x - 22, y - 6, 2, 10), PlankDark);
                canvas.DrawRect(new Rect2(x + 20, y - 6, 2, 10), PlankDark);
                break;
            }

            case SiegeEngineKind.Tower:
            {
                // Three tiles wide and tall on the map, drawn standing up the screen from its foot.
                canvas.DrawRect(new Rect2(x - 26, y + 10, 52, 8), Shadow);
                var body = new Rect2(x - 22, y - 70, 44, 82);
                canvas.DrawRect(body, PlankDark);
                for (float py = body.Position.Y + 2; py < body.End.Y; py += 6)
                {
                    canvas.DrawRect(new Rect2(body.Position.X + 2, py, body.Size.X - 4, 4), Plank);
                }

                canvas.DrawRect(new Rect2(body.Position.X, body.Position.Y + 20, body.Size.X, 3), PlankDark);
                canvas.DrawRect(new Rect2(body.Position.X, body.Position.Y + 48, body.Size.X, 3), PlankDark);
                canvas.DrawRect(new Rect2(body.Position.X + 4, body.Position.Y + 26, body.Size.X - 8, 18), Hide);
                canvas.DrawRect(new Rect2(body.Position.X + 4, body.Position.Y + 54, body.Size.X - 8, 18), Hide);
                for (int k = 0; k < 4; k++)
                {
                    canvas.DrawRect(new Rect2(body.Position.X + 2 + k * 12, body.Position.Y - 6, 6, 6), PlankDark);
                }

                foreach (float wx in new[] { x - 20f, x + 12f })
                {
                    canvas.DrawRect(new Rect2(wx, y + 8, 9, 9), Iron);
                }

                if (engine.State == SiegeEngineState.Docked)
                {
                    // The bridge lies across onto the battlements.
                    canvas.DrawRect(new Rect2(x + 22, y - 64, 26, 6), Oak);
                    canvas.DrawRect(new Rect2(x + 22, y - 64, 26, 1), Plank);
                }
                else
                {
                    canvas.DrawRect(new Rect2(x + 18, y - 70, 6, 34), Oak);
                }

                break;
            }

            default:
            {
                // Two rails leaning from the ground before the wall up to its parapet, with rungs between.
                float top = y - 26;
                canvas.DrawLine(new Vector2(x - 6, y + 6), new Vector2(x + 10, top), PlankDark, 2f);
                canvas.DrawLine(new Vector2(x + 2, y + 6), new Vector2(x + 18, top), PlankDark, 2f);
                for (int r = 1; r < 6; r++)
                {
                    float t = r / 6f;
                    Vector2 a = new Vector2(x - 6, y + 6).Lerp(new Vector2(x + 10, top), t);
                    canvas.DrawLine(a, a + new Vector2(8, 0), Plank, 1f);
                }

                break;
            }
        }

        if (hurt)
        {
            int flicker = (world.Tick / 3 + engine.Id) % 3;
            canvas.DrawRect(new Rect2(x - 8 + flicker * 4, y - 20, 3, 4), Ember);
            canvas.DrawRect(new Rect2(x + 4 - flicker * 3, y - 12, 2, 3), Ember);
        }
    }

    /// <summary>
    /// Draws the engine from the painted sheet, standing on the same ground as the plain shapes: the ram's beam picks
    /// one of three swing frames, the tower lets its bridge down when docked, and a hurt engine burns with real flames.
    /// </summary>
    private bool DrawPainted(CanvasItem canvas, FxArt art, BattleWorld world, SiegeEngine engine, float x, float y)
    {
        float seconds = world.Tick / SimClockTicks;
        if (!engine.Stands)
        {
            if (art.FrameCount("wreck") == 0)
            {
                return false;
            }

            art.DrawStanding(canvas, "wreck", art.FrameAt("wreck", seconds + engine.Id * 0.37f, loop: true), new Vector2(x, y + 8), Colors.White);
            if (Fx is { } smoke && smoke.FrameCount("smoke") > 0)
            {
                float t = seconds + engine.Id * 0.53f;
                smoke.DrawStanding(canvas, "smoke", smoke.FrameAt("smoke", t, loop: true), new Vector2(x - 4, y - 2), new Color(1f, 1f, 1f, 0.55f));
            }

            return true;
        }

        switch (engine.Kind)
        {
            case SiegeEngineKind.Ram when art.FrameCount("ram") >= 3:
            {
                canvas.DrawRect(new Rect2(x - 26, y + 11, 52, 5), Shadow);
                float swing = engine.State == SiegeEngineState.Docked && world.GateStands
                    ? MathF.Sin(world.Tick * MathF.Tau / SimClockTicks)
                    : 0f;
                int frame = swing < -0.4f ? 0 : swing > 0.4f ? 2 : 1;
                art.DrawStanding(canvas, "ram", frame, new Vector2(x + 3, y + 16), Colors.White);
                break;
            }

            case SiegeEngineKind.Tower when art.FrameCount("tower") >= 2:
                canvas.DrawRect(new Rect2(x - 28, y + 12, 56, 6), Shadow);
                art.DrawStanding(canvas, "tower", engine.State == SiegeEngineState.Docked ? 1 : 0, new Vector2(x + 4, y + 18), Colors.White);
                break;

            case SiegeEngineKind.Ladder when art.FrameCount("ladder") >= 1:
                art.DrawStanding(canvas, "ladder", 0, new Vector2(x + 6, y + 8), Colors.White);
                break;

            default:
                return false;
        }

        if (engine.Hp * 2 < SiegeRules.MaxHp(engine.Kind) && Fx is { } fx && fx.FrameCount("flame") > 0)
        {
            float tall = engine.Kind == SiegeEngineKind.Tower ? -40f : -10f;
            for (int k = 0; k < 2; k++)
            {
                float t = seconds + engine.Id * 0.29f + k * 0.41f;
                var at = new Vector2(x - 8 + k * 14, y + tall + k * 6);
                fx.DrawStanding(canvas, "flame", fx.FrameAt("flame", t, loop: true), at, Colors.White, 0.75f);
            }
        }

        return true;
    }

    private const float SimClockTicks = Hanul.Sim.Core.SimClock.BattleTicksPerSecond;

    private static void DrawWallRow(CanvasItem canvas, float left, int y)
    {
        float top = y * Tile;
        canvas.DrawRect(new Rect2(left - 6, top, 6, Tile), Shadow);
        canvas.DrawRect(new Rect2(left, top, 2 * Tile, Tile), Stone);

        // Brick courses, staggered every other row of blocks.
        for (int row = 0; row < 2; row++)
        {
            float ry = top + row * 8;
            canvas.DrawRect(new Rect2(left, ry + 7, 2 * Tile, 1), Mortar);
            int offset = ((y * 2 + row) & 1) == 0 ? 0 : 5;
            for (float bx = left + offset; bx < left + 2 * Tile; bx += 10)
            {
                canvas.DrawRect(new Rect2(bx, ry, 1, 7), Mortar);
            }
        }

        // The walkway behind the parapet, and the parapet's merlons on the outer (left) edge.
        canvas.DrawRect(new Rect2(left + 9, top, 2 * Tile - 12, Tile), new Color(Walk, 0.85f));
        canvas.DrawRect(new Rect2(left + 9, top, 1, Tile), StoneDark);
        canvas.DrawRect(new Rect2(left, top, 8, Tile), StoneDark);
        for (int m = 0; m < 2; m++)
        {
            float my = top + m * 8;
            canvas.DrawRect(new Rect2(left, my, 8, 5), Stone);
            canvas.DrawRect(new Rect2(left, my, 8, 1), StoneLight);
        }

        canvas.DrawRect(new Rect2(left + 2 * Tile - 2, top, 2, Tile), StoneDark);
    }

    private static void DrawTower(CanvasItem canvas, float left, int y)
    {
        // A square watchtower 3 tiles across, centred on the wall, under a hipped roof of red tiles with upturned eaves.
        float cx = left + Tile;
        float cy = y * Tile + Tile / 2f;
        var body = new Rect2(cx - 22, cy - 18, 44, 36);
        canvas.DrawRect(new Rect2(body.Position - new Vector2(6, -4), body.Size), Shadow);
        canvas.DrawRect(body, StoneDark);
        canvas.DrawRect(new Rect2(body.Position + new Vector2(2, 2), body.Size - new Vector2(4, 4)), Stone);
        for (float by = body.Position.Y + 8; by < body.End.Y - 2; by += 8)
        {
            canvas.DrawRect(new Rect2(body.Position.X + 2, by, body.Size.X - 4, 1), Mortar);
        }

        // Roof: stepped bands, widest at the eaves, with tips that curl up at the corners.
        float roofBottom = cy + 4;
        for (int band = 0; band < 5; band++)
        {
            float w = 54 - band * 9;
            float h = 6;
            float ry = roofBottom - (band + 1) * h;
            canvas.DrawRect(new Rect2(MathF.Round(cx - w / 2), ry, w, h), band % 2 == 0 ? Roof : RoofDark);
            canvas.DrawRect(new Rect2(MathF.Round(cx - w / 2), ry, w, 1), RoofLight);
        }

        canvas.DrawRect(new Rect2(cx - 29, roofBottom - 9, 4, 3), Roof);
        canvas.DrawRect(new Rect2(cx + 25, roofBottom - 9, 4, 3), Roof);
        canvas.DrawRect(new Rect2(cx - 30, roofBottom - 11, 2, 2), RoofLight);
        canvas.DrawRect(new Rect2(cx + 28, roofBottom - 11, 2, 2), RoofLight);
        canvas.DrawRect(new Rect2(cx - 2, roofBottom - 34, 4, 4), new Color("#e0b63c"));
    }

    private static void DrawGate(CanvasItem canvas, BattleWorld world, float left, int gateTop, int gateBottom)
    {
        float top = gateTop * Tile;
        float height = (gateBottom - gateTop) * Tile;
        if (!world.GateStands)
        {
            // Splinters and broken stone where the gate stood.
            canvas.DrawRect(new Rect2(left, top, 2 * Tile, height), Rubble);
            for (int i = 0; i < 40; i++)
            {
                int h = (i * 7919 + 13) % 9973;
                float px = left + h % (2 * Tile - 4);
                float py = top + (h / 7) % (int)(height - 2);
                bool wood = i % 3 != 0;
                canvas.DrawRect(new Rect2(px, py, wood ? 4 : 2, wood ? 1 : 2), wood ? Splinter : StoneDark);
            }

            return;
        }

        float middle = top + height / 2f;
        canvas.DrawRect(new Rect2(left - 6, top, 6, height), Shadow);
        canvas.DrawRect(new Rect2(left, top, 2 * Tile, height), OakDark);
        for (float py = top + 1; py < top + height; py += 4)
        {
            canvas.DrawRect(new Rect2(left + 1, py, 2 * Tile - 2, 3), Oak);
        }

        // Iron bands and studs, and the seam where the two leaves meet.
        foreach (float band in new[] { top + 10, middle - 14, middle + 12, top + height - 12 })
        {
            canvas.DrawRect(new Rect2(left, band, 2 * Tile, 3), Iron);
            for (float sx = left + 3; sx < left + 2 * Tile; sx += 7)
            {
                canvas.DrawRect(new Rect2(sx, band + 1, 1, 1), StoneLight);
            }
        }

        canvas.DrawRect(new Rect2(left, middle - 1, 2 * Tile, 2), Iron);

        // Cracks that open as the gate is battered.
        float damage = 1f - (float)world.GateHp / BattleWorld.GateMaxHp;
        int cracks = (int)(damage * 10);
        for (int i = 0; i < cracks; i++)
        {
            float cy = top + 6 + (i * 37 % (int)(height - 12));
            float cx = left + 4 + (i * 11 % (2 * Tile - 10));
            for (int k = 0; k < 4; k++)
            {
                canvas.DrawRect(new Rect2(cx + k, cy + k * (i % 2 == 0 ? 1 : -1), 1, 2), Iron);
            }
        }
    }
}
