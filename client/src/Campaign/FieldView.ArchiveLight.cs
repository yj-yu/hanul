using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private void DrawArchive(Vector2 offset)
    {
        _gateHit = _potReturn = _archiveInvite = default;
        if (_run is not { } run || InteractionOpen || _postcardFrame || _way >= 0 ||
            _archiveStand is not { } stand || (_archive == null && !ArchiveAvailable)) return;
        if (_archive is { Door: { } door } active && AtArchive)
        {
            DrawKeeperVisit(active, door, run);
            return;
        }
        float s = GrainScale;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        Vector2 desk = FieldPoint(stand, offset) + new Vector2(-5, -24) * s;
        Vector2 hearth = desk + new Vector2(54, 16) * s;
        Vector2 troop = desk + new Vector2(-55, 24) * s;
        var receipt = _archive?.Receipt ?? _archiveVisit;
        var quote = _archive?.Offer ?? _archiveOffer;
        int patron = receipt?.Patron ?? quote!.Value.Patron;
        Rect2 Say(float x, int y, string words) => BirdCaption(new Vector2(x, y), words);
        const int mid = Width / 2;
        if ((!_visiting || _archive is { Door: null }) && run.World.CharacterById(patron) is { IsAlive: true, HeldBy: < 0, TravelTo: < 0 } person &&
            run.World.LocationOf(person) == _region && !run.World.IsJailed(person) &&
            !run.World.IsAsleep(person) && !run.World.IsBusy(person))
        {
            Vector2 feet = desk + new Vector2(-26, 0) * s;
            var (sheet, src) = FieldPersonArt(run.World, person.Culture, person, 0, false, false);
            if (sheet != null)
            {
                WorldContactShadow.Draw(this, feet, PersonScale);
                DrawTextureRectRegion(sheet, PersonDestination(feet), src, new Color("#e0fff0"));
            }
        }
        DrawArchiveStand(desk, s, _time, receipt == null || receipt.Value.DueDay > run.World.Day);
        bool warm = WarmArchive(receipt);
        if (warm || receipt == null)
            DrawGrainHearth(hearth, _time, warm, s);
        if (warm) DrawEchoBowl(hearth + new Vector2(-6, 6) * s, 0.65f * s, _time, false);
        if (_keeperFeet is { } step && (_archive == null || _archive.Door != null))
        {
            DrawKeeperLane(run, FieldPoint(step, offset), s, warm, desk);
            return;
        }
        if (_archive is not { } g)
        {
            if (!CanVisitArchive)
            {
                if (receipt is { } past && run.World.Day >= past.DueDay && _hero.DistanceTo(stand) < 23)
                    Say(mid, 54, past.Kitchen
                        ? Loc.F("{0}의 장부에 남은 {1}인분   아이들의 밥상", run.PersonName(patron), past.Strength)
                        : Loc.F("{0}의 장부에 남은 {1}인분   서고를 기다린 병사들", run.PersonName(patron), past.Strength));
                return;
            }
            if (quote is { } ask)
                _archiveInvite = Say(mid, Height - 38, "Ctrl+E  " + Loc.F("{0}의 집안에서 보낸 반쪽 배급표   {1} 만나기",
                    run.PersonName(ask.Child), run.PersonName(patron)));
            else if (receipt is { } open && run.World.Day >= open.DueDay && ArchivePage() >= 0)
                _archiveInvite = Say(mid, Height - 38, "Ctrl+E  " + Loc.T("서고에서 기다리는 다율에게 가기"));
            else if (warm)
                _archiveInvite = Say(mid, Height - 38, "Ctrl+E  " + Loc.T("아이들이 남겨 둔 빈 그릇 살피기"));
            else if (receipt is { } note && run.World.Day < note.DueDay)
                _archiveInvite = Say(mid, Height - 38, "Ctrl+E  " + Loc.T("서고 앞의 배급 장부로 돌아가기"));
            return;
        }
        g.Left = g.Right = g.Confirm = default;
        if (!AtArchive) return;
        if (receipt is { } slip)
        {
            float age = _time - g.SettledAt;
            if (age < 3 && !still)
            {
                float t = Mathf.SmoothStep(0, 1, Mathf.Min(age, 1));
                Vector2 to = slip.Kitchen ? hearth : troop;
                DrawTeaBird(desk.Lerp(to, t) - Vector2.Down * (16 + 52 * t * (1 - t)) * s,
                    (to - desk).Normalized(), s, t == 1 ? 0 : Mathf.Sin(age * 21) > 0 ? 1 : 2);
            }
            if (!slip.Kitchen && run.World.Day < slip.DueDay)
            {
                DrawArchiveSoldier(g, troop);
                DrawGrainScale(troop + new Vector2(-29, 1) * s, troop + new Vector2(-11, 2) * s, age, 1, true, s);
            }
            if (run.World.Day >= slip.DueDay && ArchivePage() >= 0)
            {
                Say(mid, Height - 38, Loc.T("서고의 종이 울렸다. 다율이 두 장을 꺼내 놓았다."));
                g.Confirm = Say(mid, Height - 15, Loc.T("E  지워진 족보 펼치기    Esc  돌아가기"));
                return;
            }
            if (warm && g.Listening && !ArchiveWaiting(g))
            {
                DrawRect(new Rect2(0, FieldHeaderHeight, Width, Height - FieldHeaderHeight), new Color("#0d1628c0"));
                DrawEchoBowl(ArchiveCentre + new Vector2(28, 0), 2.25f, _time - g.ListenedAt, true);
                Say(mid, 51, Loc.T("아이 “문지기 댁에선 맨날 한 그릇 더 떠요. 누가 오는 걸까요?”"));
                Say(mid, Height - 38, Loc.T("빈 그릇 안에서 아기 울음이 났다. 안쪽 빗장이 철컥 잠겼다."));
                if (run.CanWaitForArchive(g.Route.Army, _region, slip.DueDay))
                    g.Confirm = Say(mid, Height - 15, Loc.T("E  서고가 열리는 자정까지 쉬기    Esc  돌아가기"));
                else Say(mid, Height - 15, Loc.T("Esc  그릇을 다시 엎어 두기"));
                return;
            }
            if (warm && !ArchiveWaiting(g))
            {
                Say(mid, 54, Loc.F("아이들 솥에 {0}인분을 부었다. 아이 하나가 빈 그릇을 내민다.", slip.Strength));
                if (run.World.Day < slip.DueDay) Say(mid, Height - 38, run.ArchiveStores(g.Route.Army, slip.DueDay));
                g.Confirm = Say(mid, Height - 15, Loc.T("E  빈 그릇에 귀 대기    Esc  떠나기"));
                return;
            }
            if (run.World.Day < slip.DueDay)
            {
                if (!ArchiveWaiting(g))
                    Say(mid, 54, Loc.F("{0}의 필체  “한쪽만 보면 또 굶는 이가 생기니.”", run.PersonName(patron)));
                Say(mid, Height - 38, run.ArchiveStores(g.Route.Army, slip.DueDay));
                if (ArchiveWaiting(g))
                    g.Confirm = Say(mid, Height - 15, Loc.T("서고의 종을 기다린다    4  빠르게    Esc  중단"));
                else if (run.CanWaitForArchive(g.Route.Army, _region, slip.DueDay))
                    g.Confirm = Say(mid, Height - 15, Loc.T("E  서고가 열리는 자정까지 쉬기    Esc  돌아가기"));
                else Say(mid, Height - 15, Loc.T("남은 군량으로는 마지막 밤을 못 넘긴다    Esc  떠나기"));
            }
            else Say(mid, Height - 38, Loc.T("서고의 종이 울렸다    Esc  돌아가기"));
            return;
        }

        var ticket = g.Offer!.Value;
        if (!g.Paired)
        {
            DrawRect(new Rect2(0, FieldHeaderHeight, Width, Height - FieldHeaderHeight), new Color("#0d1628a0"));
            DrawArchiveLeaf(ArchiveCentre, 1.75f, _time, false, true);
            DrawArchiveLeaf(ArchiveCentre + g.Slip, 1.75f, _time, true, true);
            Say(mid, 51, Loc.F("{0} “도깨비등에 비춰 보시오. 이쪽엔 그릇이 반밖에 없소.”", run.PersonName(patron)));
            Say(mid, Height - 38, Loc.T("두 종이의 붉은 도장을 포개기"));
            Say(mid, Height - 15, Loc.T("방향키 또는 끌기    Esc  내려놓기"));
            return;
        }

        float progress = still ? (g.Kitchen != null || _time - g.PairedAt >= 0.92f ? 1 : 0) : Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - g.PairedAt - 0.72f) / 0.54f, 0, 1));
        if (progress < 1)
            DrawRect(new Rect2(0, FieldHeaderHeight, Width, Height - FieldHeaderHeight), new Color(0.05f, 0.09f, 0.16f, 0.63f * (1 - progress)));
        Vector2 end = g.Kitchen switch
        {
            false => troop, true => hearth, _ => desk
        };
        end -= Vector2.Down * (g.Kitchen == null ? 21 : 25) * s;
        Vector2 joined = ArchiveCentre.Lerp(end, progress);
        float size = Mathf.Lerp(1.75f, 0.46f * s, progress);
        DrawArchiveLeaf(joined, size, _time, false, true);
        DrawArchiveLeaf(joined, size, _time, true, true);
        if (progress < 0.99f) return;
        Say(mid, 54, run.ArchiveStores(ticket.Army, ticket.DueDay));
        DrawArchiveSoldier(g, troop);
        g.Left = Say(mid - 85, Height - 38, Loc.F("1  병사 {0}명의 하루치", ticket.Strength));
        g.Right = Say(mid + 85, Height - 38, Loc.T("2  아이들 밥솥에 붓기"));
        if (g.Kitchen == null)
            Say(mid, Height - 15, Loc.F("{0}의 사비 {1}냥   쌀 한 섬을 어디로 보낼까?", run.PersonName(patron), ticket.Silver));
        else
            g.Confirm = Say(mid, Height - 15, g.Kitchen.Value
                ? Loc.T("E  아이들 몫으로 남기기   부대 식량은 그대로    Esc  보류")
                : Loc.T("E  병사들에게 쌀 한 섬 건네기    Esc  보류"));
    }

    private void DrawArchiveSoldier(ArchiveScene g, Vector2 troop)
    {
        if (_sprites != null && _run!.World.ArmyById(g.Route.Army) is { Strength: > 0 } army)
        {
            var unit = army.Squads.First(squad => squad.Count > 0).Unit;
            var sheet = _sprites.ForDirectionalUnit(unit, false) ?? _sprites.ForUnit(unit);
            if (sheet != null)
            {
                WorldContactShadow.Draw(this, troop, PersonScale);
                DrawTextureRectRegion(sheet, PersonDestination(troop), _sprites.FrameRect(0, sheet, army.Id), Colors.White);
            }
        }
    }
}
