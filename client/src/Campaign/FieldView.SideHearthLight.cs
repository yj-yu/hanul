using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static int WatchingCot(CampaignRun run, HearthEmber e) =>
        run.World.SwallowSentBy(e.Hero)?.AtCot ?? e.Parent;

    // A sleeping infant still has a cradle. The lamp, the paper bird and
    // the hit target must disappear together when the child leaves or grows.
    private static bool HasCradleAt(CampaignWorld world, int id, int town, int years = 2) =>
        world.CharacterById(id) is { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Army: < 0, Follows: < 0 } child &&
        world.AgeOf(child) < years && world.LocationOf(child) == town && !world.IsJailed(child);

    private static bool AtCradle(CampaignRun run, HearthEmber e)
    {
        bool Here(int id) => run.World.CharacterById(id) is { IsAlive: true, TravelTo: < 0, HeldBy: < 0, Army: < 0 } p
            && !run.World.IsJailed(p) && run.World.LocationOf(p) == e.Region;
        int watcher = WatchingCot(run, e);
        return e.Stage == EmberStage.Together && Here(e.Child) && Here(watcher) &&
            run.World.CharacterById(watcher) is { Follows: < 0 } adult && !run.World.IsBusy(adult) && !run.World.IsAsleep(adult);
    }

    private void DrawEmberLane(CampaignRun run, HearthEmber e, Vector2 foot, float scale)
    {
        var bed = foot + new Vector2(-41, 5) * scale;
        if (HasCradleAt(run.World, e.Child, e.Region))
        {
            if (AtCradle(run, e))
            {
                Vector2 beside = bed - new Vector2(22, 0) * scale;
                DrawGateGuest(run, WatchingCot(run, e), beside, 0, false);
                if (WatchingCot(run, e) != e.Parent) DrawJadeSash(beside, PersonScale);
            }
            DrawEmberCradle(bed, 0.56f * scale, true);
            if (run.World.SwallowSentBy(e.Hero) is { Stage: SwallowStage.Arrived } letter)
                DrawReplyKnot(bed, .56f * scale, letter.Tower);
        }
        DrawFieldGlow(foot - new Vector2(24, 22) * scale, 14 * scale, new Color("#1ef7caa0"));
    }

    private void DrawHearthVisit(ArchiveScene g, HearthScene h, CampaignRun run)
    {
        if (h.Bird is { } bird)
        {
            DrawSwallowFlight(g, bird, run);
            return;
        }
        var world = run.World;
        int mid = Width / 2;
        Rect2 Say(int y, string text) => BirdCaption(new Vector2(mid, y), text);
        var e = world.EmberFor(run.HeroId);
        bool still = UiFx.Still || GameOptions.LowGraphics;
        bool shared = e?.Shared == true;
        float sent = h.Sent < 0 || still ? 1 : Mathf.Clamp((_time - h.Sent) / 0.64f, 0, 1);
        bool placed = e != null && sent >= 1;
        var lit = shared && placed;
        DrawSideYard();
        DrawFieldLight(new Vector2(mid, 160), new Vector2(434, 47), new Color("#100e1ce8"));
        DrawHearthCourt(e?.Shared ?? h.Share, still, sent);
        Vector2 kitchen = YardScreen(new Vector2(mid, 175));
        Vector2 tent = YardScreen(TentFoot), cot = YardScreen(CotFoot);
        DrawSideHearth(kitchen, 1.27f, placed && e?.Stage != EmberStage.Riding, lit);
        DrawEmberCamp(tent, 1.34f, e?.Stage == EmberStage.Packed && placed ? 2 : 1);
        if (e is { } family && AtCradle(run, family) && HasCradleAt(world, family.Child, _region))
        {
            float walk = h.Arrived < 0 || still ? 1 : Mathf.Clamp((_time - h.Arrived) / 2, 0, 1);
            DrawReturningParent(run, WatchingCot(run, family), walk);
        }
        h.Knot = default;
        if (e == null || HasCradleAt(world, e.Value.Child, _region))
        {
            DrawEmberCradle(cot, 1.34f, lit);
            if (world.SwallowSentBy(run.HeroId) is { Stage: SwallowStage.Arrived } reply)
                h.Knot = DrawReplyKnot(cot, 1.34f, reply.Tower);
        }
        if (h.Offer is { } q)
        {
            var food = world.ArmyById(q.Army)!.Food.ToDouble();
            string child = run.PersonName(q.Child);
            g.Left = new Rect2(tent - new Vector2(58, 103), new Vector2(116, 110));
            g.Right = new Rect2(cot - new Vector2(58, 103), new Vector2(116, 110));
            BirdCaption(tent - Vector2.Down * 99, Loc.F("1  행군   {0:0.##}일분", food + 2));
            BirdCaption(cot - Vector2.Down * 99, Loc.F("2  나눔   {0:0.##}일분", food + 1));
            Say(47, Loc.F("쌀값 {0}냥   한 묶음은 병사 {1}명에게. 남은 한 묶음은?", q.Silver, q.Strength));
            var p = HeldParcel(h);
            if (h.Share is bool share)
            {
                Vector2 end = share ? cot : tent;
                Color trail = share ? new("#7af5dc") : new("#ffc972");
                DrawFieldGlow(end - Vector2.Down * 15, 43, new Color(trail, 0.31f));
                for (int i = 0; i < 5; i++)
                    DrawRect(new Rect2(p.Lerp(end, 0.17f + 0.14f * i).Round(), Vector2.One * 2), trail);
            }
            DrawEmberParcel(p, 1.42f, h.Share == true);
            Say(191, h.Share switch
            {
                true when q.WillRide => Loc.F("{0}의 요람에 불을 켜면 {1}에서 {2}도 길을 나선다.",
                    child, run.RegionName(q.From), run.PersonName(q.Parent)),
                true => Loc.F("{0} 곁에 불을 켠다. 지금은 가족이 올 수 없다.", child),
                false => h.Road.Length > 0 ? h.Road : Loc.T("남은 밥도 군량으로 싼다."),
                _ => Loc.F("쌀도깨비가 {0}의 요람과 병사들 사이에서 맴돈다.", child)
            });
            if (h.Share == null || h.Grab)
                Say(215, Loc.T("보따기를 끌거나 좌우로 옮기기    Esc  나가기"));
            else g.Confirm = Say(215, h.Share == true
                ? Loc.T("E  아이들 밥상에 놓기    Esc  나가기")
                : Loc.T("E  두 묶음 다 싣기    Esc  나가기"));
            return;
        }
        if (e is not { } receipt) return;
        if (!placed)
        {
            Vector2 target = shared ? cot : tent;
            DrawEmberParcel(HeldParcel(h).Lerp(target, sent) + Vector2.Up * (42 * sent * (1 - sent)), 1.3f, shared);
        }
        string parent = run.PersonName(receipt.Parent);
        string baby = run.PersonName(receipt.Child);
        string from = run.RegionName(receipt.From);
        Say(47, shared
            ? Loc.F("아이들 밥상에 {0}인분을 남겼다. 병사들은 하루치를 쌌다.", receipt.Strength)
            : Loc.F("{0}명의 이틀 치를 쌌다. 쌀도깨비는 솥으로 돌아갔다.", receipt.Strength));
        if (receipt.Stage == EmberStage.Riding)
        {
            float portion = Mathf.Clamp((world.Tick - receipt.Start) / (float)(receipt.Due - receipt.Start), 0, 1);
            for (int i = 0; i <= 29; ++i)
                DrawRect(new Rect2(mid - 160 + 11 * i, 62, 4, 2), i / 29f <= portion ? new("#7af5dc") : new Color("#586479"));
            DrawRiceSpirit(new Vector2(mid - 160 + Mathf.Round(319 * portion), 63), 1, true);
            int hours = (receipt.Due - world.Tick + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
            Say(191, Loc.F("{0}에서 {1} 출발. {2}에게 닿기까지 약 {3}시간.", from, parent, baby, hours));
            g.Confirm = Say(215, h.Waiting ? Loc.T("4  빨리 감기    E  계속 기다리기    Esc  떠나기")
                : Loc.T("E  도착까지 기다리기    Esc  먼저 떠나기"));
            return;
        }
        if (h.HasBird)
        {
            var letter = world.SwallowSentBy(run.HeroId);
            if (letter == null)
            {
                DrawPaperSwallow(kitchen + new Vector2(59, -33), 0.4f, still);
                Say(191, Loc.F("{0} “{1}, 네가 보낸 불이 내 창에 와 앉았단다.”", parent, baby));
            }
            else Say(191, Loc.F("{0}의 요람을 지키기로 한 사람은 {1}.", baby, run.PersonName(letter.Value.AtCot)));
            h.Fold = BirdCaption(new Vector2(161, 215), letter == null ? Loc.T("↑  종이제비 접기") : Loc.T("↑  제비가 전한 소식"));
            g.Confirm = BirdCaption(new Vector2(323, 215), Loc.T("E  골목으로 돌아가기"));
            return;
        }
        Say(191, receipt.Stage switch
        {
            EmberStage.Together => Loc.F("{0} “{1}, 네가 보낸 불이 내 창에 와 앉았단다.”", parent, baby),
            EmberStage.Lit => Loc.F("{0}의 초롱만 켜졌다. {1}은 길을 나서지 않았다.", baby, parent),
            EmberStage.Missed => Loc.F("초롱이 깜박였다. {0}과 {1}은 서로 만나지 못했다.", parent, baby),
            _ => Loc.F("요람 곁에 {0}의 이름이 수놓여 있다.", baby)
        });
        g.Confirm = Say(215, Loc.T("E  골목으로 돌아가기"));
    }
}
