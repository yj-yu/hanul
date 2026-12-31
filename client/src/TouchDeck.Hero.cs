using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;
using Hanul.Sim.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private int _heroPage;
    private int _heroStart;
    private int[][] _plans = [];
    private int _chosenPlan;
    private static readonly Color[] AbilityInk = [new("ff977d"), new("9fb9fa"), new("8ae5ce"), new("f6c97f"), new("e1a6e5")];
    private PhoneBook.Editor? _editor;
    private LineEdit? _rename;
    private static readonly int[][] Fields = [[2,3,4,14],[7,8,9,10,11],[5,6,12,13]];

    private void DrawHero(HeroSetupScene hero)
    {
        Canvas();
        Bar(hero.Drafting ? Loc.T("장수 만들기") : Loc.T("인물 선택"), PhoneBack, () => GoTo(Page.Guide));
        int page = hero.FindingHero ? 3 : _heroPage;
        float step = Mathf.Clamp((Available - 320)/5, 49, 61);
        float bottom = _bottom-70;
        float y = bottom - 12 - 5*step;
        float tabs = y-61;
        float head = _top+57;
        float h = tabs-head-6;
        var frame = new Rect2(0,head,360,h);
        ImageAt(KeyArt.HeroCreation,frame,.51f,.34f);
        Wash(frame, new("0c112370"), Night, true);
        float faceHeight = Math.Min(170,h-10);
        float cy = frame.GetCenter().Y;
        if (hero.PhoneFace is { } face)
        {
            float w = Math.Min(136,faceHeight*face.GetWidth()/face.GetHeight());
            ImageAt(face, new Rect2(81-w/2,cy-faceHeight/2,w,faceHeight));
        }
        Type(hero.PhoneName,158,cy-32,25,Gilt,190,face:PixelFont.Title);
        Paragraph(hero.PhoneHome,new(158,cy-8,189,47),14,Paper,2);
        if (page != 1 && h >= 158) Paragraph(hero.PhoneDetails,new(158,cy+39,183,42),12,Muted,2);
        string[] tabsText = [Loc.C("phoneHero", "인물"),Loc.C("phoneHero", "능력"),Loc.T("외모와 성격"),Loc.T("기존 인물")];
        Tabs(tabs, hero.Drafting ? tabsText[..3] : tabsText, page, i =>
        {
            _heroPage = i == 3 ? 0 : i;
            hero.FindHero(i==3);
            _heroStart = hero.CurrentPerson/4*4;
        });
        if (page == 3)
        {
            int count = hero.PeopleCount;
            if (count == 0) Centre(Loc.T("인물을 불러오는 중"),y+step*2,15,Muted);
            else
            {
                _heroStart = Math.Clamp(_heroStart,0,(count-1)/4*4);
                for (int i=0; i<4 && _heroStart+i < count; i++)
                {
                    int id = _heroStart+i;
                    bool current = id == hero.CurrentPerson;
                    ButtonAt(new(16,y+i*step,328,step-5),hero.PersonAt(id),()=>hero.PickHero(id),current,
                        current ? Glyph.Check : Glyph.Person);
                }
                Stepper(y+4*step,Loc.T("목록"),$"{_heroStart/4+1} / {(count+3)/4}",d =>
                {
                    int pages = (count+3)/4;
                    _heroStart = 4*((_heroStart/4 + d + pages)%pages);
                },height:step-5);
            }
        }
        else
        {
            if (page == 0)
            {
                void Name(int field,float x)
                {
                    var cell = new Rect2(x,y,161,step-5);
                    Box(cell,Down(cell) ? new("403949") : Slate,LineGold,8);
                    Type(hero.PhoneCaption(field),x+13,cell.GetCenter().Y,13,Muted,50);
                    Type(hero.PhoneValue(field),x+144,cell.GetCenter().Y,16,Gilt,86,right:true);
                    Hit(cell,()=>Rename(hero,field));
                }
                Name(1,16);
                Name(0,183);
                y+=step;
            }
            if (page == 2)
            {
                Paragraph(hero.PhoneDetails,new(20,y,320,step-5),13,Muted,2,true);
                y+=step;
            }
            foreach (int field in Fields[page])
            {
                if (page == 1) DrawAbility(hero, field-7, y, step-5);
                else if (hero.Drafting && field is 2 or 14)
                {
                    Box(new(16,y,328,step-5),Slate,Edge);
                    Type(field == 2 ? Loc.T("문화") : Loc.T("주둔지"),30,y+(step-5)/2,14,Muted,75);
                    Type(hero.PhoneValue(field),328,y+(step-5)/2,15,Paper,209,right:true);
                }
                else Stepper(y,hero.PhoneCaption(field),hero.PhoneValue(field),d=>hero.ChangeHero(field,d),height:step-5);
                y += step;
            }
            if (page == 1)
            {
                Box(new(159,cy+32,172,25),Shade,LineGold,6);
                Type(hero.PhoneBudget,245,cy+44,14,Gilt,160,true);
            }
        }
        string roll = page switch { 1 => Loc.T("추천 배분"), 2 => Loc.T("새 얼굴"), 0 => Loc.T("새 후보"), _ => Loc.T("무작위") };
        ButtonAt(new(16,bottom,105,54),roll,() =>
        {
            if (page == 1)
            {
                _plans = hero.TrainingChoices();
                _chosenPlan = Enumerable.Range(0, _plans.Length).MaxBy(hero.AbilityPoints);
                GoTo(Page.Training);
                return;
            }

            if (page == 2)
            {
                hero.ChangePortrait();
                return;
            }

            if (page == 0)
            {
                _originalHero = hero.CurrentDraft();
                _newHero = hero.PreviewCandidate(_originalHero);
                GoTo(Page.Candidates);
                return;
            }
            hero.RollHero();
            _heroStart = hero.CurrentPerson/4*4;
        },icon:Glyph.Reroll,size:15);
        int remaining = HeroSetup.PointBudget - Enumerable.Range(0,5).Sum(hero.AbilityPoints);
        string start = hero.Drafting ? (remaining > 0 ? Loc.F("{0}점 배분하기", remaining) : Loc.T("임명하고 통치 시작")) : Loc.T("길 떠나기");
        ButtonAt(new(131,bottom,213,54),start,() =>
        {
            if (hero.Drafting && remaining > 0)
            {
                _heroPage = 1;
                Message(Loc.F("능력 점수 {0}점을 더 배분하세요", remaining));
                return;
            }
            Loading(Loc.T("첫 여정을 준비하는 중"),() =>
            {
                if (hero.BeginJourney() is { } problem) Message(problem);
            });
        },true,Glyph.Flag,size:18);
    }

    private void DrawAbility(HeroSetupScene hero, int ability, float y, float height)
    {
        int field = ability + 7;
        int value = hero.AbilityPoints(ability);
        float mid = y + height/2;
        var cell = new Rect2(Margin,y,Across,height);
        Box(cell,Slate,Edge,8);
        Type(hero.PhoneCaption(field),28,mid,14,Paper,72);
        Type(value.ToString(),103,mid,17,AbilityInk[ability],32,right:true);
        var less = Disc(129,mid,22);
        var more = Disc(320,mid,22);
        Box(new(155,mid-3,138,6),Night,Clear,3);
        Box(new(155,mid-3,138f*value/HeroSetup.MaxStart,6),AbilityInk[ability],Clear,3);
        Icon(Glyph.Minus,less.GetCenter(),19,Down(less)?Gilt:Paper);
        Icon(Glyph.Plus,more.GetCenter(),19,Down(more)?Gilt:Paper);
        Hit(less,()=>hero.ChangeHero(field,-1));
        Hit(more,()=>
        {
            if (Enumerable.Range(0,5).Sum(hero.AbilityPoints) >= HeroSetup.PointBudget)
                Message(Loc.T("다른 능력을 먼저 낮추면 점수를 옮길 수 있어요."));
            else hero.ChangeHero(field,1);
        });
        // Tap the bar to assign a larger number of points, still constrained by the real budget.
        for (int k = 0; k < 17; k++)
        {
            int target = Math.Max(HeroSetup.MinStart,(k+1)*5);
            Hit(new(155 + k*138f/17,mid-22,138f/17,44),()=>
            {
                int change = target - hero.AbilityPoints(ability);
                if (change > 0 && Enumerable.Range(0,5).Sum(hero.AbilityPoints) >= HeroSetup.PointBudget)
                    Message(Loc.T("다른 능력을 먼저 낮추면 점수를 옮길 수 있어요."));
                else hero.ChangeHero(field,change);
            });
        }
    }

    private void DrawTraining(HeroSetupScene hero)
    {
        Bar(Loc.T("추천 배분"),BackPage);
        string[] titles = [Loc.T("선봉장"),Loc.T("책사"),Loc.T("총사령관"),Loc.T("행정가"),Loc.T("외교관")];
        string[] descriptions =
        [
            Loc.T("무력을 높여 직접 공격할 때 더 오래 버텨요."),
            Loc.T("지략을 키워 연구와 계책에 힘을 실어요."),
            Loc.T("통솔로 부대를 지휘하고 방어력을 높여요."),
            Loc.T("정무에 집중해 고을을 다스려요."),
            Loc.T("매력을 살려 인재를 설득하고 교섭해요."),
        ];
        Glyph[] icons = [Glyph.Sword,Glyph.Scroll,Glyph.Flag,Glyph.House,Glyph.People];
        float bottom = _bottom - 70;
        float band = Math.Clamp((Available - 333)/5,40,60);
        float list = bottom - 26 - band*5;
        float top = _top + 66;
        if (list - top > 226 && hero.PhoneFace is { } face)
        {
            ImageAt(face,new(22,top+3,70,89));
            Type(hero.PhoneName,106,top+18,18,Paper,230);
            Type(titles[_chosenPlan],106,top+50,24,AbilityInk[_chosenPlan],226,face:PixelFont.Title);
            top += 102;
        }
        else
        {
            Type(titles[_chosenPlan],Margin,top+14,21,AbilityInk[_chosenPlan],230,face:PixelFont.Title);
            top += 34;
        }
        Paragraph(descriptions[_chosenPlan],new(Margin,top,Across,43),14,Paper,2);
        float tabs = list - 75;
        for (int i=0;i<5;i++)
        {
            int index = i;
            var button = new Rect2(15+67*i,tabs,62,63);
            Color accent = AbilityInk[i];
            bool selected = _chosenPlan == i;
            Box(button,selected?new Color("313949"):Slate,selected?accent:Edge,8);
            Icon(icons[i],button.GetCenter()-new Vector2(0,11),21,selected?accent:Muted);
            Type(titles[i],button.GetCenter().X,tabs+47,13,selected?accent:Paper,58,true);
            Hit(button,()=>_chosenPlan=index);
        }
        for (int i=0;i<5;i++)
        {
            int old = hero.AbilityPoints(i);
            int points = _plans[_chosenPlan][i];
            float y = list + band*(i+.5f);
            Type(hero.PhoneCaption(i+7),18,y,14,Paper,66);
            Type(old.ToString(),109,y,14,Muted,35,right:true);
            Box(new(121,y-5,162,10),Slate,Clear,3);
            Box(new(121,y-5,162f*points/HeroSetup.MaxStart,10),AbilityInk[i],Clear,3);
            float mark = 121 + 162f*old/HeroSetup.MaxStart;
            DrawLine(new(mark,y-8),new(mark,y+8),Paper,2);
            Type(points.ToString(),337,y,18,AbilityInk[i],50,right:true);
        }
        ButtonAt(new(16,bottom,104,54),Loc.T("다시 뽑기"),()=>_plans=hero.TrainingChoices(),icon:Glyph.Reroll,size:14);
        ButtonAt(new(129,bottom,215,54),Loc.T("능력치만 적용"),()=>
        {
            hero.SelectTraining(_plans[_chosenPlan]);
            BackPage();
        },true,Glyph.Check);
    }

    private void DrawEditor()
    {
        float head = _top+57;
        if (_rename != null && _editor != null)
        {
            DrawRect(new(0,0,360,_height),Shade);
            _targets.Clear();
            Box(new(15,head,330,225),Night,LineGold,12);
            Centre(_editor.Caption,head+34,20,Gilt);
            ButtonAt(new(35,head+144,131,53),Loc.T("취소"),CloseName);
            ButtonAt(new(178,head+144,147,53),Loc.T("확인"),AcceptName,true);
        }
    }

    private void Rename(HeroSetupScene hero, int field) =>
        EditText(new PhoneBook.Editor(field,hero.PhoneCaption(field),hero.PhoneValue(field),text =>
        {
            if (IsInstanceValid(hero) && hero == _scene) hero.RenameHero(field,text);
        }));

    private void EditText(PhoneBook.Editor field)
    {
        CloseName();
        _editor = field;
        if (PhoneStream)
        {
            GD.Print("Phone edit ",field.Field);
            return;
        }
        var edit = new LineEdit
        {
            Text = field.Initial, MaxLength = field.Field < 2 ? 16 : 48, Size = new(290,54), Position = new(35,_top+122),
            VirtualKeyboardEnabled = true, ClearButtonEnabled = true, Alignment = HorizontalAlignment.Center,
        };
        edit.AddThemeFontOverride("font",PixelFont.Bold);
        edit.AddThemeFontSizeOverride("font_size",20);
        _rename = edit;
        AddChild(edit);
        edit.TextSubmitted += _ => AcceptName();
        edit.GrabFocus();
        edit.Edit();
        edit.SelectAll();
    }

    private void AcceptName() => AcceptText(_rename?.Text ?? "");

    private void AcceptText(string value)
    {
        var edit = _editor;
        CloseName();
        if (edit == null || !IsInstanceValid(_scene) || _scene != GetTree().CurrentScene) return;
        edit.Submit(value.Trim());
        _readAgain = 0;
        _scroll = 0;
        _paintAfter = 0;
        QueueRedraw();
    }

    private void CloseName()
    {
        if (_rename != null) { _rename.QueueFree(); _rename = null; }
        _editor = null;
        QueueRedraw();
    }
}
