using System.Collections.Generic;
using System.Linq;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The words of the town screen: stats, goods kinds, tax bases, obstacles, amounts and the clerks' names.</summary>
public static class CityText
{
    public static string StatName(CityStat stat) => stat switch
    {
        CityStat.Output => Loc.T("생산"),
        CityStat.Approval => Loc.T("민심"),
        CityStat.Growth => Loc.T("인구 증가"),
        CityStat.Housing => Loc.T("집"),
        CityStat.Trade => Loc.T("교역"),
        CityStat.Storage => Loc.T("저장"),
        CityStat.Spoil => Loc.T("상함"),
        CityStat.Tax => Loc.T("세수"),
        CityStat.Upkeep => Loc.T("유지비"),
        CityStat.Order => Loc.T("질서"),
        CityStat.Promotion => Loc.T("신분 상승"),
        CityStat.Corruption => Loc.T("부패"),
        CityStat.Speculation => Loc.T("매점"),
        CityStat.Piracy => Loc.T("해적"),
        _ => Loc.T("공사"),
    };

    public static string KindName(CommodityKind kind) => kind switch
    {
        CommodityKind.Staple => Loc.T("곡식"),
        CommodityKind.Food => Loc.T("먹거리"),
        CommodityKind.Drink => Loc.T("마실 것"),
        CommodityKind.Cloth => Loc.T("옷감"),
        CommodityKind.Raw => Loc.T("원료"),
        CommodityKind.Material => Loc.T("재료"),
        CommodityKind.Tool => Loc.T("연장"),
        CommodityKind.Luxury => Loc.T("사치품"),
        CommodityKind.Learning => Loc.T("학문"),
        CommodityKind.Faith => Loc.T("신앙"),
        CommodityKind.Remedy => Loc.T("약"),
        _ => Loc.T("병장기"),
    };

    /// <summary>The ability an office draws on, as content names it.</summary>
    public static string AbilityName(string ability) => ability switch
    {
        "command" => Loc.T("통솔"),
        "governance" => Loc.T("정무"),
        "wisdom" => Loc.T("지략"),
        "charm" => Loc.T("매력"),
        _ => ability,
    };

    /// <summary>The group a town policy belongs to; one policy of a group at a time.</summary>
    /// <summary>The stage a work under way has reached: groundwork, frame, finishing.</summary>
    public static string Stage(CityProject work)
    {
        int done = work.Days <= 0 ? 0 : (work.Days - work.DaysLeft) * 3 / work.Days;
        return done switch
        {
            <= 0 => Loc.T("터 닦기"),
            1 => Loc.T("뼈대 세우기"),
            _ => Loc.T("마무리"),
        };
    }

    /// <summary>The materials a work uses up in all (its size taken into account).</summary>
    public static string Materials(CampaignWorld world, City city, CityProject work)
    {
        IReadOnlyList<CommodityAmount> materials = work.Kind == CityWorkKind.District ? world.DistrictList[work.Def].Materials : world.WorkshopList[work.Def].Materials;
        int scale = work.Kind == CityWorkKind.Level && work.Target >= 0 && work.Target < city.Workshops.Count ? city.Workshops[work.Target].Level + 2 : 2;
        return string.Join(" ", materials.Select(m => (world.CommodityIndexOf(m.Commodity) is int c && c >= 0 ? world.CommodityList[c].Names.Local() : "?") + " " + (m.Amount * scale / 2)));
    }

    /// <summary>How the year's harvest reads: 대풍 to 대흉.</summary>
    public static string HarvestName(int harvest) => harvest switch
    {
        >= 118 => Loc.T("대풍"),
        >= 100 => Loc.T("풍년"),
        >= 90 => Loc.T("평년"),
        >= 70 => Loc.T("흉년"),
        _ => Loc.T("대흉"),
    };

    public static string GroupName(string group) => group switch
    {
        "port" => Loc.T("포구"),
        "labour" => Loc.T("부역"),
        "focus" => Loc.T("장려"),
        "relief" => Loc.T("구휼"),
        "spending" => Loc.T("씀씀이"),
        "market" => Loc.T("장시"),
        "local" => Loc.T("향촌"),
        "grain" => Loc.T("곡식 거래"),
        "navy" => Loc.T("뱃길 단속"),
        _ => group,
    };

    public static string BaseName(TaxBase taxBase) => taxBase switch
    {
        TaxBase.Output => Loc.T("생산"),
        TaxBase.Head => Loc.T("머릿수"),
        TaxBase.Trade => Loc.T("교역"),
        _ => Loc.T("판매"),
    };

    /// <summary>Why a town order cannot be given, in words.</summary>
    public static string Obstacle(string? code) => code switch
    {
        null => Loc.T("할 수 있다"),
        CityObstacle.Authority => Loc.T("다스릴 권한이 없다"),
        CityObstacle.Place => Loc.T("이 고을에는 맞지 않는다"),
        CityObstacle.Tier => Loc.T("고을이 더 커져야 한다"),
        CityObstacle.Slots => Loc.T("자리가 없다"),
        CityObstacle.Silver => Loc.T("고을 곳간에 은이 모자란다"),
        CityObstacle.Requires => Loc.T("땅이나 바다가 맞지 않는다"),
        CityObstacle.MaxLevel => Loc.T("더 올릴 수 없다"),
        CityObstacle.Queue => Loc.T("공사가 가득 찼다"),
        CityObstacle.Person => Loc.T("맡길 수 없는 사람이다"),
        _ => Loc.T("할 수 없다"),
    };

    /// <summary>A stock or flow counted in thousandths, as whole units.</summary>
    public static string Units(long thousandths)
    {
        long units = thousandths / 1000;
        return units >= 100_000 ? Loc.F("{0}만", units / 10_000) : units.ToString("N0");
    }

    public static string MaterialQuantity(long thousandths) =>
        (thousandths / 1000m).ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Money counted in 푼, as silver.</summary>
    public static string Silver(long pun) => (pun / 100).ToString("N0");

    public static string ExactSilver(decimal pun) => (pun / 100m).ToString("#,0.##");

    /// <summary>A per-mille share as a percent.</summary>
    public static string Percent(int perMille) => (perMille / 10) + "%";

    public static string Effects(CampaignWorld world, IReadOnlyList<CityModifier> effects)
    {
        if (effects.Count == 0)
        {
            return "-";
        }

        return string.Join(", ", effects.Select(m =>
        {
            string who = m.Class is { } c && world.ClassIndexOf(c) is int k && k >= 0 ? world.ClassList[k].Names.Local() + " "
                : m.Kind is { } kind ? KindName(kind) + " " : string.Empty;
            return who + StatName(m.Stat) + (m.Value >= 0 ? " +" : " ") + m.Value;
        }));
    }

    public static string Amounts(CampaignWorld world, IReadOnlyList<CommodityAmount> amounts) =>
        amounts.Count == 0 ? "-" : string.Join(" ", amounts.Select(a => world.CommodityIndexOf(a.Commodity) is int c && c >= 0 ? world.CommodityList[c].Names.Local() + " " + a.Amount : "?"));

    /// <summary>The town's tier name; tiers past the listed ones carry a step count.</summary>
    public static string TierName(CampaignWorld world, int rank)
    {
        (CityTierDef? tier, int beyond) = world.TierOf(rank);
        if (tier is null)
        {
            return "-";
        }

        return beyond > 0 ? Loc.F("{0} {1}단", tier.Names.Local(), beyond + 1) : tier.Names.Local();
    }

    /// <summary>Who sits in a town office: a court person, a local clerk, or nobody.</summary>
    public static string Holder(CampaignWorld world, City city, int office)
    {
        CityOfficial seat = city.Offices[office];
        if (seat.Person >= 0)
        {
            return world.CharacterById(seat.Person)?.Shown() ?? "?";
        }

        if (seat.IsEmpty)
        {
            return Loc.T("빈 자리");
        }

        if (!Loc.IsEnglish)
        {
            return seat.Family + seat.Given;
        }

        int owner = world.Regions[city.Region].Owner;
        string culture = (owner >= 0 ? world.Factions[owner].Culture : world.RegionData(city.Region).Culture).ToString();
        return NameRoman.Romanize(seat.Family, culture) + " " + NameRoman.Romanize(seat.Given, culture);
    }
}
