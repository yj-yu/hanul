using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private void PaintTaleTable(Node2D canvas, LanternWalk walk)
    {
        if (walk is not { Stage: WalkStage.Home, Table: { } table }) return;
        PaintSupperBowl(canvas, table.Anchor, WatchFacesLeft(walk.Bearer), 1f, true);
        if (table.Story is { } story && (story.Told || story.Site >= 0))
            PaintTaleMirage(canvas, ToView(table.Anchor), story.Told, walk.Report.GuardReturn!.Value.AtWater, table.Age);
    }

    private bool PaintTableTalk(Node2D canvas, LanternWalk walk)
    {
        if (walk.Table is not { Stage: TableStage.Seated or TableStage.Story } table || _run is not { } run) return false;
        Vector2 focus = ToView(table.Anchor);
        if (!new Rect2(0, 0, Width, Height).HasPoint(focus)) return false;
        string speaker = Loc.T("주막의 이야기꾼");
        string line = Loc.T("안개 너머로 돌계단이 보였지.\n자네도 들려줄 얘기가 있나?");
        bool present = table.Guest is { Path.Count: 0 } guest && guest.Position.DistanceTo(table.Anchor) < 44;
        float lift = SpriteSize + 5;
        if (table.Story is { } story)
        {
            string guard = Loc.Of(run.Content.GetUnit(walk.Report.GuardReturn!.Value.Unit).Names);
            if (story.Told && table.Age < 2.15f)
            {
                speaker = Loc.T("주막 손님");
                line = story.Success ? Loc.T("그럼 장수가 직접 돌아갔다고요?") : Loc.T("에이, 어느 장수가 병사를 데리러 돌아가?");
            }
            else if (present && table.Age >= 5.1f)
            {
                speaker = run.PersonName(table.Guest!.Id);
                line = story.Told ? Loc.T("예전에 간병하던 밤이 생각나네.\n한 그릇 더 놓아 주게.") :
                    Loc.T("밤새 간병할 때도 들었던 얘기야.\n식기 전에 들게.");
            }
            else if (story.Told)
            {
                speaker = guard;
                line = story.Success ? Loc.T("맨 뒤에 선 게 접니다.\n제 이름까지 불러 주셨죠.") :
                    Loc.T("저는 믿습니다.\n제가 거기 있었으니까요.");
            }
            else if (story.Place is { } place)
                line = Loc.F("{0}\n달빛이 닿으면 돌계단이 드러난다네.", place);
            else
                line = Loc.T("이미 아는 길이었군.\n그래도 한 잔 고맙네.");
        }
        else if (present)
        {
            speaker = run.PersonName(table.Guest!.Id);
            line = Loc.T("부상병들 곁을 지키던 그 밤에도\n이렇게 김이 올랐지.");
        }
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        if (table.Story is not null)
        {
            // Let the tale rise above the table. Put the reply beneath the actors so
            // neither a long translated name nor the clock can cover the miniature.
            float size = _font.GetHeight(_fontSize);
            float width = Mathf.Min(Width - 20, Mathf.Max(95, _font.GetStringSize(line.Replace('\n', ' '),
                fontSize: _fontSize).X + 12));
            Vector2 start = new((Width - width) * 0.5f, Height - 2 * size - 27);
            Rect2 box = new(start.Round(), new Vector2(width, size * 2 + 9));
            canvas.DrawRect(box, UiTheme.JourneyInk);
            canvas.DrawRect(box, UiTheme.JourneyBrass, filled: false);
            Vector2 text = box.Position + new Vector2(5, 3 + _font.GetAscent(_fontSize));
            canvas.DrawString(_font, text, speaker, HorizontalAlignment.Center, width - 10, _fontSize, UiPalette.GoldHi);
            canvas.DrawString(_font, text + Vector2.Down * (size + 2), line.Replace('\n', ' '),
                HorizontalAlignment.Center, width - 10, _fontSize, UiTheme.JourneySecondary);
            return true;
        }
        Rect2? bounds = DrawBubble(canvas, focus - Vector2.Down * lift * _zoom, line, speaker, 181f, 1f,
            CaptionClock?.CaptionBoundsIn(this) ?? default);
        if (SpatialActive) PaintSpatialSigns(canvas, _spatial!.VisibleGround(36f), bounds);
        return true;
    }
}
