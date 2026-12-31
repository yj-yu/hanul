using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class TouchDeck
{
    private IGrouping<MenuGroup, CommandDock.PhoneAction>[] _groups = [];
    private int _commandGroup;
    private int _commandPage;
    private bool _region;

    private void OpenCommands(CampaignScene map, bool region = false)
    {
        _region = region;
        _groups = map.PhoneActions
            .Where(c => c.Id is not ("map.menu" or "map.help" or "map.save" or "map.load" or "map.command" or "map.pause" or "map.act"))
            .GroupBy(c=>c.Group).OrderBy(g=>g.Key).ToArray();
        _commandGroup = _commandPage = 0;
        GoTo(Page.Journal);
    }

    private static Glyph CommandIcon(MenuGroup group) => group switch
    {
        MenuGroup.Talk => Glyph.People, MenuGroup.Work => Glyph.Scroll, MenuGroup.War => Glyph.Sword,
        MenuGroup.Realm => Glyph.Crown, MenuGroup.Travel => Glyph.Map, MenuGroup.Life => Glyph.Leaf,
        _ => Glyph.Gear,
    };

    private void DrawCommands()
    {
        if (_scene is not CampaignScene map) return;
        if (_region) { DrawRegion(map); return; }
        Bar(map.PhoneHero ? Say("모든 행동","Actions") : Say("모든 명령","Orders"),BackPage,()=>GoTo(Page.Guide));
        int columns = _groups.Length > 6 ? 4 : 3;
        float w = (Across + 6) / columns;
        float y = _top + 69;
        bool canAct = map.PhoneCan("map.act");
        void Open(string id)
        {
            ResumePlay();
            map.PhoneCommand(id);
        }
        ButtonAt(new(16,y,canAct ? 160 : Across,48),Say("찾기","Search"),()=>Open("map.command"),icon:Glyph.Target);
        if (canAct)
            ButtonAt(new(184,y,160,48),Say("대화와 행동","Interact"),()=>Open("map.act"),true,Glyph.People,size:15);
        y += 58;
        for (int i=0; i<_groups.Length; i++)
        {
            var group = _groups[i].Key;
            int index = i;
            var r = new Rect2(16+w*(i%columns), y+56*(i/columns), w-6, 50);
            bool active = i == _commandGroup;
            Box(r,active || Down(r) ? new("383448") : Slate,active ? LineGold : Edge);
            float x = r.GetCenter().X;
            if (Loc.IsEnglish) Type(Loc.T(CommandDock.Title(group)),x,r.Position.Y+25,15,active ? Gilt : Paper,r.Size.X-8,true);
            else
            {
                Icon(CommandIcon(group),new(x-20,r.Position.Y+25),17,active ? Gilt : Muted);
                Type(Loc.T(CommandDock.Title(group)),x+10,r.Position.Y+25,14,active ? Gilt : Paper,r.Size.X-29,true);
            }
            Hit(r,()=>{ _commandGroup=index; _commandPage=0; });
        }
        y += ((_groups.Length+columns-1)/columns)*56+6;
        if (_groups.Length == 0) { Centre(Say("지금은 할 수 있는 행동이 없어요.","No actions available."),y+53,16,Muted); return; }
        var actions = _groups[_commandGroup];
        int per = Math.Max(2,(int)((_bottom-y-74)/53));
        int pages = (actions.Count()+per-1)/per;
        _commandPage = Math.Min(_commandPage,Math.Max(0,pages-1));
        int start = _commandPage * per;
        foreach (var action in actions.Skip(start).Take(per))
        {
            RowButton(y,CommandIcon(action.Group),action.Name,"",() =>
            {
                ResumePlay();
                action.Invoke();
            },47);
            y += 53;
        }
        Pager(pages);
    }

    private void DrawRegion(CampaignScene map)
    {
        Bar(Say("지도 정보","Map details"),BackPage);
        float h = Mathf.Clamp(Available*.22f,114,210);
        float y = _top + 57;
        ImageAt(ClansArt,new(0,y,360,h));
        Wash(new(0,y,360,h),new("0d112032"),Night);
        y += h;
        Type(map.PhoneTitle,18,y-51,23,Paper,Across,face:PixelFont.Title,shadow:true);
        Type(map.PhoneSubtitle,18,y-22,15,Teal);
        var stats = map.PhoneStats;
        if (stats.Count != 0)
        {
            int n = Math.Min(4,stats.Count);
            float w = 334f / n;
            for (int i=0; i<n; i++)
            {
                var r = new Rect2(16+i*w,y+4,w-6,42);
                Box(r,Slate,Edge);
                Type(stats[i].Value,r.GetCenter().X,y+25,14,Paper,w-12,true);
            }
            y+=55;
        }
        y+=10;
        var lines = Lines(map.PhoneBody.Length > 0 ? map.PhoneBody : map.PhoneStatus,Across,16);
        int per = Math.Max(2, (int)((_bottom-y-79)/23));
        int pages = Math.Max(1,(lines.Count+per-1)/per);
        _commandPage = Math.Min(_commandPage,pages-1);
        foreach (string line in lines.Skip(per*_commandPage).Take(per))
        {
            Type(line,16,y+10,16,Paper,Across,face:PixelFont.Large);
            y += 23;
        }
        Pager(pages);
    }

    private void Pager(int pages)
    {
        if (pages <= 1)
        {
            ButtonAt(new(16,_bottom-64,328,49),Say("지도로 돌아가기","Return"),BackPage,icon:Glyph.Back);
            return;
        }
        ButtonAt(new(16,_bottom-64,104,49),Say("이전","Back"),()=>_commandPage=(_commandPage+pages-1)%pages,icon:Glyph.Back);
        Centre($"{_commandPage+1} / {pages}",_bottom-39,16,Gilt,110);
        ButtonAt(new(240,_bottom-64,104,49),Say("다음","Next"),()=>_commandPage=(_commandPage+1)%pages,icon:Glyph.Next);
    }
}
