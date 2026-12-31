using Godot;
using Hanul.Client.Story;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private int _readPage;
    private string _lastPassage = "";

    private void EnterRoad(Action enter)
    {
        Loading(Say("첫 여정을 준비하는 중","Preparing the road"),() =>
        {
            try { enter(); }
            finally
            {
                // The atlas, town and opening walk live in the same scene.
                // Release the loading plate when the first view is ready.
                _busy = false;
                _paintAfter = 0;
                QueueRedraw();
            }
        });
    }

    private void DrawPrologue(ProloguePlayer intro)
    {
        if (_lastPassage != intro.PhoneText) { _lastPassage = intro.PhoneText; _readPage = 0; }
        bool choice = intro.PhoneGate != null || intro.PhoneWay != null;
        float bottom = _bottom - (choice ? 144 : 82);
        int size = Available < 620 ? 16 : 18;
        var lines = Lines(intro.PhoneText.Trim(), 316, size);
        int count = Math.Clamp((int)((bottom - _top - 225) / (size + 7)), 4, 10);
        int pages = Math.Max(1, (lines.Count + count - 1) / count);
        _readPage = Math.Min(_readPage, pages - 1);
        float horizon = bottom - (size + 7) * Math.Min(count, Math.Max(4, lines.Count)) - 16;
        if (intro.PhonePicture is { } art && art.GetSize().X > 1)
            ImageAt(art, new(0,0,360,horizon+26), .5f, .40f);
        DrawRect(new(0,horizon+25,360,_height-horizon-25),Night);
        Wash(new(0,0,360,_top+101),new("080b19d9"),Clear);
        Wash(new(0,horizon-119,360,145),Clear,Night);
        Box(new(16,_top+15,70,38),Shade,new("ffe0a54a"),18);
        Type(intro.PhonePage,51,_top+34,14,Paper,64,true);
        if (intro.PhoneCanSkip)
        {
            Rect2 skip = new(239,_top+11,109,46);
            Box(skip.Grow(-4),Down(skip) ? Slate : Shade,new("ffe0a54a"),18);
            Type(Say("건너뛰기","Skip"),286,_top+34,14,Paper,72,true);
            Icon(Glyph.Next,new(326,_top+34),13,Gilt);
            Hit(skip,()=>EnterRoad(intro.PhoneSkip));
        }
        Type(intro.PhoneCaption,21,horizon-28,25,Gilt,317,face:PixelFont.Title,shadow:true);
        DrawLine(new(22,horizon),new(338,horizon),LineGold);
        for (int i = 0, start = _readPage * count; i < count && i+start < lines.Count; i++)
            Type(lines[start+i],22,horizon+26+i*(size+7),size,Paper,316,face:PixelFont.Large);
        void Next()
        {
            if (_readPage < pages-1) _readPage++;
            else if (intro.PhoneLastPage) EnterRoad(()=>intro.PhoneTurn(1));
            else intro.PhoneTurn(1);
        }
        void Prev()
        {
            if (_readPage > 0) _readPage--;
            else intro.PhoneTurn(-1);
        }
        if (!choice) Hit(new Rect2(0,_top+70,360,bottom-_top-70),Next);
        if (choice)
        {
            var gate = intro.PhoneGate;
            var way = intro.PhoneWay;
            float w = gate == null || way == null ? Across : 160;
            if (gate != null) ButtonAt(new(16,bottom+3,w,51), gate,()=>EnterRoad(()=>intro.TakeRoad(true)),true,Glyph.House);
            if (way != null) ButtonAt(new(344-w,bottom+3,w,51), way,()=>EnterRoad(()=>intro.TakeRoad(false)),true,Glyph.Flag);
        }
        bool prev = intro.PhoneHasBack || _readPage > 0;
        if (prev) ButtonAt(new(16,_bottom-70,103,54),Say("이전","Back"),Prev,icon:Glyph.Back);
        string label = _readPage+1 < pages ? Say("계속 읽기","Keep reading")
            : choice ? Say("직접 걷기","Walk on my own") : intro.PhoneNext;
        ButtonAt(new(prev ? 127 : Margin, _bottom-70,prev ? 217 : Across,54),label,Next,!choice,Glyph.Next);
    }

    private void DrawCall(CampaignScene map)
    {
        Canvas();
        float split = Mathf.Clamp(Available*.43f,202,341)+_top;
        ImageAt(ClansArt,new(0,0,360,split+14));
        Wash(new(0,split-156,360,170),Clear,Night);
        Medal(28,_top+30,Glyph.Menu,()=>GoTo(Page.Pause));
        var (region,us,them) = map.PhoneClash;
        Centre(map.PhoneResolving ? Say("전투 진행 중","Battle underway") : Say("적군과 조우","Battle ahead"),
            split-65,17,Gilt);
        Centre(region,split-28,28,Paper,Across,PixelFont.Title);
        Box(new(16,split+8,328,107),Slate,Edge);
        Type(us,32,split+34,16,Teal,293);
        DrawLine(new(34,split+60),new(326,split+60),Edge);
        Type(them,32,split+86,16,Red,293);
        if (map.PhoneResolving) return;
        if (map.PhoneConfirmAuto)
        {
            Centre(Say("군사들에게 전투를 맡길까요?","Let the troops decide?"),_bottom-169,17,Paper);
            ButtonAt(new(16,_bottom-129,328,51),Say("자동 전투 확정","Confirm auto-battle"),()=>Tap(Key.A),true,Glyph.Check);
            ButtonAt(new(16,_bottom-68,328,50),Say("취소","Cancel"),map.PhoneClose);
            return;
        }
        var options = new List<(string Text,Action Run)>();
        if (map.PhoneTechnique) options.Add((Say("무예 변경","Skills"),()=>Tap(Key.S)));
        if (map.PhoneDefend) options.Add((Say("방어선 출전","Defend"),()=>SendWith(Key.Enter, true)));
        if (map.PhonePledge) options.Add((Say("군령장","Pledge"),()=>Tap(Key.G)));
        if (options.Count > 0)
        {
            float step = 336f / options.Count;
            for (int i=0; i<options.Count; i++)
                ButtonAt(new(16+i*step,_bottom-183,step-8,46), options[i].Text, options[i].Run, size:15);
        }
        ButtonAt(new(16,_bottom-128,328,47),Say("자동 전투","Auto-battle"),()=>Tap(Key.A));
        ButtonAt(new(16,_bottom-72,328,56),Say("직접 지휘","Take command"),()=>Tap(Key.Enter),true,Glyph.Sword);
    }

    private static void SendWith(Key key, bool shift)
    {
        foreach (bool down in new[] { true,false })
            Input.ParseInputEvent(new InputEventKey { Pressed = down, Keycode = key, ShiftPressed = shift });
    }
}
