using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;

namespace Hanul.Client;

public partial class TouchDeck
{
    private int _heroPage;
    private int _heroStart;
    private PhoneBook.Editor? _editor;
    private LineEdit? _rename;
    private static readonly int[][] Fields = [[2,3,4,14],[7,8,9,10,11],[5,6,12,13]];

    private void DrawHero(HeroSetupScene hero)
    {
        Canvas();
        Bar(Say("인물 선택","Choose a hero"), PhoneBack, () => GoTo(Page.Guide));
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
        Tabs(tabs,[Say("인물","Hero"),Say("능력","Stats"),Say("외모·성격","Traits"),Say("기존 인물","Roster")], page, i =>
        {
            _heroPage = i == 3 ? 0 : i;
            hero.FindHero(i==3);
            _heroStart = hero.CurrentPerson/4*4;
        });
        if (page == 3)
        {
            int count = hero.PeopleCount;
            if (count == 0) Centre(Say("인물을 불러오는 중","Loading heroes"),y+step*2,15,Muted);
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
                Stepper(y+4*step,Say("목록","Page"),$"{_heroStart/4+1} / {(count+3)/4}",d =>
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
                Stepper(y,hero.PhoneCaption(field),hero.PhoneValue(field),d=>hero.ChangeHero(field,d),height:step-5);
                y += step;
            }
            if (page == 1)
            {
                Box(new(159,cy+32,172,25),Shade,LineGold,6);
                Type(hero.PhoneBudget,245,cy+44,14,Gilt,160,true);
            }
        }
        ButtonAt(new(16,bottom,105,54),Say("무작위","Roll"),() =>
        {
            hero.RollHero();
            _heroStart = hero.CurrentPerson/4*4;
        },icon:Glyph.Reroll,size:15);
        ButtonAt(new(131,bottom,213,54),Say("길 떠나기","Set out"),() =>
            Loading(Say("첫 여정을 준비하는 중","Beginning your journey"),() =>
            {
                if (hero.BeginJourney() is { } problem) Message(problem);
            }),true,Glyph.Flag,size:18);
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
            ButtonAt(new(35,head+144,131,53),Say("취소","Cancel"),CloseName);
            ButtonAt(new(178,head+144,147,53),Say("확인","OK"),AcceptName,true);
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
