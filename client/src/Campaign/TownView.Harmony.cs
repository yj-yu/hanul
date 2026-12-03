using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// Harmony in the holder's hand: every lot wears a small badge with how glad it is where it stands, the ghost (or a
/// hovered lot) draws a line to each neighbour that pleases or bothers it with the points beside it, the note says
/// what the town would gain, and F slides the ghost to the spot in view it would like best.
/// </summary>
public sealed partial class TownView
{
    private static readonly Color HarmonyGood = new("#7be08a");
    private static readonly Color HarmonyBad = new("#ff7466");

    private readonly List<HarmonyLink> _harmonyLinks = new();
    private readonly Dictionary<int, int> _lotHarmony = new();
    private Vector2 _harmonyFrom;
    private int _harmonyDelta;
    private ulong _harmonyFor;
    private TownHarmonyScore _townHarmony;

    /// <summary>Recomputes every lot's badge when the plan changed.</summary>
    private void RefreshHarmony()
    {
        if (_run is null || _plan is null || _harmonyFor == _signature + 1)
        {
            return;
        }

        _harmonyFor = _signature + 1;
        _lotHarmony.Clear();
        CampaignWorld world = _run.World;
        foreach (TownLot lot in _plan.Lots)
        {
            _lotHarmony[lot.Id] = world.LotHarmony(_plan, _occupancy, lot);
        }

        _townHarmony = world.HarmonyOf(_plan);
    }

    /// <summary>The links of what the cursor holds or hovers, and the change to the town it would make.</summary>
    private void UpdateHarmony(int structure, int x, int y, Facing facing, int ignoreLot)
    {
        _harmonyLinks.Clear();
        _harmonyDelta = 0;
        if (structure < 0 || _run is null || _plan is null)
        {
            return;
        }

        _harmonyLinks.AddRange(_run.World.HarmonyAt(_plan, _occupancy, structure, x, y, facing, ignoreLot));
        StructureDef def = _defs[structure];
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, facing);
        _harmonyFrom = new Vector2((x + w / 2f) * Tile, (y + h / 2f) * Tile);
        foreach (HarmonyLink link in _harmonyLinks)
        {
            _harmonyDelta += link.Points;
        }

        // A lot being moved takes its old harmony with it.
        if (ignoreLot >= 0 && _plan.LotById(ignoreLot) is { } moving && x == moving.X && y == moving.Y && facing == moving.Facing)
        {
            _harmonyDelta = 0;
        }
        else if (ignoreLot >= 0 && _plan.LotById(ignoreLot) is { } old)
        {
            _harmonyDelta -= _run.World.HarmonyDelta(_plan, _occupancy, old.Structure, old.X, old.Y, old.Facing, old.Id);
        }
    }

    private string HarmonyNote() => _harmonyLinks.Count == 0 && _harmonyDelta == 0
        ? string.Empty
        : Loc.F(", 어울림 {0}", Signed(_harmonyDelta));

    private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString();

    /// <summary>The town's harmony as the panel shows it.</summary>
    private string HarmonyLine()
    {
        TownHarmonyScore score = _townHarmony;
        string average = $"{score.Average / 10}.{Math.Abs(score.Average % 10)}";
        return _run?.World.KeptTownPlan(_region) is null
            ? Loc.F("고을 어울림 {0}/채, 손대면 질서 {1}", average, Signed(score.Order))
            : Loc.F("고을 어울림 {0}/채, 질서 {1}, 성장 {2}", average, Signed(score.Order), Signed(score.Growth));
    }

    /// <summary>Slides the ghost to the free spot in view the chosen or held structure likes best (F).</summary>
    private void SnapToHarmony()
    {
        if (_run is null || _plan is null || _paving || _palette.Count == 0)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int structure = _heldLot >= 0 && _plan.LotById(_heldLot) is { } held ? held.Structure : _palette[_choice];
        StructureDef def = _defs[structure];
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, _facing);
        int x0 = Math.Max(0, (int)(_camera.X / Tile));
        int y0 = Math.Max(0, (int)(_camera.Y / Tile));
        int x1 = Math.Min(_plan.Width - w, x0 + (int)(Width / _zoom / Tile));
        int y1 = Math.Min(_plan.Height - h, y0 + (int)(Height / _zoom / Tile));
        (int Score, int X, int Y)? best = null;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                string? why = _heldLot >= 0
                    ? world.MoveObstacle(_run.PlayerId, _region, _heldLot, x, y, _facing)
                    : world.BuildObstacle(_run.PlayerId, _region, structure, x, y, _facing);
                if (why is not null and not TownObstacle.Silver and not TownObstacle.Owner)
                {
                    continue;
                }

                int score = world.HarmonyDelta(_plan, _occupancy, structure, x, y, _facing, _heldLot);
                if (best is null || score > best.Value.Score)
                {
                    best = (score, x, y);
                }
            }
        }

        if (best is { } spot)
        {
            _cursor = new Vector2I(spot.X + (w - 1) / 2, spot.Y + (h - 1) / 2);
            _snapped = 0.6;
            GameAudio.Play("confirmation_001", -14f, 100);
        }
        else
        {
            Refuse(TownObstacle.Place);
        }
    }

    private double _snapped;

    /// <summary>Badges on every lot in view: green when glad, red when sorry, with the points.</summary>
    private void PaintLotBadges(Node2D canvas)
    {
        Rect2 view = SpatialActive ? _spatial!.VisibleGround(Tile * 2)
            : new Rect2(_camera - Vector2.One * Tile * 2, new Vector2(Width, Height) / _zoom + Vector2.One * Tile * 4);
        foreach (TownLot lot in _plan!.Lots)
        {
            if (!_lotHarmony.TryGetValue(lot.Id, out int score) || lot.Id == _heldLot)
            {
                continue;
            }

            StructureDef def = _defs[lot.Structure];
            (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
            var foot = new Vector2((lot.X + w / 2f) * Tile, (lot.Y + h) * Tile - 4);
            if (!view.HasPoint(foot))
            {
                continue;
            }

            Vector2 at = VisualPoint(foot);
            Color colour = score > 0 ? HarmonyGood : score < 0 ? HarmonyBad : UiPalette.CreamLo;
            string text = Signed(score);
            float width = 4 + text.Length * 4;
            canvas.DrawRect(new Rect2(at.X - width / 2, at.Y - 4, width, 8), new Color(0.06f, 0.05f, 0.08f, 0.78f));
            canvas.DrawRect(new Rect2(at.X - width / 2, at.Y - 4, width, 8), new Color(colour, 0.9f), false, 1f);
            canvas.DrawString(PixelFont.Small, new Vector2(at.X - width / 2 + 2, at.Y + 3), text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, colour);
        }
    }

    /// <summary>A line from what the cursor holds to each neighbour or feature it weighs, with the points.</summary>
    private void PaintHarmonyLinks(Node2D canvas)
    {
        if (_harmonyLinks.Count == 0)
        {
            return;
        }

        float pulse = 0.65f + 0.35f * Mathf.Sin(_time * 5f);
        Vector2 from = VisualPoint(_harmonyFrom);
        var shown = new HashSet<(int, int, bool)>();
        foreach (HarmonyLink link in _harmonyLinks)
        {
            Vector2 to = VisualPoint(new Vector2((link.X + 0.5f) * Tile, (link.Y + 0.5f) * Tile));
            Color colour = link.Points > 0 ? HarmonyGood : HarmonyBad;
            canvas.DrawDashedLine(from, to, new Color(colour, 0.75f * pulse), 1f, 3f);
            canvas.DrawCircle(to, 2f, new Color(colour, 0.9f));
            if (!shown.Add((link.X, link.Y, link.Theirs)))
            {
                continue;
            }

            string text = Signed(link.Points) + (link.Theirs ? "↩" : string.Empty);
            Vector2 label = to + new Vector2(3, link.Theirs ? 8 : -2);
            canvas.DrawString(PixelFont.Small, label + Vector2.One, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, new Color(0, 0, 0, 0.7f));
            canvas.DrawString(PixelFont.Small, label, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, colour);
        }

        string total = Signed(_harmonyDelta);
        Color sum = _harmonyDelta > 0 ? HarmonyGood : _harmonyDelta < 0 ? HarmonyBad : UiPalette.Cream;
        float scale = _snapped > 0 ? 1f + (float)_snapped : 1f;
        Vector2 at = from - new Vector2(6, 10 + 4 * (scale - 1));
        canvas.DrawString(PixelFont.Small, at + Vector2.One, total, HorizontalAlignment.Left, -1, (int)(PixelFont.SmallSize * scale), new Color(0, 0, 0, 0.8f));
        canvas.DrawString(PixelFont.Small, at, total, HorizontalAlignment.Left, -1, (int)(PixelFont.SmallSize * scale), sum);
    }
}
