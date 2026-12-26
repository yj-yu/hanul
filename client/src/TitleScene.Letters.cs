using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class TitleScene
{
    private Control? _letterPicker;
    // Keep slot keys stable even when a book, or its second half, isn't installed.
    private sealed record StoryBook(string Tab, string Label, Control List, Control Picture, int Start, int Count, int Columns);
    private readonly Dictionary<int, Button> _letterChoices = new();
    private StoryBook? _activeBook;
    private int _letterIndex;
    private Action<int>? _previewLetter;
    private Action? _changeBook;
    private bool _startingLetter;

    private void OpenLetterPicker()
    {
        if (_layer is null || _letterPicker != null)
            return;
        GameAudio.Play("bookOpen", -6f, 100);
        SaveSlots.LetterSession = true;
        var latest = SaveSlots.Latest();
        var shade = new ColorRect { Name = "LetterPicker", Color = new Color(UiPalette.Void, .73f),
            Size = new Vector2(Width, Height), MouseFilter = Control.MouseFilterEnum.Stop };
        _layer.AddChild(shade);
        _letterPicker = shade;
        var card = Widgets.Panel("panel_title", new Vector2(35, 36), new Vector2(570, 288));
        shade.AddChild(card);
        bool letters = SaveSlots.HasLetterStories;
        bool watch = SaveSlots.HasWatchStories;
        bool testimony = SaveSlots.HasTestimonyStories;
        if (!letters && !watch && !testimony)
        {
            CloseLetterPicker();
            return;
        }
        var title = Widgets.Text("", TextStyle.Heading, new Vector2(20, 16), color: UiPalette.GoldHi);
        card.AddChild(title);
        var picture = new LetterMiniature { Position = new Vector2(20, 46) };
        var visit = new VisitMiniature { Position = picture.Position };
        var folio = new WitnessFolio { Position = picture.Position };
        var description = Widgets.Text("", TextStyle.Small, new Vector2(20, 151), new Vector2(156, 65), UiPalette.Cream);
        description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        card.AddChild(description);
        card.AddChild(new ColorRect { Color = UiPalette.GoldLo, Position = new Vector2(191, 19), Size = new Vector2(1, 250) });
        var correspondence = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        var households = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        var accounts = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        card.AddChild(correspondence);
        card.AddChild(households);
        card.AddChild(accounts);
        card.AddChild(picture);
        card.AddChild(visit);
        card.AddChild(folio);
        correspondence.Visible = households.Visible = accounts.Visible = false;
        picture.Visible = visit.Visible = folio.Visible = false;
        bool epilogue = Enumerable.Range(SaveSlots.LetterCount + 4, SaveSlots.WatchCount - 4).Any(SaveSlots.HasLetterStory);
        List<StoryBook> books = new();
        if (letters)
            books.Add(new("LetterTab", Loc.T("나루를 건넌 안부"), correspondence, picture, 0, SaveSlots.LetterCount, 2));
        if (watch)
            books.Add(new("WatchTab", Loc.T("두 집의 당번"), households, visit, SaveSlots.LetterCount,
                epilogue ? SaveSlots.WatchCount : 4, epilogue ? 2 : 1));
        if (testimony)
            books.Add(new("TestimonyTab", Loc.T("다섯 자리"), accounts, folio, SaveSlots.TestimonyStart, SaveSlots.TestimonyCount, 1));
        bool tabs = books.Count > 1;
        int top = tabs ? 48 : 16;
        int gap = tabs ? 92 : 109;
        correspondence.AddChild(Widgets.Text(Loc.T("편지와 청원"), TextStyle.Heading, new Vector2(208, top), color: UiPalette.GoldHi));
        correspondence.AddChild(Widgets.Text(Loc.T("자정 직전의 두 갈래"), TextStyle.Heading, new Vector2(208, top + gap), color: UiPalette.GoldHi));
        if (epilogue)
        {
            households.AddChild(Widgets.Text(Loc.T("매나루의 첫 휴가"), TextStyle.Heading, new Vector2(208, top), color: UiPalette.GoldHi));
            households.AddChild(Widgets.Text(Loc.T("갈라진 두 집의 기록"), TextStyle.Heading, new Vector2(208, top + gap), color: UiPalette.GoldHi));
        }
        else if (!tabs)
            households.AddChild(Widgets.Text(Loc.T("매나루의 첫 휴가"), TextStyle.Heading, new Vector2(208, 16), color: UiPalette.GoldHi));
        var note = Widgets.Text(Loc.T("여기서 시작한 유세는 따로 저장됩니다."), TextStyle.Small,
            new Vector2(208, 243), new Vector2(176, 30), UiPalette.Jade);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        card.AddChild(note);

        (string Name, LetterScene Scene, string Description)[] pages =
        [
            (Loc.T("국경 너머"), LetterScene.Message, Loc.T("흰별새벽이 다른 나라에 임관했다. 간병인의 안부를 전할까, 마을을 위해 청원할까?")),
            (Loc.T("한 마을의 이웃"), LetterScene.Road, Loc.T("옛 길벗은 매나루에, 나는 바람재에 있다. 청원이 통하면 부대를 직접 데려가야 한다.")),
            (Loc.T("길 위의 편지"), LetterScene.Road, Loc.T("이미 떠난 전령을 따라간다. 계속 기다리기를 눌러 국경 너머의 답장을 기다리자.")),
            (Loc.T("사흘의 허가장"), LetterScene.Court, Loc.T("군량 하루치로 마을에 밥상을 차릴까? 직접 결정하고 골목에서 매마루늘을 만나 보자.")),
            (Loc.T("부치지 않은 편지"), LetterScene.Visit, Loc.T("편지를 보내지 않은 날의 뒷이야기. 3으로 자정을 넘기고 Z로 매마루늘의 기록을 찾자.")),
            (Loc.T("먼저 온 두 냥"), LetterScene.Reply, Loc.T("안부를 부치고 여드레가 흘렀다. 3으로 자정을 넘긴 뒤 Z를 열어 5번과 비교해 보자.")),
            (Loc.T("솥을 걸었던 밤"), LetterScene.Visit, Loc.T("군량을 나눈 뒤 맞은 한겨울이다. 3으로 자정을 넘기고 두 사람의 소식을 살피자.")),
            (Loc.T("허가장을 돌려준 밤"), LetterScene.Oath, Loc.T("군량을 남긴 또 하나의 겨울. 3으로 자정을 넘기고 매나루 골목에 들러 보자.")),
        ];
        (string Name, string Tag, VisitScene Scene, string Description)[] watches =
        [
            (Loc.T("두 집의 보따리"), Loc.T("당번을 정하기 전"), VisitScene.Bundles,
                Loc.T("매나루의 두 벗은 배우자와 떨어져 산다. 한집이 만나는 동안 누가 관아를 지킬까?")),
            (Loc.T("의형제의 몫"), Loc.T("벗이 당번을 선 날"), VisitScene.Reunion,
                Loc.T("의형제 한 명이 자기 차례를 양보했다. 매나루 골목에서 먼저 만난 부부를 찾아보자.")),
            (Loc.T("내가 남은 날"), Loc.T("첫 번째 부부"), VisitScene.Ferry,
                Loc.T("내가 당번을 맡았다. 부부가 헤어질 때까지 자리를 지키면 다음 집도 만날 수 있다.")),
            (Loc.T("다음 배가 닿다"), Loc.T("두 번째 부부"), VisitScene.Reunion,
                Loc.T("약속을 지켜 두 번째 집도 만났다. 골목에 들러 두 사람의 이야기를 들어보자.")),
            (Loc.T("배를 못 탄 사람"), "", VisitScene.Empty,
                Loc.T("배웅 전에 떠난 장수. 소년의 일은 Esc로 미루고 바람재 성문에서 두 사람의 말을 듣자.")),
            (Loc.T("지킨 약속의 가을"), "", VisitScene.Reunion,
                Loc.T("두 집이 만난 뒤의 가을. 3으로 자정을 넘기고 Z를 열어 옛 길벗의 소식을 찾자.")),
            (Loc.T("떠난 장수의 가을"), "", VisitScene.Bundles,
                Loc.T("배를 놓친 집은 어떻게 됐을까? 3으로 자정을 넘기고 Z로 옛 길벗의 기록을 보자.")),
            (Loc.T("바람재의 겨울"), "", VisitScene.Ferry,
                Loc.T("출정한 장수가 그대로 바람재에 남았다. 3으로 교전을 기다린 뒤 Enter로 성을 지키자.")),
        ];
        (string Name, string Tag, string Description)[] testimonyPages =
        [
            (Loc.T("죽 다섯 그릇"), Loc.T("중상병에게 끓여 준 죽"),
                Loc.T("일흔둘을 데려오겠다고 약속했다. 열여섯이 돌아왔다. 나는 다친 다섯에게 죽을 끓였다.")),
            (Loc.T("장터로 간 쌀"), Loc.T("바람재에 나눈 열여섯 인분"),
                Loc.T("살아 돌아온 병사 하나에 한 그릇씩. 나는 그 열여섯 그릇을 바람재 장터에 보탰다.")),
            (Loc.T("남겨 둔 군량"), Loc.T("행군을 위해 아낀 하루치"),
                Loc.T("나는 다음 행군을 위해 군량을 남겼다. 증인도 그날의 내 결정을 기억할까?")),
            (Loc.T("흰뫼의 두 깃발"), "",
                Loc.T("3번에서 간병을 마치고 떠난 길이다. Esc로 길가의 일을 미루고 3으로 달려 보자.")),
            (Loc.T("한발 늦은 출정"), "",
                Loc.T("같은 부대가 조금 늦게 떠났다. Esc를 누르고 3으로 달려 보자. 누가 먼저 닿을까?")),
        ];
        Button Chapter(int i, string name)
        {
            int y = top + gap * (i / 4) + (tabs ? 20 : 27) + (tabs ? 33 : 36) * (i / 2 % 2);
            return Widgets.Button($"{i + 1}    {name}", new Vector2(208 + 174 * (i % 2), y),
                new Vector2(168, tabs ? 28 : 30), padding: 5);
        }
        static void AddTag(Button button, string text, int x, int y)
        {
            // Style before setting the text. The default font's minimum width can otherwise
            // push right-aligned English captions past the edge of the button.
            var tag = Widgets.Text("", TextStyle.Small, new Vector2(x, y), new Vector2(328 - x, 15),
                UiPalette.Jade, HorizontalAlignment.Right);
            tag.ClipText = true;
            tag.Text = text;
            button.AddChild(tag);
        }
        for (int i = 0; i < pages.Length; i++)
            AddStory(correspondence, Chapter(i, pages[i].Name), i, $"LetterStart{i + 1}");
        for (int i = 0; i < watches.Length; i++)
        {
            if (epilogue)
            {
                AddStory(households, Chapter(i, watches[i].Name), SaveSlots.LetterCount + i, $"WatchStart{i + 1}");
                continue;
            }
            if (i >= 4) break;
            var button = Widgets.Button($"{i + 1}    {watches[i].Name}", new Vector2(208, 52 + 45 * i),
                new Vector2(342, 36), padding: 8);
            AddTag(button, watches[i].Tag, 174, 11);
            AddStory(households, button, SaveSlots.LetterCount + i, $"WatchStart{i + 1}");
        }
        accounts.AddChild(Widgets.Text(Loc.T("매나루의 자정"), TextStyle.Heading, new Vector2(208, top), color: UiPalette.GoldHi));
        accounts.AddChild(Widgets.Text(Loc.T("1~3은 자정의 증언이다. 3으로 시간을 보내자."),
            TextStyle.Small, new Vector2(208, top + 20), color: UiPalette.Cream));
        bool road = Enumerable.Range(SaveSlots.TestimonyStart + 3, 2).Any(SaveSlots.HasLetterStory);
        for (int i = 0; i < testimonyPages.Length; i++)
        {
            bool onRoad = i >= 3;
            var page = testimonyPages[i];
            var pos = onRoad ? new Vector2(208 + 174 * (i - 3), top + 150)
                : new Vector2(208, top + 40 + (road ? 36 : 46) * i);
            var size = onRoad ? new Vector2(168, 32) : new Vector2(342, road ? 31 : 38);
            var button = Widgets.Button($"{i + 1}    {page.Name}", pos, size, padding: 8);
            if (!onRoad) AddTag(button, page.Tag, 154, road ? 8 : 12);
            AddStory(accounts, button, SaveSlots.TestimonyStart + i, $"TestimonyStart{i + 1}");
            button.Visible = !onRoad || road;
        }
        ColorRect? activeTab = null;
        int tabStep = 348 / books.Count;
        int currentBook = books.Count - 1;
        if (tabs)
        {
            for (int i = 0; i < books.Count; i++)
            {
                int index = i;
                var tab = Widgets.Button(books[i].Label, new Vector2(208 + i * tabStep, 13), new Vector2(tabStep - 6, 26), padding: 4);
                tab.Name = books[i].Tab;
                tab.Pressed += () => OpenBook(index);
                card.AddChild(tab);
            }
            activeTab = new ColorRect { Color = UiPalette.Gold, Size = new Vector2(tabStep - 10, 2), MouseFilter = Control.MouseFilterEnum.Ignore };
            card.AddChild(activeTab);
            card.AddChild(Widgets.Text(Loc.T("Tab   이야기 전환"), TextStyle.Small, new Vector2(20, 220), color: UiPalette.GoldHi));
            _changeBook = () => OpenBook((currentBook + books.Count - 1) % books.Count);
        }
        var back = Widgets.Button(Loc.T("돌아가기"), new Vector2(20, 242), new Vector2(156, 26));
        back.Name = "LetterBack";
        back.Pressed += CloseLetterPicker;
        card.AddChild(back);
        var resume = Widgets.Button(Loc.T("이 이야기 이어하기"), new Vector2(389, 242), new Vector2(161, 26), primary: true, small: true, padding: 4);
        resume.Name = "LetterResume";
        resume.Disabled = latest == null;
        resume.Pressed += () => { if (latest != null) StartLetter(latest.Key); };
        card.AddChild(resume);

        void AddStory(Control parent, Button button, int index, string name)
        {
            button.Name = name;
            button.Alignment = HorizontalAlignment.Left;
            button.Disabled = !SaveSlots.HasLetterStory(index);
            button.MouseEntered += () => { if (parent.Visible && !button.Disabled) Preview(index); };
            button.Pressed += () => StartLetter(SaveSlots.LetterKey(index));
            _letterChoices.Add(index, button);
            parent.AddChild(button);
        }

        void OpenBook(int next)
        {
            currentBook = next;
            var book = books[next];
            _activeBook = book;
            foreach (var entry in books)
                entry.Picture.Visible = entry.List.Visible = entry == book;
            if (activeTab != null)
                activeTab.Position = new Vector2(210 + next * tabStep, 40);
            for (int index = book.Start; index < book.Start + book.Count; index++)
                if (!_letterChoices[index].Disabled)
                {
                    Preview(index);
                    break;
                }
        }

        void Preview(int index)
        {
            _letterIndex = index;
            if (index < SaveSlots.LetterCount)
            {
                title.Text = tabs ? pages[index].Name : Loc.T("나루를 건넌 안부");
                picture.Scene = pages[index].Scene;
                description.Text = pages[index].Description;
            }
            else if (index < SaveSlots.TestimonyStart)
            {
                var page = watches[index - SaveSlots.LetterCount];
                title.Text = tabs || epilogue ? page.Name : Loc.T("두 집의 당번");
                visit.Scene = page.Scene;
                description.Text = page.Description;
            }
            else
            {
                int meal = index - SaveSlots.TestimonyStart;
                title.Text = testimonyPages[meal].Name;
                folio.Meal = meal;
                description.Text = testimonyPages[meal].Description;
            }
            foreach (var (i, button) in _letterChoices)
            {
                int padding = i >= SaveSlots.TestimonyStart || i >= SaveSlots.LetterCount && !epilogue ? 8 : 5;
                button.AddThemeStyleboxOverride("normal", UiKit.Box(i == index ? "button_hover" : "button", padding));
                button.AddThemeColorOverride("font_color", i == index ? UiPalette.GoldHi : UiPalette.Cream);
            }
        }
        _previewLetter = Preview;
        OpenBook(currentBook);
    }

    private void PickLetterKey(Key key)
    {
        if (_activeBook is not { } book)
            return;
        int start = book.Start, count = book.Count;
        if (key == Key.Escape)
            CloseLetterPicker();
        else if (key == Key.Tab)
            _changeBook?.Invoke();
        else if (key is >= Key.Key1 and <= Key.Key8)
        {
            int number = (int)key - (int)Key.Key1;
            if (number < count && !_letterChoices[start + number].Disabled)
                StartLetter(SaveSlots.LetterKey(start + number));
        }
        else if (key is Key.Enter or Key.KpEnter or Key.Space)
            StartLetter(SaveSlots.LetterKey(_letterIndex));
        else if (key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            int columns = book.Columns;
            int change = key switch { Key.Up => -columns, Key.Down => columns, Key.Left => -1, _ => 1 };
            for (int step = 1; step < count; step++)
            {
                int next = start + (_letterIndex - start + step * change + count * 2) % count;
                if (!_letterChoices[next].Disabled)
                {
                    _previewLetter?.Invoke(next);
                    break;
                }
            }
        }
    }

    private void StartLetter(string key)
    {
        if (_startingLetter || _letterPicker == null)
            return;
        _startingLetter = true;
        if (CampaignScene.LoadInto(ContentDatabase.LoadDirectory(ContentPaths.Resolve()), key, GetTree()) is { } problem)
        {
            _startingLetter = false;
            _menu?.Toast(problem, bad: true);
        }
    }

    private void CloseLetterPicker()
    {
        if (_startingLetter)
            return;
        _letterPicker?.QueueFree();
        _letterPicker = null;
        _previewLetter = null;
        _changeBook = null;
        _activeBook = null;
        _letterChoices.Clear();
        SaveSlots.LetterSession = false;
    }
}
