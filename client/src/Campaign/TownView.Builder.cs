using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The holder's hand on the town (B in town): a palette of structures to put down, a ghost on the cursor that shows
/// the footprint, the door and why it cannot stand there, R to turn it, a click on a standing structure to pick it up
/// and put it down elsewhere, X to pull one down, and L to lay or take up lanes. Every change is a sim command paid
/// from the hero's purse or the court's treasury.
/// </summary>
public partial class TownView
{
    private const int PaletteRows = 11;
    private const int RowHeight = 12;
    private static readonly Color Good = new(0.45f, 0.95f, 0.55f, 0.35f);
    private static readonly Color Bad = new(1f, 0.35f, 0.3f, 0.4f);
    private readonly List<int> _palette = new();
    private readonly List<Label> _rows = new();
    private Panel? _builder;
    private Label? _builderPurse;
    private Label? _builderDetail;
    private Label? _builderNote;
    private ColorRect? _builderBack;
    private int _choice;
    private Facing _facing = Facing.South;
    private int _heldLot = -1;
    private int _hoverLot = -1;
    private bool _paving;
    private Vector2I _cursor = new(-1, -1);
    private string? _obstacle;
    private double _flash;

    private bool Building { get; set; }

    private void BuildBuilder()
    {
        _builder = Widgets.Panel("panel", new Vector2(4, 16), new Vector2(146, Height - 34), 0.94f);
        _builder.MouseFilter = Control.MouseFilterEnum.Ignore;
        _builder.Visible = false;
        _builder.AddChild(Widgets.Text(Loc.T("마을 꾸미기"), TextStyle.Heading, new Vector2(8, 4), new Vector2(130, 14), UiPalette.GoldHi));
        _builderPurse = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 19), new Vector2(130, 12), UiPalette.Cream);
        _builder.AddChild(_builderPurse);
        for (int i = 0; i < PaletteRows; i++)
        {
            Label row = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 34 + i * RowHeight), new Vector2(132, RowHeight), UiPalette.Cream);
            _rows.Add(row);
            _builder.AddChild(row);
        }

        _builderDetail = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(8, 36 + PaletteRows * RowHeight), new Vector2(132, 64), UiPalette.CreamLo);
        _builderDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _builder.AddChild(_builderDetail);
        AddChild(_builder);
        _builderBack = new ColorRect { Position = new Vector2(154, 15), Size = new Vector2(Width - 158, 13), Color = new Color(0.05f, 0.04f, 0.08f, 0.78f), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(_builderBack);
        _builderNote = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(156, 16), new Vector2(Width - 162, 12), UiPalette.GoldHi, HorizontalAlignment.Right);
        _builderNote.ClipText = true;
        _builderNote.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _builderNote.Visible = false;
        AddChild(_builderNote);
        DockBuilderNote();
    }

    private void DockBuilderNote()
    {
        if (_builderNote is not { } note || _builderBack is not { } background)
        {
            return;
        }
        note.Size = new Vector2(Mathf.Max(0f, _headerRight - note.Position.X - 4f), note.Size.Y);
        background.Size = new Vector2(Mathf.Max(0f, _headerRight - background.Position.X), background.Size.Y);
    }

    private void OpenBuilder(bool force = false)
    {
        if (_run is null)
        {
            return;
        }

        if (!force && !MayArrange())
        {
            _flash = 2.5;
            SetBuilderFooter(Loc.T("이 고을을 다스려야(태수나 군주) 건물을 놓고 옮길 수 있다"));
            GameAudio.Play("error_004", -12f, 100);
            return;
        }

        if (WalkingToContact || WalkingHomeToRest) ClearWalk();
        _palette.Clear();
        IReadOnlyList<StructureDef> defs = _run.World.StructureList;
        for (int i = 0; i < defs.Count; i++)
        {
            StructureDef def = defs[i];
            if (def.Cost > 0 && !def.Wonder && !def.Seat)
            {
                _palette.Add(i);
            }
        }

        _palette.Sort((a, b) => defs[a].Decor != defs[b].Decor ? defs[a].Decor.CompareTo(defs[b].Decor) : defs[a].Cost != defs[b].Cost ? defs[a].Cost.CompareTo(defs[b].Cost) : a.CompareTo(b));
        _choice = Math.Clamp(_choice, 0, Math.Max(0, _palette.Count - 1));
        Building = true;
        _heldLot = -1;
        _paving = false;
        _facing = Facing.South;
        _builder!.Visible = true;
        _builderNote!.Visible = true;
        _builderBack!.Visible = true;
        SetBuilderFooter(Loc.T("좌클릭 놓기, R 돌리기, Tab/휠 고르기, 건물 클릭해 옮기기, X 허물기, L 길 닦기, F 어울리는 자리, Z 넓게, B 끝"));
        UiFx.PopIn(_builder);
        GameAudio.Play("bookOpen", -10f, 100);
    }

    private void CloseBuilder()
    {
        Building = false;
        _spatial?.EndCameraDrag();
        _heldLot = -1;
        _hoverLot = -1;
        _paving = false;
        if (_builder is not null)
        {
            _builder.Visible = false;
            _builderNote!.Visible = false;
            _builderBack!.Visible = false;
        }

        if (_run is not null && _footer is not null)
        {
            SetBuilderFooter(string.Empty);
        }

        _zoom = 1f;
    }

    /// <summary>Screenshot tooling: the hero at the square, and the holder's hand open on a house over open ground.</summary>
    public void ShowForScreenshot(bool square, bool build, string? venue = null)
    {
        if (_plan is null)
        {
            return;
        }

        // "@office" stands the hero in the street before the venue instead of inside it.
        if (venue is ['@', ..] && _placed.Find(p => p.Venue == venue[1..]) is { Door: { } front })
        {
            _hero = TileCentre(new Vector2I(front.X, front.Y)) + new Vector2(0, Tile);
            _camera = _hero - new Vector2(Width / 2f, Height * 0.62f);
            ClampCamera();
            return;
        }

        if (venue is not null && _placed.Find(p => p.Venue == venue) is { } inside)
        {
            EnterInterior(inside);
            _hero = new Vector2(RoomWidth / 2f, RoomHeight - 30);
            return;
        }

        if (square)
        {
            _hero = TileCentre(new Vector2I(_plan.CenterX, _plan.CenterY + 1));
            _camera = _hero - new Vector2(Width, Height) / 2f;
            ClampCamera();
        }

        if (build)
        {
            bool allowed = MayArrange();
            OpenBuilder(force: true);
            _choice = Math.Max(0, _palette.FindIndex(s => _defs[s].Id.Name == "house_large"));
            _cursor = new Vector2I(_plan.CenterX + 6, _plan.CenterY - 4);
            _camera = new Vector2(_cursor.X * Tile, _cursor.Y * Tile) - new Vector2(Width / 2f + 40, Height / 2f);
            ClampCamera();
            if (!allowed)
            {
                _footer!.Text += Loc.T(" (보기만)");
            }
        }
    }

    private bool HandleBuilderKey(InputEventKey key)
    {
        if (CameraView is { } camera && camera.HandleOrbitKey(key))
        {
            if (key.Keycode == Key.Home)
            {
                _zoom = 1f;
            }
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape when _heldLot >= 0:
                _heldLot = -1;
                return true;
            case Key.Escape or Key.B:
                CloseBuilder();
                GameAudio.Play("bookClose", -10f, 100);
                return true;
            case Key.R:
                _facing = (Facing)(((int)_facing + (key.ShiftPressed ? 3 : 1)) % 4);
                GameAudio.Play("click_002", -14f, 100);
                return true;
            case Key.Tab:
                Choose(_choice + (key.ShiftPressed ? -1 : 1));
                return true;
            case Key.Q or Key.Pageup:
                Choose(_choice - 1);
                return true;
            case Key.E or Key.Pagedown:
                Choose(_choice + 1);
                return true;
            case Key.L:
                _paving = !_paving;
                _heldLot = -1;
                return true;
            case Key.Z:
                _zoom = _zoom >= 1f ? 0.5f : 1f;
                return true;
            case Key.F:
                SnapToHarmony();
                return true;
            case Key.X or Key.Delete:
                Demolish();
                return true;
            case Key.Enter or Key.KpEnter or Key.Space:
                Act(primary: true);
                return true;
            default:
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    private void Choose(int index)
    {
        if (_palette.Count == 0)
        {
            return;
        }

        _choice = ((index % _palette.Count) + _palette.Count) % _palette.Count;
        _paving = false;
        _heldLot = -1;
        GameAudio.Play("click_001", -16f, 100);
    }

    private void HandleBuilderMouse(InputEventMouse mouse)
    {
        Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
        bool overPanel = _builder!.GetRect().HasPoint(local);
        bool inView = new Rect2(0f, HeaderHeight, Width, Height - HeaderHeight - 14f).HasPoint(local);
        if (CameraView is { } camera && camera.HandleCameraPointer(mouse, inView && !overPanel, fieldZoom: false))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (local.X < 0 || local.Y < 0 || local.X >= Width || local.Y >= Height)
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (!overPanel && inView)
        {
            Vector2 world = ToWorld(local);
            _cursor = TileOf(world);
            if (SpatialActive && !_paving && _heldLot < 0 && BuilderRoofAt(local, world) is { } roof)
            {
                _cursor = new Vector2I(roof.X, roof.Y);
            }
            _hoverLot = BuilderLotAtCursor();
        }

        if (mouse is not InputEventMouseButton { Pressed: true } button)
        {
            return;
        }

        switch (button.ButtonIndex)
        {
            case MouseButton.WheelUp:
                Choose(_choice - 1);
                break;
            case MouseButton.WheelDown:
                Choose(_choice + 1);
                break;
            case MouseButton.Left when overPanel:
                int row = (int)((local.Y - _builder.Position.Y - 34) / RowHeight);
                int first = FirstRow();
                if (row >= 0 && row < PaletteRows && first + row < _palette.Count)
                {
                    Choose(first + row);
                }

                break;
            case MouseButton.Left when inView:
                Act(primary: true);
                break;
            case MouseButton.Right when inView:
                Act(primary: false);
                break;
            default:
                break;
        }
    }

    private TownLot? BuilderRoofAt(Vector2 pointer, Vector2 ground)
    {
        TownSpatialView view = _spatial!;
        Rect2 visible = view.VisibleGround(40f);
        TownLot? nearest = null;
        float depth = float.MinValue;
        foreach ((int id, TownSpatialView.Building building) in _spatialBuildings)
        {
            if (!visible.Intersects(building.Bounds) || (!building.Bounds.HasPoint(ground)
                && !building.Bounds.HasPoint(view.ViewToGround(pointer, building.Eave))
                && !building.Bounds.HasPoint(view.ViewToGround(pointer, building.RoofHeight))))
            {
                continue;
            }

            float front = view.GroundToView(building.Bounds.GetCenter()).Y;
            if (front > depth && _plan!.LotById(id) is { } lot)
            {
                nearest = lot;
                depth = front;
            }
        }
        return nearest;
    }

    private int BuilderLotAtCursor() =>
        !_paving && _heldLot < 0 && _plan is { } plan && plan.InBounds(_cursor.X, _cursor.Y)
            ? _occupancy[_cursor.Y * plan.Width + _cursor.X] - 1
            : -1;

    private void PanCamera(float delta)
    {
        Vector2 move = HeldDirection();
        if (move != Vector2.Zero)
        {
            if (CameraView is { } camera)
            {
                Vector2 centre = _camera + new Vector2(Width, Height) / (2f * _zoom);
                move = camera.FieldWalkDirection(centre, move);
            }
            _camera += move.Normalized() * 180f / _zoom * delta;
        }
    }

    private int FirstRow() => Math.Clamp(_choice - PaletteRows / 2, 0, Math.Max(0, _palette.Count - PaletteRows));

    /// <summary>Where the chosen or held structure would stand with the cursor over its middle.</summary>
    private (int Structure, int X, int Y, int W, int H)? Ghost()
    {
        if (_plan is null || _paving || _palette.Count == 0 || _cursor.X < 0)
        {
            return null;
        }

        int structure = _heldLot >= 0 && _plan.LotById(_heldLot) is { } held ? held.Structure : _palette[_choice];
        StructureDef def = _defs[structure];
        (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, _facing);
        return (structure, _cursor.X - (w - 1) / 2, _cursor.Y - (h - 1) / 2, w, h);
    }

    private void UpdateBuilder()
    {
        if (_run is null || _plan is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int player = _run.PlayerId;
        RefreshHarmony();
        UpdateHarmony(-1, 0, 0, Facing.South, -1);
        if (_snapped > 0)
        {
            _snapped -= GetProcessDeltaTime();
        }

        _hoverLot = BuilderLotAtCursor();

        _obstacle = null;
        string action;
        if (_paving)
        {
            bool lay = _plan.InBounds(_cursor.X, _cursor.Y) && _plan[_cursor.X, _cursor.Y] == TownTile.Open;
            _obstacle = world.PaveObstacle(player, _region, _cursor.X, _cursor.Y, lay);
            action = lay ? Loc.F("길 닦기, 한 칸 은 {0}", CampaignWorld.LaneCost) : Loc.T("길 걷어내기 (우클릭)");
        }
        else if (_heldLot >= 0 && _plan.LotById(_heldLot) is { } held && Ghost() is { } spot)
        {
            _obstacle = world.MoveObstacle(player, _region, held.Id, spot.X, spot.Y, _facing);
            UpdateHarmony(held.Structure, spot.X, spot.Y, _facing, held.Id);
            action = Loc.F("{0} 옮기기, 은 {1}", _defs[held.Structure].Names.Local(), world.MoveCost(held.Structure)) + HarmonyNote();
        }
        else if (_hoverLot >= 0 && _plan.LotById(_hoverLot) is { } over)
        {
            string? clear = world.ClearObstacle(player, _region, over.Id);
            UpdateHarmony(over.Structure, over.X, over.Y, over.Facing, over.Id);
            action = clear is null
                ? Loc.F("{0}, 클릭해 옮기기, X 허물기", _defs[over.Structure].Names.Local())
                : Loc.F("{0}, 클릭해 옮기기 (허물 수 없다)", _defs[over.Structure].Names.Local());
        }
        else if (Ghost() is { } place)
        {
            _obstacle = world.BuildObstacle(player, _region, place.Structure, place.X, place.Y, _facing);
            UpdateHarmony(place.Structure, place.X, place.Y, _facing, -1);
            action = Loc.F("{0} 짓기, 은 {1}", _defs[place.Structure].Names.Local(), _defs[place.Structure].Cost) + HarmonyNote();
        }
        else
        {
            action = string.Empty;
        }

        _builderNote!.Text = _obstacle is null ? action : $"{action}, {Obstacle(_obstacle)}";
        _builderNote.Modulate = _obstacle is null ? Colors.White : new Color(1f, 0.6f, 0.55f);
        _builderPurse!.Text = Loc.F("은 {0}, {1}", world.ArrangePurse(player), FacingWord(_facing));
        int first = FirstRow();
        for (int i = 0; i < _rows.Count; i++)
        {
            int index = first + i;
            if (index >= _palette.Count)
            {
                _rows[i].Text = string.Empty;
                continue;
            }

            StructureDef def = _defs[_palette[index]];
            bool can = def.Development <= world.RealmOf(_region).Development;
            _rows[i].Text = $"{(index == _choice && !_paving && _heldLot < 0 ? "▶ " : "  ")}{def.Names.Local()}  {def.Cost}";
            _rows[i].Modulate = index == _choice && !_paving ? new Color(1.2f, 1.1f, 0.7f) : can ? Colors.White : new Color(1f, 1f, 1f, 0.45f);
        }

        if (_palette.Count > 0)
        {
            StructureDef chosen = _defs[_palette[_choice]];
            _builderDetail!.Text = _paving
                ? Loc.T("길 닦기: 빈 땅을 좌클릭하면 골목을 낸다. 문은 길에 닿아야 한다.")
                : Loc.F("{0}×{1}칸, {2}{3}", chosen.Width, chosen.Depth, DistrictWord(chosen.District), chosen.Development > 1 ? Loc.F(", 개발 {0} 이상", chosen.Development) : string.Empty);
            _builderDetail.Text += "\n" + HarmonyLine();
        }

        if (_flash > 0)
        {
            _flash -= GetProcessDeltaTime();
        }
    }

    /// <summary>Left click or Enter: put down, pick up, set down or pave. Right click: let go or take up a lane.</summary>
    private void Act(bool primary)
    {
        if (_run is null || _plan is null || !_plan.InBounds(_cursor.X, _cursor.Y))
        {
            return;
        }

        CampaignWorld world = _run.World;
        int player = _run.PlayerId;
        if (_paving)
        {
            bool lay = primary;
            if (world.PaveObstacle(player, _region, _cursor.X, _cursor.Y, lay) is { } why)
            {
                Refuse(why);
                return;
            }

            _run.PaveInTown(_region, _cursor.X, _cursor.Y, lay);
            if (lay)
            {
                GameAudio.UiConfirm();
            }
            else
            {
                GameAudio.Play("cloth1", -12f, 60);
            }
            _recheck = 0.05;
            return;
        }

        if (!primary)
        {
            if (_heldLot >= 0)
            {
                _heldLot = -1;
                GameAudio.Play("bookClose", -14f, 100);
            }

            return;
        }

        if (_heldLot >= 0 && _plan.LotById(_heldLot) is { } held && Ghost() is { } spot)
        {
            if (world.MoveObstacle(player, _region, held.Id, spot.X, spot.Y, _facing) is { } why)
            {
                Refuse(why);
                return;
            }

            _run.MoveInTown(_region, held.Id, spot.X, spot.Y, _facing);
            _heldLot = -1;
            GameAudio.Play("handleCoins2", -12f, 100);
            _recheck = 0.05;
            return;
        }

        if (_hoverLot >= 0 && _plan.LotById(_hoverLot) is { } over)
        {
            _heldLot = over.Id;
            _facing = over.Facing;
            GameAudio.Play("cloth1", -12f, 100);
            return;
        }

        if (Ghost() is { } place)
        {
            if (world.BuildObstacle(player, _region, place.Structure, place.X, place.Y, _facing) is { } why)
            {
                Refuse(why);
                return;
            }

            _run.BuildInTown(_region, _defs[place.Structure].Id, place.X, place.Y, _facing);
            GameAudio.Play("handleCoins1", -10f, 100);
            _recheck = 0.05;
        }
    }

    private void Demolish()
    {
        if (_run is null || _hoverLot < 0)
        {
            return;
        }

        if (_run.World.ClearObstacle(_run.PlayerId, _region, _hoverLot) is { } why)
        {
            Refuse(why);
            return;
        }

        _run.ClearInTown(_region, _hoverLot);
        GameAudio.Play("cloth1", -10f, 100);
        _recheck = 0.05;
    }

    private void Refuse(string why)
    {
        _builderNote!.Text = Obstacle(why);
        GameAudio.Play("error_004", -12f, 100);
    }

    /// <summary>A faint grid over the town, and the doors of every structure marked on the street.</summary>
    private void PaintBuilderUnder(Node2D canvas)
    {
        TownPlan plan = _plan!;
        var line = new Color(1f, 1f, 1f, 0.07f);
        Rect2 visible = SpatialActive ? _spatial!.VisibleGround(0f)
            : new Rect2(_camera, new Vector2(Width, Height) / _zoom + Vector2.One * Tile * 2);
        int x0 = Math.Max(0, (int)(visible.Position.X / Tile));
        int y0 = Math.Max(0, (int)(visible.Position.Y / Tile));
        int x1 = Math.Min(plan.Width, (int)(visible.End.X / Tile));
        int y1 = Math.Min(plan.Height, (int)(visible.End.Y / Tile));
        for (int x = x0; x <= x1; x++)
        {
            canvas.DrawLine(VisualPoint(new Vector2(x * Tile, y0 * Tile)), VisualPoint(new Vector2(x * Tile, y1 * Tile)), line);
        }

        for (int y = y0; y <= y1; y++)
        {
            canvas.DrawLine(VisualPoint(new Vector2(x0 * Tile, y * Tile)), VisualPoint(new Vector2(x1 * Tile, y * Tile)), line);
        }
    }

    private void PaintBuilderRect(Node2D canvas, Rect2 rect, Color color, bool filled = true)
    {
        if (!SpatialActive)
        {
            canvas.DrawRect(rect, color, filled, filled ? -1f : 1f);
            return;
        }

        Vector2 a = VisualPoint(rect.Position);
        Vector2 b = VisualPoint(new Vector2(rect.End.X, rect.Position.Y));
        Vector2 c = VisualPoint(rect.End);
        Vector2 d = VisualPoint(new Vector2(rect.Position.X, rect.End.Y));
        if (filled)
        {
            canvas.DrawColoredPolygon(new[] { a, b, c, d }, color);
        }
        else
        {
            canvas.DrawPolyline(new[] { a, b, c, d, a }, color, 1f);
        }
    }

    /// <summary>The ghost on the cursor: its footprint green or red, its picture, and the street tile its door needs.</summary>
    private void PaintBuilderOver(Node2D canvas)
    {
        TownPlan plan = _plan!;
        if (_paving)
        {
            if (plan.InBounds(_cursor.X, _cursor.Y))
            {
                PaintBuilderRect(canvas, new Rect2(_cursor.X * Tile, _cursor.Y * Tile, Tile, Tile), _obstacle is null ? Good : Bad);
            }

            return;
        }

        PaintLotBadges(canvas);
        if (_hoverLot >= 0 && plan.LotById(_hoverLot) is { } over)
        {
            StructureDef def = _defs[over.Structure];
            (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, over.Facing);
            PaintBuilderRect(canvas, new Rect2(over.X * Tile, over.Y * Tile, w * Tile, h * Tile), new Color(1f, 0.9f, 0.5f, 0.8f), filled: false);
            PaintHarmonyLinks(canvas);
            return;
        }

        if (Ghost() is not { } ghost || _sheets is null)
        {
            return;
        }

        StructureDef chosen = _defs[ghost.Structure];
        PaintBuilderRect(canvas, new Rect2(ghost.X * Tile, ghost.Y * Tile, ghost.W * Tile, ghost.H * Tile), _obstacle is null ? Good : Bad);
        if (!SpatialActive && _sheets.Structure(chosen.Id.Name, _facing, 0) is { } sprite)
        {
            Rect2 src = sprite.Source;
            if (sprite.Mirrored)
            {
                src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
            }

            var at = new Vector2(Mathf.Round(ghost.X * Tile + (ghost.W * Tile - sprite.Width) / 2f), (ghost.Y + ghost.H) * Tile - sprite.Feet);
            canvas.DrawTextureRectRegion(sprite.Sheet, new Rect2(at, sprite.Source.Size), src, new Color(1f, 1f, 1f, 0.7f));
        }

        if (!chosen.Decor)
        {
            (int dx, int dy) = TownPlan.DoorTile(ghost.X, ghost.Y, ghost.W, ghost.H, _facing);
            bool street = plan.InBounds(dx, dy) && TownPlan.IsStreet(plan[dx, dy]);
            PaintBuilderRect(canvas, new Rect2(dx * Tile + 3, dy * Tile + 3, Tile - 6, Tile - 6),
                street ? new Color(0.5f, 1f, 0.6f, 0.9f) : new Color(1f, 0.4f, 0.35f, 0.9f), filled: false);
        }

        PaintHarmonyLinks(canvas);
    }

    private static string FacingWord(Facing facing) => facing switch
    {
        Facing.South => Loc.T("문은 남쪽"),
        Facing.East => Loc.T("문은 동쪽"),
        Facing.North => Loc.T("문은 북쪽"),
        _ => Loc.T("문은 서쪽"),
    };

    private static string DistrictWord(TownDistrict district) => district switch
    {
        TownDistrict.Residential => Loc.T("주거"),
        TownDistrict.Market => Loc.T("저자"),
        TownDistrict.Civic => Loc.T("관청"),
        TownDistrict.Military => Loc.T("군영"),
        TownDistrict.Sacred => Loc.T("성소"),
        TownDistrict.Craft => Loc.T("공방"),
        TownDistrict.Harbour => Loc.T("나루"),
        TownDistrict.Farm => Loc.T("들"),
        TownDistrict.Green => Loc.T("뜰"),
        _ => Loc.T("양반 마을"),
    };

    /// <summary>Why a structure cannot go down, move or come down, by the sim's obstacle code.</summary>
    public static string Obstacle(string code) => code switch
    {
        TownObstacle.Owner => Loc.T("이 고을을 다스리는 이만 손댈 수 있다"),
        TownObstacle.Place => Loc.T("그 자리는 비어 있지 않다"),
        TownObstacle.Street => Loc.T("문 앞이 길에 닿아야 한다"),
        TownObstacle.Walls => Loc.T("성 안팎이 맞지 않는다 (관청, 성소는 안, 밭은 밖)"),
        TownObstacle.Water => Loc.T("물가에 붙여야 한다"),
        TownObstacle.Silver => Loc.T("은이 모자란다"),
        TownObstacle.Unique => Loc.T("고을에 하나만 둘 수 있다"),
        TownObstacle.Development => Loc.T("고을이 더 커져야 한다"),
        TownObstacle.Fixed => Loc.T("허물거나 새로 지을 수 없는 건물이다"),
        _ => code,
    };
}
