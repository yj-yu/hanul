using Godot;
using Hanul.Client.Campaign;
using Company = Hanul.Client.Campaign.CampaignScene.FieldCommand;

namespace Hanul.Client;

public partial class TouchDeck
{
    private Company[] _columns = [];
    private CampaignScene.NearbyTown[] _roads = [];
    private int _forcePage;

    private void CourtDock(CampaignScene map) => Dock(_bottom - 65,
        (Glyph.Flag, Loc.T("부대"), () => OpenForces(map)),
        (Glyph.People, Loc.T("장수"), () => map.PhoneCommand("map.court")),
        (Glyph.House, Loc.T("내정"), () => map.PhoneCommand("map.realm")),
        (Glyph.Crown, Loc.T("조정"), () => map.PhoneCommand("map.council")),
        (Glyph.Menu, Loc.T("더보기"), () => OpenCommands(map)));

    private void OfficerArt(Company unit, float x, float y, float w, Color accent)
    {
        Rect2 r = new(x, y, w, w * 1.25f);
        Box(r.Grow(2), Night, accent, 5);
        if (unit.Face != null) ImageAt(unit.Face, r, .5f, .3f);
        else Icon(Glyph.Flag, r.GetCenter(), 26, accent);
    }

    private void DrawFieldOrders(CampaignScene map, Company unit, float foot)
    {
        if (map.PhoneMarch)
        {
            var hint = new Rect2(55, _playArea.Position.Y + 10, 250, 44);
            Box(hint, Shade, LineGold, 16);
            Centre(map.PhoneHint == "" ? Loc.T("목적지를 눌러 경로 확인") : map.PhoneHint,
                hint.GetCenter().Y, 15, map.PhoneHint == "" ? Paper : Red, 236);
        }
        else
        {
            DrawInset(map);
            FieldChip(12, foot - 57, Glyph.Flag, Loc.T("다음 부대"), () => map.PhoneCommand("map.next_army"), 114);
            if (map.PhoneCan("map.halt"))
                FieldChip(237, foot - 57, Glyph.Pause, Loc.T("정지"), () => map.PhoneCommand("map.halt"), 111);
            else FieldChip(237, foot - 57, Glyph.Target, Loc.T("목표"), () => map.PhoneCommand("map.goals"), 111);
        }

        var summary = new Rect2(7, foot + 5, 225, 83);
        if (Down(summary)) Box(summary, Slate, Edge);
        OfficerArt(unit, 15, foot + 14, 49, LineGold);
        Type(unit.Officer, 75, foot + 22, 18, Paper, 129, face: PixelFont.Title);
        Icon(Glyph.Next, new(214, foot + 22), 15, Gilt);
        Type(unit.Status + "   " + unit.Where, 75, foot + 45, 13, Teal, 150);
        Type(Loc.F("{0}명", unit.Troops) + "   " + Loc.F("군량 {0}일", unit.Rations),
            75, foot + 67, 13, unit.Rations < 1 ? Red : Muted, 152);
        Hit(summary, () => OpenCommands(map, true));
        var cta = new Rect2(234, foot + 16, 114, 58);
        if (map.PhoneMarch)
            ButtonAt(cta, Loc.T("취소"), () => map.PhoneCommand("map.march_target"), icon: Glyph.Close);
        else if (map.PhoneCan("map.march_target"))
            ButtonAt(cta, unit.Moving ? Loc.T("경로 변경") : Loc.C("phone", "행군"),
                () => map.PhoneCommand("map.march_target"), true, Glyph.Pin);
        else ButtonAt(cta, Loc.T("부대 선택"), () => OpenForces(map), icon: Glyph.Flag);
        CourtDock(map);
    }

    private int ForceRows => Math.Max(1, (int)((Available - 231) / 91));

    private void OpenForces(CampaignScene map)
    {
        _columns = map.PhoneForces();
        _roads = map.PhoneRoads();
        _forcePage = Math.Max(0, Array.FindIndex(_columns, c => c.Id == map.PhoneSelected)) / ForceRows;
        GoTo(Page.Forces);
    }

    private void DrawForces(CampaignScene map)
    {
        Bar(Loc.T("부대 지휘"));
        int count = _columns.Length;
        int pages = Math.Max(1, (count + ForceRows - 1) / ForceRows);
        _forcePage = Math.Clamp(_forcePage, 0, pages - 1);
        float y = _top + 57;
        float h = Mathf.Clamp(Available - 168 - ForceRows * 91, 69, 130);
        ImageAt(ArmiesArt, new(0, y, 360, h));
        Wash(new(0, y, 360, h), new("13182c55"), Night);
        Type(map.PhoneLeader, 18, y + h - 29, 22, Paper, 173, face: PixelFont.Title, shadow: true);
        Type(Loc.F("{0}개 부대   {1}명", count, _columns.Sum(c => c.Troops)), 341, y + h - 29,
            15, Gilt, 151, right: true, shadow: true);
        y += h;
        Heading(y + 11, Loc.T("지휘할 부대를 고르세요"), pages > 1 ? $"{_forcePage + 1} / {pages}" : "");
        y += 32;
        if (count == 0)
        {
            Centre(Loc.T("지휘할 수 있는 부대가 없어요"), y + 51, 16, Muted);
            ButtonAt(new(36, y + 100, 288, 56), Loc.T("내정"), () =>
            {
                ResumePlay();
                map.PhoneCommand("map.realm");
            }, true, Glyph.House);
        }
        for (int i = _forcePage * ForceRows; i < Math.Min(count, (_forcePage + 1) * ForceRows); i++)
        {
            Company unit = _columns[i];
            bool selected = unit.Id == map.PhoneSelected;
            Rect2 row = new(15, y, 330, 84);
            Box(row, Down(row) || selected ? new("303049") : Slate, selected ? LineGold : Edge);
            OfficerArt(unit, 26, y + 11, 49, selected ? Gilt : Edge);
            Type(unit.Officer, 88, y + 20, 17, Paper, 145);
            Type(Loc.F("{0}명", unit.Troops), 310, y + 20, 16, selected ? Gilt : Paper, 73, right: true);
            Type(unit.Status + "   " + unit.Where, 88, y + 42, 14, Teal, 219);
            Type(Loc.F("군량 {0}일", unit.Rations) + "    " + Loc.F("사기 {0}", unit.Morale)
                + "    " + Loc.F("피로 {0}", unit.Fatigue), 88, y + 64, 13, unit.Rations == 0 ? Red : Muted, 237);
            Icon(selected ? Glyph.Check : Glyph.Next, new(326, y + 42), 16, selected ? Gilt : Muted);
            Hit(row, () => { map.PhoneSelectForce(unit.Id); ResumePlay(); });
            y += 91;
        }
        int nearby = Math.Min(_roads.Length, (int)((_bottom - 77 - y - 33) / 61));
        if (nearby > 0)
        {
            Heading(y + 14, Loc.T("가까운 고을"), Loc.T("눌러서 행군 계획 보기"));
            y += 33;
            for (int i = 0; i < nearby; i++)
            {
                var road = _roads[i];
                string detail = road.Short ? Loc.T("군량 부족") : !road.Hostile ? Loc.T("이동")
                    : road.Troops == 0 ? Loc.T("적군 주둔 없음") : Loc.F("예상 적군 {0}명", road.Troops);
                RowButton(y, road.Hostile ? Glyph.Sword : Glyph.Pin, road.Town,
                    road.Side + "   " + detail, () =>
                    {
                        if (map.PhonePlanFor(road.Region)) GoTo(Page.MarchPlan);
                        else Message(Loc.T("행군 경로를 다시 확인하세요"));
                    }, 55, road.Short || road.Hostile ? Red : Teal, road.Duration);
                y += 61;
            }
        }
        if (pages > 1)
        {
            ButtonAt(new(16, _bottom - 64, 110, 49), Loc.T("이전"), () => _forcePage = (_forcePage + pages - 1) % pages, icon: Glyph.Back);
            ButtonAt(new(234, _bottom - 64, 110, 49), Loc.T("다음"), () => _forcePage = (_forcePage + 1) % pages, icon: Glyph.Next);
        }
        else ButtonAt(new(16, _bottom - 64, 328, 49), Loc.T("지도로 돌아가기"), BackPage, icon: Glyph.Map);
    }

    private void DrawMarchPlan(CampaignScene map)
    {
        if (map.PhoneOrder is not { } order) return;
        Bar(Loc.T("행군 계획"));
        Company unit = order.Army;
        var plan = order.Plan;
        float y = _top + 57;
        float banner = Mathf.Clamp(Available - 463, 90, 202);
        bool hostile = plan.Hostile || order.Enemy != null;
        int threat = plan.Defenders + plan.Levy;
        ImageAt(ClansArt, new(0, y, 360, banner), .5f, .49f);
        Wash(new(0, y, 360, banner), new("0c152637"), Night);
        OfficerArt(unit, 19, y + banner - 80, 52, LineGold);
        Type(unit.Officer + "   →", 85, y + banner - 62, 15, Gilt, 154, shadow: true);
        Type(order.Destination, 85, y + banner - 32, 24, Paper, 160, face: PixelFont.Title, shadow: true);
        Type(order.Holder, 340, y + banner - 31, 14, plan.Hostile ? Red : Teal, 91, right: true, shadow: true);
        y += banner;
        Heading(y + 15, Loc.T("예상 도착"), order.Duration);
        Type(order.At, 17, y + 43, 19, Paper);
        Paragraph(order.Path, new(18, y + 61, 324, 38), 13, Muted, 2);
        y += 108;
        void Compare(float x, float top, Glyph icon, string label, string value, Color color)
        {
            Box(new(x, top, 160, 61), Slate, Edge);
            Icon(icon, new(x + 21, top + 30), 20, color);
            Type(label, x + 40, top + 17, 13, Muted, 114);
            Type(value, x + 40, top + 40, 16, color, 114);
        }
        Compare(16, y, Glyph.Flag, Loc.T("아군 병력"), Loc.F("{0}명", unit.Troops + plan.Support), Teal);
        Compare(184, y, Glyph.Shield, Loc.T("목적지 적군"), Loc.F("{0}명", threat), threat > 0 ? Red : Paper);
        Compare(16, y + 67, Glyph.Leaf, Loc.T("필요 군량"), Loc.F("{0}시간분", plan.RationHours), order.Shortfall != null ? Red : Paper);
        Compare(184, y + 67, Glyph.Wind, Loc.T("도착 시 피로"), $"{unit.Fatigue} → {plan.Fatigue}", plan.Fatigue >= 75 ? Red : Paper);
        y += 146;
        string contact = plan.Hostile && plan.FirstEnemy == plan.Region && threat == 0
            ? Loc.T("적 영토에 현재 주둔군 없음")
            : order.Enemy != null ? Loc.F("{0}에서 교전 가능", order.Enemy)
            : order.Reverse ? Loc.T("지나온 길로 회군") : Loc.T("현재 경로에 적군 없음");
        Type(contact, 18, y + 9, 15, hostile ? Red : Teal);
        string condition = order.Shortfall != null ? Loc.F("{0}부터 군량 부족", order.Shortfall)
            : plan.Levy > 0 ? Loc.F("적군에 예상 민병 {0}명 포함", plan.Levy)
            : plan.CanOccupy ? Loc.F("점령에 추가로 {0}시간 필요", plan.CaptureHours)
            : unit.Delegated ? Loc.T("직접 명령하면 위임이 풀려요") : Loc.T("이동 중 전황은 바뀔 수 있어요");
        Type(condition, 18, y + 33, 14, order.Shortfall != null ? Red : Muted);
        void Confirm(bool run)
        {
            if (!map.PhoneCommitOrder(run)) { Message(Loc.T("행군 경로를 다시 확인하세요")); return; }
            ResumePlay();
            Message(run ? Loc.F("{0} 방면으로 출발", order.Destination) : Loc.T("시간을 재개하면 출발해요"));
        }
        ButtonAt(new(16, _bottom - 74, 125, 56), Loc.T("명령 대기"), () => Confirm(false), icon: Glyph.Time, size: 15);
        ButtonAt(new(149, _bottom - 74, 195, 56), order.Reverse ? Loc.T("회군 시작") : Loc.T("행군 시작"),
            () => Confirm(true), true, Glyph.Play);
    }
}
