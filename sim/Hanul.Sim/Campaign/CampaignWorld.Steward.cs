using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The steward (집사) who runs a manor when its lord does not: fills empty places, sets the ration and the levy by the
/// stores and the mood, sells what overflows at the market, keeps a garrison armed, and raises one building at a
/// time by a plain rule of thumb, ending with a ring of palisade and towers around the village.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Silver a steward keeps back in the purse it spends from, so the court's wages and the lord's living still get paid.</summary>
    public const int StewardReserve = 80;

    private void Steward(Manor manor)
    {
        StaffVacancies(manor);
        int need = Math.Max(1, (manor.People.Count * 2 + 3) / 4);
        int food = FoodStoredOf(manor);
        manor.Ration = food >= need * 20 && manor.Happiness < 70 ? Ration.Extra : food >= need * 3 ? Ration.Normal : food > 0 ? Ration.Half : Ration.Normal;
        manor.Levy = manor.Happiness >= 75 ? Levy.Normal : manor.Happiness >= 55 ? Levy.Light : Levy.None;
        StewardSell(manor);
        StewardArm(manor);
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            if (!manor.Buildings[i].Standing)
            {
                return;
            }
        }

        int pick = StewardWant(manor);
        if (pick >= 0)
        {
            StewardPlace(manor, pick);
        }
        else if (manor.People.Count >= 25)
        {
            StewardRing(manor);
        }
    }

    private void StewardSell(Manor manor)
    {
        if (!HasMarket(manor))
        {
            return;
        }

        foreach (WareStore store in new[] { WareStore.Food, WareStore.Goods })
        {
            int cap = StoreCapOf(manor, store);
            int over = StoredIn(manor, store) - cap * 85 / 100;
            for (int w = 0; w < _wareDefs.Length && over > 0; w++)
            {
                if (_wareDefs[w].Store != store || _wareDefs[w].Kind == WareKind.Food)
                {
                    continue;
                }

                int sell = Math.Min(over, manor.Stores[w] / 2);
                if (sell > 0)
                {
                    Trade(manor, w, -sell);
                    over -= sell;
                }
            }
        }
    }

    /// <summary>Keeps about one household in six under arms, as many as the barracks quarter and the armoury equips.</summary>
    private void StewardArm(Manor manor)
    {
        int want = Math.Min(GarrisonCapOf(manor), manor.People.Count / 6);
        int soldiers = SoldiersOf(manor);
        for (int i = 0; i < manor.People.Count && soldiers < want; i++)
        {
            Commoner c = manor.People[i];
            if (c.Job == CommonerJob.Idle && PickArms(manor, null) >= 0)
            {
                SetJob(manor, c, CommonerJob.Soldier, -1, null);
                soldiers++;
            }
        }
    }

    /// <summary>The next building the steward wants, by need: homes, food, timber, stores, then comforts and trades as the village grows.</summary>
    private int StewardWant(Manor manor)
    {
        int pop = manor.People.Count;
        int Count(string name) => CountOf(manor, EstateIndexOf(ContentId.Parse("core:estate/" + name)), standingOnly: false);
        int Want(string name) => EstateIndexOf(ContentId.Parse("core:estate/" + name));

        if (HousingOf(manor) - pop < 3 && pop < MaxManorPeople)
        {
            int tiled = Want("tile_house");
            return tiled >= 0 && FitsAnywhere(manor, tiled) && PlaceAffordable(manor, tiled) ? tiled : Want("house");
        }

        if (FoodRate(manor) < FoodNeedOf(manor) + 1)
        {
            int fishery = Want("fishery");
            if (fishery >= 0 && Count("fishery") < 1 && FitsAnywhere(manor, fishery))
            {
                return fishery;
            }

            if (Count("orchard") < 2)
            {
                return Want("orchard");
            }

            if (Count("pasture") < 1)
            {
                return Want("pasture");
            }

            if (Count("grain_farm") > Count("mill") * 2 - 1 && Count("mill") < Count("grain_farm"))
            {
                return Want("mill");
            }

            if (Count("bakery") < Count("mill") * 2)
            {
                return Want("bakery");
            }

            return Count("grain_farm") < 4 ? Want("grain_farm") : Want("pasture");
        }

        if (Count("woodcutter") < 1 + pop / 25)
        {
            return Want("woodcutter");
        }

        if (StoredIn(manor, WareStore.Food) * 4 >= StoreCapOf(manor, WareStore.Food) * 3)
        {
            return Want("granary");
        }

        if (StoredIn(manor, WareStore.Goods) * 4 >= StoreCapOf(manor, WareStore.Goods) * 3)
        {
            return Want("stockpile");
        }

        (string Name, int Pop)[] ladder =
        {
            ("shrine", 10), ("well", 12), ("quarry", 15), ("market", 20), ("barracks", 25), ("spear_shop", 28),
            ("armoury", 30), ("bowyer", 35), ("brewery", 35), ("tavern", 36), ("school", 40), ("herbalist", 45),
            ("mine", 45), ("smelter", 48), ("smithy", 50), ("temple", 55), ("garden", 60),
        };
        foreach ((string name, int atPop) in ladder)
        {
            int e = Want(name);
            if (e >= 0 && pop >= atPop && Count(name) == 0 && FitsAnywhere(manor, e))
            {
                return e;
            }
        }

        return -1;
    }

    /// <summary>Food the manor's standing works would bring in a day at full staff, in the cakes and fruit the people eat.</summary>
    private int FoodRate(Manor manor)
    {
        int rate = 0;
        for (int i = 0; i < manor.Buildings.Count; i++)
        {
            EstateDef def = _estateDefs[manor.Buildings[i].Estate];
            if (def.Recipe is not EstateRecipe recipe)
            {
                continue;
            }

            foreach (WareAmount o in recipe.Outputs)
            {
                if (_wareDefs[WareIndexOf(o.Ware)].Kind == WareKind.Food)
                {
                    rate += o.Amount / recipe.Days;
                }
            }
        }

        return rate;
    }

    private bool PlaceAffordable(Manor manor, int estate)
    {
        EstateDef def = _estateDefs[estate];
        if (PurseOf(manor) < def.Silver + StewardReserve)
        {
            return false;
        }

        foreach (WareAmount cost in def.Wares)
        {
            if (manor.Stores[WareIndexOf(cost.Ware)] < cost.Amount)
            {
                return false;
            }
        }

        return true;
    }

    private bool FitsAnywhere(Manor manor, int estate) => StewardSpot(manor, estate, best: false) is not null;

    /// <summary>
    /// A free spot inside the ring line that fits the building and its ground: with <paramref name="best"/>, the one
    /// its harmony likes most (the first such, scanning row by row); otherwise simply the first.
    /// </summary>
    private (int X, int Y)? StewardSpot(Manor manor, int estate, bool best = true)
    {
        EstateDef def = _estateDefs[estate];
        int width = UsableWidth(manor);
        int[] cells = ManorCells(manor);
        (int X, int Y)? pick = null;
        int pickScore = int.MinValue;
        for (int y = 2; y + def.Height <= Manor.GridHeight - 2; y++)
        {
            for (int x = 2; x + def.Width <= width - 2; x++)
            {
                if (FitObstacle(manor, estate, x, y, cells) is not null)
                {
                    continue;
                }

                if (!best)
                {
                    return (x, y);
                }

                int score = ManorHarmonyDelta(manor, cells, estate, x, y);
                if (score > pickScore)
                {
                    (pick, pickScore) = ((x, y), score);
                }
            }
        }

        return pick;
    }

    private void StewardPlace(Manor manor, int estate)
    {
        if (estate < 0 || !PlaceAffordable(manor, estate) || StewardSpot(manor, estate) is not (int x, int y))
        {
            return;
        }

        Place(manor, estate, x, y);
    }

    /// <summary>
    /// Lays the next piece of a palisade ring one tile in from the edge of the land: a gate in the middle of the south
    /// side, towers at the corners, walls between; stone once the village is rich in it.
    /// </summary>
    private void StewardRing(Manor manor)
    {
        int width = UsableWidth(manor);
        int left = 1;
        int right = width - 2;
        int top = 1;
        int bottom = Manor.GridHeight - 2;
        int gateX = (left + right) / 2;
        int wall = EstateIndexOf(ContentId.Parse("core:estate/palisade"));
        int stoneWall = EstateIndexOf(ContentId.Parse("core:estate/stone_wall"));
        int tower = EstateIndexOf(ContentId.Parse("core:estate/tower"));
        int gate = EstateIndexOf(ContentId.Parse("core:estate/gate"));
        if (wall < 0 || tower < 0 || gate < 0)
        {
            return;
        }

        int stone = WareIndexOf(ContentId.Parse("core:ware/stone"));
        int[] cells = ManorCells(manor);
        for (int x = left; x <= right; x++)
        {
            for (int y = top; y <= bottom; y++)
            {
                bool edge = x == left || x == right || y == top || y == bottom;
                if (!edge)
                {
                    continue;
                }

                bool corner = (x == left || x == right) && (y == top || y == bottom);
                int piece = corner ? tower : y == bottom && x == gateX ? gate : stoneWall >= 0 && stone >= 0 && manor.Stores[stone] >= 30 ? stoneWall : wall;
                if (FitObstacle(manor, piece, x, y, cells) is not null)
                {
                    if (piece == stoneWall && FitObstacle(manor, wall, x, y, cells) is null)
                    {
                        piece = wall;
                    }
                    else
                    {
                        continue;
                    }
                }

                if (PlaceAffordable(manor, piece))
                {
                    Place(manor, piece, x, y);
                }

                return;
            }
        }
    }
}
