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
        }
    }

    private void LoadSlot(string key)
    {
        if (PhoneMenu?.LoadFrom is not { } load) return;
        Loading(Say("기록을 펼치는 중","Opening your save"), () =>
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
        Message(SaveSlots.LabelOf(key) + Say("에 저장했어요."," saved."));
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
        Bar(saving ? Say("여정 저장","Save journey") : Say("불러오기","Load journey"));
        float y = _top + 82;
        if (!saving && _slots.All(s => s.Header == null) && _scene is TitleScene title)
        {
            ImageAt(StarsArt, new(0, _top + 57, 360, Available*.43f));
            Wash(new(0,_top + 58,360,Available*.43f),Clear,Night);
            float cy = _top + Available * .55f;
            Centre(Say("아직 저장한 여정이 없어요","No saved journeys yet"),cy,22,Gilt,Across,PixelFont.Title);
            Paragraph(Say("여정 중에 메뉴를 열어 저장하면\n이곳에서 이어갈 수 있어요.","Open the menu during a campaign to save your progress."),new(34,cy+26,292,65),15,Muted,3,true);
            ButtonAt(new(36,_bottom-92,288,56),Say("새 여정 시작","New journey"),() =>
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
            string action = saving ? Say("다시 누르면 덮어써요","Tap again to overwrite") : Say("다시 누르면 현재 진행을 바꿔요","Tap again to replace current progress");
            Type(confirm ? action : slot.Label,30,r.GetCenter().Y-11,15,confirm ? Red : ink, confirm ? 274 : 137);
            if (!confirm && slot.Header != null)
                Type(SaveSlots.Stamp(slot.ModifiedUnix),326,r.GetCenter().Y-11,12,Gilt,155,right:true);
            Type(slot.Header?.Subtitle ?? slot.Problem ?? Say("빈 기록","Empty"),
                30,r.GetCenter().Y+11,13,Muted,285,face:PixelFont.Large);
            if (enabled) Hit(r, () => PickRecord(slot));
            y += step;
        }
        Centre(saving ? Say("자동 저장은 게임에서 관리해요.","Automatic saves are managed by the game.")
            : Say("열고 싶은 기록을 선택하세요.","Choose a save to open."),_bottom-32,13,Muted);
    }

    private static void ApplyPhoneOptions()
    {
        GameOptions.Apply();
        GameOptions.Save();
    }

    private void DrawSettings()
    {
        Bar(Say("설정","Settings"));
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
        Option(Say("공격 버튼","Attack side"),OffHand ? Say("왼쪽","Left") : Say("오른쪽","Right"),
            _ => GameOptions.PhoneLeftHand = !OffHand);
        Option(Say("화질","Detail"), GameOptions.Graphics switch
        {
            GameOptions.GraphicsMode.High => Say("높음","High"),
            GameOptions.GraphicsMode.Light => Say("가볍게","Light"),
            _ => Say("균형","Balanced")
        },d => GameOptions.Graphics = (GameOptions.GraphicsMode)Wrap((int)GameOptions.Graphics+d,3));
        Option(Say("카메라","Camera"),GameOptions.ReduceCameraMotion ? Say("움직임 줄이기","Reduced motion") : Say("기본","Normal"),
            _ => GameOptions.ReduceCameraMotion = !GameOptions.ReduceCameraMotion);
        Option(Say("화면 흔들림","Shake"),GameOptions.ScreenShake ? Say("켬","On") : Say("끔","Off"),
            _ => GameOptions.ScreenShake = !GameOptions.ScreenShake);
        Option(Say("자동 저장","Autosave"),GameOptions.AutosaveDays == 0 ? Say("끔","Off") : GameOptions.AutosaveDays + Say("일마다"," days"),
            d => GameOptions.Autosave = Wrap(GameOptions.Autosave+d, GameOptions.AutosaveSteps.Count));
        if (!PhoneStream)
            Option(Say("음량","Volume"),GameOptions.MasterVolume * 10 + "%",d => GameOptions.MasterVolume = Math.Clamp(GameOptions.MasterVolume+d,0,10));
        if (title)
        {
            Stepper(y, Say("언어","Language"), Loc.IsEnglish ? "English" : "한국어", _ =>
            {
                Loc.SetLanguage(Loc.IsEnglish ? "ko" : "en");
                GetTree().ReloadCurrentScene();
            },height:step-6);
            y += step;
        }
        if (PhoneStream)
        {
            Paragraph(Say("브라우저로 플레이할 때는 게임 소리가 전달되지 않아요.","Browser play does not carry audio."),new(25,y+13,310,50),14,Muted,3,true);
        }
        ButtonAt(new(16,_bottom-70,328,52),Say("완료","Done"),BackPage,true,Glyph.Check);
    }

    private void DrawLibrary()
    {
        if (_scene is not TitleScene title) return;
        Bar(Say("이야기","Stories"));
        float y = _top+57;
        float cover = Math.Min(235, Available-421);
        ImageAt(KeyArt.Road,new(0,y,360,cover));
        Wash(new(0,y,360,cover),Clear,Night);
        Type(Say("천추의 기록","Chronicles"),18,y+cover-28,25,Paper,Across,face:PixelFont.Title);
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
        Story(Entry.Maenaru,Glyph.Flag,Say("명령서를 들고 나루로 떠납니다.","Carry the orders to the ferry."));
        Story(Entry.Letters,Glyph.Scroll,Say("기록에 남은 인물과 사건","Lives and events in the archives"));
        Story(Entry.Annals,Glyph.Crown,Say("기록한 시대를 돌아봅니다.","Revisit a recorded era."));
        Story(Entry.World,Glyph.Book,Say("나라와 인물, 오래된 전설","Realms, people and legends"));
        ButtonAt(new(16,_bottom-65,160,49),Say("업적","Achievements"),() =>
        {
            title.OpenAchievements();
            GoTo(Page.Details);
        },icon:Glyph.Star,size:15);
        ButtonAt(new(184,_bottom-65,160,49),Say("만든 사람들","Credits"),() =>
        {
            title.OpenCredits();
            GoTo(Page.Details);
        },icon:Glyph.People,size:15);
    }

    private void DrawPause()
    {
        bool battle = _scene is BattleScene;
        Bar(Say("게임 메뉴","Game menu"), ResumePlay);
        float y = _top+81;
        float step = Mathf.Clamp((Available-176)/6,54,70);
        void Option(Glyph icon,string text,Action action)
        {
            RowButton(y,icon,text,"",action,step-7);
            y += step;
        }
        if (PhoneMenu?.SaveTo != null)
        {
            Option(Glyph.Disk,Say("빠른 저장","Quick save"),() => SaveSlot(SaveSlots.Quick));
            Option(Glyph.Folder,Say("다른 칸에 저장","Save to slot"),()=>GoTo(Page.Save));
        }
        if (PhoneMenu?.LoadFrom != null) Option(Glyph.Scroll,Say("불러오기","Load"),()=>GoTo(Page.Load));
        Option(Glyph.Hand,Say("조작법","How to play"),()=>GoTo(Page.Guide));
        Option(Glyph.Gear,Say("설정","Settings"),()=>GoTo(Page.Settings));
        Option(Glyph.House,Say("첫 화면으로","Return to title"),()=>GoTo(Page.Leave));
        if (battle) Centre(Say("전투 중에는 저장할 수 없어요.","You cannot save during a battle."),y+24,14,Muted);
        ButtonAt(new(16,_bottom-73,328,55),Say("계속하기","Resume"),ResumePlay,true,Glyph.Play);
    }

    private void DrawLeave()
    {
        Bar(Say("첫 화면으로","Return to title"));
        float y = _top+Available*.28f;
        Icon(Glyph.House,new(180,y),45,Gilt);
        Centre(Say("여기서 나갈까요?","Leave the game?"),y+61,23,Paper,Across,PixelFont.Title);
        Centre(Say("저장하지 않은 진행은 사라져요.","Unsaved progress will be lost."),y+102,15,Muted);
        ButtonAt(new(24,y+150,312,54),Say("계속 플레이","Keep playing"),ResumePlay,true);
        ButtonAt(new(24,y+218,312,54),Say("나가기","Leave"),() =>
        {
            Unpause();
            if (PhoneMenu != null) PhoneMenu.ToTitle(); else GetTree().ChangeSceneToFile(Main.TitleScenePath);
        },danger:true);
    }
}
