using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Words for the wide world: site names, delve outcomes, journal lines, obstacles and the arrival card.</summary>
public static class ExploreText
{
    /// <summary>The site's name: a landmark's own, or the kind's name after its prefix (with the region's name where the prefix asks for it).</summary>
    public static string SiteName(CampaignWorld world, Site site)
    {
        if (world.AgeSiteOf(site) is { } past)
        {
            return Story.AgeText.SiteName(world, past);
        }

        if (world.LandmarkOf(site) is { } landmark)
        {
            return landmark.Names.Local();
        }

        SiteKindDef kind = world.KindOf(site);
        string noun = kind.Names.Local();
        if (site.Prefix < 0 || site.Prefix >= kind.Prefixes.Count)
        {
            return noun;
        }

        string prefix = kind.Prefixes[site.Prefix].Local().Replace("{region}", world.RegionData(site.Region).Names.Local(), StringComparison.Ordinal);
        return Loc.IsEnglish && prefix.EndsWith('-') ? prefix + noun.ToLowerInvariant() : prefix + " " + noun;
    }

    public static string Category(SiteCategory category) => category switch
    {
        SiteCategory.Ruin => Loc.T("유적"),
        SiteCategory.Shrine => Loc.T("사당"),
        SiteCategory.Cave => Loc.T("동굴"),
        SiteCategory.Lair => Loc.T("짐승 굴"),
        SiteCategory.Village => Loc.T("숨은 마을"),
        SiteCategory.Wonder => Loc.T("경이"),
        SiteCategory.Shard => Loc.T("별의 자리"),
        SiteCategory.Tomb => Loc.T("무덤"),
        SiteCategory.Spring => Loc.T("샘"),
        _ => Loc.T("옛 자취"),
    };

    /// <summary>One glyph that marks the category on a map.</summary>
    public static string Glyph(SiteCategory category) => category switch
    {
        SiteCategory.Ruin => "▲",
        SiteCategory.Shrine => "⛩",
        SiteCategory.Cave => "◖",
        SiteCategory.Lair => "☠",
        SiteCategory.Village => "⌂",
        SiteCategory.Wonder => "✦",
        SiteCategory.Shard => "✶",
        SiteCategory.Tomb => "◒",
        SiteCategory.Spring => "♨",
        _ => "⚑",
    };

    public static string Danger(int danger) => danger switch
    {
        < 30 => Loc.T("순함"),
        < 42 => Loc.T("만만찮음"),
        < 55 => Loc.T("위험"),
        < 66 => Loc.T("아주 위험"),
        _ => Loc.T("목숨을 건다"),
    };

    public static string Outcome(CampaignWorld world, Explorer explorer)
    {
        int amount = explorer.LastAmount;
        return explorer.LastOutcome switch
        {
            DelveOutcome.Entered => Loc.T("입구에 섰다. 안쪽은 어둡다."),
            DelveOutcome.Treasure => Loc.F("은 {0}을 찾아 짐에 넣었다.", amount),
            DelveOutcome.Item => Loc.F("{0}을(를) 찾았다!", amount >= 0 && amount < world.ItemDefList.Count ? world.ItemDefList[amount].Names.Local() : "?"),
            DelveOutcome.TrapAvoided => Loc.T("발밑의 덫을 알아채고 비켜 갔다."),
            DelveOutcome.Trap => Loc.T("덫이 튀었다! 상처를 입었다."),
            DelveOutcome.GuardianBeaten => Loc.F("지키던 것을 물리쳤다. 은 {0}이 있었다.", amount),
            DelveOutcome.Guardian => Loc.T("지키던 것에게 당했다! 상처를 입었다."),
            DelveOutcome.Lore => Loc.T("옛 글귀를 읽었다. 이름이 조금 오르고 마음이 가라앉는다."),
            DelveOutcome.Empty => Loc.T("먼지뿐이다."),
            DelveOutcome.Detour => Loc.T("외벽 난간을 돌아 다음 층에 닿았다."),
            DelveOutcome.Heart => Loc.F("가장 깊은 곳에 닿았다! 은 {0}과 보물을 들고 나왔다.", amount),
            DelveOutcome.HeartGuarded => Loc.T("가장 깊은 곳의 주인이 길을 막았다! 상처를 입고 물러섰다."),
            DelveOutcome.CarriedOut => Loc.F("정신을 잃고 실려 나왔다. 짐 반을 잃었다 (은 {0}만 남았다).", amount),
            DelveOutcome.Left => Loc.F("짐을 챙겨 밖으로 나왔다 (은 {0}).", amount),
            DelveOutcome.Visited => Loc.T("둘러보고 마음에 새겼다."),
            _ => string.Empty,
        };
    }

    public static string Obstacle(string why) => why switch
    {
        "keeper" => Loc.T("영웅만 탐험할 수 있다"),
        "far" => Loc.T("그곳에 서 있어야 한다"),
        "unknown" => Loc.T("아직 찾지 못한 곳이다"),
        "delving" => Loc.T("다른 곳을 탐색하는 중이다"),
        "visited" => Loc.T("이미 다녀왔다"),
        "emptied" => Loc.T("누군가 이미 비웠다. 시간이 지나야 다시 찬다"),
        "tide" => Loc.T("썰물에 입구가 열린다"),
        "flood" => Loc.T("밀물이 되어야 둘러볼 수 있다"),
        "searched" => Loc.T("오늘은 이 고을을 이미 뒤졌다"),
        "guided" => Loc.T("이미 길잡이가 함께한다"),
        "chart" => Loc.T("팔지 않는 지도다"),
        "town" => Loc.T("지도 장수가 있는 큰 고을이어야 한다"),
        "continent" => Loc.T("다른 땅의 지도는 항구에서만 판다"),
        "owned" => Loc.T("이미 가지고 있다"),
        "silver" => Loc.T("은이 모자란다"),
        "travel" => Loc.T("길 위에서는 할 수 없다"),
        "busy" => Loc.T("다른 일을 하는 중이다"),
        "encounter" => Loc.T("눈앞의 일부터 마무리해야 한다"),
        "jailed" => Loc.T("갇혀 있다"),
        "place" => Loc.T("여기서는 할 수 없다"),
        _ => Loc.T("지금은 할 수 없다"),
    };

    public static string Journal(CampaignWorld world, JournalEntry entry, Func<int, string> regionName)
    {
        string where = entry.Region >= 0 ? regionName(entry.Region) : string.Empty;
        string site = entry.Site >= 0 && entry.Site < world.Sites.Count ? SiteName(world, world.Sites[entry.Site]) : string.Empty;
        string line = entry.Kind switch
        {
            JournalKind.MemorialHonored when entry.Value == 2 => Loc.F("{0}에 들러 돌을 닦았다", site),
            JournalKind.MemorialHonored => entry.Value == 1
                ? Loc.F("{0}에서 고인을 위해 기도했다", site)
                : Loc.F("{0}에서 말없이 고인을 기렸다", site),
            JournalKind.Began => Loc.F("{0}에서 길을 나섰다", where),
            JournalKind.Region => Loc.F("{0}에 처음 발을 디뎠다", where),
            JournalKind.Landfall => Loc.F("{0} 땅에 처음 닿았다 ({1})", ContinentName(world, entry.Value), where),
            JournalKind.Found => Loc.F("{0}에서 {1}을(를) 찾았다", where, site),
            JournalKind.Rumour => Loc.F("{0}에 {1}이(가) 있다는 소문을 들었다", where, site),
            JournalKind.Visited => Loc.F("{0}에 들렀다", site),
            JournalKind.Cleared => Loc.F("{0}의 가장 깊은 곳에 닿았다 (은 {1})", site, entry.Value),
            JournalKind.Fled => Loc.F("{0}에서 실려 나왔다", site),
            JournalKind.Feat => Loc.F("업적: {0}", entry.Value >= 0 && entry.Value < world.FeatList.Count ? world.FeatList[entry.Value].Names.Local() : "?"),
            JournalKind.Chart => Loc.F("지도를 펼쳐 보았다 ({0})", ChartName(world, entry.Value)),
            JournalKind.Voyage => Loc.F("{0}(으)로 배를 띄웠다", where),
            JournalKind.NamedRoadGreeting when world.CharacterById(entry.Site) is { } traveller =>
                Loc.F("길에서 {0}와 인사를 나눴다. 당시 {1}로 가는 중이었다.", traveller.Shown(), where),
            JournalKind.RoadFoodDirections when world.CharacterById(entry.Site) is { } guide =>
                Loc.F("전에 끼니를 나눴던 길손 {0}의 안내로, {1} 너머 {2}까지 이어지는 길을 지도에 적었다.", guide.Shown(), regionName(entry.Value), where),
            JournalKind.RoadRestStopRecorded => Loc.F("{0}에 쉴 곳을 적어 두었다. {1}", where, LifeText.RoadRestStopName((RoadRestStopKind)entry.Value)),
            JournalKind.RoadRestStopInherited => Loc.F("{0}에게서 {1}의 쉼터를 물려받았다.",
                world.CharacterById(entry.Site)?.Shown() ?? Loc.T("선대"), where),
            JournalKind.RoadRestWelcomePassed => Loc.F("{0}의 찻집 주인은 {1}의 이름을 기억한다.",
                where, world.CharacterById(entry.Site)?.Shown() ?? Loc.T("선대")),
            JournalKind.RoadRestStopUseInherited => Loc.F("{0} 쉼터에는 선대가 최근에 들렀다.", where),
            JournalKind.RoadRestStopArranged => Loc.F("{0} 쉼터에 새 약속이 생겼다. {1}",
                where, LifeText.RoadRestArrangementText((RoadRestArrangement)entry.Value)),
            JournalKind.RoadRestStopUsed when entry.Site == 1 => Loc.F("{0}에서 쉬며 길양식 한 끼를 챙겼다.", where),
            JournalKind.RoadRestStopUsed => Loc.F("{0}의 {1}에서 쉬기 시작했다.", where, LifeText.RoadRestStopName((RoadRestStopKind)entry.Value)),
            JournalKind.RoadDirectionsDiscussed when world.CharacterById(entry.Site) is { } guide =>
                Loc.F("길손 {0}에게 {1}까지 다녀온 일을 이야기했다.", guide.Shown(), where),
            JournalKind.MarketShortageReport =>
                Loc.F("길에서 들은 {0} 장터 소식, 당시 식량은 필요량의 {1}%", where, entry.Value),
            JournalKind.ReliefNeedsFollowUp =>
                Loc.F("{0}에 구호가 도착했다. 식량은 필요량의 {1}%. 돌아오는 주민을 먹이기엔 아직 부족하다.", where, entry.Value),
            JournalKind.ReliefMarketRecovered =>
                Loc.F("{0}에 구호가 도착했다. 식량은 필요량의 {1}%. 돌아오는 주민을 먹일 만큼 모였다.", where, entry.Value),
            JournalKind.Guide => Loc.F("{0}에서 길잡이를 샀다 (은 {1})", where, entry.Value),
            _ => string.Empty,
        };
        return line;
    }

    public static string ContinentName(CampaignWorld world, int index) =>
        index >= 0 && index < world.ContinentDefs.Count ? world.ContinentDefs[index].Names.Local() : "?";

    private static string ChartName(CampaignWorld world, int itemId) =>
        world.ItemById(itemId) is { } item ? world.ItemDefOf(item).Names.Local() : "?";

    /// <summary>The lines of the arrival card for a region: the landscape in the season, a dish of its table and a custom of its people.</summary>
    public static (string Landscape, string Dish, string Custom, string Greeting) Arrival(CampaignWorld world, int region, int salt)
    {
        Region data = world.RegionData(region);
        string landscape = string.Empty;
        if (world.Content.LandscapeOf(data.Terrain) is { } scape)
        {
            var lines = new List<LocalizedText>(scape.Lines);
            if (world.CurrentSeason is { } season && scape.Seasons.TryGetValue(season.Id, out IReadOnlyList<LocalizedText>? seasonal))
            {
                lines.AddRange(seasonal);
                lines.AddRange(seasonal);
            }

            landscape = lines.Count > 0 ? lines[Math.Abs(salt) % lines.Count].Local() : string.Empty;
        }

        string dish = string.Empty;
        string custom = string.Empty;
        string greeting = string.Empty;
        if (world.Content.CustomsOf(data.Culture) is { } customs)
        {
            dish = customs.Dishes.Count > 0 ? customs.Dishes[Math.Abs(salt / 3) % customs.Dishes.Count].Local() : string.Empty;
            custom = customs.Customs.Count > 0 ? customs.Customs[Math.Abs(salt / 7) % customs.Customs.Count].Local() : string.Empty;
            greeting = customs.Greetings.Count > 0 ? customs.Greetings[Math.Abs(salt / 11) % customs.Greetings.Count].Local() : string.Empty;
        }

        return (landscape, dish, custom, greeting);
    }
}
