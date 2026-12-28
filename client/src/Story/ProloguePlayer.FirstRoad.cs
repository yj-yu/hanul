using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

public partial class ProloguePlayer
{
    private int _homePanel = -1;
    private FieldView? _firstField;
    private string _home = string.Empty;
    private string _homeland = string.Empty;
    private FirstRoadAim _selectedRoad;
    private Control? _roadMarks;
    private RoadMark? _gateMark, _wayMark, _hoveredMark;
    private sealed record RoadMark(FirstRoadAim Aim, Rect2 Bounds, Vector2? Pin, string Text, string Key);

    // Match the actual authored panels. A replay, a ruler's opening or a
    // replacement sequence must not start a walk because it uses similar art.
    internal void LinkFirstRoad(ContentDatabase content, FieldView field, string home)
    {
        if (_panels.Count < 2 || _panels[^2].Scene != "road" || _panels[^1].Scene != "road_inn") return;
        foreach (var def in content.Prologues)
        {
            if (def.Id.Namespace != "core") continue;
            if (def.Scope == PrologueScope.Hero && def.Panels.Count == 2
                && ReferenceEquals(def.Panels[0], _panels[^2]) && ReferenceEquals(def.Panels[1], _panels[^1]))
            {
                _firstField = field;
                _home = home;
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
        _gateMark = Mark(gate, "E", left, gate.Choice == FirstRoadChoice.Host
            ? en ? "Follow the lantern" : "등불 따라가기" : en ? "Enter town" : "마을 들어가기");
        _wayMark = Mark(road, "B", !left, road.Choice == FirstRoadChoice.Convoy
            ? en ? "Guard the cart" : "수레 호위" : en ? "Join the traveller" : "동행하기");
        _text.AccessibilityDescription = string.Join("  ", new[] { _gateMark, _wayMark }
            .OfType<RoadMark>().Select(m => $"{m.Key}  {m.Text}"));
        _roadMarks.Visible = true;
        _roadMarks.QueueRedraw();
    }

    private RoadMark? Mark(FirstRoadAim aim, string key, bool left, string text)
    {
        if (aim.Choice == FirstRoadChoice.None) return null;
        float w = Mathf.Ceil(PixelFont.Bold.GetStringSize(text, fontSize: 10).X) + 29;
        Vector2? pin = aim.Anchor is { } point && point.IsFinite()
            ? (RoadFrame.Position + point / new Vector2(FieldView.Width, FieldView.Height) * RoadFrame.Size).Round()
            : null;
        Vector2 target = pin ?? new Vector2(left ? 260 : 380, 204);
        float x = Mathf.Clamp(left ? target.X - w - 16 : target.X + 16, 12, ViewWidth - w - 12);
        float y = Mathf.Clamp(target.Y - 37, RoadFrame.Position.Y + 6, 198);
        var bounds = new Rect2(Mathf.Round(x), Mathf.Round(y), w, 19);
        if (_gateMark != null && bounds.Grow(5).Intersects(_gateMark.Bounds))
            bounds.Position += new Vector2(0, y >= 90 ? -26 : 26);
        return new RoadMark(aim, bounds, pin, text, key);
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
                Vector2 a = new(Mathf.Clamp(p.X, r.Position.X + 5, r.End.X - 5), r.End.Y);
                Vector2 b = p.MoveToward(a, 11f).Round();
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
        var point = (where - RoadFrame.Position) / RoadFrame.Size * new Vector2(FieldView.Width, FieldView.Height);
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
        if (mark == null || !_onRoad || _roadMarks is not { Visible: true }) return false;
        _selectedRoad = mark.Aim;
        Finish();
        return true;
    }
}
