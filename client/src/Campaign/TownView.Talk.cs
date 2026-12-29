using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client.Campaign;

/// <summary>
/// Street talk: every townsperson has a name and a trade, stops when spoken to and answers in a speech bubble (a
/// greeting, then news heard in this town, an old tale, the way to a building, talk of the festival, the hour, the
/// season or the hero's renown, all from the <see cref="ChatterDef"/> content), and passers-by let fall a word now and
/// then. Presentation only: nothing said changes the world.
/// </summary>
public sealed partial class TownView
{
    private const float ChatReach = 34f;
    private const int MaxBarks = 3;
    private const float AmbientCaptionWidth = 150f;
    private const int FamousAt = 40;

    private static int _serials;

    private readonly List<string> _chatLines = new();
    private readonly List<Bark> _barks = new();
    private readonly Dictionary<int, Memory> _calledWatches = new();
    private readonly List<Rect2> _ambientBubbleBounds = new(MaxBarks);
    private (Npc Target, int Tick, string Language, bool Working)? _npcActionStamp;
    private string _npcActionText = string.Empty;
    private Npc? _chatNpc;
    private int _chatIndex;
    private float _chatShown;
    private float _nextBark = 2f;
    private (int Region, string Topic)? _heardMemorial;
    private Font? _font;
    private int _fontSize = 11;

    /// <summary>True while a townsperson is talking to the hero.</summary>
    private bool Chatting => _chatNpc is not null;

    private void UpdateNpcActionCaption()
    {
        if (_nearNpc is not { } npc || Chatting || InnOpen || Card.Visible)
        {
            _townActionCaption!.Hide();
            return;
        }

        var stamp = (npc, _run!.World.Tick, Loc.Language, npc.PaidMarketShift);
        if (_npcActionStamp != stamp)
        {
            _npcActionStamp = stamp;
            string name = _run.World.CharacterById(npc.Id)?.Shown() ?? FolkLabel(npc);
            _npcActionText = npc.PaidMarketShift ? Loc.F("{0} (장터 근무 중)", name) : name;
        }

        (Npc Guest, Placed Door)? invitation = null;
        string action = _npcActionText;
        if (GuestDoor is { } door && TownDoorName(door) is { } nameAtDoor)
        {
            invitation = (npc, door);
            action += Loc.IsEnglish ? $"\nEnter {nameAtDoor} together" : $"\n함께 {nameAtDoor} 들어가기";
        }
        PlaceTownAction(action, ToView(npc.Position) + new Vector2(0f, 5f),
            keyed: true, below: true, post: invitation.HasValue, invitation: invitation);
    }

    // ---------------------------------------------------------------- who they are

    /// <summary>The name a townsperson goes by, made once from the town's culture.</summary>
    private string FolkName(Npc npc)
    {
        npc.Name ??= FolkGivenName(_run!.World, _region, npc.Culture, npc.Serial);
        return LocalFolkName(npc.Name, npc.Culture);
    }

    private static string FolkGivenName(CampaignWorld world, int town, ContentId culture, int serial)
    {
        var random = new DeterministicRandom(world.Seed * 131 + (ulong)(town * 977) + (ulong)serial * 7919);
        return PersonNames.Given(world.Content.GetCulture(culture), random);
    }

    private static string LocalFolkName(string name, ContentId culture) =>
        Loc.IsEnglish ? NameRoman.Romanize(name, culture.ToString()) : name;

    /// <summary>The townsfolk look id (farmer, monk…), or "watch" for the night watch.</summary>
    private string TradeOf(Npc npc) => npc.Role == NpcRole.Watch ? "watch" : FolkTrade(_sprites, npc.Look);

    private static string FolkTrade(UnitSprites? sprites, int look) =>
        sprites != null && (uint)look < (uint)sprites.FolkLooks.Count ? sprites.FolkLooks[look].Id : "youth";

    private static string TradeWord(string trade) => trade switch
    {
        "farmer" => Loc.T("농부"),
        "farmwife" => Loc.T("아낙"),
        "merchant" => Loc.T("장사치"),
        "scholar" => Loc.T("선비"),
        "monk" => Loc.T("스님"),
        "elder" => Loc.T("노인"),
        "lady" => Loc.T("아씨"),
        "porter" => Loc.T("짐꾼"),
        "maid" => Loc.T("하녀"),
        "watch" => Loc.T("순라꾼"),
        _ => Loc.T("젊은이"),
    };

    /// <summary>"Farmer Dolsoe": the trade and the name, as the town knows them.</summary>
    private string FolkLabel(Npc npc) => FolkLabel(TradeOf(npc), FolkName(npc));
    private static string FolkLabel(string trade, string name) => Loc.F("{0} {1}", TradeWord(trade), name);

    // The road knows the household's town and slot. Reuse its street name
    // without creating a second NPC or advancing the street's random stream.
    internal static string SearchNeighbourLabel(CampaignWorld world, int town, SearchNeighbour neighbour, UnitSprites sprites)
    {
        var culture = world.RegionData(town).Culture;
        string name = FolkGivenName(world, town, culture, neighbour.Serial);
        return FolkLabel(FolkTrade(sprites, neighbour.Look), LocalFolkName(name, culture));
    }

    // ---------------------------------------------------------------- talking

    private string? FirstHomecomingGreeting(Npc npc)
    {
        if (npc.Id < 0 || npc.Talked != 0 || _run?.Hero is not { } hero)
            return null;
        if (RecentKitchenWatch(_run, npc.Id) is { } watch)
        {
            if (watch.Region == watch.Value && _run.World.RememberedPledge(npc.Id, hero.Id) is { } oath && oath.Region == watch.Region)
                return oath.Kind == MemoryKind.WitnessedBattlePledgeKept
                    ? Loc.T("장수님은 약속도 지키고 우리 밥까지 챙겨 주셨지요. 이번엔 제가 관아 마루에 자리를 펴고 다친 분들 곁을 지켰어요.")
                    : Loc.T("약속을 어기신 건 아직 서운해요. 그래도 우리와 밥을 나눈 분들을 문밖에 둘 순 없어 관아 마루에 자리를 폈어요.");
            string source = _run.RegionName(watch.Region);
            string town = _run.RegionName(watch.Value);
            return ReceivedMeal(_run, npc.Id, watch.Region).HasValue
                ? Loc.F("{0}에서 받은 밥 한 그릇을 잊지 못했어요. {1}에선 제가 한 시간 동안 다친 병사 곁을 지켰지요.", source, town)
                : Loc.F("{0}에서 군량을 나누셨다지요? 그 얘길 듣고 {1}에서 한 시간 동안 다친 병사 곁을 지켰어요.", source, town);
        }
        if (SoulText.PledgeGreeting(_run, npc.Id, hero.Id) is { } witnessed)
            return witnessed;
        return ReceivedMeal(_run, npc.Id) is { } meal
            ? Loc.F("{0}에서 군량을 나눠 주시던 날 기억하세요? {1} 덕에 제 몫도 한 그릇 받았어요.",
                _run.RegionName(meal.Region), _run.PersonName(meal.Value)) : null;
    }

    /// <summary>Stops a townsperson and has them say their piece: a greeting, then one or two things they know.</summary>
    private void StartChat(Npc npc, string? pledge = null)
    {
        EndChat();
        npc.Talked++;
        string trade = TradeOf(npc);
        Character? hero = _run!.World.CharacterById(_run.HeroId);
        bool famous = hero is not null && hero.Fame >= FamousAt;
        if (npc.Talked > 2 && (npc.Id < 0 || pledge == null))
        {
            AddLines("farewell", trade, npc);
        }
        else
        {
            if (pledge is not null)
            {
                if (RecentKitchenWatch(_run, npc.Id) is { } watch)
                    _calledWatches[npc.Id] = watch;
                _chatLines.Add(pledge);
            }
            bool personalGreeting = pledge is not null || (npc.Talked == 1 && (AddSiblingLessonGreeting(npc, hero) || AddHouseSupportGreeting(npc, hero)));
            if (npc.Talked == 1 && !personalGreeting)
            {
                if (!AddLines(famous && _rng.Next(3) > 0 ? "famous" : hero is { Fame: < 5 } && _rng.Next(3) == 0 ? "stranger" : "greeting", trade, npc))
                {
                    AddLines("greeting", trade, npc);
                }
            }

            if (!personalGreeting && (npc.Talked != 1 || npc.Role == NpcRole.Watch ||
                (!AddMarketReliefWitness(npc) && !AddCrisisWitness(trade) && !AddMemorialWitness(trade, npc)
                    && !AddMarketMovementWitness(npc) && !AddWaitingRefugeeWitness(npc) && !AddMarketWorkWitness(npc))))
            {
                string topic = PickTopic(npc, trade);
                if (!AddLines(topic, trade, npc))
                {
                    AddLines("trade", trade, npc);
                }
            }
        }

        if (_chatLines.Count == 0)
        {
            return;
        }

        _chatNpc = npc;
        _chatIndex = 0;
        _chatShown = 0;
        // An errand already owns its route and waits here until the conversation ends.
        if (!OnOrdinaryRoute(npc) || npc.Role != NpcRole.Folk || npc.PaidMarketShift) npc.Path.Clear();
        npc.Wait = 999f;
        npc.FaceAlong(_hero - npc.Position);
        FaceHero(npc.Position - _hero);
        ClearWalk();
        GameAudio.Play("select_001", -14f, 150);
    }

    private bool AddHouseSupportGreeting(Npc npc, Character? hero)
    {
        CampaignRun run = _run!;
        if (hero is null || run.World.CharacterById(npc.Id) is not { } resident
            || SoulText.HouseSupportGreeting(run, resident, hero) is not { } greeting)
            return false;

        _chatLines.Add(greeting);
        return true;
    }

    private bool AddSiblingLessonGreeting(Npc npc, Character? hero)
    {
        CampaignWorld world = _run!.World;
        if (hero is null || world.CharacterById(npc.Id) is not { } relative
            || (world.PendingSiblingLesson(relative, hero) ?? world.SharedSiblingLesson(relative, hero)) is not { } lesson
            || !hero.IsAdultAt(world.Day, world.DaysPerYear) || !relative.IsAdultAt(world.Day, world.DaysPerYear))
            return false;

        _chatLines.Add(SoulText.SiblingLessonGreeting(world, relative, hero, lesson));
        if (relative.RelationWith(hero.Id) < 0)
            return true;

        if (lesson.Reunion == SiblingReunionChoice.SeekCounsel)
            _chatLines.Add(Loc.T("지난번에 말한 일은 좀 나아졌어? 가는 길에 잠깐 앉았다 가도 돼."));
        else if (lesson.Reunion == SiblingReunionChoice.WorkTogether)
            _chatLines.Add(Loc.T("다시 손을 맞춰 보니 어릴 때보다 제법 잘하던데. 다음에도 같이 하자."));
        else if (lesson.Reunion == SiblingReunionChoice.RememberOnRoad)
            _chatLines.Add(Loc.T("길에서 잠깐 만났던 날 있잖아. 그 뒤로 한동안 어릴 적 생각이 나더라."));
        else if (lesson.Reunion == SiblingReunionChoice.Remember)
            _chatLines.Add(Loc.T("네가 먼저 그날 얘길 꺼내 줘서 좋았어. 나도 오래 기억하고 있었거든."));
        return true;
    }

    private Memory? RecentMarketAidWitness(int person)
    {
        CampaignRun run = _run!;
        return run.World.RecentMarketReliefWitness(person, _region, run.HeroId)
            ?? run.World.RecentMarketReliefWitness(person, _region);
    }

    private bool AddMarketReliefWitness(Npc npc)
    {
        if (RecentMarketAidWitness(npc.Id) is not { } memory)
        {
            return false;
        }

        _chatLines.Add(SoulText.MarketReliefGreeting(memory, _run!.HeroId));
        return true;
    }

    private bool AddMarketMovementWitness(Npc npc)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        if (world.SoulOf(npc.Id) is not { } resident)
        {
            return false;
        }

        for (int i = resident.Memories.Count - 1; i >= 0; i--)
        {
            Memory memory = resident.Memories[i];
            if (world.Day - memory.Day > CampaignWorld.RoadReportRecentDays)
            {
                break;
            }

            if (memory.Kind == MemoryKind.ReturnedAfterMarketRecovery && memory.Region == _region)
            {
                _chatLines.Add(memory.Other >= 0 && memory.Other == run.Hero?.Id
                    ? Loc.T("알려 주신 길 덕분에 무사히 집으로 돌아왔어요.")
                    : Loc.T("장터에 다시 먹을 것이 들어온다는 소식을 듣고 집으로 돌아왔어요."));
                return true;
            }

            if (memory.Kind == MemoryKind.DisplacedByMarketHunger && memory.Value == _region
                && (uint)memory.Region < (uint)world.RegionCount)
            {
                int home = memory.Region;
                bool campOnHomeRoad = world.WayBetween(_region, home) is >= 0 and var way
                    && world.Ways[way].Camp > 0
                    && world.TradeWarClosureBetween(_region, home) == WartimeTradeClosure.None
                    && world.CityAt(home) is { Peril: 0 }
                    && world.MarketFoodAt(home).HasRoomToFeedReturnees;
                _chatLines.Add(Loc.F(campOnHomeRoad
                    ? "{0} 장터에 먹을 게 다시 들어왔지만 바로 가는 길에 산적이 있어요."
                    : "{0}에 먹을 게 떨어져 이리로 피란 왔어요.", run.RegionName(home)));
                return true;
            }
        }
        return false;
    }
    private bool AddWaitingRefugeeWitness(Npc npc)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        if (world.CharacterById(npc.Id) is not { } resident || world.RefugeeWaitingForHomeRoad(resident) is not (>= 0 and var home))
        {
            return false;
        }

        _chatLines.Add(Loc.F("{0} 사정이 나아졌다더군요. 돌아갈 길이 열리면 떠날 거예요.", run.RegionName(home)));
        return true;
    }

    private bool AddMarketWorkWitness(Npc npc)
    {
        CampaignWorld world = _run!.World;
        if (world.CharacterById(npc.Id) is not { } resident)
        {
            return false;
        }

        if (world.ActiveMarketPartnerOf(resident) is int partnerId && world.CharacterById(partnerId) is { } partner)
        {
            bool workedTogetherBefore = world.SoulOf(resident.Id)?.Memories.Any(memory =>
                memory.Kind == MemoryKind.SharedMarketShift && memory.Other == partner.Id && memory.Region == _region
                && world.Day - memory.Day is > 0 and <= 7) == true;
            _chatLines.Add(Loc.F(workedTogetherBefore
                ? "지난번에 이어 오늘도 {0} 장터 짐을 나르고 있어요."
                : "오늘은 {0} 장터 짐을 나르기로 했어요.", PeopleText.With(partner.Shown())));
            return true;
        }

        if (world.SoulOf(resident.Id) is { } soul)
        {
            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory memory = soul.Memories[i];
                if (world.Day - memory.Day > 7)
                {
                    break;
                }

                if (memory.Kind == MemoryKind.SharedMarketShift && memory.Region == _region
                    && world.CharacterById(memory.Other) is { } coworker)
                {
                    _chatLines.Add(Loc.F("며칠 전 {0} 여기서 짐을 날라 은 {1}냥을 벌었어요.",
                        PeopleText.With(coworker.Shown()), memory.Value));
                    return true;
                }
            }
        }
        return false;
    }

    private string? MemorialTopic() => _run!.World.HauntOf(_region) switch
    {
        { Bloom: > 0 } => "memorial_bloom",
        { Spirits: >= CampaignWorld.HauntedAt } => "restless_dead",
        _ => null,
    };

    private bool AddMemorialWitness(string trade, Npc npc)
    {
        if (MemorialTopic() is not { } topic || _heardMemorial == (_region, topic) || !AddLines(topic, trade, npc))
        {
            return false;
        }

        _heardMemorial = (_region, topic);
        return true;
    }

    /// <summary>What a townsperson has to talk about now, weighed by who they are and what is going on.</summary>
    private string PickTopic(Npc npc, string trade)
    {
        CampaignWorld world = _run!.World;
        var topics = new List<(string Topic, int Weight)>();
        if (npc.Role == NpcRole.Watch)
        {
            return "night";
        }

        if (_festival is not null)
        {
            topics.Add((_festivalEve ? "eve" : "festival", 6));
        }

        if (world.RumoursHeardAt(_region, 6).Count > 0)
        {
            topics.Add(("rumour", trade is "merchant" or "porter" or "maid" or "farmwife" ? 7 : 4));
        }

        if (LegendCount() > 0)
        {
            topics.Add(("legend", trade is "elder" or "monk" or "scholar" ? 8 : trade == "youth" ? 3 : 0));
        }

        topics.Add(("directions", 2));
        topics.Add(("trade", 3));
        topics.Add((HourTopic(), 3));
        if (world.CurrentSeason?.Id is { } season)
        {
            topics.Add((season, 2));
            topics.Add((season == "winter" ? "snow" : "rain", season is "winter" or "summer" ? 1 : 0));
        }

        topics.Add(("lord", 1));
        topics.Add(("war", 1));
        int total = topics.Sum(t => t.Weight);
        int roll = _rng.Next(Math.Max(1, total));
        foreach ((string topic, int weight) in topics)
        {
            if ((roll -= weight) < 0)
            {
                return topic;
            }
        }

        return "trade";
    }

    private string HourTopic()
    {
        float hour = Hour;
        return Daylight.IsNight(hour) ? "night" : hour < 10f ? "morning" : hour < 17f ? "day" : "evening";
    }

    /// <summary>Adds the lines of a piece of talk on the topic that this townsperson would say; false when there is none.</summary>
    private bool AddLines(string topic, string trade, Npc npc)
    {
        ChatterDef? pick = PickChatter(topic, trade, npc, bark: false);
        if (pick is null)
        {
            return false;
        }

        var words = Words(npc);
        foreach (LocalizedText line in pick.Lines)
        {
            _chatLines.Add(SoulText.Fill(line.Local(), key => words.TryGetValue(key, out string? w) ? w : null));
        }

        return true;
    }

    private ChatterDef? PickChatter(string topic, string trade, Npc npc, bool bark)
    {
        CampaignWorld world = _run!.World;
        ContentId culture = npc.Culture;
        bool watch = npc.Role == NpcRole.Watch;
        var fits = new List<ChatterDef>();
        int total = 0;
        foreach (ChatterDef c in world.Content.Chatter)
        {
            if (c.Topic != topic || (bark && !c.Bark) || (c.Watch && !watch) || (c.Roles.Count > 0 && !c.Roles.Contains(trade)) || (c.Cultures.Count > 0 && !c.Cultures.Contains(culture)))
            {
                continue;
            }

            // Lines that need news or a tale only fit when there is one to tell.
            if ((c.Topic == "rumour" && world.RumoursHeardAt(_region, 6).Count == 0) || (c.Topic == "legend" && LegendCount() == 0) || (c.Topic is "festival" or "eve" && _festival is null))
            {
                continue;
            }

            fits.Add(c);
            total += c.Weight * (c.Roles.Count > 0 ? 3 : 1);
        }

        if (fits.Count == 0)
        {
            return null;
        }

        int roll = _rng.Next(total);
        foreach (ChatterDef c in fits)
        {
            if ((roll -= c.Weight * (c.Roles.Count > 0 ? 3 : 1)) < 0)
            {
                return c;
            }
        }

        return fits[^1];
    }

    private int LegendCount() => _run!.World.LoreDefs.Count(IsTale);

    private static bool IsTale(LoreDef lore) => lore.Category is LoreCategory.Folktale or LoreCategory.Legend or LoreCategory.Mystery or LoreCategory.Figure;

    /// <summary>The words street talk is filled with, for this townsperson at this moment.</summary>
    private Dictionary<string, string> Words(Npc npc)
    {
        CampaignWorld world = _run!.World;
        var words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["town"] = _run.RegionName(_region),
            ["hero"] = _run.PersonName(_run.HeroId),
        };
        int owner = world.Regions[_region].Owner;
        words["lord"] = world.GovernorOf(_region)?.Shown() ?? (owner >= 0 ? world.RulerOf(owner)?.Shown() : null) ?? _run.FactionName(owner);
        if (_festival is not null)
        {
            words["festival"] = _festival.Names.Local();
        }

        List<Rumour> rumours = world.RumoursHeardAt(_region, 6);
        if (rumours.Count > 0)
        {
            words["rumour"] = SoulText.Rumour(_run, rumours[_rng.Next(rumours.Count)]);
        }

        // Folktales are what townsfolk tell best; the codex's legends and mysteries come up now and then.
        var folk = world.LoreDefs.Where(l => l.Category == LoreCategory.Folktale).ToList();
        var tales = folk.Count > 0 && _rng.Next(3) > 0 ? folk : world.LoreDefs.Where(IsTale).ToList();
        if (tales.Count > 0)
        {
            LoreDef tale = tales[_rng.Next(tales.Count)];
            words["legend"] = tale.Names.Local();
            words["tale"] = tale.Summary.Local();
        }

        var venues = _placed.Where(p => p.Venue is not null && p.Door is not null).ToList();
        if (venues.Count > 0)
        {
            Placed place = venues[_rng.Next(venues.Count)];
            words["place"] = place.Lot is { } lot ? _defs[lot.Structure].Names.Local() : LifeText.Venue(place.Venue!);
            words["way"] = WayTo(npc.Position, TileCentre(place.Door!.Value));
        }
        else
        {
            words["place"] = LifeText.Venue("tavern");
            words["way"] = Loc.T("저쪽");
        }

        return words;
    }

    /// <summary>The compass word for where a point lies from another.</summary>
    private static string WayTo(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        if (d.Length() < 40f)
        {
            return Loc.T("이 근처");
        }

        return Math.Abs(d.X) > Math.Abs(d.Y)
            ? d.X > 0 ? Loc.T("동쪽") : Loc.T("서쪽")
            : d.Y > 0 ? Loc.T("남쪽") : Loc.T("북쪽");
    }

    /// <summary>E goes on to the next line, Esc or walking away ends the talk.</summary>
    private bool HandleChatKey(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.E or Key.Enter or Key.KpEnter or Key.Space:
                AdvanceChat();
                return true;
            case Key.Escape:
                EndChat();
                return true;
            default:
                return false;
        }
    }

    private void AdvanceChat()
    {
        UpdateWitnessReaction();
        if (_chatIndex < _chatLines.Count && _chatShown < _chatLines[_chatIndex].Length)
        {
            _chatShown = _chatLines[_chatIndex].Length;
            return;
        }

        _chatIndex++;
        _chatShown = 0;
        if (_chatIndex >= _chatLines.Count)
        {
            // A named resident's introduction leads to the normal actions. Esc and walking away do not.
            Npc? speaker = _chatNpc;
            string lastLine = _chatLines[^1];
            EndChat();
            if (speaker is { Id: >= 0, Indoors: false } && ResidentStillHere(speaker))
                ContinueStreetTalk(speaker, lastLine);
            return;
        }

        GameAudio.Play("tick_001", -20f, 60);
    }

    private void EndChat()
    {
        FinishWorkGreeting();
        StopWitnessReaction();
        if (_chatNpc is { } npc)
        {
            npc.Wait = 0.6f;
            PartAtSquare(npc);
        }

        _chatNpc = null;
        _speechBounds = default;
        _chatLines.Clear();
    }

    private void UpdateTalk(float delta)
    {
        UpdateWitnessReaction();
        if (_chatNpc is { } npc)
        {
            _chatShown += delta * 28f;
            if (npc.Indoors || npc.Position.DistanceTo(_hero) > ChatReach * 1.6f || Inside || InnOpen || Building)
            {
                EndChat();
            }
        }

        for (int i = _barks.Count - 1; i >= 0; i--)
        {
            Bark b = _barks[i];
            b.Left -= delta;
            if (b.Left <= 0 || b.Npc.Indoors)
            {
                _barks.RemoveAt(i);
            }
        }

        _nextBark -= delta;
        if (_nextBark <= 0 && !Inside && !Building)
        {
            _nextBark = 2.5f + (float)_rng.NextDouble() * 3.5f;
            TryBark();
        }
    }

    /// <summary>Someone near the hero lets fall a word about the hour, the weather, the festival or the hero.</summary>
    private void TryBark()
    {
        if (_barks.Count >= MaxBarks)
        {
            return;
        }

        var near = _npcs.Where(n => !n.Indoors && n != _chatNpc && n.Position.DistanceTo(_hero) < 130f && _barks.All(b => b.Npc != n)).ToList();
        if (near.Count == 0)
        {
            return;
        }

        // Fresh news is called out once per watch even if the player re-enters the square.
        if (!Chatting && !InnOpen && AcceptsWorldInput)
        {
            foreach (Npc visitor in near)
            {
                if (visitor == _nearNpc || FreshWatchHere(visitor) is not { } watch)
                    continue;
                _calledWatches[visitor.Id] = watch;
                visitor.FaceAlong(_hero - visitor.Position);
                visitor.Wait = Math.Max(visitor.Wait, 1.2f);
                _barks.Add(new Bark(visitor, Loc.T("장수님! 다친 병사들 소식이에요.")) { Left = 3.6f });
                return;
            }
        }

        Npc npc = near[_rng.Next(near.Count)];
        string trade = TradeOf(npc);
        Character? hero = _run!.World.CharacterById(_run.HeroId);
        var topics = new List<string> { HourTopic(), HourTopic() };
        if (MemorialTopic() is { } memorial)
        {
            topics.Add(memorial);
        }
        if (_festival is not null)
        {
            topics.Add(_festivalEve ? "eve" : "festival");
            topics.Add(_festivalEve ? "eve" : "festival");
        }

        if (_run.World.CurrentSeason?.Id is { } season)
        {
            topics.Add(season);
            topics.Add(season == "winter" ? "snow" : "rain");
        }

        if (hero is not null && npc.Position.DistanceTo(_hero) < 70f)
        {
            topics.Add(hero.Fame >= FamousAt ? "famous" : "stranger");
        }

        if (npc.Role == NpcRole.Watch)
        {
            topics.Clear();
            topics.Add("night");
        }

        ChatterDef? pick = PickChatter(topics[_rng.Next(topics.Count)], trade, npc, bark: true);
        if (pick is null)
        {
            return;
        }

        var words = Words(npc);
        string text = SoulText.Fill(pick.Lines[0].Local(), key => words.TryGetValue(key, out string? w) ? w : null);
        _barks.Add(new Bark(npc, text) { Left = 3.6f });
    }

    /// <summary>Screenshot tooling (--town-talk): a resident witness if present, otherwise the nearest passer-by.</summary>
    public void TalkForScreenshot()
    {
        Npc? nearest = _npcs.FirstOrDefault(n => n.Id >= 0 && !n.Indoors && ResidentStillHere(n) && FirstHomecomingGreeting(n) is not null)
            ?? _npcs.Where(n => n.Id < 0 && !n.Indoors && n.Role == NpcRole.Folk).OrderBy(n => n.Position.DistanceSquaredTo(_hero)).FirstOrDefault();
        if (nearest is null)
        {
            return;
        }

        nearest.Position = _hero + new Vector2(14, 0);
        StartChat(nearest, FirstHomecomingGreeting(nearest));
        _chatShown = 999f;
        for (int i = 0; i < 6 && _barks.Count < 2; i++)
        {
            TryBark();
        }

        foreach (Bark b in _barks)
        {
            b.Left = 30f;
        }
    }

    // ---------------------------------------------------------------- drawing

    internal TimeBar? CaptionClock { private get; set; }

    private static Rect2 ClearTownClock(Rect2 box, Rect2 clock, float bottomMargin)
    {
        if (!clock.HasArea() || !clock.Intersects(box))
        {
            return box;
        }

        float left = clock.Position.X - box.Size.X - 1f;
        float below = Mathf.Min(clock.End.Y + 1f, Height - box.Size.Y - bottomMargin);
        // Shift along the shorter clear path so the label stays close to its speaker or roof.
        box.Position = left >= 2f && box.Position.X - left < below - box.Position.Y
            ? new Vector2(left, box.Position.Y)
            : new Vector2(box.Position.X, below);
        return box;
    }

    /// <summary>Speech bubbles over the talking townsperson and the passers-by, in screen space over the town.</summary>
    private void PaintBubbles(Node2D canvas)
    {
        if (_font is null)
        {
            _font = PixelFont.Small;
            _fontSize = PixelFont.SmallSize;
        }

        Rect2? dialogue = null;
        Rect2 clock = CaptionClock?.CaptionBoundsIn(this) ?? default;
        if (_chatNpc is { } npc && _chatIndex < _chatLines.Count)
        {
            string line = _chatLines[_chatIndex];
            int shown = Math.Clamp((int)_chatShown, 0, line.Length);
            string more = npc.Id >= 0 || _chatIndex + 1 < _chatLines.Count ? "\u00a0▸" : string.Empty;
            string name = npc.Id >= 0 ? _run!.PersonName(npc.Id) : FolkLabel(npc);
            // The gate can slope towards the searcher. Clear both heads
            // while keeping the tail over the person holding the lantern.
            bool search = RoadTalkActive && _roadTalk?.Watch is { Won: false };
            Vector2 tip = (!RoadTalkActive || search) && StreetSpeechTip() is { } at ? ToLocal(at)
                : ToView(npc.Position) - Vector2.Down * (_zoom * (search ? 26f : 24f * PersonScale));
            if (search && !SpatialActive) tip.Y = Mathf.Min(tip.Y, ToView(_hero).Y - SpriteSize * _zoom);
            dialogue = DrawBubble(canvas, tip,
                line[..shown] + (shown >= line.Length ? more : string.Empty), name, 210f, 1f, clock);
            _speechBounds = dialogue ?? default;
        }

        bool spatialSigns = SpatialActive && !Building;
        if (spatialSigns)
        {
            PaintSpatialSigns(canvas, _spatial!.VisibleGround(36f), dialogue);
        }
        if (Chatting)
        {
            return;
        }

        _ambientBubbleBounds.Clear();
        Rect2? actionCaption = TownActionBounds();
        foreach (Bark bark in _barks)
        {
            if (actionCaption.HasValue && bark.Npc == _nearNpc)
            {
                continue;
            }
            float fade = Mathf.Clamp(bark.Left / 0.4f, 0f, 1f) * Mathf.Clamp((3.6f - bark.Left) / 0.2f, 0f, 1f);
            if (fade > 0f)
            {
                DrawBubble(canvas, ToView(bark.Npc.Position) - new Vector2(0, 22 * _zoom * PersonScale), bark.Text, null,
                    AmbientCaptionWidth, fade, clock, bark, actionCaption, spatialSigns);
            }
        }
    }

    private Rect2? DrawBubble(Node2D canvas, Vector2 tip, string text, string? name, float maxWidth, float alpha,
        Rect2 clock, Bark? bark = null, Rect2? actionCaption = null, bool spatialSigns = false)
    {
        Font font = _font!;
        int size = bark is not null ? Math.Max(8, _fontSize - 1) : _fontSize;
        (Vector2 textSize, float ascent) = bark is not null
            ? bark.Measure(font, size)
            : (font.GetMultilineStringSize(text.Length == 0 ? " " : text, HorizontalAlignment.Left, maxWidth, size), font.GetAscent(size));
        float width = Math.Max(textSize.X, name is null ? 0 : font.GetStringSize(name, HorizontalAlignment.Left, -1, size).X) + 10;
        float nameHeight = name is null ? 0 : size + 3;
        float height = textSize.Y + nameHeight + 6;
        var box = new Rect2(tip.X - width / 2f, tip.Y - height - 5, width, height);
        box.Position = new Vector2(Mathf.Clamp(box.Position.X, 2, Width - width - 2), Mathf.Clamp(box.Position.Y, HeaderHeight / Scale.Y + 2f, Height - height - 16));
        box = ClearTownClock(box, clock, 16f);
        bool ambient = bark is not null;
        Rect2 occupied = box.Grow(2f);
        if (ambient)
        {
            // Keep passing remarks clear of the walker and the short invitation.
            var host = _gateHost ?? StreetPartner ?? (CanHearCall ? DepartingHost : null);
            if (host != null && new Rect2(ToView(host.Position) - new Vector2(88, 88), new Vector2(176, 90)).Intersects(occupied))
                return null;
            if (HostAtRest?.Intersects(occupied) == true ||
                (actionCaption is { } action && action.Intersects(occupied)) ||
                IntersectsCaption(_ambientBubbleBounds, occupied) ||
                (spatialSigns && IntersectsCaption(_visibleVenueSigns, occupied)))
            {
                return null;
            }
            _ambientBubbleBounds.Add(occupied);
        }
        var fill = new Color(UiTheme.JourneyInk, (ambient ? 0.85f : UiTheme.JourneyInk.A) * alpha);
        Color border = ambient ? UiTheme.HairlineStrong : UiTheme.JourneyBrass;
        canvas.DrawRect(box, fill);
        canvas.DrawRect(box, new Color(border, border.A * alpha), filled: false, width: 1f);
        if (!ambient)
        {
            Vector2 tail = new(Mathf.Clamp(tip.X, box.Position.X + 4, box.End.X - 4), box.End.Y);
            canvas.DrawColoredPolygon(new[] { tail + new Vector2(-3, -0.5f), tail + new Vector2(3, -0.5f), tail + new Vector2(0, 4) }, fill);
            occupied.Size += new Vector2(0f, 4f);
        }
        float y = box.Position.Y + 3 + ascent;
        if (name is not null)
        {
            canvas.DrawString(font, new Vector2(box.Position.X + 5, y), name, HorizontalAlignment.Left, -1, size, new Color(UiPalette.GoldHi, alpha));
            y += nameHeight;
        }

        canvas.DrawMultilineString(font, new Vector2(box.Position.X + 5, y), text, HorizontalAlignment.Left, maxWidth, size,
            -1, new Color(ambient ? UiTheme.JourneySecondary : UiPalette.Cream, alpha));
        return occupied;
    }

    private static bool IntersectsCaption(List<Rect2> bounds, Rect2 candidate)
    {
        foreach (Rect2 caption in bounds)
        {
            if (caption.Intersects(candidate))
            {
                return true;
            }
        }
        return false;
    }

    private sealed class Bark
    {
        private Font? _measuredFont;
        private int _measuredSize;
        private (Vector2 Size, float Ascent) _layout;

        public (Vector2 Size, float Ascent) Measure(Font font, int size)
        {
            if (_measuredFont != font || _measuredSize != size)
            {
                _layout = (font.GetMultilineStringSize(Text.Length == 0 ? " " : Text, HorizontalAlignment.Left,
                    AmbientCaptionWidth, size), font.GetAscent(size));
                _measuredFont = font;
                _measuredSize = size;
            }
            return _layout;
        }

        public Bark(Npc npc, string text)
        {
            Npc = npc;
            Text = text;
        }

        public Npc Npc { get; }

        public string Text { get; }

        public float Left { get; set; }
    }
}
