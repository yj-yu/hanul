using Godot;
using Hanul.Client.Ui;
using Hanul.Client.Story;
using Entry = Hanul.Client.TitleScene.Entry;

namespace Hanul.Client;

public partial class TouchDeck
{
    private void DrawPhoneTitle(TitleScene title)
    {
        Canvas();
        FirstPlate();
        if (title.PhoneSetup is { } settings)
        {
            DrawSetup(settings);
            return;
        }

        float dock = _bottom - 65;
        float modes = Mathf.Clamp(Available * .154f, 83, 117);
        float rowY = dock - modes - 15;
        float startY = rowY - 72;
        ImageAt(DawnArt, new(0, 0, 360, startY + 82), .5f, .27f);
        Wash(new(0, 0, 360, _top + 124), new("100e2e5e"), Clear);
        Wash(new(0, startY - 68, 360, 150), Clear, Night);
        Logo(_top + Mathf.Clamp(Available * .125f, 56, 105));
        Medal(330, _top + 31, Glyph.Gear, () => GoTo(Page.Settings), true, true);

        if (title.PhoneSave?.Header is { } header)
        {
            var c = new Rect2(16, startY, 232, 60);
            Box(c, Down(c) ? new("d99e5a") : new("ffd68c"), new("ffeac4"));
            Box(c.Grow(-3), Clear, new("95532175"), 8);
            Icon(Glyph.Play, new(44,startY+30),21,Umber);
            Type(Loc.T("이어하기"), 67, startY+20, 19, Umber, 164);
            Type(header.Subtitle, 67, startY+42, 13, new("5c341c"), 164);
            Hit(c, () => LoadSlot(title.PhoneSave.Key));
            ButtonAt(new(256, startY, 88, 60), Loc.C("phone", "새 여정"), () => OpenGame(title, Entry.NewCampaign));
        }
        else
        {
            ButtonAt(new(16, startY, 328, 60), Loc.T("새 여정 시작"),
                () => OpenGame(title, Entry.NewCampaign), true, Glyph.Map, size: 20);
        }

        void Mode(float x, string art, string label, string subtitle, Entry entry, Glyph icon, float focus)
        {
            var r = new Rect2(x, rowY, 158, modes);
            Box(r, Night, LineGold, 8);
            ImageAt(art, r.Grow(-2), focus, .5f);
            Wash(r.Grow(-2), new("0d122421"), new("07091aef"));
            Wash(new(x+2,r.End.Y-54,154,52), Clear, new("07091af0"));
            if (Down(r)) DrawRect(r.Grow(-2), new("faa15063"));
            Icon(icon, new(x+24,rowY+22), 22, Gilt);
            Type(label,x+13,r.End.Y-36,18,Paper,128,face:PixelFont.Title,shadow:true);
            Type(subtitle,x+13,r.End.Y-15,12,new("f8d8ac"),130);
            Icon(Glyph.Next,new(x+137,r.End.Y-33),16,Gilt);
            Hit(r, () => OpenGame(title,entry));
        }
        Mode(16, ArmiesArt, Loc.T("빠른 전투"), Loc.T("직접 전장 선택"),
            Entry.Skirmish, Glyph.Cross, .07f);
        Mode(186, ClansArt, Loc.C("phone", "대군 전투"), Loc.T("두 군단의 격돌"),
            Entry.GreatBattle, Glyph.Flag, .82f);
        Dock(dock, (Glyph.Scroll, Loc.C("phone", "이야기"), () => GoTo(Page.Library)),
            (Glyph.Folder, Loc.T("불러오기"), () => GoTo(Page.Load)),
            (Glyph.Book, Loc.C("phone", "세계관"), () => LibraryEntry(title, Entry.World)),
            (Glyph.Hand, Loc.T("조작법"), () => GoTo(Page.Guide)));

        if (title.PhoneNotice)
        {
            DrawRect(new(0,0,360,_height), Shade);
            _targets.Clear();
            float y = _top + (Available-190)/2;
            Box(new(20,y,320,190), Night, LineGold, 14);
            Centre(Loc.T("지난 게임이 중단됐어요"), y+38, 19, Gilt);
            Centre(title.PhoneSave != null ? Loc.T("저장된 여정에서 이어갈 수 있어요.")
                : Loc.T("아직 저장된 여정이 없어요."),y+75,15,Paper,282);
            ButtonAt(new(38,y+115,284,52),Loc.T("확인"), () => { Tap(Key.Enter); _paintAfter = 0; }, true);
        }
    }

    private void OpenGame(TitleScene title, Entry entry)
    {
        if (entry == Entry.GreatBattle || entry == Entry.Maenaru)
            Loading(Loc.T("전장으로 가는 중"), () => title.ChoosePhone(entry));
        else title.ChoosePhone(entry);
    }

    private void LibraryEntry(TitleScene title, Entry entry)
    {
        title.ChoosePhone(entry);
        if (title.PhoneDetails) GoTo(Page.Details);
    }

    private void DrawSetup(NewGamePanel setup)
    {
        bool battle = setup.PhoneMode == GameStart.Kind.Skirmish;
        bool hero = setup.PhoneMode == GameStart.Kind.Hero;
        string caption = battle ? Loc.T("전투 준비") : Loc.T("새 여정");
        Bar(caption, PhoneBack, () => GoTo(Page.Guide));
        float start = _bottom - 73;
        int rows = setup.PhoneRows - 1;
        float step = Mathf.Clamp((Available - (battle ? 270 : 368)) / rows, 50, 63);
        float y = start - 12 - rows * step;
        float bannerBottom = battle ? y - 15 : y - 108;
        var banner = new Rect2(0,_top + 57,360,bannerBottom - _top - 57);
        if (battle)
        {
            ImageAt(ArmiesArt, banner, .5f, .45f);
            Wash(banner, new("100f247b"), new("0d1120f2"));
            float h = Math.Min(92, banner.Size.Y - 42);
            if (h > 34)
            {
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? 80 : 280;
                    float cy = banner.GetCenter().Y - 12;
                    Color c = i == 0 ? Teal : Red;
                    var face = PortraitArt.HeroBust(setup.PhoneArmy(i==1), i==1);
                    if (face != null)
                    {
                        var rect = new Rect2(x - h*.4f,cy-h/2,h*.8f,h);
                        Box(rect.Grow(2), Shade, c, 7);
                        ImageAt(face, rect);
                    }
                    else Icon(Glyph.Flag,new(x,cy),Math.Min(38,h),c);
                    Type(setup.PhoneValue(i+1), x, cy+h/2+17,15,Paper,140,true,shadow:true);
                }
                Icon(Glyph.Cross, new(Middle,banner.GetCenter().Y-8), 36, Gilt);
            }
        }
        else
        {
            ImageAt(hero ? KeyArt.HeroCreation : KeyArt.Title, banner, .59f, .5f);
            Wash(banner, Clear, Night);
            Type(hero ? Loc.T("한 사람의 일생") : Loc.T("한 나라의 운명"),
                Margin, bannerBottom-24,24,Paper,Across,face:PixelFont.Title,shadow:true);
            Tabs(bannerBottom+6,[Loc.T("장수로 살기"),Loc.T("군주로 통치")],hero ? 0 : 1,
                i => setup.PhoneSetMode(i == 0 ? GameStart.Kind.Hero : GameStart.Kind.Court));
            Type(hero ? Loc.T("인물을 만들고 대륙을 누비세요.")
                : Loc.T("나라를 선택하고 내정과 전쟁을 이끄세요."),
                18, bannerBottom+80,14,Muted,324);
        }
        for (int i=1; i<setup.PhoneRows; i++)
        {
            int index = i;
            Stepper(y, setup.PhoneRowTitle(i), setup.PhoneRowValue(i),
                setup.PhoneCanChange(i) ? d => setup.PhoneChange(index,d) : null, height: step-5);
            y += step;
        }
        if (!battle)
        {
            var customize = new Rect2(222,_top + 68, 124,44);
            ButtonAt(customize,Loc.T("이야기 설정"),
                () => { setup.OpenWorld(); GoTo(Page.Details); }, icon:Glyph.Book,size:14);
        }
        if (setup.PhoneDraftAvailable)
        {
            ButtonAt(new(16, start, 149, 56), Loc.T("장수 만들기"),
                () => Loading(Loc.T("여정을 준비하는 중"), setup.StartWithOfficer), icon: Glyph.Person);
            ButtonAt(new(173, start, 171, 56), Loc.T("통치 시작"),
                () => Loading(Loc.T("여정을 준비하는 중"), setup.Start), true, Glyph.Crown, size: 18);
            return;
        }
        ButtonAt(new(16, start, 328, 56), battle ? Loc.T("전투 시작")
                : hero ? Loc.T("인물 선택") : Loc.T("통치 시작"),
            () => Loading(battle ? Loc.C("phone", "전장으로 가는 중") : Loc.T("여정을 준비하는 중"),
                setup.Start),true,battle ? Glyph.Sword : Glyph.Next,size:19);
    }
}
