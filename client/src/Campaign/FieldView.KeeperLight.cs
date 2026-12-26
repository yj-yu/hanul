using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawKeeperLane(CampaignRun run, Vector2 step, float s, bool warm, Vector2 desk)
    {
        int mark = _keeperEntry < 0 ? -1 : run.World.SagaChosen(_keeperEntry);
        int host = _keeperOffer?.Host ?? run.World.SagaLog[_keeperEntry].Subject;
        Vector2 foot = step - Vector2.Down * (12 * s);
        DrawKeeperGate(foot, 0.71f * s, _time, mark is 0 or 1 ? 1 : 0, -1, mark);
        if (mark == 2 && run.World.EmberFor(run.HeroId) is { Shared: true } ember)
            DrawEmberLane(run, ember, foot, s);
        if (_visiting && _archiveVisit is { } slip)
        {
            if (_readerAt < 0 && AcceptsWorldInput) _readerAt = _time;
            float t = GameOptions.LowGraphics || UiFx.Still ? 1 : _readerAt < 0 ? 0 : Mathf.Clamp((_time - _readerAt) / 2.35f, 0, 1);
            var start = desk - new Vector2(26, 0) * s;
            var finish = foot + new Vector2(-18, 4) * s;
            var reader = start.Lerp(finish, t) + Vector2.Down * (51 * t * (1 - t) * s);
            DrawGateGuest(run, host, foot + new Vector2(18, 3) * s, 0, false);
            DrawGateGuest(run, slip.Patron, reader, start.DistanceTo(finish) * t, t > 0 && t < 1);
        }
        if (!CanVisitArchive) return;
        _gateHit = new Rect2(foot - new Vector2(35, 46) * s, new Vector2(70, 46) * s);
        if (_guide != null && _hero.DistanceTo(_keeperFeet!.Value) > 52f) return;
        if (warm) _potReturn = BirdCaption(new Vector2(Width / 2, Height - 15), Loc.T("Ctrl+Shift+E  아이들의 빈 그릇으로"));
        string name = run.PersonName(host);
        if (mark >= 0 && mark != 2 && _hero.DistanceTo(_keeperFeet!.Value) > 52)
            return;
        string hint = mark switch
        {
            0 when _keeperLines is { Count: > 0 } && _archiveVisit is { } paid =>
                Loc.F("방을 읽은 {0}과 {1}의 대화", run.PersonName(paid.Patron), name),
            0 => Loc.F("{0}의 대문에 나붙은 증언", name),
            1 => Loc.F("{0}의 대문에 걸린 가문 인장", name),
            2 when run.World.EmberFor(run.HeroId) is not null => Loc.F("{0} 댁 옆문의 보자기", name),
            2 => Loc.F("{0}의 대문에 매인 푸른 끈", name),
            _ => _keeperOffer == null
                ? Loc.F("{0}의 증언 다시 듣기", name)
                : Loc.F("다율이 적어 준 주소   {0} 댁으로", name)
        };
        _archiveInvite = BirdCaption(new Vector2(Width / 2, Height - 38), "Ctrl+E  " + hint);
    }

    private void DrawGateGuest(CampaignRun run, int id, Vector2 feet, float distance, bool walking)
    {
        var who = run.World.CharacterById(id)!;
        var (sheet, src) = FieldPersonArt(run.World, who.Culture, who, distance, walking, false);
        if (sheet == null) return;
        WorldContactShadow.Draw(this, feet, PersonScale);
        DrawTextureRectRegion(sheet, PersonDestination(feet), src, new Color("#ffe7cd"));
    }

    private void DrawKeeperVisit(ArchiveScene g, KeeperScene door, CampaignRun run)
    {
        const int mid = Width / 2;
        Rect2 Say(int y, string line) => BirdCaption(new Vector2(mid, y), line);
        g.Left = g.Right = g.Confirm = default;
        DrawRect(new Rect2(0, FieldHeaderHeight, Width, Height - FieldHeaderHeight), new Color("#081122c6"));
        if (door.Hearth is { } hearth)
        {
            DrawHearthVisit(g, hearth, run);
            return;
        }
        if (door.Offer is not { } q)
        {
            int mark = run.World.SagaChosen(door.Entry);
            DrawKeeperGate(DoorFoot, DoorSize, _time, mark == 2 ? 0 : 1, -1, mark);
            if (door.Line >= 0 && _keeperLines is { } lines && door.Line < lines.Count)
            {
                Say(49, Loc.F("대문 앞에서 나눈 말    {0} / {1}", door.Line + 1, lines.Count));
                Say(192, lines[door.Line]);
                g.Confirm = Say(216, door.Line + 1 < lines.Count ? Loc.T("E  다음 말    Esc  나가기") : Loc.T("E  골목으로 돌아가기"));
                return;
            }
            Say(49, mark switch
            {
                0 => Loc.T("방에는 문을 걸었던 집안의 이름과 밥을 지은 해가 나란히 적혔다."),
                1 => Loc.T("가문 인장 아래에 내 이름이 찍혔다."),
                2 => Loc.T("푸른 끈에 달린 쪽지 한 장. 증언은 서고에 두었습니다."),
                _ => Loc.T("문 안에서 접어 둔 기록을 꺼내는 소리가 난다.")
            });
            Say(192, mark switch
            {
                0 => Loc.T("아이들 이름만큼은 먹으로 가렸다."),
                1 => Loc.T("태어난 날 옆에 이 집으로 들어온 날이 적혀 있다."),
                2 => Loc.T("쪽지 뒷면에 작은 글씨가 보인다. 밥을 청하러 오신 분은 옆문으로."),
                _ => Loc.T("문지기의 증언을 어떻게 남길지 아직 정하지 않았다.")
            });
            g.Confirm = Say(216, _keeperLines is { Count: > 0 } ? Loc.T("E  대문 앞의 대화 듣기    Esc  돌아가기")
                : mark == 2 && SideDoorAvailable(run) ? Loc.T("E  푸른 끈을 따라 옆문으로    Esc  돌아가기")
                : mark < 0 ? Loc.T("E  증언 펼치기    Esc  돌아가기") : Loc.T("E  골목으로 돌아가기"));
            return;
        }
        float opened = door.Opened < 0 ? 0 : UiFx.Still || GameOptions.LowGraphics ? 1 :
            Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - door.Opened) / 0.75f, 0, 1));
        DrawKeeperGate(DoorFoot, DoorSize, _time, opened, _time < door.LitUntil ? door.Lit : -1, -1);
        if (door.Opened >= 0)
        {
            Say(49, Loc.F("{0} “그릇의 무늬를 잊지 않았군요. 들어오시오.”", run.PersonName(q.Host)));
            Say(192, Loc.T("빗장이 풀렸다. 안마당에선 아직도 솥이 끓고 있다."));
            g.Confirm = Say(216, Loc.T("E  문지기의 기록 읽기    Esc  물러서기"));
            return;
        }
        g.Left = new Rect2(DoorFoot - new Vector2(25, 40) * DoorSize, new Vector2(24, 29) * DoorSize);
        g.Right = new Rect2(DoorFoot - new Vector2(-1, 40) * DoorSize, new Vector2(24, 29) * DoorSize);
        Say(49, door.Wrong ? Loc.T("빗장이 도로 걸렸다. 안에서 다시 네 번 두드린다.")
            : door.Sounded < 4 ? Loc.T("안에서 문고리가 네 번 울린다. 어느 쪽인지 기억하자.")
            : q.Kitchen ? Loc.T("아이들의 밥상   들은 순서대로 같은 쪽 고리를 울리자.")
            : Loc.T("보초 교대   들은 순서대로 반대쪽 고리를 울리자."));
        for (int i = 0; i < 4; ++i)
        {
            int x = mid + i * 29 - 44;
            bool answered = door.Count > i;
            bool miss = door.Wrong && door.Count == i + 1;
            Color ink = miss ? new("#ff866a") : answered ? new("#ffce70") : new("#60f3d3");
            DrawRect(new Rect2(x - 12, 181, 25, 20), new Color("#08121d"));
            DrawRect(new Rect2(x - 12, 181, 25, 20), i < door.Sounded ? ink : new Color("#705846"), false);
            if (i >= door.Sounded) continue;
            int sign = (q.Pattern & (8 >> i)) == 0 ? -1 : 1;
            DrawRect(new Rect2(x - 6, 188, 13, 2), new Color("#60f3d3"));
            for (int j = 0; j < 5; ++j)
                DrawRect(new Rect2(x + sign * (7 - j), 188 - j, 1, 2 + 2 * j), new Color("#60f3d3"));
            if (answered)
            {
                int reply = (door.Reply >> (door.Count - i - 1)) & 1;
                DrawRect(new Rect2(x + (reply == 0 ? -9 : 1), 196, 9, 3), ink);
            }
        }
        g.Confirm = Say(216, Loc.T("좌우 방향키 또는 고리 누르기    E  다시 듣기    Esc  나가기"));
    }
}
