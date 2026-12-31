using Godot;
using Hanul.Client.Campaign;
using Town = Hanul.Client.Campaign.CampaignScene.ChartTown;

namespace Hanul.Client;

public partial class TouchDeck
{
    private CampaignScene.WarChart? _chart;
    private Vector2[] _chartSpots = [];
    private int _targetTown;
    private int _plannedTown = -1;
    private CampaignScene.ChartRoad? _chartRoad;

    private void DrawInset(CampaignScene map)
    {
        if (!map.PhoneInset(out var image, out var frame, out var marker)) return;
        var chip = new Rect2(55, _playArea.Position.Y + 8, 116, 56);
        Rect2 face = chip.Grow(-4);
        Box(chip, Shade, Down(chip) ? Gilt : LineGold, 7);
        if (image != null) DrawTextureRect(image, face, false, new Color("a4b2c2"));
        if (frame.HasArea())
        {
            var here = new Rect2(face.Position + frame.Position * face.Size, frame.Size * face.Size);
            DrawRect(here, new Color("fff4d423"));
            DrawRect(here, Paper, false, 1.4f);
        }
        Vector2 pos = face.Position + marker.Clamp(Vector2.Zero, Vector2.One) * face.Size;
        DrawCircle(pos, 4.5f, Night);
        DrawCircle(pos, 2.9f, Gilt);
        var corner = chip.End - new Vector2(10, 10);
        DrawCircle(corner, 10, Night);
        Icon(Glyph.Expand, corner, 14, Paper);
        Hit(chip, () =>
        {
            if (map.PhoneWarChart() is not { } sheet) return;
            _chart = sheet;
            _chartSpots = new Vector2[sheet.Total];
            _targetTown = sheet.Selected;
            _plannedTown = -1;
            _chartArea = default;
            FrameChart(new(.5f,.5f), 1);
            GoTo(Page.Chart);
        });
    }

    private static Color Team(Town town) => town.Ours ? Teal : town.Hostile ? Red : Paper;

    // Clip road segments rather than moving offscreen towns to the edge or
    // losing a long road whose two endpoints are both outside the viewport.
    private static bool ChartSegment(Rect2 box, Vector2 p, Vector2 q, out Vector2 a, out Vector2 b)
    {
        Vector2 ray = q - p;
        float from = 0, to = 1;
        bool Inside(float origin, float step, float min, float max)
        {
            if (Mathf.IsZeroApprox(step)) return origin >= min && origin <= max;
            float t = (min - origin) / step;
            float u = (max - origin) / step;
            from = Math.Max(from, Math.Min(t, u));
            to = Math.Min(to, Math.Max(t, u));
            return from < to;
        }
        bool valid = Inside(p.X, ray.X, box.Position.X, box.End.X) && Inside(p.Y, ray.Y, box.Position.Y, box.End.Y);
        a = p + ray * from;
        b = p + ray * to;
        return valid && a.DistanceSquaredTo(b) >= 1;
    }

    private void DrawChart(CampaignScene map)
    {
        if (_chart is not { } sheet) return;
        var towns = sheet.Towns;
        Town target = towns[_targetTown];
        if (_plannedTown != _targetTown)
        {
            _chartRoad = map.PhoneChartRoad(target.Id);
            _plannedTown = _targetTown;
        }
        Bar(Loc.T("전황 지도"));
        bool zoomed = _chartZoom > 1.02f;
        ButtonAt(new(259, _top + 6, 94, 44), zoomed ? Loc.T("지도 전체") : Loc.T("확대"),
            () => FrameChart(ChartUv(sheet.Crop, target.Point), zoomed ? 1 : towns.Length > 80 ? 4 : 2.5f),
            icon: zoomed ? Glyph.Expand : Glyph.Plus, size: 14);
        string hint = _chartRoad is { } road ? Loc.F("행군 {0}", road.Duration) : Loc.T("고을을 누르면 선택");
        Heading(_top + 75, hint, _chartRoad?.Short == true ? Loc.T("군량 부족") : Loc.F("영지 {0} / {1}", sheet.Owned, towns.Length));
        float foot = _bottom - 157;
        var chart = new Rect2(9, _top + 94, 342, Math.Max(106, foot - _top - 94));
        Box(chart, Slate, Edge, 9);
        var inner = chart.Grow(-3);
        _chartArea = inner;
        var crop = ChartCrop(sheet.Crop);
        var safe = inner.Grow(-9);
        Vector2 Project(Vector2 point) => inner.Position + inner.Size * ChartUv(crop, point);
        bool VisibleTown(Vector2 p) => p != Vector2.Zero && safe.HasPoint(p);
        // A quarter turn gives long east-west roads the tall axis of the phone.
        if (sheet.Picture != null)
        {
            DrawSetTransform(new Vector2(inner.End.X, inner.Position.Y), Mathf.Pi / 2, Vector2.One);
            var source = new Rect2(crop.Position * sheet.Picture.GetSize(), crop.Size * sheet.Picture.GetSize());
            DrawTextureRectRegion(sheet.Picture, new(0,0,inner.Size.Y,inner.Size.X), source, new("9aa7bc"));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
        foreach (var city in towns) _chartSpots[city.Id] = Project(city.Point);
        bool dense = towns.Length > 80 && _chartZoom < 2;
        foreach (var city in towns)
        {
            Vector2 p = _chartSpots[city.Id];
            foreach (int id in city.Links)
            {
                Vector2 q = _chartSpots[id];
                if (q == Vector2.Zero || !ChartSegment(inner, p, q, out var a, out var b)) continue;
                if (!dense) DrawLine(a, b, Night, 3, true);
                DrawLine(a, b, dense ? new Color("fff3d065") : new Color("cbbba0"), 1, true);
            }
        }
        if (_chartRoad is { Points: var path })
        {
            for (int i = 1; i < path.Length; i++)
            {
                if (!ChartSegment(inner, Project(path[i-1]), Project(path[i]), out var a, out var b)) continue;
                DrawLine(a, b, Night, 6, true);
                DrawLine(a, b, Gilt, 3, true);
                if (a.DistanceSquaredTo(b) < 42 * 42) continue;
                var c = a.Lerp(b, .5f);
                if (!safe.HasPoint(c)) continue;
                var forward = a.DirectionTo(b) * 5;
                var side = forward.Orthogonal();
                DrawColoredPolygon([c + forward, c - forward + side, c - forward - side], Gilt);
            }
        }
        bool detailed = towns.Length <= 16 || _chartZoom >= (towns.Length > 80 ? 3.8f : 2.3f);
        foreach (var city in towns)
        {
            Vector2 p = _chartSpots[city.Id];
            if (!VisibleTown(p)) continue;
            if (detailed && inner.Grow(-13).HasPoint(p))
            {
                DrawCircle(p, 13, Night);
                Icon(city.Capital ? Glyph.Crown : city.Guard > 0 ? Glyph.Flag : Glyph.House, p, 17, Team(city), 2);
                DrawArc(p, 12, 0, Mathf.Tau, 24, Team(city), 1.5f, true);
                continue;
            }
            float r = dense ? (city.Capital ? 4.2f : 2.4f) : city.Capital ? 6 : 4.2f;
            DrawCircle(p, r + (dense ? 1 : 2), Night);
            DrawCircle(p, r, Team(city));
            if (city.Capital) DrawCircle(p, r * .53f, Night);
        }
        var start = _chartSpots[towns[sheet.Selected].Id];
        if (sheet.Selected != _targetTown && inner.Grow(-16).HasPoint(start))
            DrawArc(start, 16, 0, Mathf.Tau, 24, Teal, 2.5f, true);
        Vector2 selected = _chartSpots[target.Id];
        if (inner.Grow(-15).HasPoint(selected))
        {
            DrawArc(selected, 15, 0, Mathf.Tau, 28, Night, 4, true);
            DrawArc(selected, 15, 0, Mathf.Tau, 28, Gilt, 2.6f, true);
        }
        _chartLabels.Clear();
        void Mark(int index, bool chosen)
        {
            Town city = towns[index];
            Vector2 p = _chartSpots[city.Id];
            if (!VisibleTown(p)) return;
            float w = Mathf.Clamp(Span(PixelFont.Bold, city.Name, 13) + 13, 47, 122);
            float padding = chosen || detailed ? 18 : 11;
            foreach (var offset in new[] { new Vector2(-w / 2, padding), new Vector2(-w / 2, -padding - 24),
                         new Vector2(padding, -12), new Vector2(-padding - w, -12) })
            {
                var rect = new Rect2(Mathf.Clamp(p.X + offset.X, 13, 347 - w), p.Y + offset.Y, w, 24);
                if (!inner.Encloses(rect) || _chartLabels.Any(other => other.Box.Intersects(rect.Grow(2)))) continue;
                if (towns.Any(t => t.Id != city.Id && rect.Grow(detailed ? 14 : 6).HasPoint(_chartSpots[t.Id]))) continue;
                _chartLabels.Add((rect, index));
                Box(rect, chosen ? Gilt : Shade, chosen ? Paper : Team(city), 5);
                Type(city.Name, rect.GetCenter().X, rect.GetCenter().Y, 13, chosen ? Umber : Paper, w - 6, true);
                break;
            }
        }
        Mark(_targetTown, true);
        for (int i = 0; i < towns.Length; i++)
            if (i != _targetTown && (detailed || towns[i].Capital)) Mark(i, false);

        Type(target.Name, 18, foot + 25, 21, Paper, 192, face: PixelFont.Title);
        Type(target.Holder, 342, foot + 25, 15, Team(target), 135, right: true);
        Type(Loc.F("주둔군 {0}명", target.Guard), 18, foot + 53, 15, Muted, 120);
        Type(Loc.T("아군"), 226, foot + 53, 13, Teal, 52, right:true);
        Type(Loc.T("적군"), 285, foot + 53, 13, Red, 52, right:true);
        Type(Loc.T("그 외"), 342, foot + 53, 13, Paper, 52, right:true);
        void Look() { map.PhoneLookAt(target.Id); ResumePlay(); }
        bool plan = _chartRoad != null;
        ButtonAt(new(16, _bottom - 74, 152, 55), Loc.T("위치 보기"), Look, !plan, Glyph.Target);
        if (plan)
            ButtonAt(new(177, _bottom - 74, 167, 55), Loc.T("행군 계획"), () =>
            {
                if (map.PhonePlanFor(target.Id)) GoTo(Page.MarchPlan);
                else Message(Loc.T("닿을 수 있는 고을을 고르세요"));
            }, true, Glyph.Pin);
        else ButtonAt(new(177, _bottom - 74, 167, 55), Loc.T("부대 선택"), () => OpenForces(map), icon: Glyph.Flag);
    }
}
