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
        Bar(_scene is BattleScene ? Loc.C("phone", "전장 상세") : Loc.T("자세히 보기"),ExitDetail);
        void Change(float step)
        {
            _viewScale = Mathf.Clamp(_viewScale+step,360f/640f,2.2f);
            PanDetail(Vector2.Zero);
        }
        DrawLine(new(0,y),new(360,y),Edge);
        ButtonAt(new(12,y+9,48,46),"−",()=>Change(-.28f),size:23);
        ButtonAt(new(67,y+9,48,46),"+",()=>Change(.28f),size:23);
        ButtonAt(new(122,y+9,113,46),Loc.C("phone", "전체"),() => { _viewScale = 360f/640; _viewPoint = WorldCenter; _panMode=false; },icon:Glyph.Expand,size:14);
        ButtonAt(new(242,y+9,106,46),_panMode ? Loc.T("화면 이동") : Loc.T("선택"),()=>_panMode=!_panMode,_panMode,Glyph.Hand,size:14);
        Centre(_panMode ? Loc.T("드래그해 이동하고 ‘화면 이동’을 눌러 선택으로 바꾸세요.")
            : Loc.T("버튼을 누르거나 아래 방향키로 항목을 선택하세요."),y+79,13,Muted);
        var keys = new[] { Key.Left,Key.Up,Key.Down,Key.Right };
        string[] arrows = ["←","↑","↓","→"];
        float keypad = _bottom-66;
        for (int i=0; i<4; i++)
        {
            Key key = keys[i];
            ButtonAt(new(12+50*i,keypad,46,50),arrows[i],()=>Tap(key),size:20);
        }
        ButtonAt(new(215,keypad,61,50),Loc.T("뒤로"),Dismiss,size:14);
        ButtonAt(new(282,keypad,66,50),Loc.T("확인"),()=>Tap(Key.Enter),true,size:15);
    }

    private void DrawInstructions()
    {
        Bar(Loc.T("터치 조작"),BackPage);
        Tabs(_top+73,[Loc.C("phone", "전투"),Loc.T("지휘"),Loc.T("여정")],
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
                Hint(Glyph.Target,Loc.T("장수 이동"),Loc.T("스틱을 끌어 이동하세요. 설정에서 스틱과 공격 버튼의 위치를 맞바꿀 수 있어요."));
                Hint(Glyph.Sword,Loc.T("공격과 돌진"),Loc.T("이동하면서 공격을 누르세요. 돌진을 쓰면 빠르게 거리를 좁혀요."));
                Hint(Glyph.Bolt,Loc.T("기술 사용"),Loc.T("기술에 표시된 시간이 지나면 다시 쓸 수 있어요. 금색 막대는 기력이에요."));
                Hint(Glyph.Pause,Loc.T("잠깐 멈추기"),Loc.T("위쪽 일시정지 버튼으로 전투를 멈춰요. 다시 누르면 이어집니다."));
                break;
            case 1:
                Hint(Glyph.Flag,Loc.T("지휘하기"),Loc.T("지휘를 누르면 장수 조작 대신 부대별 명령을 내릴 수 있어요."));
                Hint(Glyph.People,Loc.C("phone", "부대 선택"),Loc.T("부대 목록에서 지휘할 부대를 고르세요. 화살표로 다음 부대를 볼 수 있어요."));
                Hint(Glyph.Pin,Loc.T("집결과 이동"),Loc.T("이동을 누르고 목적지를 찍으세요. 두 손가락을 벌리면 확대돼요."));
                Hint(Glyph.Person,Loc.T("직접 싸우기"),Loc.T("장수 버튼을 누르면 스틱과 공격 버튼이 다시 나타나요."));
                break;
            default:
                Hint(Glyph.Map,Loc.T("대륙 살피기"),Loc.T("군주로 통치할 때 작은 지도를 눌러 먼 고을을 찾으세요. 두 손가락으로 확대해요."));
                Hint(Glyph.Time,Loc.T("시간 조절"),Loc.T("지도의 시간 버튼을 눌러 진행하거나 멈춰요. 빠르기도 바꿀 수 있어요."));
                Hint(Glyph.Pin,Loc.T("행군 계획"),Loc.T("부대에서 고을을 눌러 군량과 적군을 확인하세요. 명령 대기는 시간을 멈춰 둬요."));
                Hint(Glyph.Disk,Loc.T("기록 남기기"),Loc.T("전투를 마친 뒤 지도 메뉴에서 저장하세요. 앱과 웹의 기록은 따로 보관해요."));
                break;
        }
        ButtonAt(new(16,_bottom-68,328,52),Loc.T("알겠어요"),BackPage,true,Glyph.Check);
    }
}
