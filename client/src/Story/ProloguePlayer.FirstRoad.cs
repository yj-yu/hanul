using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

public partial class ProloguePlayer
{
    private int _homePanel = -1, _beaconPanel = -1;
    private FieldView? _firstField;
    private string _home = string.Empty;
    private string _homeland = string.Empty;
    private string? _traveller;
    private Control? _hometown;
    private bool FirstNight => _traveller != null && _index == 0;
    private FirstRoadAim _selectedRoad;
    private Control? _roadMarks;
    private RoadMark? _gateMark, _wayMark, _hoveredMark;
    private sealed record RoadMark(FirstRoadAim Aim, Rect2 Bounds, Vector2? Pin, string Text, string Key);

    // Match the actual authored panels. A replay, a ruler's opening or a
    // replacement sequence must not start a walk because it uses similar art.
    internal void LinkFirstRoad(ContentDatabase content, FieldView field, string home, ContentId homeId, string? traveller)
    {
        if (_panels.Count < 2 || _panels[^2].Scene != "road" || _panels[^1].Scene != "road_inn") return;
        int lastWorldPanel = _panels.Count - 4;
        bool coreWorld = false, coreHero = false;
        foreach (var def in content.Prologues)
        {
            if (def.Id.Namespace != "core") continue;
            // The first live shot belongs to the actual last chapter
            // of the core world, immediately before the player's homeland.
            if (def.Scope == PrologueScope.World && lastWorldPanel >= 0
                && def.Panels.Count > 0 && def.Panels[^1].Scene == "strife"
                && ReferenceEquals(def.Panels[^1], _panels[lastWorldPanel]))
            {
                _beaconPanel = lastWorldPanel;
                coreWorld = def.Id.Name == "world" && def.Panels.Count == 6 && lastWorldPanel == 5
                    && _panels[0].Scene == "nine_stars" && def.Panels[^1].Caption != null
                    && _panels.Take(6).SequenceEqual(def.Panels, ReferenceEqualityComparer.Instance);
            }
            if (def.Scope == PrologueScope.Hero && def.Panels.Count == 2
                && ReferenceEquals(def.Panels[0], _panels[^2]) && ReferenceEquals(def.Panels[1], _panels[^1]))
            {
                _firstField = field;
                _home = home;
                coreHero = def.Id.Name == "hero";
            }
            if (def.Scope == PrologueScope.Culture && _panels.Count >= 3
                && def.Panels.Count > 0 && ReferenceEquals(def.Panels[^1], _panels[^3]))
            {
                _homePanel = _panels.Count - 3;
                // The plate names the pictured capital. Our live view can be any port in the culture.
                _homeland = def.Names.Local();
            }
        }
        if (_firstField == null) _homePanel = -1;
        if (_homePanel < 0) _beaconPanel = -1;
        // Only a newly named traveller with the unextended core sequence.
        // Keep the authored list intact. Back can still open it at page one.
        if (traveller is { Length: > 0 } && coreWorld && coreHero && _homePanel >= 0 && _index == 0)
        {
            _traveller = traveller;
            ShowPanel(0, instant: true);
            _hometown = JourneyVista.TakeHome(this, _previous!.GetIndex(), homeId);
            if (_hometown != null) _picture!.Texture = null;
        }
    }

    // Called only after all hidden field slices have drawn. Advancing
    // sooner uses the ordinary live choice, never a waiting screen.
    internal bool RevealFirstNight()
    {
        if (!FirstNight || _onRoad || RoadView == null) return false;
        SetPicture(_panels[0], 2, instant: StillCamera);
        return _onRoad;
    }

    private void ShowFirstNight()
    {
        bool en = Loc.IsEnglish;
        string date = SagaText.Prologue(_panels[_beaconPanel].Caption!.Local(), _year);
        _caption!.Text = $"{_home} · {date}";
        _caption.Visible = _captionRule!.Visible = true;
        _text!.Text = en
            ? $"Kings fight over the shards of Heavenspire.\n{_traveller}. Who here will be the first to remember that name?"
            : $"왕들은 부서진 천추의 조각을 두고 다툰다.\n{_traveller}. 이 고을에서 그 이름을 맨 먼저 기억할 사람은 누굴까?";
        _back!.Text = en ? "Full story" : "전편 보기";
        _back.Disabled = false;
    }

    internal FirstRoadAim TakeFirstRoad()
    {
        var aim = _selectedRoad;
        _selectedRoad = default;
        return aim;
    }

    private void HideFirstRoad()
    {
        _gateMark = _wayMark = _hoveredMark = null;
        if (_text != null) _text.AccessibilityDescription = string.Empty;
        if (_roadMarks != null) _roadMarks.Visible = false;
        if (_skip != null) _skip.Visible = true;
        MouseDefaultCursorShape = CursorShape.Arrow;
    }

    private void ShowFirstRoad()
    {
        HideFirstRoad();
        if (!_onRoad || _roadShot != 2 || _index != _panels.Count - 1 || _firstField == null) return;

        var gate = _firstField.OpeningRoadKey(false);
        var road = _firstField.OpeningRoadKey(true);
        if (gate.Choice == FirstRoadChoice.None && road.Choice == FirstRoadChoice.None) return;

        bool en = Loc.IsEnglish;
        _caption!.Text = _home;
        _caption.Visible = _captionRule!.Visible = true;
        string welcome = gate.Choice == FirstRoadChoice.Host
            ? en ? $"{gate.Name} holds up a lantern by the gate." : $"{PeopleText.Subject(gate.Name)} 성문에서 등불을 들어 보인다."
            : en ? "The street leads to the square." : "문 안으로 장터 가는 길이 보인다.";
        _text!.Text = road.Choice switch
        {
            FirstRoadChoice.Convoy => welcome + (en
                ? $" A grain cart needs a guard on the road to {road.Name}."
                : $" {road.Name}행 구휼 수레도 호위를 기다린다."),
            FirstRoadChoice.Traveller => welcome + (en
                ? $" {road.Name} waves you over for the walk to {road.Destination}."
                : $" {road.Destination} 쪽으로 가던 {PeopleText.Subject(road.Name)} 길에서 손짓한다."),
            _ => welcome + (en ? " Your life on the road begins here." : " 길 위의 삶이 여기서 시작된다."),
        };
        _skip!.Visible = false;
        _next!.Text = en ? "Explore" : "직접 걷기";
        if (_roadMarks == null)
        {
            _roadMarks = new Control { Size = Size, MouseFilter = MouseFilterEnum.Ignore };
            _roadMarks.Draw += DrawFirstRoad;
            AddChild(_roadMarks);
        }
        // Put the two actions on opposite sides of their subjects, even if
        // the entrance faces the opposite way in this settlement.
        bool left = gate.Anchor?.X < road.Anchor?.X;
        var subjects = _firstField.OpeningRoadSubjects(RoadFrame);
        _gateMark = Mark(gate, "E", left, subjects, gate.Choice == FirstRoadChoice.Host
            ? en ? "Follow the lantern" : "등불 따라가기" : en ? "Enter town" : "마을 들어가기");
        if (_gateMark != null) subjects.Add((FirstRoadChoice.None, _gateMark.Bounds.Grow(6)));
        _wayMark = Mark(road, "B", !left, subjects, road.Choice == FirstRoadChoice.Convoy
            ? en ? "Guard the cart" : "수레 호위" : en ? "Join the traveller" : "동행하기");
        _text.AccessibilityDescription = string.Join("  ", new[] { _gateMark, _wayMark }
            .OfType<RoadMark>().Select(m => $"{m.Key}  {m.Text}"));
        _roadMarks.Visible = true;
        _roadMarks.QueueRedraw();
    }

    private RoadMark? Mark(FirstRoadAim aim, string key, bool left,
        List<(FirstRoadChoice Subject, Rect2 Bounds)> subjects, string text)
    {
        if (aim.Choice == FirstRoadChoice.None) return null;
        float w = Mathf.Ceil(PixelFont.Bold.GetStringSize(text, fontSize: 10).X) + 29;
        Vector2? pin = aim.Anchor is { } point && point.IsFinite()
            ? (RoadFrame.Position + point / (Vector2)FieldView.OpeningPixels * RoadFrame.Size).Round()
            : null;
        Vector2 target = pin ?? new Vector2(left ? 260 : 380, 204);
        if (aim.Choice == FirstRoadChoice.Town && pin.HasValue)
            subjects.Add((aim.Choice, new Rect2(target - new Vector2(20, 16), new Vector2(40, 32))));

        // Start on the outward shoulder. A complete label can slide up
        // above a head, or sideways past a group, whichever is closer.
        float minX = Mathf.Max(12, RoadFrame.Position.X + 5);
        float maxX = Mathf.Min(ViewWidth - 12, RoadFrame.End.X - 5) - w;
        float top = RoadFrame.Position.Y + 6;
        float x = Mathf.Clamp(left ? target.X - w - 16 : target.X + 16, minX, maxX);
        float y = Mathf.Clamp(target.Y - 37, top, Mathf.Min(198, RoadFrame.End.Y - 25));
        var preferred = new Vector2(x, y).Round();
        var bounds = new Rect2(preferred, new Vector2(w, 19));
        float best = float.PositiveInfinity;
        Place(x);
        Place(target.X - w * .5f);
        Place(left ? target.X + 16 : target.X - w - 16);
        foreach (var (_, box) in subjects)
        {
            Place(Mathf.Floor(box.Position.X - w));
            Place(Mathf.Ceil(box.End.X));
        }
        Place(minX);
        Place(maxX);
        return new RoadMark(aim, bounds, pin, text, key);

        void Place(float column)
        {
            var pos = new Vector2(Mathf.Clamp(column, minX, maxX), y).Round();
            var r = new Rect2(pos, bounds.Size);
            // Each move clears at least one box. Nothing here runs per frame.
            while (true)
            {
                float above = r.Position.Y;
                foreach (var (_, box) in subjects)
                    if (r.Intersects(box)) above = Mathf.Min(above, Mathf.Floor(box.Position.Y - r.Size.Y));
                if (above == r.Position.Y) break;
                if (above < top) return;
                r.Position = new Vector2(pos.X, above);
            }
            float cost = r.Position.DistanceSquaredTo(preferred);
            var (start, end) = RoadLead(r, target, aim.Choice);
            if (pin.HasValue)
            {
                foreach (var (owner, box) in subjects)
                    if (owner != aim.Choice && RoadLeadCrosses(box, start, end))
                        cost += owner == FirstRoadChoice.None ? 1_000_000 : 4096;
            }
            if (_gateMark is { Pin: { } p } gate)
            {
                var (a, b) = RoadLead(gate.Bounds, p, gate.Aim.Choice);
                if (RoadLeadCrosses(r.Grow(3), a, b)) cost += 1_000_000;
                if (pin.HasValue && (b - a).Cross(start - a) * (b - a).Cross(end - a) < 0
                    && (end - start).Cross(a - start) * (end - start).Cross(b - start) < 0)
                    cost += 100_000;
            }
            if (cost >= best) return;
            best = cost;
            bounds = r;
        }
    }

    private static (Vector2 Start, Vector2 End) RoadLead(Rect2 r, Vector2 pin, FirstRoadChoice choice)
    {
        Vector2 start = new(Mathf.Clamp(pin.X, r.Position.X + 5, r.End.X - 5), r.End.Y);
        return (start, choice == FirstRoadChoice.Town ? pin : pin.MoveToward(start, 11f).Round());
    }

    private static bool RoadLeadCrosses(Rect2 box, Vector2 a, Vector2 b)
    {
        if (!box.Intersects(new Rect2(a, b - a).Abs(), true)) return false;
        Vector2 d = b - a;
        return 2f * Mathf.Abs(d.Cross(box.GetCenter() - a)) <=
            box.Size.X * Mathf.Abs(d.Y) + box.Size.Y * Mathf.Abs(d.X);
    }

    private void DrawFirstRoad()
    {
        if (_roadMarks == null) return;
        Draw(_gateMark, UiPalette.GoldHi);
        Draw(_wayMark, new Color("#9feadd"));

        void Draw(RoadMark? mark, Color tint)
        {
            if (mark == null) return;
            Rect2 r = mark.Bounds;
            bool hot = _hoveredMark == mark;
            if (mark.Pin is { } p && RoadFrame.HasPoint(p))
            {
                var (a, b) = RoadLead(r, p, mark.Aim.Choice);
                _roadMarks.DrawLine(a, b, UiPalette.Shadow, 2);
                _roadMarks.DrawLine(a, b, tint);
                _roadMarks.DrawRect(new Rect2(b - Vector2.One, new Vector2(3, 3)), tint);
            }
            _roadMarks.DrawRect(r, UiPalette.Shadow);
            if (hot) _roadMarks.DrawRect(r, tint, false);
            _roadMarks.DrawRect(new Rect2(r.Position + new Vector2(3, 3), new Vector2(14, 13)), tint);
            _roadMarks.DrawString(PixelFont.Bold, r.Position + new Vector2(3, 13), mark.Key,
                HorizontalAlignment.Center, 14, 10, UiPalette.OnGold);
            _roadMarks.DrawString(PixelFont.Bold, r.Position + new Vector2(22, 13), mark.Text,
                fontSize: 10, modulate: hot ? Colors.White : UiPalette.Cream);
        }
    }

    private RoadMark? FirstRoadAt(Vector2 where)
    {
        if (_roadMarks is not { Visible: true } || _firstField == null || !RoadFrame.HasPoint(where)) return null;
        if (_gateMark?.Bounds.HasPoint(where) == true) return _gateMark;
        if (_wayMark?.Bounds.HasPoint(where) == true) return _wayMark;
        if (where.Y >= 225) return null;
        var point = (where - RoadFrame.Position) / RoadFrame.Size * (Vector2)FieldView.OpeningPixels;
        var hit = _firstField.PointOpeningRoad(point);
        if (hit.Choice == FirstRoadChoice.None) return null;
        if (_gateMark?.Aim.Choice == hit.Choice) return _gateMark;
        return _wayMark?.Aim.Choice == hit.Choice ? _wayMark : null;
    }

    private void AimFirstRoad(Vector2 where)
    {
        var mark = FirstRoadAt(where);
        if (mark == _hoveredMark) return;
        _hoveredMark = mark;
        MouseDefaultCursorShape = mark == null ? CursorShape.Arrow : CursorShape.PointingHand;
        _roadMarks!.QueueRedraw();
    }

    private bool ChooseFirstRoad(RoadMark? mark)
    {
        if (_awaitingPanelDraw || mark == null || !_onRoad || _roadMarks is not { Visible: true }) return false;
        _selectedRoad = mark.Aim;
        Finish();
        return true;
    }
}
