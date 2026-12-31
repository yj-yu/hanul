using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;
using Entry = Hanul.Client.TitleScene.Entry;

namespace Hanul.Client;

public partial class TouchDeck
{
    private void DrawPage()
    {
        if (_page == Page.Details) { DrawDetail(); return; }
        Canvas();
        switch (_page)
        {
            case Page.Settings: DrawSettings(); break;
            case Page.Library: DrawLibrary(); break;
            case Page.Load: case Page.Save: DrawRecords(); break;
            case Page.Guide: DrawInstructions(); break;
            case Page.Pause: DrawPause(); break;
            case Page.Leave: DrawLeave(); break;
            case Page.Journal: DrawCommands(); break;
            case Page.Forces when _scene is CampaignScene map: DrawForces(map); break;
            case Page.Chart when _scene is CampaignScene map: DrawChart(map); break;
            case Page.MarchPlan when _scene is CampaignScene map: DrawMarchPlan(map); break;
            case Page.Training when _scene is HeroSetupScene hero: DrawTraining(hero); break;
            case Page.Candidates when _scene is HeroSetupScene hero: DrawCandidates(hero); break;
        }
    }

    private void LoadSlot(string key)
    {
        if (PhoneMenu?.LoadFrom is not { } load) return;
        Loading(Loc.T("기록을 펼치는 중"), () =>
        {
            if (load(key) is { } problem) Message(problem);
            else { Unpause(); GetTree().Paused = false; }
        });
    }

    private void SaveSlot(string key)
    {
        if (PhoneMenu?.SaveTo is not { } save) return;
        if (save(key) is { } problem) { Message(problem); return; }
        ResumePlay();
        Message(SaveSlots.LabelOf(key) + Loc.T("에 저장했어요."));
    }

    private void PickRecord(SaveSlotInfo slot)
    {
        bool saving = _page == Page.Save;
        if (saving && slot.Key == SaveSlots.Auto) return;
        if (!saving && slot.Header == null) return;
        if ((saving ? !slot.Empty : _scene is not TitleScene) && _confirmSlot != slot.Key)
        {
            _confirmSlot = slot.Key;
            return;
        }
        if (saving) SaveSlot(slot.Key); else LoadSlot(slot.Key);
    }

    private void DrawRecords()
    {
        bool saving = _page == Page.Save;
        Bar(saving ? Loc.T("여정 저장") : Loc.C("phone", "불러오기"));
        float y = _top + 82;
        if (!saving && _slots.All(s => s.Header == null) && _scene is TitleScene title)
        {
            ImageAt(StarsArt, new(0, _top + 57, 360, Available*.43f));
            Wash(new(0,_top + 58,360,Available*.43f),Clear,Night);
            float cy = _top + Available * .55f;
            Centre(Loc.T("아직 저장한 여정이 없어요"),cy,22,Gilt,Across,PixelFont.Title);
            Paragraph(Loc.T("여정 중에 메뉴를 열어 저장하면\n이곳에서 이어갈 수 있어요."),new(34,cy+26,292,65),15,Muted,3,true);
            ButtonAt(new(36,_bottom-92,288,56),Loc.C("phone", "새 여정 시작"),() =>
            {
                ResumePlay(); OpenGame(title,Entry.NewCampaign);
            },true,Glyph.Map);
            return;
        }
        float step = Mathf.Clamp((Available-144)/_slots.Count,60,89);
        foreach (SaveSlotInfo slot in _slots)
        {
            bool enabled = saving ? slot.Key != SaveSlots.Auto : slot.Header != null;
            bool confirm = _confirmSlot == slot.Key;
            var r = new Rect2(16,y,328,step-7);
            Box(r,confirm ? new("46272f") : Down(r) ? new("303451") : Slate,confirm ? Red : Edge);
            var ink = enabled ? Paper : Muted;
            string action = saving ? Loc.T("다시 누르면 덮어써요") : Loc.T("다시 누르면 현재 진행을 바꿔요");
            Type(confirm ? action : slot.Label,30,r.GetCenter().Y-11,15,confirm ? Red : ink, confirm ? 274 : 137);
            if (!confirm && slot.Header != null)
                Type(SaveSlots.Stamp(slot.ModifiedUnix),326,r.GetCenter().Y-11,12,Gilt,155,right:true);
            Type(slot.Header?.Subtitle ?? slot.Problem ?? Loc.T("빈 기록"),
                30,r.GetCenter().Y+11,13,Muted,285,face:PixelFont.Large);
            if (enabled) Hit(r, () => PickRecord(slot));
            y += step;
        }
        Centre(saving ? Loc.T("자동 저장은 게임에서 관리해요.")
            : Loc.T("열고 싶은 기록을 선택하세요."),_bottom-32,13,Muted);
    }

    private static void ApplyPhoneOptions()
    {
        GameOptions.Apply();
        GameOptions.Save();
    }

    private void DrawSettings()
    {
        Bar(Loc.T("설정"));
        float y = _top + 75;
        bool title = _scene is TitleScene && !PhoneStream;
        int count = PhoneStream ? 5 : title ? 7 : 6;
        float step = Mathf.Clamp((Available-166)/count,50,66);
        void Option(string name,string value,Action<int> change)
        {
            Stepper(y,name,value, i => { change(i); ApplyPhoneOptions(); },height:step-6);
            y += step;
        }
        static int Wrap(int n, int size) => (n+size)%size;
        Option(Loc.T("공격 버튼"),OffHand ? Loc.T("왼쪽") : Loc.T("오른쪽"),
            _ => GameOptions.PhoneLeftHand = !OffHand);
        Option(Loc.T("화질"), GameOptions.Graphics switch
        {
            GameOptions.GraphicsMode.High => Loc.T("높음"),
            GameOptions.GraphicsMode.Light => Loc.T("가볍게"),
            _ => Loc.T("균형")
        },d => GameOptions.Graphics = (GameOptions.GraphicsMode)Wrap((int)GameOptions.Graphics+d,3));
        Option(Loc.T("카메라"),GameOptions.ReduceCameraMotion ? Loc.T("움직임 줄이기") : Loc.C("phone", "기본"),
            _ => GameOptions.ReduceCameraMotion = !GameOptions.ReduceCameraMotion);
        Option(Loc.C("phone", "화면 흔들림"),GameOptions.ScreenShake ? Loc.T("켬") : Loc.T("끔"),
            _ => GameOptions.ScreenShake = !GameOptions.ScreenShake);
        Option(Loc.T("자동 저장"),GameOptions.AutosaveDays == 0 ? Loc.T("끔") : GameOptions.AutosaveDays + Loc.T("일마다"),
            d => GameOptions.Autosave = Wrap(GameOptions.Autosave+d, GameOptions.AutosaveSteps.Count));
        if (!PhoneStream)
            Option(Loc.T("음량"),GameOptions.MasterVolume * 10 + "%",d => GameOptions.MasterVolume = Math.Clamp(GameOptions.MasterVolume+d,0,10));
        if (title)
        {
            Stepper(y, Loc.C("phone", "언어"), Loc.IsEnglish ? "English" : "한국어", _ =>
            {
                Loc.SetLanguage(Loc.IsEnglish ? "ko" : "en");
                GetTree().ReloadCurrentScene();
            },height:step-6);
            y += step;
        }
        if (PhoneStream)
        {
            Paragraph(Loc.T("브라우저로 플레이할 때는 게임 소리가 전달되지 않아요."),new(25,y+13,310,50),14,Muted,3,true);
        }
        ButtonAt(new(16,_bottom-70,328,52),Loc.T("완료"),BackPage,true,Glyph.Check);
    }

    private void DrawLibrary()
    {
        if (_scene is not TitleScene title) return;
        Bar(Loc.C("phone", "이야기"));
        float y = _top+57;
        float cover = Math.Min(235, Available-421);
        ImageAt(KeyArt.Road,new(0,y,360,cover));
        Wash(new(0,y,360,cover),Clear,Night);
        Type(Loc.T("천추의 기록"),18,y+cover-28,25,Paper,Across,face:PixelFont.Title);
        y+=cover+6;
        void Story(Entry entry,Glyph icon,string caption)
        {
            if (title.PhoneEntry(entry) is not { } label) return;
            RowButton(y,icon,label,caption,()=>
            {
                if (entry == Entry.Maenaru) OpenGame(title,entry); else LibraryEntry(title,entry);
            });
            y+=69;
        }
        Story(Entry.Maenaru,Glyph.Flag,Loc.T("명령서를 들고 나루로 떠납니다."));
        Story(Entry.Letters,Glyph.Scroll,Loc.T("기록에 남은 인물과 사건"));
        Story(Entry.Annals,Glyph.Crown,Loc.T("기록한 시대를 돌아봅니다."));
        Story(Entry.World,Glyph.Book,Loc.T("나라와 인물, 오래된 전설"));
        ButtonAt(new(16,_bottom-65,160,49),Loc.C("phone", "업적"),() =>
        {
            title.OpenAchievements();
            GoTo(Page.Details);
        },icon:Glyph.Star,size:15);
        ButtonAt(new(184,_bottom-65,160,49),Loc.T("만든 사람들"),() =>
        {
            title.OpenCredits();
            GoTo(Page.Details);
        },icon:Glyph.People,size:15);
    }

    private void DrawPause()
    {
        bool battle = _scene is BattleScene;
        Bar(Loc.T("게임 메뉴"), ResumePlay);
        float y = _top+81;
        float step = Mathf.Clamp((Available-176)/6,54,70);
        void Option(Glyph icon,string text,Action action)
        {
            RowButton(y,icon,text,"",action,step-7);
            y += step;
        }
        if (PhoneMenu?.SaveTo != null)
        {
            Option(Glyph.Disk,Loc.T("빠른 저장"),() => SaveSlot(SaveSlots.Quick));
            Option(Glyph.Folder,Loc.T("다른 칸에 저장"),()=>GoTo(Page.Save));
        }
        if (PhoneMenu?.LoadFrom != null) Option(Glyph.Scroll,Loc.T("불러오기"),()=>GoTo(Page.Load));
        Option(Glyph.Hand,Loc.C("phone", "조작법"),()=>GoTo(Page.Guide));
        Option(Glyph.Gear,Loc.T("설정"),()=>GoTo(Page.Settings));
        Option(Glyph.House,Loc.T("첫 화면으로"),()=>GoTo(Page.Leave));
        if (battle) Centre(Loc.T("전투 중에는 저장할 수 없어요."),y+24,14,Muted);
        ButtonAt(new(16,_bottom-73,328,55),Loc.T("계속하기"),ResumePlay,true,Glyph.Play);
    }

    private void DrawLeave()
    {
        Bar(Loc.T("첫 화면으로"));
        float y = _top+Available*.28f;
        Icon(Glyph.House,new(180,y),45,Gilt);
        Centre(Loc.T("여기서 나갈까요?"),y+61,23,Paper,Across,PixelFont.Title);
        Centre(Loc.T("저장하지 않은 진행은 사라져요."),y+102,15,Muted);
        ButtonAt(new(24,y+150,312,54),Loc.T("계속 플레이"),ResumePlay,true);
        ButtonAt(new(24,y+218,312,54),Loc.C("phone", "나가기"),() =>
        {
            Unpause();
            if (PhoneMenu != null) PhoneMenu.ToTitle(); else GetTree().ChangeSceneToFile(Main.TitleScenePath);
        },danger:true);
    }
}
