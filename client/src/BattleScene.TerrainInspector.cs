using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private const int TerrainInspectionRadius = 8;
    private static readonly Color FordContourColor = UiPalette.Jade.Lerp(UiPalette.Sky, 0.4f);

    private PanelContainer? _terrainInspector;
    private Label? _terrainHeading;
    private Label? _terrainMovement;
    private Label? _terrainWading;
    private Label? _terrainCover;
    private Label? _terrainRange;
    private Label? _terrainCharge;
    private Vector2 _terrainPointer;
    private Ground _terrainGround;
    private Battlefield? _terrainContourField;
    private Vector2I _terrainContourCell;
    private Ground? _terrainContourKind;
    private Vector2[] _terrainContour = [];
    private Vector2[] _projectedTerrainContour = [];
    private (Squad Squad, int Tick)? _waterRosterKey;
    private string? _waterRosterLanguage;
    private int _waterRosterWet;
    private int _waterRosterAlive;
    private (int Wet, int Alive)? _waterRosterLabelCounts;

    private void BuildTerrainInspector(CanvasLayer layer)
    {
        _terrainInspector = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            CustomMinimumSize = new Vector2(179f, 0f),
        };
        _terrainInspector.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 5));
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 2);
        _terrainInspector.AddChild(rows);
        _terrainHeading = AddLine(UiPalette.GoldHi);
        _terrainMovement = AddLine(UiPalette.Cream);
        _terrainWading = AddLine(UiPalette.Sky);
        _terrainCover = AddLine(UiPalette.CreamLo);
        _terrainRange = AddLine(UiPalette.CreamLo);
        _terrainCharge = AddLine(UiPalette.CreamLo);
        layer.AddChild(_terrainInspector);

        Label AddLine(Color color)
        {
            Label line = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: color);
            line.MouseFilter = Control.MouseFilterEnum.Ignore;
            rows.AddChild(line);
            return line;
        }
    }

    private void UpdateTerrainInspector()
    {
        if (_terrainInspector is null)
        {
            return;
        }
        if (!_commandMode || World.IsOver || !Input.IsKeyPressed(Key.Alt) || _leftDragFrom.HasValue ||
            _rightDragFrom.HasValue || _panningBattle || GetViewport().GuiGetHoveredControl() is not null)
        {
            _terrainInspector.Hide();
            return;
        }

        _terrainPointer = GetGlobalMousePosition();
        FixVec2 tile = ToTiles(GroundUnder(_terrainPointer));
        Fix64 edge = Fix64.FromInt(World.Field.Size);
        if (tile.X < Fix64.Zero || tile.Y < Fix64.Zero || tile.X >= edge || tile.Y >= edge)
        {
            _terrainInspector.Hide();
            return;
        }

        Ground ground = World.GroundAt(tile);
        _terrainGround = ground;
        Ground? contour = ground switch
        {
            Ground.Ford or Ground.Water => Ground.Ford,
            Ground.Cliff => Ground.Cliff,
            _ => null,
        };
        if (contour is Ground kind)
        {
            UpdateTerrainContour(World.Field, new Vector2I(tile.X.FloorToInt(), tile.Y.FloorToInt()), kind);
        }
        int slowest = int.MaxValue, fastest = 0, leastExposed = int.MaxValue, mostExposed = 0;
        bool chargingUnit = false;
        Squad? single = null;
        foreach (int id in _selectedSquads)
        {
            if ((uint)id >= World.Squads.Count || World.Squads[id] is not { IsFighting: true } squad || squad.Side != LocalSide)
            {
                continue;
            }
            single = squad;
            UnitType unit = World.UnitTypeOf(squad);
            int speed = Percent(Battlefield.SpeedFactor(ground, unit.Traits, (unit.Traits & UnitTraits.Mounted) != 0));
            int exposed = Percent(Battlefield.CoverFactor(Ground.Open, ground, unit.Traits));
            slowest = Math.Min(slowest, speed);
            fastest = Math.Max(fastest, speed);
            leastExposed = Math.Min(leastExposed, exposed);
            mostExposed = Math.Max(mostExposed, exposed);
            chargingUnit |= unit.Stats.Charge > 0;
        }

        bool selected = slowest != int.MaxValue;
        _terrainHeading!.Text = Loc.F("지형, {0}", BattleGroundName(ground));
        _terrainMovement!.Text = ground switch
        {
            Ground.Gate => Loc.T("성문이 닫혀 통과할 수 없다"),
            Ground.Cliff => Loc.T("절벽은 통과할 수 없다"),
            _ => selected
                ? Loc.F("선택 부대 이동 배율 {0}%", ReadoutRange(slowest, fastest))
                : Loc.F("이동 배율, 보병 {0}%, 기병 {1}%",
                    Percent(Battlefield.SpeedFactor(ground, mounted: false)), Percent(Battlefield.SpeedFactor(ground, mounted: true))),
        };
        if (!selected)
        {
            leastExposed = mostExposed = Percent(Battlefield.CoverFactor(Ground.Open, ground));
        }
        _terrainCover!.Visible = leastExposed != 100 || mostExposed != 100;
        if (_terrainCover.Visible)
        {
            _terrainCover.Text = Loc.F("평지 사격에서 받는 명중 배율 {0}%", ReadoutRange(leastExposed, mostExposed));
        }
        _terrainRange!.Text = TerrainRangeText(ground, _selectedSquads.Count == 1 ? single : null) ?? string.Empty;
        _terrainRange.Visible = _terrainRange.Text.Length > 0;
        _terrainCharge!.Visible = chargingUnit && !Battlefield.AllowsCharge(ground);
        _terrainCharge.Text = Loc.T("돌격 보너스 없음");
        UpdateTerrainWading(ground, tile, _selectedSquads.Count == 1 ? single : null);
        Vector2 size = _terrainInspector.GetCombinedMinimumSize();
        _terrainInspector.Size = size;
        _terrainInspector.Position = new Vector2(636f - size.X, 291f - size.Y);
        _terrainInspector.Visible = true;
    }

    private string? TerrainRangeText(Ground ground, Squad? squad)
    {
        if (squad is not null)
        {
            if (World.RangedReachAt(squad, ground) is not Fix64 projected || !World.HasAmmunition(squad))
                return null;

            Fix64 current = World.RangedReachAt(squad, World.GroundAt(squad.Anchor)) ?? projected;
            return current == projected ? Loc.F("사거리 {0}칸", ReachText(projected))
                : Loc.F("사거리 {0}칸 → {1}칸", ReachText(current), ReachText(projected));
        }

        int range = Percent(Battlefield.RangeFactor(ground));
        return range == 100 ? null : Loc.F("원거리 사거리 {0}%", range);
    }

    private static string ReachText(Fix64 reach) => reach.ToDouble().ToString("0.#", CultureInfo.InvariantCulture);

    private void UpdateTerrainWading(Ground ground, FixVec2 pointer, Squad? squad)
    {
        if (squad is null || ground is not (Ground.Water or Ground.Ford)
            || FixVec2.DistanceSquared(pointer, squad.Anchor) > Fix64.FromInt(TerrainInspectionRadius * TerrainInspectionRadius)
            || World.GroundAt(squad.Anchor) is not (Ground.Water or Ground.Ford))
        {
            _terrainWading!.Hide();
            return;
        }

        _terrainWading!.Show();
        // Snapshot loads create new squad instances, including a resync at the same tick.
        var key = (squad, World.Tick);
        bool counted = _waterRosterKey != key;
        if (counted)
        {
            _waterRosterKey = key;
            (_waterRosterWet, _waterRosterAlive) = CountDeepWater(World, squad);
        }

        var counts = (_waterRosterWet, _waterRosterAlive);
        if (_waterRosterLabelCounts != counts || _waterRosterLanguage != Loc.Language)
        {
            _waterRosterLabelCounts = counts;
            _waterRosterLanguage = Loc.Language;
            _terrainWading.Text = Loc.F("선택 부대, 깊은 물 {0}/{1}명", _waterRosterWet, _waterRosterAlive);
        }
    }

    private static (int Wet, int Alive) CountDeepWater(BattleWorld world, Squad squad)
    {
        int wet = 0, alive = 0;
        foreach (ref readonly Soldier soldier in world.Soldiers.Slice(squad.FirstSoldier, squad.SoldierCount))
        {
            if (!soldier.IsAlive)
            {
                continue;
            }

            alive++;
            if (world.GroundAt(soldier.Position) == Ground.Water)
            {
                wet++;
            }
        }

        return (wet, alive);
    }

    internal static int Percent(Fix64 factor) => (factor * Fix64.FromInt(100) + Fix64.Half).FloorToInt();

    private static string ReadoutRange(int start, int end) => start == end ? $"{start}" : $"{start}–{end}";

    internal static string BattleGroundName(Ground ground) => ground switch
    {
        Ground.Forest => Loc.T("숲"),
        Ground.Hill => Loc.T("언덕"),
        Ground.Road => Loc.T("도로"),
        Ground.Ford => Loc.T("여울"),
        Ground.Water => Loc.T("물"),
        Ground.Marsh => Loc.T("습지"),
        Ground.Hamlet => Loc.T("농가 터"),
        Ground.Courtyard => Loc.T("공동 마당"),
        Ground.StoneBank => Loc.T("낮은 돌담"),
        Ground.Cliff => Loc.T("절벽"),
        Ground.Wall => Loc.T("성벽"),
        Ground.Gate => Loc.T("성문"),
        _ => Loc.T("평지"),
    };

    private void UpdateTerrainContour(Battlefield field, Vector2I cell, Ground kind)
    {
        if (ReferenceEquals(field, _terrainContourField) && cell == _terrainContourCell && kind == _terrainContourKind)
        {
            return;
        }

        _terrainContourField = field;
        _terrainContourCell = cell;
        _terrainContourKind = kind;
        _terrainContour = BuildTerrainContour(field, cell, kind);
    }

    private static Vector2[] BuildTerrainContour(Battlefield field, Vector2I cell, Ground kind)
    {
        int left = Math.Max(0, cell.X - TerrainInspectionRadius);
        int top = Math.Max(0, cell.Y - TerrainInspectionRadius);
        int right = Math.Min(field.Size - 1, cell.X + TerrainInspectionRadius);
        int bottom = Math.Min(field.Size - 1, cell.Y + TerrainInspectionRadius);
        var edges = new List<Vector2>();
        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                if (field.At(x, y) != kind)
                {
                    continue;
                }

                Vector2 nw = new(x * PixelsPerTile, y * PixelsPerTile);
                Vector2 ne = nw + Vector2.Right * PixelsPerTile;
                Vector2 sw = nw + Vector2.Down * PixelsPerTile;
                Vector2 se = sw + Vector2.Right * PixelsPerTile;

                // Sample the whole field across every edge, including neighbours beyond the inspection area.
                AddEdge(x, y - 1, nw, ne);
                AddEdge(x + 1, y, ne, se);
                AddEdge(x, y + 1, se, sw);
                AddEdge(x - 1, y, sw, nw);
            }
        }

        return edges.ToArray();

        void AddEdge(int x, int y, Vector2 from, Vector2 to)
        {
            if (field.At(x, y) != kind)
            {
                edges.Add(from);
                edges.Add(to);
            }
        }
    }

    private void DrawTerrainContour(float pixel)
    {
        if (_terrainInspector is { Visible: true } && _terrainGround is Ground.Ford or Ground.Water or Ground.Cliff && _terrainContour.Length > 0)
        {
            Vector2[] points = _terrainContour;
            if (_groundLayer?.Relief is { } relief)
            {
                if (_projectedTerrainContour.Length != _terrainContour.Length)
                {
                    _projectedTerrainContour = new Vector2[_terrainContour.Length];
                }
                points = _projectedTerrainContour;
                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = relief.ProjectGroundFoot(_terrainContour[i]);
                }
            }
            DrawMultiline(points, new Color(UiPalette.Ink, 0.82f), 3f * pixel);
            Color edge = _terrainGround == Ground.Cliff ? UiPalette.Vermilion.Lerp(UiPalette.GoldHi, 0.35f) : FordContourColor;
            DrawMultiline(points, new Color(edge, 0.94f), 1.25f * pixel);
        }
    }

    private void DrawTerrainInspectorPointer(float pixel)
    {
        if (_terrainInspector is { Visible: true })
        {
            DrawCircle(_terrainPointer, 5f * pixel, new Color(UiPalette.Ink, 0.75f), filled: false, width: 2.6f * pixel);
            DrawCircle(_terrainPointer, 5f * pixel, new Color(UiPalette.Jade, 0.9f), filled: false, width: 1.2f * pixel);
        }
    }
}
