using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The clerks running a town by themselves: they fill empty offices with local clerks, and when nothing is being built
/// and the coffer allows, they raise what the town lacks most for its silver: homes for a crowded class, a workshop for
/// a dear commodity with hands free to work it, or a service the town's mood calls for.
/// </summary>
internal static class CityStewardship
{
    /// <summary>Silver the clerks keep back in the coffer.</summary>
    public const int Reserve = 10;

    /// <summary>In a lean year with grain dear, the clerks put in force the policy that curbs hoarding most, if any is open to them.</summary>
    private static void Famine(CampaignWorld world, CityRules rules, City city)
    {
        if (city.Harvest >= 90)
        {
            return;
        }

        bool dear = false;
        foreach (int c in rules.KindMembers[(int)CommodityKind.Staple])
        {
            dear |= city.Price[c] >= 180 && city.Desired[c] > 0;
        }

        if (!dear)
        {
            return;
        }

        IReadOnlyList<PolicyDef> policies = world.PolicyList;
        int best = -1;
        int curb = 0;
        for (int p = 0; p < policies.Count; p++)
        {
            int value = 0;
            foreach (CityModifier m in policies[p].Effects)
            {
                value += m.Stat == CityStat.Speculation ? m.Value : 0;
            }

            if (value < curb && world.PolicyObstacle(city, p) is null)
            {
                best = p;
                curb = value;
            }
        }

        if (best >= 0 && !city.Policies[best])
        {
            world.Enact(city, best);
        }
    }

    public static void Run(CampaignWorld world, CityRules rules, City city, CityStats stats, long[] workforce, long[] wanted)
    {
        IReadOnlyList<OfficeDef> offices = world.OfficeList;
        for (int o = 0; o < offices.Count; o++)
        {
            if (city.Offices[o].IsEmpty && offices[o].Tier <= city.Tier)
            {
                world.HireClerk(city, o);
            }
        }

        Famine(world, rules, city);
        if (city.Projects.Count > 0 || city.Coffer < Reserve * 200L)
        {
            return;
        }

        int classes = city.People.Length;
        bool[] crowded = new bool[classes];
        for (int k = 0; k < classes; k++)
        {
            crowded[k] = city.People[k] >= (long)city.Housing[k] * 95 / 100 && city.Basic[k] >= 900;
        }

        long bestValue = 0;
        CityWorkKind bestKind = CityWorkKind.District;
        int bestDef = -1;
        int bestTarget = -1;
        IReadOnlyList<DistrictDef> districts = world.DistrictList;
        IReadOnlyList<ClassDef> classDefs = world.ClassList;
        for (int k = 0; k < classes; k++)
        {
            if (!crowded[k])
            {
                continue;
            }

            int best = -1;
            for (int d = 0; d < districts.Count; d++)
            {
                if (rules.DistrictHousing[d][k] > 0 && (best < 0 || rules.DistrictHousing[d][k] > rules.DistrictHousing[best][k]) && world.WorkObstacle(city, CityWorkKind.District, d, -1) is null)
                {
                    best = d;
                }
            }

            if (best >= 0)
            {
                Consider(3000 + 500 * classDefs[k].Rank, CityWorkKind.District, best, -1);
            }
        }

        int stapleKind = (int)CommodityKind.Staple;
        bool dearGrain = false;
        foreach (int c in rules.KindMembers[stapleKind])
        {
            dearGrain |= city.Price[c] > 130 && city.Desired[c] > 0;
        }

        int mood = city.AverageApproval;
        int merchant = -1;
        for (int k = 0; k < classes; k++)
        {
            merchant = classDefs[k].Trades ? k : merchant;
        }

        IReadOnlyList<WorkshopDef> workshops = world.WorkshopList;
        for (int w = 0; w < workshops.Count; w++)
        {
            WorkshopDef def = workshops[w];
            if (def.Tier > city.Tier || !world.WorkshopFits(city, w))
            {
                continue;
            }

            long score = 0;
            foreach ((int c, int amount) in rules.Outputs[w])
            {
                if (city.Price[c] > 110 && city.Desired[c] > 0)
                {
                    score += (long)amount * rules.BasePrice[c] * (city.Price[c] - 100) / 100;
                }
            }

            foreach (CityMod m in rules.WorkshopEffects[w])
            {
                score += m.Stat switch
                {
                    CityStat.Housing when m.Class >= 0 && crowded[m.Class] => 2000,
                    CityStat.Trade when merchant >= 0 && workforce[merchant] > wanted[merchant] + def.Workers => 300,
                    CityStat.Approval when mood < 50 => 400,
                    CityStat.Growth => 150,
                    CityStat.Storage or CityStat.Spoil when dearGrain => 500,
                    CityStat.Tax => 300,
                    CityStat.Order when mood < 40 => 300,
                    _ => 0,
                };
            }

            if (score <= 0)
            {
                continue;
            }

            int cls = rules.WorkshopClass[w];
            if (def.Workers > 0 && workforce[cls] - wanted[cls] < def.Workers / 2)
            {
                score /= 4;
            }

            foreach ((int c, _) in rules.Inputs[w])
            {
                if (city.Price[c] > 180)
                {
                    score /= 3;
                }
            }

            int lowest = -1;
            for (int i = 0; i < city.Workshops.Count; i++)
            {
                if (city.Workshops[i].Def == w && (lowest < 0 || city.Workshops[i].Level < city.Workshops[lowest].Level))
                {
                    lowest = i;
                }
            }

            int free = world.FreeDistrict(city, rules.WorkshopDistrict[w]);
            if (free >= 0 && (lowest < 0 || city.Workshops[lowest].Level >= 3))
            {
                Consider(score, CityWorkKind.Workshop, w, free);
            }
            else if (lowest >= 0)
            {
                Consider(score, CityWorkKind.Level, -1, lowest);
            }
            else
            {
                Consider(score * 2 / 3, CityWorkKind.District, rules.WorkshopDistrict[w], -1);
            }
        }

        if (bestDef >= 0 || bestKind == CityWorkKind.Level && bestTarget >= 0)
        {
            world.QueueWork(city, bestKind, bestDef, bestTarget);
        }

        void Consider(long score, CityWorkKind kind, int def, int target)
        {
            if (world.WorkObstacle(city, kind, def, target) is not null)
            {
                return;
            }

            int level = kind == CityWorkKind.Level ? world.NextLevel(city, target) : 1;
            int cost = world.WorkCost(city, kind, kind == CityWorkKind.Level ? city.Workshops[target].Def : def, level);
            if (city.Coffer < (cost + Reserve) * 100L)
            {
                return;
            }

            long value = score * 1000 / Math.Max(1, cost);
            if (value > bestValue)
            {
                bestValue = value;
                bestKind = kind;
                bestDef = def;
                bestTarget = target;
            }
        }
    }
}
