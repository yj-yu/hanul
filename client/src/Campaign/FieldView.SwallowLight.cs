using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawSwallowFlight(ArchiveScene g, SwallowScene b, CampaignRun run)
    {
        var q = b.Family;
        bool still = GameOptions.LowGraphics || UiFx.Still;
        string NameOf(int id) => run.PersonName(id);
        Rect2 Say(int y, string words) => BirdCaption(new Vector2(Width / 2, y), words);
        bool? lit = b.Sent?.Tower ?? (b.Phase is BirdPhase.Turn or BirdPhase.Perch ? b.Tower : null);
        bool missed = b.Sent is { Stage: SwallowStage.Missed };
        DrawSwallowValley(!missed && lit == true, !missed && lit == false);
        float progress = b.Sent is { Stage: SwallowStage.Riding } ride
            ? Mathf.Clamp((run.World.Tick - ride.Start) / (float)(ride.Due - ride.Start), 0, 1) : 0;
        bool crossing = b.Phase is BirdPhase.Story or BirdPhase.Perch or BirdPhase.Sent;
        // Rise with the swallow so both windows and the low wind loop clear
        // the rail. The wind targets themselves stay fixed for pointing.
        if (crossing || _spatialSupported)
        {
            int lift = crossing ? 0 : still ? 48 : Mathf.RoundToInt(48 * Mathf.SmoothStep(0, .65f, _time - b.LaunchTime));
            DrawHearthBridge(crossing && lit == true, still, progress, lift);
        }
        if (b.Sent is { } sent)
        {
            DrawSwallowAnswer(g, run, b, sent, still, progress);
            return;
        }
        if (b.Phase == BirdPhase.Story)
        {
            var lost = run.World.CharacterById(q.Lost)!;
            Say(47, Loc.F("{0}의 어버이 {1}, 세상을 떠난 지 {2}일", NameOf(q.Child), NameOf(q.Lost), run.World.Day - lost.DeathDay));
            DrawPaperSwallow(new Vector2(180, 106), 0.25f, still);
            DrawSwallowGuest(run, q.Parent, 160, false);
            DrawSwallowGuest(run, q.Carer, 202, false, left: true);
            DrawBridgeRail(false);
            BirdCaption(new Vector2(293, 82), Loc.F("누각   태수 {0}", NameOf(q.Governor)));
            BirdCaption(new Vector2(312, 118), Loc.F("초가   {0}", NameOf(q.Spouse)));
            Say(184, Loc.F("{0} “{1} 의를 맺었소. 그 아이도 내 아이도 눈에 밟히오.”",
                NameOf(q.Carer), PeopleText.With(NameOf(q.Lost))));
            g.Confirm = Say(213, Loc.T("E  바람에 띄우기    Esc  간직하기"));
            return;
        }
        if (b.Phase == BirdPhase.Perch)
        {
            bool high = b.Tower;
            int rider = high ? q.Parent : q.Carer;
            int stay = high ? q.Carer : q.Parent;
            Say(47, high ? Loc.F("{0} “내 의형제여, 관아로 돌아오게.”", NameOf(q.Governor))
                : Loc.F("{0} “여보, {1} 문 앞에서 기다려요.”", NameOf(q.Spouse), PeopleText.Subject(NameOf(q.Little))));
            DrawPaperSwallow(new Vector2(WindowX - 26, high ? 85 : 156), 0, still);
            DrawEmberCradle(BridgeFoot(90, high), 1.1f * BridgeScale(90, high), true);
            DrawSwallowGuest(run, stay, 50, high);
            DrawSwallowGuest(run, rider, 221, high);
            DrawBridgeRail(high);
            BirdCaption(new Vector2(75, 100), Loc.F("요람   {0}", NameOf(stay)));
            BirdCaption(new Vector2(221, high ? 83 : 100), Loc.F("길   {0}", NameOf(rider)));
            Say(185, high ? Loc.F("{1} 떠나면 {2} {0} 곁에 남는다.", NameOf(q.Child), PeopleText.Subject(NameOf(q.Parent)), PeopleText.Subject(NameOf(stay)))
                : Loc.F("{0} 곁엔 {1}. {3} {2} 보러 떠난다.", NameOf(q.Child), NameOf(q.Parent), PeopleText.Object(NameOf(q.Little)), PeopleText.Subject(NameOf(rider))));
            g.Confirm = BirdCaption(new Vector2(161, 214), Loc.T("E  답장 보내기"));
            b.Retry = BirdCaption(new Vector2(324, 214), Loc.T("R  다시 날리기"));
            return;
        }

        DrawBridgeRail(false);
        if (!b.Flame)
        {
            DrawWindLoop(EmberLoop, new Color("#fff5cd"), still, true);
            DrawRiceSpirit(EmberLoop + Vector2.Down * 6, 1, true);
        }
        if (lit == null)
        {
            DrawWindLoop(TowerLoop, new Color("#ffd367"), still, b.Flame);
            DrawWindLoop(CottageLoop, new Color("#72ffde"), still, b.Flame);
        }
        Vector2 p = b.Bird;
        if (b.Flame)
        {
            DrawFieldGlow(p, 22, new Color("#7afcdf85"));
            for (int i = 1; i <= 9; i++)
            {
                Vector2 fleck = p + new Vector2(-10 - 3 * i, i * b.Pitch + 2 * Mathf.Sin(i + (still ? 0 : _time * 6)));
                DrawRect(new Rect2(fleck.Round(), Vector2.One * (i < 5 ? 2 : 1)), new Color("#fffbad"));
            }
        }
        DrawPaperSwallow(p, b.Pitch, still);
        Say(47, b.Miss ? Loc.T("제비가 돌아왔다. 불씨는 아직 여기 있다.")
            : b.Flame ? Loc.T("한 번 더 날갯짓을. 어느 창에 닿을까?")
            : Loc.T("흰 고리 안의 쌀도깨비를 태우자."));
        Say(185, Loc.F("위   {0}의 누각      아래   {1}의 초가", NameOf(q.Governor), NameOf(q.Spouse)));
        Say(214, Loc.T("↑ ↓  높이 바꾸기    마우스로 끌기    R  다시"));
    }

    private void DrawWindLoop(Vector2 at, Color light, bool still, bool active)
    {
        float t = still ? 0 : _time;
        DrawFieldGlow(at, 22, new Color(light, active ? 0.33f : 0.13f));
        for (int i = 0; i < 36; ++i)
        {
            if (i % 6 == 5) continue;
            float a = t * 0.7f + i * Mathf.Tau / 36;
            Vector2 dot = (at + new Vector2(12 * Mathf.Cos(a), 19 * Mathf.Sin(a))).Round();
            DrawRect(new Rect2(dot - Vector2.One, new Vector2(4, 4)), new Color("#172543ac"));
            DrawRect(new Rect2(dot, Vector2.One * 2), new Color(light, active ? 1 : 0.74f));
        }
    }

    private void DrawSwallowAnswer(ArchiveScene g, CampaignRun run, SwallowScene b, SwallowFlight s, bool still, float progress)
    {
        var q = s.Offer;
        string NameOf(int id) => run.PersonName(id);
        Rect2 Say(int y, string line) => BirdCaption(new Vector2(Width / 2, y), line);
        var world = run.World;
        bool Present(int id, int town) => world.CharacterById(id) is { IsAlive: true, Army: < 0, Follows: < 0,
            HeldBy: < 0, TravelTo: < 0 } who && world.LocationOf(who) == town &&
            !world.IsJailed(who) && !world.IsBusy(who) && !world.IsAsleep(who);
        bool cot = HasCradleAt(world, q.Child, q.From);
        if (cot)
        {
            DrawEmberCradle(BridgeFoot(89, s.Tower), 1.17f * BridgeScale(89, s.Tower), true);
            if (Present(s.AtCot, q.From)) DrawSwallowGuest(run, s.AtCot, 51, s.Tower);
        }
        bool little = !s.Tower && HasCradleAt(world, q.Little, q.To, 3);
        if (s.Stage == SwallowStage.Riding)
        {
            if (little) DrawDestinationCradle();
            DrawPaperSwallow(ReturnPerch(s.Tower), 0.5f, still);
            int x = 139 + Mathf.RoundToInt(187 * progress);
            for (int j = 139; j < x; j += 6)
                DrawRect(new Rect2(BridgeFoot(j, s.Tower) - Vector2.Down, new Vector2(2, 2)), new Color("#fff6ad"));
            DrawSwallowGuest(run, s.Rider, x, s.Tower, !still);
            DrawBridgeRail(s.Tower);
            Say(47, Loc.F("{0}에서 {1}까지   {2}의 귀로", run.RegionName(q.From), run.RegionName(q.To), NameOf(s.Rider)));
            Say(185, Loc.F("{0}의 요람을 지키기로 한 사람은 {1}.", NameOf(q.Child), NameOf(s.AtCot)));
            g.Confirm = Say(214, b.Waiting ? Loc.T("4  빨리 감기    E  계속 기다리기    Esc  떠나기")
                : Loc.T("E  도착까지 기다리기    Esc  먼저 떠나기"));
            return;
        }
        bool met = s.Stage == SwallowStage.Arrived;
        bool guest = met && Present(s.Rider, q.To), host = met && Present(s.Receiver, q.To);
        DrawSwallowWelcome(run, b, s, guest, host, little, still);
        DrawBridgeRail(s.Tower);
        if (met && cot) DrawSwallowReturn(b, s, still);
        Say(47, s.Stage == SwallowStage.Arrived
            ? Loc.F("{0}에서 {2} {1} 맞았다.", run.RegionName(q.To), PeopleText.Object(NameOf(s.Rider)), PeopleText.Subject(NameOf(s.Receiver)))
            : Loc.T("약속한 창에서 만나지 못했다."));
        Say(185, !host || !guest || (!s.Tower && !little) ? Loc.F("{0}의 요람을 지키기로 한 사람은 {1}.", NameOf(q.Child), NameOf(s.AtCot))
            : s.Tower ? Loc.F("{0} “술은 다음에 사지. 먼저 아이 얘기부터 해 주게.”", NameOf(q.Governor))
            : Loc.F("{0} “{1}, 저 발소리 기억나니?”", NameOf(q.Spouse), NameOf(q.Little)));
        g.Confirm = Say(214, CanRecallSwallow(run, b)
            ? Loc.T("E  제비를 따라 요람으로") : Loc.T("E  요람으로 돌아가기"));
    }
}
