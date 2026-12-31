using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class TouchDeck
{
    // A book scrolls only inside its content well. The title, section picker
    // and back target stay in the same place even on short phones.
    private PhoneBook? _book;
    private string _bookId = "";
    private bool _bookRaw, _inspect;
    private int _bookTab, _tabStart;
    private double _readAgain;
    private Rect2 _well;
    private float _scroll, _maxScroll, _listScroll, _fling;
    private int _swipe = -1;
    private Vector2 _downPoint, _lastPoint;
    private double _lastSlide;
    private bool _sliding;
    private readonly List<(PhoneBook.Entry Row, List<string> Lines, float Top, float Height)> _paper = [];
    private float _paperHeight;
    private bool Reading => _page == Page.Details && !_bookRaw && _book != null;

    private void ClearBook()
    {
        _book = null;
        _bookId = "";
        _bookRaw = _inspect = false;
        _bookTab = _tabStart = 0;
        _scroll = _maxScroll = _listScroll = _fling = 0;
        _swipe = -1;
        _readAgain = 0;
        _paper.Clear();
    }

    private PhoneBook? ReadPage(bool inspect) => _scene switch
    {
        CampaignScene map when map.PhoneHasPanel => map.PhoneBookForPanel(inspect,_bookTab,tab=>_bookTab=tab),
        TitleScene title when title.PhoneDetails => title.ReadPhonePage(inspect),
        BattleScene battle => battle.PhoneReport(),
        _ => null,
    };

    private void UpdateBook()
    {
        if (Now < _readAgain || _swipe >= 0 || Math.Abs(_fling) > 8) return;
        // Both are immutable snapshots until the player leaves the card.
        if (_book?.Id is "credits" or "deeds" && _scene is TitleScene { PhoneDetails: true }) return;
        _readAgain = Now + .55;
        _book = ReadPage(_inspect);
        if (_book is not { } b) return;
        if (_bookId != b.Id)
        {
            if (_inspect && b.Inspect)
                b = _book = ReadPage(false) ?? b;
            _inspect = false;
            _bookId = b.Id;
            _scroll = _listScroll = _fling = 0;
            int current = b.Tabs.FindIndex(t=>t.Active);
            _tabStart = Math.Max(0,current/3*3);
        }
        _inspect = b.Inspect;
        _paper.Clear();
        float y = 12;
        if (b.Art != null) y += 167;
        if (b.Officer != null) y += 257;
        else if (b.Face != null) y += 98;
        else
        {
            if (!string.IsNullOrEmpty(b.Heading)) y += 35;
            if (!string.IsNullOrEmpty(b.Subtitle)) y += 53;
        }
        foreach (var row in b.Rows)
        {
            if (row.Abilities != null)
            {
                _paper.Add((row, [], y, 96));
                y += 103;
                continue;
            }
            var lines = row.Note.Length == 0 ? [] : Lines(row.Note,
                row.Text=="" ? 323 : row.Face != null ? 228 : 276,row.Text=="" ? 16 : 14);
            float h = row.Text == "" ? lines.Count*23+9 : Math.Max(row.Face==null ? 51 : 69,
                39 + (b.Table && !b.Inspect ? Math.Min(1,lines.Count) : lines.Count)*20);
            _paper.Add((row,lines,y,h));
            y += h + 7;
        }
        _paperHeight = y+8;
        QueueRedraw();
    }

    private void BookBack()
    {
        if (_bookRaw && _book != null)
        {
            _bookRaw = false;
            _panMode = false;
            _readAgain = 0;
        }
        else if (Reading && _inspect)
        {
            _inspect = false;
            _scroll = _listScroll;
            _book = null;
            _readAgain = 0;
        }
        else if (_scene is CampaignScene map) map.PhoneClose();
        else if (_scene is TitleScene) Dismiss();
        else if (_scene is BattleScene) { ClearBook(); BackPage(); return; }
        UpdateBook();
        QueueRedraw();
    }

    private void SelectBookRow(PhoneBook.Entry row)
    {
        if (row.Input != null) { EditText(row.Input); return; }
        if (_book is { Table:true, Inspect:false }) { _listScroll = _scroll; _inspect = true; }
        if (_scene is not TitleScene { PhoneSetup.PhoneWorld: true }) _scroll = 0;
        _fling = 0;
        _readAgain = 0;
        row.Choose?.Invoke();
        if (IsInstanceValid(_scene)) UpdateBook();
    }

    private void DrawOfficerCard(PhoneBook b, PhoneBook.Profile card, float y)
    {
        ImageAt(ClansArt, new(0,y-12,360,151), .55f, .42f);
        Wash(new(0,y-12,360,151), new("0d142473"), Night);
        Rect2 art = new(18, y + 2, 83, 104);
        Box(art.Grow(2), Night, LineGold, 8);
        if (b.Face != null) ImageAt(b.Face, art);
        else Icon(Glyph.Person, art.GetCenter(), 44, Gilt);
        Type(b.Heading, 115, y + 14, 22, Paper, 227, face:PixelFont.Title, shadow:true);
        Type(b.Subtitle, 115, y + 42, 14, Paper, 227, shadow:true);
        Type(card.Position, 115, y + 66, 14, Teal, 227, shadow:true);
        Icon(Glyph.Star, new(124, y + 92), 16, Gilt);
        Type(card.Traits, 140, y + 92, 15, Gilt, 202);
        for (int i = 0; i < card.Stats.Length; i++)
        {
            int value = card.Stats[i];
            float x = 16 + i * 67;
            float top = y + 125;
            Color color = AbilityInk[i];
            string label = PeopleText.Ability((Hanul.Sim.Campaign.People.Ability)i);
            Box(new(x, top, 60, 73), Slate, Edge, 8);
            Type(label, x + 30, top + 16, Loc.IsEnglish ? 12 : 14, Muted, 56, true);
            Type(value.ToString(), x + 30, top + 42, 21, color, 55, true);
            Box(new(x + 7, top + 61, 46, 4), Night, Clear, 2);
            if (value > 0) Box(new(x + 7, top + 61, Math.Min(value, 100) * .46f, 4), color, Clear, 2);
        }
        Type(card.Context, 18, y + 224, 15, Gilt, 177);
        Type(card.Badge, 342, y + 224, 15, Teal, 144, right:true);
        DrawLine(new(18, y + 245), new(342, y + 245), Edge);
    }

    private void DrawBook(PhoneBook b)
    {
        Canvas();
        float top = _top+57 + (b.Tabs.Count>1 ? 62 : 0);
        float floor = _bottom-73;
        float edge = b.Notice.Length == 0 ? floor : floor-72;
        _well = new(0,top,360,edge-top);
        _maxScroll = Math.Max(0,_paperHeight-_well.Size.Y);
        _scroll = Mathf.Clamp(_scroll,0,_maxScroll);
        float origin = top-_scroll;
        float y = origin + 12;
        if (b.Art != null)
        {
            ImageAt(b.Art,new(0,y-12,360,176));
            Wash(new(0,y+83,360,81),Clear,Night);
            y+=167;
        }
        if (b.Officer is { } profile) DrawOfficerCard(b, profile, y);
        else if (b.Face != null)
        {
            var portrait = new Rect2(17,y,82,82);
            Box(portrait,Slate,LineGold,12);
            ImageAt(b.Face,portrait.Grow(-3));
            Type(b.Heading,112,y+18,22,Gilt,230,face:PixelFont.Title);
            Paragraph(b.Subtitle,new(112,y+38,229,42),14,Muted,2);
        }
        else
        {
            if (b.Heading.Length>0)
            {
                Type(b.Heading,18,y+13,21,Gilt,Across,face:PixelFont.Title);
                y+=35;
            }
            if (b.Subtitle.Length>0)
            {
                Paragraph(b.Subtitle,new(18,y+4,325,45),15,Muted,2);
                y+=53;
            }
        }
        foreach (var (row,lines,start,h) in _paper)
        {
            float at = origin+start;
            if (at+h<top) continue;
            if (at>floor) break;
            if (row.Text == "")
            {
                for (int i=0; i<lines.Count; i++)
                    Type(lines[i],19,at+10+i*23,16,Paper,323,face:PixelFont.Large);
                continue;
            }
            var rect = new Rect2(16,at,328,h);
            bool down = Down(rect) && !_sliding;
            Color fill = row.Primary ? new("f8c477") : down ? new("353f5b") : row.Selected ? new("313146") : Slate;
            Color ink = row.Primary ? Umber : row.Selected ? Gilt : row.Interactive ? Paper : Muted;
            Box(rect,fill,row.Primary || row.Selected ? LineGold : Edge,10);
            if (row.Abilities is { } stats)
            {
                var portrait = new Rect2(26, at + 12, 58, 72);
                Box(portrait.Grow(2), Night, row.Selected ? LineGold : Edge, 6);
                if (row.Face != null) ImageAt(row.Face, portrait);
                else Icon(Glyph.Person, portrait.GetCenter(), 24, Muted);
                Type(row.Text, 95, at + 20, 17, ink, 141);
                Type(row.Badge, 312, at + 20, 13, Teal, 76, right: true);
                Type(row.Note, 95, at + 44, 13, Muted, 214, face: PixelFont.Large);
                for (int k = 0; k < stats.Length; k++)
                {
                    float left = 95 + 47 * k;
                    string key = k switch { 0 => Loc.T("무"), 1 => Loc.T("지"), 2 => Loc.T("통"), 3 => Loc.T("정"), _ => Loc.T("매") };
                    Type(key, left, at + 67, 13, Muted, 16);
                    Type(stats[k].ToString(), left + 42, at + 67, 14, AbilityInk[k], 27, right: true);
                    Box(new(left, at + 80, 42, 3), Night, Clear, 2);
                    Box(new(left, at + 80, Math.Clamp(stats[k], 0, 100) * .42f, 3), AbilityInk[k], Clear, 2);
                }
                if (row.Interactive)
                {
                    Icon(Glyph.Next, new(327, at + 31), 15, Gilt);
                    Hit(rect.Intersection(_well), () => SelectBookRow(row));
                }
                continue;
            }
            float x = 30;
            if (row.Face != null)
            {
                ImageAt(row.Face,new(24,at+(h-52)/2,52,52));
                x=86;
            }
            float mid = at+h/2;
            Type(row.Text,x,lines.Count>0 ? at+18 : mid,16,ink,313-x);
            int n = b.Table && !b.Inspect ? Math.Min(1,lines.Count) : lines.Count;
            for (int i=0; i<n; i++)
                Type(lines[i]+(i==n-1 && lines.Count>n ? "…" : ""),x,at+41+20*i,14,row.Primary ? Umber : Muted,315-x,face:PixelFont.Large);
            if (row.Interactive)
            {
                Icon(row.Primary ? Glyph.Check : Glyph.Next,new(325,mid),16,row.Primary ? Umber : Gilt);
                Hit(rect.Intersection(_well),()=>SelectBookRow(row));
            }
        }
        if (b.Rows.Count==0) Centre(Loc.T("아직 기록이 없어요."),y+45,16,Muted);
        if (_maxScroll>0)
        {
            float track = _well.Size.Y-16;
            float len = Math.Max(24,track*_well.Size.Y/_paperHeight);
            DrawRect(new(352,top+8+_scroll/_maxScroll*(track-len),3,len),LineGold);
        }

        DrawRect(new(0,0,360,top),Night);
        Bar(b.Title,BookBack);
        Medal(333,_top+28,Glyph.Expand,()=>_bookRaw=true,false);
        if (b.Tabs.Count>1)
        {
            bool more = b.Tabs.Count>3;
            float x = more ? 49 : 12;
            int n = Math.Min(b.Tabs.Count,3);
            _tabStart = Math.Clamp(_tabStart,0,(b.Tabs.Count-1)/3*3);
            float w = (360-2*x+5)/n;
            y = _top+65;
            if (more)
            {
                Medal(24,y+23,Glyph.Back,()=>_tabStart=_tabStart>0 ? _tabStart-3 : (b.Tabs.Count-1)/3*3,false);
                Medal(336,y+23,Glyph.Next,()=>_tabStart=_tabStart+3<b.Tabs.Count ? _tabStart+3 : 0,false);
            }
            for (int i=0; i<n && i+_tabStart<b.Tabs.Count; i++)
            {
                var tab = b.Tabs[i+_tabStart];
                var rect = new Rect2(x+w*i,y,w-5,46);
                Box(rect,tab.Active || Down(rect) ? new("383448") : Slate,tab.Active ? LineGold : Edge,9);
                Type(tab.Label,rect.GetCenter().X,y+23,15,tab.Active ? Gilt : Muted,w-11,true);
                Hit(rect,() =>
                {
                    _inspect=false;
                    _scroll = _fling = 0;
                    _readAgain=0;
                    tab.Open();
                    UpdateBook();
                });
            }
        }
        DrawRect(new(0,edge,360,_height-edge),Night);
        DrawLine(new(0,floor),new(360,floor),Edge);
        if (b.Notice.Length>0)
        {
            Box(new(12,floor-65,336,60),new("16222dfa"),LineGold);
            Paragraph(b.Notice,new(22,floor-58,316,46),14,Teal,2,true);
        }
        string back = b.Inspect ? Loc.T("목록으로") : Loc.T("닫기");
        if (b.Offer is { } offer)
        {
            ButtonAt(new(16,floor+11,128,49),back,BookBack,icon:Glyph.Back);
            if (offer.Interactive)
                ButtonAt(new(153,floor+11,191,49),offer.Text,() => SelectBookRow(offer),offer.Primary,Glyph.People);
            else
            {
                Box(new(153, floor + 11, 191, 49), Slate, Edge, 10);
                Icon(Glyph.Check, new(175, floor + 35), 17, Teal);
                Type(offer.Text, 259, floor + 35, 15, Teal, 141, true);
            }
        }
        else if (_maxScroll > 0)
        {
            ButtonAt(new(16,floor+11,158,49),back,BookBack,icon:Glyph.Back);
            ButtonAt(new(182,floor+11,162,49),_scroll >= _maxScroll-1 ? Loc.T("맨 위로") : Loc.C("phone", "아래로"),
                ()=>{_scroll = _scroll>=_maxScroll-1 ? 0 : Math.Min(_scroll+_well.Size.Y*.80f,_maxScroll);},icon:Glyph.Scroll);
        }
        else ButtonAt(new(16,floor+11,328,49),back,BookBack,icon:Glyph.Back);
    }

    private void GlideBook(double delta)
    {
        if (!Reading || _swipe>=0 || Math.Abs(_fling)<8) return;
        _scroll = Mathf.Clamp(_scroll + _fling * (float)delta,0,_maxScroll);
        _fling *= Mathf.Exp(-6.7f*(float)delta);
        if (_scroll <= 0 || _scroll >= _maxScroll) _fling = 0;
        QueueRedraw();
    }

    private bool SlideBook(int id,char phase,Vector2 at)
    {
        if (id==_swipe)
        {
            if (phase=='m')
            {
                if (!_sliding && at.DistanceTo(_downPoint)>6) { _sliding=true; _presses.Remove(id); }
                if (_sliding)
                {
                    float delta = _lastPoint.Y-at.Y;
                    _scroll = Mathf.Clamp(_scroll+delta,0,_maxScroll);
                    _fling = Mathf.Clamp(delta / (float)Math.Max(Now-_lastSlide,.015),-1250,1250);
                    _lastSlide = Now;
                    _lastPoint = at;
                    QueueRedraw();
                }
                return true;
            }
            if (phase is 'c' or 'u')
            {
                _swipe=-1;
                if (phase=='c' || Now-_lastSlide>.1) _fling=0;
                bool consumed = _sliding;
                _sliding = false;
                return consumed;
            }
        }
        if (phase=='d')
        {
            if (_swipe>=0) return true;
            _fling=0;
            if (_well.HasPoint(at))
            {
                _swipe=id;
                _sliding=false;
                _lastSlide=Now;
                _lastPoint = _downPoint = at;
            }
        }
        return false;
    }
}
