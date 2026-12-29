using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private static readonly Color SwallowCottageKnot = new("#4dffdf");
    private static readonly Color SwallowTowerKnot = new("#ffc755");
    private static readonly string SwallowRoadKey = Hotkeys.Caption("hero.fields");
    private Node2D? _swallowInk;
    private ImageTexture? _swallowWings;
    private int _swallowFrom = -1, _swallowTo = -1;
    private bool _swallowPerched;
    private SavedWaypost? _restingPost;
    private ulong _swallowLift;
    private Color _swallowThread;
    private (int From, int To, int Rider, string Language, bool Clickable, bool Muster, bool SeasonalClosed, bool Escort,
        string? Duration)? _swallowCaption;
    private string _swallowWords = "", _swallowControl = "";
    private float _swallowWidth, _swallowKeyWidth;

    // The field lays out one exit per travel link, including closed crossings.
    // The guide leads to that exit. It never orders a march or grants passage.
    private int HoveredSwallowRoad()
    {
        int from = MapWalkOrigin();
        if (from < 0) return -1;
        int town = PointedRoadTown(from, GetLocalMousePosition());
        return town >= 0 && KnownMapRoad(from, town) ? town : -1;
    }

    private int SwallowOrigin(int to)
    {
        if ((uint)to >= (uint)_regionPixels.Length) return -1;
        int from = MapWalkOrigin();
        return from >= 0 && KnownMapRoad(from, to) ? from : -1;
    }

    private bool KnownMapRoad(int from, int to) => from != to && MapKnowsRegion(to)
        && World.TravelLinksOf(from).Contains(to);

    private int MapWalkOrigin()
    {
        if (ExploringLocally || _dragging
            || _pickingMarchArmy >= 0 || _pickingWaypointArmy >= 0 || _marchWaypoint.HasValue
            || CampaignHandoff.Active || CampaignOverlayOpen
            || _run is not { HeroMode: true, AwaitingBattle: null, Hero: { IsAlive: true } hero } run)
            return -1;

        int from = run.StationaryTownOf(hero);
        return (uint)from < (uint)_regionPixels.Length && from == World.LocationOf(hero) && MapKnowsRegion(from)
            ? from : -1;
    }

    private Button? _joinColumn;
    private (int Army, int To, bool Moving, string Language)? _columnLabel;

    private bool OfferMarchView(CampaignRun run)
    {
        var leg = ArmyRoad.Current(run);
        var company = leg?.Army ?? (run.PersonalGarrison is { } here && _selectedArmy == here.Id ? here : null);
        if (ExploringLocally || _dragging || _pickingMarchArmy >= 0 || _pickingWaypointArmy >= 0
            || _marchWaypoint.HasValue || CampaignHandoff.Active || CampaignOverlayOpen
            || run.AwaitingBattle != null || _witnessLetter is { Visible: true } || _visitCard is { Visible: true }
            || company == null || _selectedArmy >= 0 && _selectedArmy != company.Id)
        {
            _joinColumn?.Hide();
            return false;
        }

        if (_joinColumn == null)
        {
            _joinColumn = Widgets.Button("", MapFrame.Position + new Vector2(9, MapFrame.Size.Y - 25), new Vector2(0, 18), small: true);
            _joinColumn.Pressed += () =>
            {
                if (!CampaignOverlayOpen && (ArmyRoad.Current(_run)?.Army ?? _run?.PersonalGarrison) is { } now
                    && now.Id == _columnLabel?.Army)
                    EnterMapFields(-1);
            };
            _hudView!.AddChild(_joinColumn);
        }
        int destination = leg?.To ?? company.Node;
        var label = (company.Id, destination, leg.HasValue, Loc.Language);
        if (_columnLabel != label)
        {
            _columnLabel = label;
            string town = run.RegionName(destination);
            string action = leg.HasValue
                ? Loc.IsEnglish ? $"March to {town}" : $"{town} 방면 대열 합류"
                : Loc.IsEnglish ? $"Join troops at {town}" : $"{town} 성문에서 합류";
            _joinColumn.Text = $"{SwallowRoadKey}   {action}";
            _joinColumn.Size = new Vector2(_joinColumn.GetCombinedMinimumSize().X + 8f, 18f);
        }
        _joinColumn.Show();
        return true;
    }

    private void UpdateSwallowRoad()
    {
        // An old reply marks the road at rest. Only pointing at its destination
        // enables the command, so ordinary field entry still starts on foot.
        if (_run is not { HeroMode: true } run || _map is null) return;
        if (_waitingForMapPointer && _hoverRegion >= 0 && !ExploringLocally)
        {
            // Keep the same subject for the region card, road preview and V.
            // Cache the idle result until motion or a press clears the pick.
            _hoverRegion = -1;
            _lastRegionPick = (GetLocalMousePosition(), -1);
            if (_selectedArmy < 0) UpdateMapInfo(run);
        }
        int here = MapWalkOrigin();
        UpdateAtlasRoads(here);
        _restingPost = null;
        if (OfferMarchView(run) || (here >= 0 && _selectedArmy >= 0 && run.Hero?.Army == _selectedArmy))
        {
            if (_swallowInk != null) _swallowInk.Hide();
            _swallowTo = _regionLabels.PointedRoad = -1;
            return;
        }
        var sent = World.SwallowSentBy(run.HeroId);
        int pointed = here >= 0 && !_waitingForMapPointer ? PointedRoadTown(here, GetLocalMousePosition()) : -1;
        // The map card has already read the ordinary circular pin at this
        // point. Extend that preview only for a walkable banner or nameplate.
        if (pointed >= 0 && pointed != _hoverRegion && KnownMapRoad(here, pointed)
            && CanClickMapRoad(GetLocalMousePosition()))
        {
            _hoverRegion = pointed;
            UpdateMapInfo(run);
        }
        _regionLabels.PointedRoad = pointed;
        bool perched = pointed < 0;
        // The thread is a local intention. Do not move the map figure or
        // let a glance at an unnamed, frozen road uncover the far bank.
        if (perched && here >= 0 && _selectedArmy < 0
            && _fieldView?.MapWaypost(run)?.Waypost is { } post && KnownMapRoad(here, post.Region))
            _restingPost = post;
        int to = _restingPost?.Region ?? (perched && sent is { Stage: SwallowStage.Arrived } old ? old.Offer.To : pointed);
        int from = SwallowOrigin(to);
        if (from < 0 || (perched && _restingPost == null && sent?.Offer.From != from))
        {
            if (_swallowInk is not null) _swallowInk.Visible = false;
            _swallowTo = -1;
            return;
        }

        // Keep the thread under the map pieces but let the bird fly over their
        // banners. A child of the clipped map inherits its pan frame and tint.
        if (_swallowInk is null)
        {
            _swallowInk = new Node2D { TextureFilter = TextureFilterEnum.Nearest };
            _swallowInk.Draw += DrawSwallowRoad;
            _map.AddChild(_swallowInk);
        }
        if ((_swallowFrom, _swallowTo, _swallowPerched) != (from, to, perched))
            _swallowLift = Time.GetTicksMsec();
        _swallowPerched = perched;
        _swallowFrom = from;
        _swallowTo = to;
        bool tower = false;
        int rider = -1;
        if (sent is { Stage: SwallowStage.Arrived } reply
            && reply.Offer.From == from && reply.Offer.To == to)
        {
            tower = reply.Tower;
            rider = reply.Rider;
        }
        bool clickable = !perched && CanClickMapRoad(GetLocalMousePosition());
        bool escort = !perched && _selectedArmy < 0 && _fieldView?.MapWaypost(run)?.Escort is { } file
            && file.Offer.Town == from && file.Offer.To == to;
        bool muster = !perched && !escort && run.Hero is { Army: < 0 } && _musterRoads.Contains(to)
            && _atlasQuote?.From == from && _atlasQuote?.Tick == World.Tick;
        bool closed = (!perched || _restingPost != null) && !muster && _selectedArmy < 0
            && run is { Autoplay: false, Hero: { Army: < 0 } hero }
            && ClosedAtlasCrossing(hero, from, to);
        _swallowThread = closed ? MapRegionLabels.ClosedInk : _restingPost != null ? UiPalette.GoldHi
            : tower ? SwallowTowerKnot : SwallowCottageKnot;
        string? duration = perched || closed || muster || escort ? null : _regionLabels.FoldedDuration(to, _camera, _zoom);
        var caption = (from, to, rider, Loc.Language, clickable, muster, closed, escort, duration);
        if (caption != _swallowCaption)
        {
            _swallowCaption = caption;
            string town = run.RegionName(to);
            if (closed)
            {
                bool ice = World.IsIceRoad(from, to);
                _swallowWords = Loc.IsEnglish
                    ? (ice ? "Ice road closed" : "Ford closed") + $"  Check the way to {town}"
                    : (ice ? "얼음길 통행 불가" : "여울 통행 불가") + $"  {town} 방면 길 살피기";
            }
            else if (escort)
                _swallowWords = Loc.IsEnglish ? $"Resume escort toward {town}" : $"{town} 방면 호위 계속";
            else if (muster)
                _swallowWords = Loc.IsEnglish ? $"Muster for {town} at the barracks" : $"{town} 방면  군영까지 걷기";
            else if (rider >= 0)
            {
                string name = run.PersonName(rider);
                _swallowWords = Loc.IsEnglish ? $"Follow {name}'s trail toward {town}" : $"{town} 방면  {name}의 자취 따라가기";
            }
            else _swallowWords = Loc.IsEnglish ? $"Follow the swallow toward {town}" : $"{town} 방면 길제비 따라가기";
            if (duration != null) _swallowWords += "  ·  " + duration;
            _swallowControl = clickable ? SwallowRoadKey + (Loc.IsEnglish ? " / Left click" : " / 좌클릭") : SwallowRoadKey;
            _swallowKeyWidth = Mathf.Ceil(PixelFont.Bold.GetStringSize(_swallowControl, fontSize: 9).X) + 8f;
            _swallowWidth = Mathf.Ceil(PixelFont.Small.GetStringSize(_swallowWords, fontSize: 9).X) + _swallowKeyWidth + 12f;
        }
        _swallowInk.Visible = true;
        _swallowInk.QueueRedraw();
    }

    private void DrawSwallowRoad()
    {
        if (_swallowInk is not { Visible: true } ink || _swallowCaption is not { } caption || _swallowTo < 0) return;
        // Keep the exit inspectable with the same key and mouse gesture.
        // A closed crossing has a barrier on the road instead of a flying guide.
        if (caption.SeasonalClosed && !_swallowPerched)
        {
            DrawSwallowPrompt(ink, closed: true);
            return;
        }
        Vector2 OnRoad(float t) => Screen(MapTravelPoint(_swallowFrom, _swallowTo, t));
        Vector2 leg = OnRoad(1f) - OnRoad(0f);
        float distance = leg.Length();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float age = (Time.GetTicksMsec() - _swallowLift) * .001f;
        float glide = still ? 1 : Mathf.SmoothStep(0f, .8f, age);
        float t = _restingPost != null ? .34f : _swallowPerched || distance < 40 ? .5f
            : 1 - Mathf.Min(.7f, 74f / distance) * (1f - .43f * glide);
        Vector2 ground = OnRoad(t);
        if (_swallowPerched && !MapFrame.Grow(-9).HasPoint(ground)) return;
        Vector2 direction = OnRoad(t + .06f) - OnRoad(t - .06f);
        if (_restingPost is { Returning: true }) direction = -direction;
        // Companies spread across the map on east/west roads. Fly above
        // their faces, keeping the shadow on the actual bend under the bird.
        float lift = distance < 40 ? 15 : 7;
        if (ShowArmyFigures && Mathf.Abs(leg.X) > distance * .8f)
        {
            Vector2 middle = OnRoad(.5f);
            foreach (Vector2 foot in _armyPixels.Values)
            {
                if (foot.DistanceSquaredTo(middle) > 23 * 23) continue;
                lift = 26;
                break;
            }
        }
        float flap = still ? 0 : Mathf.Sin(age * (_swallowPerched ? 3f : 9f));
        Vector2 bird = (ground + Vector2.Up * (lift + flap)).Round();
        var area = MapFrame.Grow(-12);
        bird = bird.Clamp(area.Position, area.End);
        ink.DrawSetTransform(ground, 0f, new Vector2(1f, .35f));
        ink.DrawCircle(Vector2.Zero, 6f, new Color(UiPalette.Void, .52f));
        ink.DrawSetTransform(bird, direction.Angle(), Vector2.One * (_swallowPerched && _restingPost == null ? .78f : 1f));
        ink.DrawTextureRectRegion(_swallowWings ??= PaintMapSwallow(), new Rect2(-10, -8, 20, 17),
            new Rect2(20 * (1 + Mathf.RoundToInt(flap)), 0, 20, 17));
        ink.DrawSetTransform(Vector2.Zero);
        if (caption.Rider >= 0)
        {
            var knot = (bird - direction.Normalized() * 5 + Vector2.Down * 6).Round();
            ink.DrawLine(bird + Vector2.Down, knot, UiPalette.Ink, 3);
            ink.DrawLine(bird + Vector2.Down, knot, _swallowThread);
            ink.DrawArc(knot, 2, 0, Mathf.Tau, 4, UiPalette.Ink, 3);
            ink.DrawArc(knot, 2, 0, Mathf.Tau, 4, _swallowThread, 1);
        }

        if (!_swallowPerched) DrawSwallowPrompt(ink, closed: false);
    }

    private void DrawSwallowPrompt(Node2D ink, bool closed)
    {
        float right = _marchCard is { Visible: true } card ? card.Position.X : MapFrame.End.X;
        float centre = (MapFrame.Position.X + right) * .5f;
        var tag = new Rect2(Mathf.Round(centre - _swallowWidth * .5f), MapFrame.End.Y - 23, _swallowWidth, 17);
        tag = _regionLabels.ClearOfRoads(tag, right);
        ink.DrawRect(tag.Grow(2), UiPalette.Ink);
        ink.DrawRect(tag.Grow(1), closed ? MapRegionLabels.ClosedInk : UiPalette.Gold);
        ink.DrawRect(tag, new Color(UiPalette.Void, .95f));
        ink.DrawRect(new Rect2(tag.Position + new Vector2(2, 2), new Vector2(_swallowKeyWidth, 13)), _swallowThread);
        ink.DrawString(PixelFont.Bold, tag.Position + new Vector2(6, 12), _swallowControl,
            HorizontalAlignment.Left, -1, 9, UiPalette.Ink);
        ink.DrawString(PixelFont.Small, tag.Position + new Vector2(_swallowKeyWidth + 7, 12), _swallowWords,
            HorizontalAlignment.Left, -1, 9, UiPalette.Cream);
    }

    private static ImageTexture PaintMapSwallow()
    {
        using var sheet = Image.CreateEmpty(60, 17, false, Image.Format.Rgba8);
        Color ivory = new("#fffdef"), fold = new("#f5b957"), teal = new("#50f8dc");
        for (int pose = -1; pose <= 1; pose++)
        for (int outline = 1; outline >= 0; outline--)
        {
            void Dot(int x, int y, Color c)
            {
                int u = (1 + pose) * 20 + 10 + x;
                if (outline == 1) sheet.FillRect(new Rect2I(u - 1, y + 7, 3, 3), UiPalette.Ink);
                else sheet.SetPixel(u, y + 8, c);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 7; i++)
                    Dot(-2 - i, side * (i / 2), teal);
                for (int j = 1; j <= 5 + 2 * pose; j++)
                for (int i = 0; i <= (5 + 2 * pose - j) * 4 / (5 + 2 * pose); i++)
                    Dot(3 - j - i, side * j, i == 0 || (side < 0 && i < 3) ? ivory : fold);
            }
            for (int x = -4; x <= 5; x++)
            {
                Dot(x, 0, ivory);
                if (x > -3) Dot(x, 1, fold);
            }
            Dot(4, -1, ivory);
            Dot(5, -1, ivory);
            Dot(5, 0, UiPalette.Ink);
            Dot(6, 0, ivory);
            Dot(7, 0, fold);
        }
        return ImageTexture.CreateFromImage(sheet);
    }
}
