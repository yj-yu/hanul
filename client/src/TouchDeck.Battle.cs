using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Story;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;

namespace Hanul.Client;

public partial class TouchDeck
{
    private readonly List<BattleScene.Regiment> _companies = [];
    private int _battalionPage;
    private const int Hz = SimClock.BattleTicksPerSecond;

    private void BattleFrame(BattleScene battle, ref Rect2 area, ref float scale, ref Vector2 focus)
    {
        float top = _top+66;
        float end = _bottom - (battle.PhoneOrders ? 214 : 197);
        area = new(0,top,360,end-top);
        // Keep the camera centred on the commander. The upper and lower edge
        // extend under the bars, so a fractional phone scale never leaks a seam.
        scale = (area.Size.Y+4)/360;
    }

    private void DrawBattle(BattleScene battle)
    {
        if (battle.PhoneField is not { } field) { DrawLoading(); return; }
        if (battle.PhoneResult) { DrawOutcome(battle,field); return; }
        MaskOutside(_playArea);
        float y = _top;
        int ours = field.AliveCount(battle.PhoneSide), theirs = field.AliveCount(1-battle.PhoneSide);
        float share = (float)ours/Math.Max(1,ours+theirs);
        int time = field.Tick/Hz;
        Wash(new(0,0,360,y+66),Slate,Night);
        Medal(26, y+30, Glyph.Menu,()=>GoTo(Page.Pause),false);
        Medal(334,y+30,battle.PhonePaused ? Glyph.Play : Glyph.Pause, battle.PauseBattle,false,true);
        Type(Say("아군","Allies"),56,y+16,12,Teal,75);
        Type(Say("적군","Enemy"),304,y+16,12,Red,75,right:true);
        Type(ours.ToString(),56,y+38,21,Paper,74);
        Type(theirs.ToString(),304,y+38,21,Paper,74,right:true);
        Centre($"{time/60:00}:{time%60:00}",y+19,17,Paper,90);
        Centre(battle.PhonePaused ? Say("일시정지","Paused") : battle.PhoneSpeed,y+41,13,Gilt);
        Hit(new Rect2(135,y+2,90,56),battle.FasterBattle);
        DrawRect(new(15,y+56,330,4),Red);
        DrawRect(new(15,y+56,330*share,4),Teal);
        DrawRect(new(14+330*share,y+55,2,6),Night);
        DrawRect(new(0,y+65,360,1),new("8b7256"));
        float foot = _playArea.End.Y;
        Wash(new(0,foot-55,360,55),Clear,new("080b17ae"));
        Wash(new(0,foot,360,_height-foot),new("1c2234"),Night);
        DrawLine(new(0,foot),new(360,foot),LineGold);
        if (battle.PhoneOrders) DrawOrders(battle,foot);
        else DrawThumbControls(battle,foot);
        if (battle.PhonePaused)
        {
            var resume = new Rect2(112,y+82,136,44);
            Box(resume,Shade,LineGold,22);
            Icon(Glyph.Play,new(136,y+104),14,Gilt);
            Type(Say("전투 재개","Resume"),192,y+104,15,Paper,100,true);
            Hit(resume,battle.PauseBattle);
        }
        if (battle.PhoneMoving)
        {
            Box(new(49,y+139,262,38),Shade,LineGold,15);
            Centre(Say("이동할 위치를 누르세요","Tap a destination"),y+158,15,Paper,250);
        }
        if (!battle.PhoneOrders)
        {
            Medal(29,y+95,Glyph.Scroll,()=>GoTo(Page.Details));
            Medal(331,y+95,Glyph.Target,()=>battle.ChangeCamera(.78f));
        }
        else
        {
            Medal(29,y+94,Glyph.Minus,()=>battle.ChangeCamera(.8f));
            Medal(331,y+94,Glyph.Plus,()=>battle.ChangeCamera(1.25f));
        }
    }

    private void FieldChip(float x,float y,Glyph glyph,string text,Action action,float width=92)
    {
        var r = new Rect2(x,y,width,44);
        Box(r,Down(r)?new("774931"):new("0c1425e9"),LineGold,10);
        Icon(glyph,new(x+20,y+22),18,Gilt);
        Type(text,x+35,y+22,14,Paper,width-39);
        Hit(r,action);
    }

    private void ToggleOrders(BattleScene battle)
    {
        ResetInput();
        battle.PhoneCommand();
        GD.Print("Portrait orders ",battle.PhoneOrders);
        _battalionPage = 0;
        if (!battle.PhoneOrders && battle.PhoneLeader is { IsAlive:false }) Message(Say("장수가 쓰러졌어요.","Your hero has fallen."));
    }

    private void DrawThumbControls(BattleScene battle,float foot)
    {
        General? hero = battle.PhoneLeader;
        int hp = hero?.Hp ?? 0, max = hero?.Stats.Hp ?? 0;
        int stamina = hero?.Stamina.FloorToInt() ?? 0;
        float Side(float x) => OffHand ? 360-x : x;
        FieldChip(OffHand ? 256 : 12,foot-54,Glyph.Flag,Say("지휘","Orders"),()=>ToggleOrders(battle));
        FieldChip(OffHand ? 12 : 256,foot-54,Glyph.Horn,hero is { RallyCooldown: >0 }
            ? WaitText(hero.RallyCooldown) : Say("집결","Rally"),()=>battle.PhoneStrike(GeneralKey.Rally));

        DrawRect(new(0,foot+39,360,1),Edge);
        Icon(Glyph.Heart,new(23,foot+19),16,Red);
        Meter(new(40,foot+11,129,6),(float)hp/Math.Max(1,max),Red);
        Type($"{hp} / {max}",40,foot+27,12,Paper,128);
        Icon(Glyph.Bolt,new(192,foot+19),16,Gilt);
        Meter(new(207,foot+11,137,6),(float)stamina/Math.Max(1,hero?.Stats.MaxStamina ?? 0),Gilt);
        Type(Say("기력 ","Stamina ")+stamina,207,foot+27,12,Paper,135);
        ThumbStick(Side(81),_bottom-83,62);

        void Cast(float x,float h, int slot, Glyph glyph,GeneralKey key)
        {
            if (hero == null || slot >= hero.Stats.Skills.Count)
            {
                if (slot == 1) Power(Side(x),_bottom-h,29,Glyph.Cross,Say("일기토","Duel"),GeneralKey.Duel,hero?.DuelCooldown ?? 0);
                else Power(Side(x),_bottom-h,29,Glyph.Horn,Say("집결","Rally"),GeneralKey.Rally,hero?.RallyCooldown ?? 0);
                return;
            }
            var skill = hero.Stats.Skills[slot];
            var ready = hero.SkillStatus(slot);
            Power(Side(x),_bottom-h,29,glyph,Loc.Of(skill.Names),key,ready.CooldownTicks,ready.StaminaCost>stamina);
        }
        Cast(202,122,0,Glyph.Fire,GeneralKey.Skill1);
        Cast(268,130,1,Glyph.Bolt,GeneralKey.Skill2);
        Power(Side(211),_bottom-52,32,Glyph.Wind,Say("돌진","Dash"),GeneralKey.Dash,hero?.DashCooldown??0);
        Power(Side(299),_bottom-58,45,Glyph.Sword,Say("공격","Attack"),GeneralKey.Attack,0);
    }

    private void ThumbStick(float x,float y,float radius)
    {
        Vector2 at = new(x,y);
        DrawCircle(at,radius,new("0a0e1ccf"),true,-1,true);
        DrawCircle(at,radius-1,new("82705e"),false,1,true);
        DrawCircle(at,radius-7,new("364056"),false,1,true);
        for (int i=0;i<4;i++)
        {
            Vector2 d = Vector2.Up.Rotated(i*Mathf.Pi/2);
            Vector2 wing = d.Orthogonal()*6;
            DrawColoredPolygon([at+d*(radius-11),at+d*(radius-18)+wing,at+d*(radius-18)-wing],Gilt);
        }
        Vector2 thumb = at+_axis*(radius*.48f);
        DrawCircle(thumb,27, _stick<0 ? new("29364b") : new("6c6555"),true,-1,true);
        DrawCircle(thumb,26,Gilt,false,1,true);
        DrawCircle(thumb,21,new("ac9a8059"),false,1,true);
        Icon(Glyph.Star,thumb,19,Gilt,1.3f);
        _targets.Add(new(Disc(x,y,radius+4),null,Kind:TouchKind.Stick,Round:true));
    }

    private static string WaitText(int ticks) => $"{(ticks+Hz-1)/Hz}" + Say("초","s");

    private void Power(float x,float y,float radius,Glyph glyph,string label,GeneralKey key,int ticks,bool empty=false)
    {
        Vector2 c=new(x,y);
        var r=Disc(x,y,radius+2);
        bool attack = key==GeneralKey.Attack;
        bool held = Down(r);
        Color line = held ? Paper : empty || ticks>0 ? Muted : Gilt;
        Color bg = attack ? new("983b2b") : new("26334b");
        if (key is GeneralKey.Skill1 or GeneralKey.Skill2) bg = new("234041");
        if (empty || ticks>0) bg = new("151e2a");
        if (held) bg = bg.Lightened(.23f);
        DrawCircle(c+Vector2.Down*2,radius+1,new("0609128a"),true,-1,true);
        DrawCircle(c,radius,bg,true,-1,true);
        DrawCircle(c,radius,line,false,held?2.6f:1.25f,true);
        DrawCircle(c,radius-4,new Color(line,.38f),false,1,true);
        if (ticks>0) Type(WaitText(ticks),x,y-6,15,Muted,radius*1.62f,true);
        else Icon(glyph,new(x,y-(attack?10:7)),attack?31:19,line);
        // Keep multi-word skill names legible, even in the compact action cluster.
        string caption = label;
        if (!attack && Span(PixelFont.Bold,label,11)>radius*1.76f && label.Contains(' '))
            caption=label.Split(' ',StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? label;
        Type(caption,x,y+(attack?15:10),attack?17:12,Paper,radius*1.79f,true,minimum:11);
        _targets.Add(new(r,()=> (_scene as BattleScene)?.PhoneStrike(key),KeyBinds.Of(key),TouchKind.Key,true));
    }

    private void DrawOrders(BattleScene battle,float foot)
    {
        FieldChip(12,foot-54,Glyph.Person,Say("장수","Hero"),()=>ToggleOrders(battle));
        FieldChip(256,foot-54,Glyph.Expand,Say("상세","Details"),()=>GoTo(Page.Details));
        battle.PhoneUnits(_companies);
        int pages = Math.Max(1,(_companies.Count+2)/3);
        _battalionPage = Math.Clamp(_battalionPage,0,pages-1);
        Type(Say("부대 지휘","Command"),16,foot+23,17,Paper,100);
        Type(Say($"선택 {battle.PhoneSelection}",$"{battle.PhoneSelection} selected"),112,foot+23,13,Teal,88);
        ButtonAt(new(203,foot+3,76,44),Say("전체","All"),battle.PhoneSelectAll,size:14);
        if (pages>1) ButtonAt(new(285,foot+3,63,44),$"{_battalionPage+1}/{pages} ›",()=>_battalionPage=(_battalionPage+1)%pages,size:14);
        for (int i=0;i<3;i++)
        {
            int index=_battalionPage*3+i;
            if (index>=_companies.Count) break;
            var unit=_companies[index];
            var r=new Rect2(12+i*114,foot+51,108,55);
            Box(r,unit.Selected?new("1b3a41"):Slate,unit.Selected?Teal:Edge,8);
            Type(unit.Name,r.GetCenter().X,foot+67,14,Paper,96,true);
            Type($"{unit.Number} / {unit.Max}",r.GetCenter().X,foot+89,12,unit.Selected?Teal:Muted,96,true);
            Hit(r,()=>battle.PhoneSelect(index));
        }
        void Order(int i,string label,Action run,bool primary=false)
        {
            var r=new Rect2(12+(i%3)*114,foot+112+i/3*49,108,45);
            ButtonAt(r,label,run,primary,size:15);
        }
        Order(0,battle.PhoneMoving ? Say("이동 취소","Cancel") : Say("이동","Move"),battle.PhoneMarch,true);
        Order(1,Say("공격","Attack"),()=>battle.PhoneOrder(SquadOrderKind.Attack));
        Order(2,Say("대기","Hold"),()=>battle.PhoneOrder(SquadOrderKind.Hold));
        Order(3,Say("따르기","Follow"),battle.PhoneFollow);
        Order(4,Say("사격","Fire"),battle.PhoneFire);
        Order(5,Say("후퇴","Retreat"),()=>battle.PhoneOrder(SquadOrderKind.Retreat));
    }

    private void DrawOutcome(BattleScene battle,BattleWorld world)
    {
        Canvas();
        bool win = world.Winner == battle.PhoneSide;
        bool draw = world.Winner == 2;
        float art = _top+Available*.51f;
        ImageAt(win?ArmiesArt:KeyArt.Eclipse,new(0,0,360,art));
        Wash(new(0,0,360,art),Clear,Night);
        Icon(win?Glyph.Crown:Glyph.Flag,new(180,art-125),54,Gilt);
        Centre(draw ? Say("무승부","Draw") : win ? Say("승리","Victory") : Say("패배","Defeat"),art-61,44,Paper,Across,PixelFont.Title);
        int seconds=world.Tick/Hz;
        Centre($"{seconds/60:00}:{seconds%60:00}",art-20,18,Muted);
        Type(Say("아군 생존","Allies"),94,art+31,15,Teal,120,true);
        Type(Say("적군 생존","Enemies"),266,art+31,15,Red,120,true);
        for (int i=0;i<2;i++) Type(world.AliveCount(i==0?battle.PhoneSide:1-battle.PhoneSide).ToString(),94+172*i,art+67,27,Paper,120,true);
        ButtonAt(new(16,_bottom-152,328,50),Say("전투 기록","Battle report"),()=>GoTo(Page.Details),icon:Glyph.Scroll);
        if (CampaignHandoff.Active)
            ButtonAt(new(16,_bottom-88,328,56),Say("여정으로 돌아가기","Return to journey"),()=>Tap(Key.Enter),true);
        else
        {
            ButtonAt(new(16,_bottom-88,152,56),Say("첫 화면","Title"),()=>battle.PhoneMenu?.ToTitle());
            ButtonAt(new(178,_bottom-88,166,56),Say("다시 전투","Fight again"),()=>Tap(Key.Enter),true);
        }
    }
}
