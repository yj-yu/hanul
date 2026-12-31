using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private Rect2 DetailArea => new(0, _top+57,360,Math.Min(472,Available-222));
    private bool _panMode;

    private void PanDetail(Vector2 delta)
    {
        Vector2 half = DetailArea.Size / (2*_viewScale);
        var room = new Vector2(Mathf.Max(0,WorldCenter.X-half.X),Mathf.Max(0,WorldCenter.Y-half.Y));
        _viewPoint = (_viewPoint - delta/_viewScale).Clamp(WorldCenter-room,WorldCenter+room);
        Reframe();
    }

    private void ExitDetail()
    {
        if (_scene is BattleScene && _book != null) { BookBack(); return; }
        if (_scene is TitleScene { PhoneDetails: true }) { BookBack(); return; }
        if (_panel && _scene is CampaignScene { PhoneHasPanel: true }) { BookBack(); return; }
        BackPage();
    }

    private void MaskOutside(Rect2 rect)
    {
        float y = Mathf.Clamp(rect.Position.Y,0,_height);
        float end = Mathf.Clamp(rect.End.Y,y,_height);
        DrawRect(new(0,0,360,y), Night);
        DrawRect(new(0,end,360,_height-end), Night);
    }

    private void DrawDetail()
    {
        if (Reading) { DrawBook(_book!); return; }
        var r = DetailArea;
        float y = r.End.Y;
        Vector2 world = _stage * Vector2.Zero;
        float start = Mathf.Max(r.Position.Y,world.Y);
        float end = Mathf.Min(r.End.Y,(_stage * new Vector2(640,360)).Y);
        MaskOutside(new(0,start,360,end-start));
        Bar(_scene is BattleScene ? Say("전장 상세","Field detail") : Say("자세히 보기","Inspect"),ExitDetail);
        void Change(float step)
        {
            _viewScale = Mathf.Clamp(_viewScale+step,360f/640f,2.2f);
            PanDetail(Vector2.Zero);
        }
        DrawLine(new(0,y),new(360,y),Edge);
        ButtonAt(new(12,y+9,48,46),"−",()=>Change(-.28f),size:23);
        ButtonAt(new(67,y+9,48,46),"+",()=>Change(.28f),size:23);
        ButtonAt(new(122,y+9,113,46),Say("전체","Fit"),() => { _viewScale = 360f/640; _viewPoint = WorldCenter; _panMode=false; },icon:Glyph.Expand,size:14);
        ButtonAt(new(242,y+9,106,46),_panMode ? Say("화면 이동","Pan") : Say("선택","Select"),()=>_panMode=!_panMode,_panMode,Glyph.Hand,size:14);
        Centre(_panMode ? Say("드래그해 이동하고 ‘화면 이동’을 눌러 선택으로 바꾸세요.","Drag to move. Tap Pan again to select.")
            : Say("버튼을 누르거나 아래 방향키로 항목을 선택하세요.","Tap an item or use the arrows below."),y+79,13,Muted);
        var keys = new[] { Key.Left,Key.Up,Key.Down,Key.Right };
        string[] arrows = ["←","↑","↓","→"];
        float keypad = _bottom-66;
        for (int i=0; i<4; i++)
        {
            Key key = keys[i];
            ButtonAt(new(12+50*i,keypad,46,50),arrows[i],()=>Tap(key),size:20);
        }
        ButtonAt(new(215,keypad,61,50),Say("뒤로","Back"),Dismiss,size:14);
        ButtonAt(new(282,keypad,66,50),Say("확인","OK"),()=>Tap(Key.Enter),true,size:15);
    }

    private void DrawInstructions()
    {
        Bar(Say("터치 조작","Touch controls"),BackPage);
        Tabs(_top+73,[Say("전투","Combat"),Say("지휘","Orders"),Say("여정","Journey")],
            _guideStep, i => _guideStep = i);
        float y = _top + 155;
        float step = Mathf.Clamp((Available - 229)/4,76,111);
        void Hint(Glyph glyph,string title,string detail)
        {
            var p = new Vector2(42,y+20);
            DrawCircle(p,23,Slate,true,-1,true);
            Icon(glyph,p,23,Gilt);
            Type(title,83,y+3,17,Paper,258);
            Paragraph(detail,new(83,y+22,255,step-14),14,Muted,2);
            y += step;
        }
        switch (_guideStep)
        {
            case 0:
                Hint(Glyph.Target,Say("장수 이동","Move"),Say("스틱을 끌어 이동하세요. 설정에서 스틱과 공격 버튼의 위치를 맞바꿀 수 있어요.","Drag the stick to move. Swap sides in Settings."));
                Hint(Glyph.Sword,Say("공격과 돌진","Attack and dash"),Say("이동하면서 공격을 누르세요. 돌진을 쓰면 빠르게 거리를 좁혀요.","Hold attack while moving. Dash closes the gap."));
                Hint(Glyph.Bolt,Say("기술 사용","Skills"),Say("기술에 표시된 시간이 지나면 다시 쓸 수 있어요. 금색 막대는 기력이에요.","Wait for the timer to expire. The gold bar shows stamina."));
                Hint(Glyph.Pause,Say("잠깐 멈추기","Take a break"),Say("위쪽 일시정지 버튼으로 전투를 멈춰요. 다시 누르면 이어집니다.","Tap pause at the top. Tap again to resume."));
                break;
            case 1:
                Hint(Glyph.Flag,Say("지휘하기","Take command"),Say("지휘를 누르면 장수 조작 대신 부대별 명령을 내릴 수 있어요.","Tap Command to give orders to your formations."));
                Hint(Glyph.People,Say("부대 선택","Select a squad"),Say("부대 목록에서 지휘할 부대를 고르세요. 화살표로 다음 부대를 볼 수 있어요.","Pick a squad. The arrows show more squads."));
                Hint(Glyph.Pin,Say("집결과 이동","Rally and move"),Say("이동을 누르고 목적지를 찍으세요. 두 손가락을 벌리면 확대돼요.","Tap Move, then a destination. Spread two fingers to zoom."));
                Hint(Glyph.Person,Say("직접 싸우기","Take the field"),Say("장수 버튼을 누르면 스틱과 공격 버튼이 다시 나타나요.","Tap Hero to bring back the stick and attack buttons."));
                break;
            default:
                Hint(Glyph.Map,Say("대륙 살피기","Read the map"),Say("원하는 지역을 한 번 누르세요. 지도를 끌고 두 손가락으로 확대할 수 있어요.","Tap a region. Drag the map or pinch to zoom."));
                Hint(Glyph.Time,Say("시간 조절","Control time"),Say("지도의 시간 버튼을 눌러 진행하거나 멈춰요. 빠르기도 바꿀 수 있어요.","Use the time controls to pause, resume or change speed."));
                Hint(Glyph.Expand,Say("자세히 보기","Inspect"),Say("작은 글자는 +로 키우고 ‘선택’을 눌러 화면 이동으로 전환하세요.","Enlarge small text with +. Tap Select to switch to Pan."));
                Hint(Glyph.Disk,Say("기록 남기기","Save"),Say("전투를 마친 뒤 지도 메뉴에서 저장하세요. 앱과 웹의 기록은 따로 보관해요.","Save in the map menu after combat. Web and app saves are separate."));
                break;
        }
        ButtonAt(new(16,_bottom-68,328,52),Say("알겠어요","Got it"),BackPage,true,Glyph.Check);
    }
}
