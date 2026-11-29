using System.Linq;
using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Words for the manor screen: kinds, jobs, policies, the reasons an action is refused, and building summaries.</summary>
public static class ManorText
{
    public static string Kind(ManorKind kind) => kind switch
    {
        ManorKind.Seat => Loc.T("본성"),
        ManorKind.Fief => Loc.T("봉토"),
        ManorKind.Holding => Loc.T("사유지"),
        _ => Loc.T("왕실 땅"),
    };

    public static string Job(CommonerJob job) => job switch
    {
        CommonerJob.Worker => Loc.T("일꾼"),
        CommonerJob.Soldier => Loc.T("병사"),
        _ => Loc.T("쉼"),
    };

    public static string Ration(Ration ration) => ration switch
    {
        Hanul.Sim.Campaign.Ration.None => Loc.T("굶김"),
        Hanul.Sim.Campaign.Ration.Half => Loc.T("반 끼"),
        Hanul.Sim.Campaign.Ration.Extra => Loc.T("넉넉히"),
        _ => Loc.T("보통"),
    };

    public static string Levy(Levy levy) => levy switch
    {
        Hanul.Sim.Campaign.Levy.None => Loc.T("없음"),
        Hanul.Sim.Campaign.Levy.Normal => Loc.T("보통"),
        Hanul.Sim.Campaign.Levy.Heavy => Loc.T("무거움"),
        _ => Loc.T("가벼움"),
    };

    public static string Category(EstateCategory category) => category switch
    {
        EstateCategory.Hall => Loc.T("대청"),
        EstateCategory.Housing => Loc.T("집"),
        EstateCategory.Storage => Loc.T("곳간"),
        EstateCategory.Food => Loc.T("먹거리"),
        EstateCategory.Industry => Loc.T("공방"),
        EstateCategory.Military => Loc.T("군사"),
        EstateCategory.Civic => Loc.T("살림"),
        _ => Loc.T("방비"),
    };

    /// <summary>Why the lord cannot do it, in a few words.</summary>
    public static string Obstacle(string reason) => reason switch
    {
        ManorObstacle.Lord => Loc.T("이 장원의 주인이 아니다"),
        ManorObstacle.Place => Loc.T("거기엔 놓을 수 없다"),
        ManorObstacle.Ground => Loc.T("이 땅에 맞지 않는다"),
        ManorObstacle.Development => Loc.T("고을이 더 커져야 한다"),
        ManorObstacle.Unique => Loc.T("하나만 지을 수 있다"),
        ManorObstacle.Silver => Loc.T("은이 모자란다"),
        ManorObstacle.Wares => Loc.T("재료가 모자란다"),
        ManorObstacle.Full => Loc.T("자리가 다 찼다"),
        ManorObstacle.Arms => Loc.T("곳간에 무기가 없다"),
        ManorObstacle.Talent => Loc.T("재주가 아직 모자란다"),
        ManorObstacle.Army => Loc.T("합류할 군대가 근처에 없다"),
        ManorObstacle.Market => Loc.T("장터가 있어야 한다"),
        ManorObstacle.Store => Loc.T("곳간이 모자라거나 비었다"),
        ManorObstacle.Taken => Loc.T("이미 장원이 있거나 자리가 찼다"),
        ManorObstacle.Here => Loc.T("그 땅에 있어야 한다"),
        _ => reason,
    };

    /// <summary>A commoner's name in the player's script.</summary>
    public static string Name(Commoner commoner, Manor manor) =>
        Loc.IsEnglish ? NameRoman.Romanize(commoner.FamilyName, manor.Culture) + " " + NameRoman.Romanize(commoner.GivenName, manor.Culture) : commoner.FamilyName + commoner.GivenName;

    public static string Wares(CampaignWorld world, System.Collections.Generic.IEnumerable<WareAmount> wares) =>
        string.Join(" ", wares.Select(w => $"{world.WareList[world.WareIndexOf(w.Ware)].Names.Local()} {w.Amount}"));

    /// <summary>What a building costs and does, for the detail box.</summary>
    public static string Estate(CampaignWorld world, EstateDef def)
    {
        var text = new StringBuilder();
        text.Append(Loc.F("{0}×{1}칸 · 은 {2}", def.Width, def.Height, def.Silver));
        if (def.Wares.Count > 0)
        {
            text.Append(" · ").Append(Wares(world, def.Wares));
        }

        text.Append(Loc.F(" · {0}일", def.Days));
        if (def.Workers > 0)
        {
            text.Append(Loc.F(" · 일꾼 {0}", def.Workers));
        }

        if (def.Recipe is { } recipe)
        {
            text.Append('\n');
            if (recipe.Inputs.Count > 0)
            {
                text.Append(Wares(world, recipe.Inputs)).Append(" → ");
            }

            text.Append(Wares(world, recipe.Outputs)).Append(Loc.F(" ({0}일마다)", recipe.Days));
        }

        var gives = new System.Collections.Generic.List<string>();
        if (def.Housing > 0)
        {
            gives.Add(Loc.F("집 {0}", def.Housing));
        }

        if (def.StoreFood + def.StoreGoods + def.StoreArms > 0)
        {
            gives.Add(Loc.F("곳간 {0}/{1}/{2}", def.StoreFood, def.StoreGoods, def.StoreArms));
        }

        if (def.Happiness != 0)
        {
            gives.Add(Loc.F("기분 +{0}", def.Happiness));
        }

        if (def.Garrison > 0)
        {
            gives.Add(Loc.F("병사 자리 {0}", def.Garrison));
        }

        if (def.Strength > 0)
        {
            gives.Add(Loc.F("튼튼함 {0}", def.Strength));
        }

        if (def.Needs.Count > 0)
        {
            gives.Add(Loc.F("땅: {0}", string.Join("·", def.Needs.Select(RealmPanel.TerrainName))));
        }

        if (gives.Count > 0)
        {
            text.Append('\n').Append(string.Join(" · ", gives));
        }

        if (def.Description is { } description)
        {
            text.Append('\n').Append(description.Local());
        }

        return text.ToString();
    }
}
