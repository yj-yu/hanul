using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    private void CampaignFrame(CampaignScene map, ref Rect2 area, ref float scale, ref Vector2 focus)
    {
        if (map.PhoneIntroduction != null)
        {
            // When a new 3D landscape has not been painted yet, show its live
            // upper frame behind the reader. Its desktop text lives below.
            scale = (Available * .65f + _top) / 211;
            focus = new(320, (Available / 2 + _top) / scale);
            return;
        }
        bool walking = map.PhoneWalking;
        float head = _top + 67;
        float foot = _bottom - (walking ? 180 : 158);
        area = new(0,head,360,foot-head);
        scale = (area.Size.Y+4)/234;
        Rect2 window = map.PhoneWindow(360/scale);
        scale = (area.Size.Y+4)/window.Size.Y;
        focus = window.GetCenter();
    }

    private void DrawCampaign(CampaignScene map)
    {
        if (map.PhoneIntroduction is { } intro) { DrawPrologue(intro); return; }
        if (map.PhoneBattle) { DrawCall(map); return; }
        MaskOutside(_playArea);
        float y = _top, foot = _playArea.End.Y;
        Wash(new(0,0,360,y+67),Slate,Night);
        DrawLine(new(0,y+66),new(360,y+66),LineGold);
        Medal(27,y+32,Glyph.Menu,()=>GoTo(Page.Pause),false);
        Type(map.PhoneLeader,53,y+20,19,Paper,162,face:PixelFont.Title);
        Type(map.PhoneDate,53,y+44,13,Muted,164);
        var speed = new Rect2(217,y+9,88,46);
        Box(speed.Grow(-3),Down(speed) ? Edge : Slate,Edge);
        string[] pace = Loc.IsEnglish ? ["Slow","Normal","Fast","Max"] : ["느리게","보통","빠르게","최고속"];
        Type(pace[Math.Clamp(map.PhoneSpeed-1,0,3)],261,y+32,15,Gilt,71,true);
        Hit(speed,map.PhoneFaster);
        Medal(331,y+32,map.PhonePaused ? Glyph.Play : Glyph.Pause,map.PhoneTime,true,true);
        Wash(new(0,foot-86,360,86),Clear,new("080c19aa"));
        Wash(new(0,foot,360,_height-foot),Slate,Night);
        DrawLine(new(0,foot),new(360,foot),LineGold);
        if (map.PhoneWalking) DrawWalk(map,foot);
        else DrawAtlas(map,foot);
    }

    private void DrawAtlas(CampaignScene map,float foot)
    {
        float top = _playArea.Position.Y;
        Medal(28,top+29,Glyph.Target,map.PhoneCentre);
        Medal(332,top+29,Glyph.Plus,()=>map.PhoneZoomBy(true));
        Medal(332,top+76,Glyph.Minus,()=>map.PhoneZoomBy(false));
        if (map.PhoneMarch)
        {
            var hint = new Rect2(57,top+10,246,44);
            Box(hint,Shade,LineGold,18);
            Centre(Say("목적지를 눌러 행군하세요","Tap a destination"),top+32,15,Paper,230);
            FieldChip(249,foot-57,Glyph.Close,Say("취소","Cancel"),()=>map.PhoneCommand("map.march_target"),99);
        }
        else
        {
            if (map.PhoneHero && map.PhoneCan("hero.fields"))
                FieldChip(12,foot-57,Glyph.Mountain,Say("들판 걷기","Explore"),()=>map.PhoneCommand("hero.fields"),114);
            else if (map.PhoneCan("map.next_army"))
                FieldChip(12,foot-57,Glyph.Flag,Say("다음 부대","Next army"),()=>map.PhoneCommand("map.next_army"),114);
            if (map.PhoneHero && map.PhoneCan("hero.town"))
                FieldChip(235,foot-57,Glyph.House,Say("마을로","To town"),()=>map.PhoneCommand("hero.town"),113);
            else if (map.PhoneCan("map.march_target"))
                FieldChip(247,foot-57,Glyph.Pin,Say("행군","March"),()=>map.PhoneCommand("map.march_target"),101);
        }
        float mid = foot+46;
        var info = new Rect2(7,foot+5,346,83);
        if (Down(info)) Box(info,Slate,Edge);
        Type(map.PhoneTitle.Length > 0 ? map.PhoneTitle : map.PhoneLeader,18,foot+21,19,Paper,295,face:PixelFont.Title);
        Type(map.PhoneSubtitle,18,mid,14,Teal,296);
        string line = string.Join("    ",map.PhoneStats.Take(4).Select(stat=>stat.Icon switch
        {
            "men"=>Say("병력 ","Troops ")+stat.Value,"food"=>Say("군량 ","Food ")+stat.Value,
            _=>stat.Value,
        }));
        if (line.Length == 0) line = map.PhoneStatus;
        Type(line,18,foot+69,14,Muted,308);
        Icon(Glyph.Next,new(330,mid),18,Gilt);
        Hit(info,()=>OpenCommands(map,true));
        if (map.PhoneHero)
        {
            Dock(_bottom-65,
                (Glyph.Person,Say("내 장수","Hero"),()=>map.PhoneCommand("hero.sheet")),
                (Glyph.Book,Say("여행 일지","Journal"),()=>map.PhoneCommand("hero.journal")),
                (Glyph.People,Say("인물","People"),()=>map.PhoneCommand("map.people")),
                (Glyph.Menu,Say("모든 행동","Actions"),()=>OpenCommands(map)));
        }
        else
        {
            Dock(_bottom-65,
                (Glyph.Crown,Say("내정","Realm"),()=>map.PhoneCommand("map.realm")),
                (Glyph.People,Say("궁정","Court"),()=>map.PhoneCommand("map.court")),
                (Glyph.Book,Say("연대기","Chronicle"),()=>map.PhoneCommand("map.chronicle")),
                (Glyph.Menu,Say("모든 명령","Orders"),()=>OpenCommands(map)));
        }
    }

    private void DrawWalk(CampaignScene map,float foot)
    {
        float top = _playArea.Position.Y;
        bool town = map.PhoneTown;
        FieldChip(12,top+11,Glyph.Map,Say("지도","Map"),map.PhoneClose,90);
        FieldChip(252,top+11,Glyph.Menu,Say("행동","Actions"),()=>OpenCommands(map),96);
        var banner = new Rect2(12,foot-56,336,44);
        Box(banner,Shade,new("ffffff40"));
        Icon(town ? Glyph.House : Glyph.Mountain,new(33,foot-34),20,Gilt);
        Type(map.PhoneHome,52,foot-34,17,Paper,166);
        Type(town ? Say("저잣거리","Town") : Say("들판","In the field"),332,foot-34,14,Teal,128,right:true);
        float Side(float x) => OffHand ? 360-x : x;
        ThumbStick(Side(82),foot+89,63);
        float start = OffHand ? 15 : 164;
        ButtonAt(new(start,foot+14,181,46),town ? Say("길잡이","Town guide") : Say("주변 탐색","Search nearby"),
            ()=>{ if (town) map.PhoneCommand("hero.town_guide"); else Tap(Key.F); },icon:Glyph.Target,size:15);
        ButtonAt(new(start,foot+68,181,46),town ? Say("들어가기","Enter") : Say("여행 일지","Journal"),
            ()=>Tap(town ? Key.Enter : Key.U),icon:town ? Glyph.House : Glyph.Book,size:15);
        string? prompt = map.PhonePrompt;
        ButtonAt(new(start,foot+122,181,48),prompt ?? Say("말 걸기 · 조사","Talk / interact"),
            ()=>map.PhoneAct(prompt),true,Glyph.Hand,size:16);
    }
}
