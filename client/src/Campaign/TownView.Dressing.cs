using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town dressed as a planned place: farmland laid out in tidy blocks of plots outside the walls (the culture's
/// crops, fences along the blocks, a windmill or a water wheel, haystacks, sheep, a wayside shrine by the road out),
/// a centrepiece in the square (a fountain, a statue, an old shade tree) ringed by stalls and planters, and the main
/// streets lined with lamps and trees at an even step. Pieces come from the Higgsfield streets sheet. Presentation only.
/// </summary>
public sealed partial class TownView
{
    private readonly HashSet<(int, int)> _dressed = new();

    private void Dress(TownPlan plan, ulong seed)
    {
        _dressed.Clear();
        StreetProps props = StreetProps.Load();
        bool[] inside = plan.Inside();
        DressBuilding(plan, props);
        DressSquare(plan, props, seed);
        DressAvenues(plan, props, inside, seed);
        DressOutskirts(plan, props, inside, seed);
        DressYards(plan, props, inside, seed);
    }

    /// <summary>The open ground between the houses inside the town: kitchen plots, fruit trees, shade trees, woodpiles.</summary>
    private void DressYards(TownPlan plan, StreetProps props, bool[] inside, ulong seed)
    {
        // Inside the walls yards are gardens and courts; the crops belong to the fields outside.
        string[] yard = { "sq_shade_tree", "sq_planter", "sq_firewood", "sq_topiary", "sq_pergola", "sq_shade_tree", "ok_herbs", "sq_roofed_well" };
        string[] culture = _ambience?.Props is { Count: > 0 } p ? p.ToArray() : Array.Empty<string>();
        for (int by = 1; by + 1 < plan.Height; by += 2)
        {
            for (int bx = 1; bx + 1 < plan.Width; bx += 2)
            {
                if (!Free(plan, bx, by) || !Free(plan, bx + 1, by) || !Free(plan, bx, by + 1) || !Free(plan, bx + 1, by + 1))
                {
                    continue;
                }

                bool within = plan.Walled ? inside[by * plan.Width + bx] && inside[(by + 1) * plan.Width + bx + 1] : true;
                uint roll = TownGround.Hash(bx, by, seed ^ 0x9a7dUL) % 100;
                if (!within || roll >= 60)
                {
                    continue;
                }

                string name = culture.Length > 0 && roll < 8 ? culture[(int)(roll % (uint)culture.Length)] : yard[(int)(roll % (uint)yard.Length)];
                _dressed.Add((bx, by));
                _dressed.Add((bx + 1, by));
                _dressed.Add((bx, by + 1));
                _dressed.Add((bx + 1, by + 1));
                Stand(props, name, (bx + 1) * Tile, (by + 2) * Tile - 2);
            }
        }
    }

    private bool Free(TownPlan plan, int x, int y) =>
        plan.InBounds(x, y) && plan[x, y] == TownTile.Open && _occupancy[y * plan.Width + x] == 0 && !_dressed.Contains((x, y));

    private void Stand(StreetProps props, string name, float x, float feet)
    {
        if (props.Sprite(name) is { } sprite)
        {
            _placed.Add(new Placed(sprite, new Vector2(Mathf.Round(x - sprite.Width / 2f), feet - sprite.Feet), feet)
            {
                SpatialProp = name,
                SpatialTree = name is "sq_shade_tree" or "sq_topiary",
            });
        }
    }

    /// <summary>A centrepiece in the middle of the square and stalls, planters and a notice board round its edge.</summary>
    private void DressSquare(TownPlan plan, StreetProps props, ulong seed)
    {
        int tier = _run!.World.TownTier(_region);
        int cx = plan.CenterX;
        int cy = plan.CenterY;
        if (plan[cx, cy] != TownTile.Plaza)
        {
            return;
        }

        string centre = tier switch
        {
            0 => "sq_shade_tree",
            1 => seed % 2 == 0 ? "sq_fountain" : "sq_shade_tree",
            _ => seed % 3 == 0 ? "sq_statue_rider" : "sq_fountain",
        };
        if (_monument is not null && props.Sprite(_monument) is not null)
        {
            // The culture's monument takes the middle; a grown town keeps its fountain or statue at the square's ends.
            Stand(props, _monument, (cx + 0.5f) * Tile, (cy + 1) * Tile - 2);
            if (tier >= 2)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    int ex = cx + side * 6;
                    if (plan.InBounds(ex, cy) && plan[ex, cy] == TownTile.Plaza)
                    {
                        Stand(props, centre == "sq_shade_tree" ? "sq_fountain" : centre, (ex + 0.5f) * Tile, (cy + 1) * Tile - 2);
                    }
                }
            }
        }
        else
        {
            Stand(props, centre, (cx + 0.5f) * Tile, (cy + 1) * Tile - 2);
        }

        // Along the square's top and bottom edges: stalls on the market side, planters and a board on the other.
        string[] stalls = { "sq_stalls3", "sq_fruit", "sq_cloth", "sq_potter", "sq_fish" };
        int row = 0;
        for (int x = cx - 8; x <= cx + 8; x += 3)
        {
            foreach (int side in new[] { -1, 1 })
            {
                int y = cy + side * 3;
                if (!plan.InBounds(x, y) || plan[x, y] != TownTile.Plaza || (Math.Abs(x - cx) < 2))
                {
                    continue;
                }

                uint roll = TownGround.Hash(x, y, seed ^ 0x5a5aUL);
                string name = side > 0 ? stalls[(int)(roll % (uint)stalls.Length)] : roll % 3 == 0 ? "sq_notice" : roll % 3 == 1 ? "sq_planter" : "sq_column_lamp";
                if (side > 0 && tier == 0 && row++ > 1)
                {
                    continue;
                }

                Stand(props, name, (x + 0.5f) * Tile, (y + 1) * Tile - 3);
            }
        }
    }

    /// <summary>Lamps and street trees at an even step along the open ground beside the main roads.</summary>
    private void DressAvenues(TownPlan plan, StreetProps props, bool[] inside, ulong seed)
    {
        int tier = _run!.World.TownTier(_region);
        string tree = _ambience?.Drift switch
        {
            "sand" or "dust" => "st_palm_pot",
            _ => tier >= 2 ? "sq_topiary" : "sq_shade_tree",
        };
        for (int y = 1; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                if (!Free(plan, x, y) || (plan.Walled && !inside[y * plan.Width + x]))
                {
                    continue;
                }

                bool roadAbove = plan[x, y - 1] == TownTile.Road;
                bool roadBelow = plan[x, y + 1] == TownTile.Road;
                bool roadLeft = plan[x - 1, y] == TownTile.Road;
                bool roadRight = plan[x + 1, y] == TownTile.Road;
                bool along = (roadAbove || roadBelow) && x % 4 == 0 || (roadLeft || roadRight) && y % 4 == 0;
                if (!along)
                {
                    continue;
                }

                _dressed.Add((x, y));
                bool lamp = (x + y) / 4 % 2 == 0;
                string name = lamp ? (tier >= 1 ? "sq_column_lamp" : "st_lantern_stone") : tree;
                if (name == "sq_shade_tree" && TownGround.Hash(x, y, seed) % 3 != 0)
                {
                    name = "sq_planter";
                }

                Stand(props, name, (x + 0.5f) * Tile, (y + 1) * Tile - 2);
            }
        }
    }

    /// <summary>Farmland in blocks of two-by-two plots outside the walls (or beyond the houses of an open village).</summary>
    private void DressOutskirts(TownPlan plan, StreetProps props, bool[] inside, ulong seed)
    {
        IReadOnlyList<string> crops = _ambience?.Fields is { Count: > 0 } f ? f : new[] { "ok_wheat", "ok_veg" };
        int rx = plan.Width / 2 - 4;
        int ry = plan.Height / 2 - 3;
        bool Outside(int x, int y)
        {
            if (plan.Walled)
            {
                return !inside[y * plan.Width + x];
            }

            float dx = (x - plan.CenterX) / (float)rx;
            float dy = (y - plan.CenterY) / (float)ry;
            return dx * dx + dy * dy > 0.8f;
        }

        Vector2I? millBank = _run?.World.RegionData(_region).Terrain == Terrain.River ? FindMillBank() : null;
        bool hasMill = millBank is not null;
        for (int by = 0; by + 1 < plan.Height; by += 2)
        {
            for (int bx = 0; bx + 1 < plan.Width; bx += 2)
            {
                if (!CanDressPatch(bx, by))
                {
                    continue;
                }

                // Blocks of six by four tiles grow one crop, so the land reads as tidy fields.
                int block = (bx / 6) * 31 + by / 4;
                uint roll = TownGround.Hash(block, 7, seed ^ 0xf1e1dUL);
                uint spot = TownGround.Hash(bx, by, seed ^ 0xbeadUL) % 100;
                string crop = crops[(int)(roll % (uint)crops.Count)];
                string name = crop;
                if (millBank == new Vector2I(bx, by))
                {
                    name = "ok_waterwheel";
                }
                else if (spot < 4)
                {
                    name = "ok_haystack";
                }
                else if (spot < 6 && !hasMill)
                {
                    bool water = plan.InBounds(bx, by + 2) && plan[bx, by + 2] == TownTile.Water;
                    name = water ? "ok_waterwheel" : crops.Contains("ok_wheat") || crops.Contains("ok_millet") ? "ok_windmill" : "ok_field_hut";
                    hasMill = true;
                }
                else if (spot < 8)
                {
                    name = spot % 2 == 0 ? "ok_bees" : "ok_ox_cart";
                }
                else if (crop == "ok_sheep")
                {
                    name = spot % 3 == 0 ? "ok_sheep" : "ok_fence";
                }

                _dressed.Add((bx, by));
                _dressed.Add((bx + 1, by));
                _dressed.Add((bx, by + 1));
                _dressed.Add((bx + 1, by + 1));
                Stand(props, name, (bx + 1) * Tile, (by + 2) * Tile - 2);
            }
        }

        bool CanDressPatch(int x, int y) =>
            Free(plan, x, y) && Free(plan, x + 1, y) && Free(plan, x, y + 1) && Free(plan, x + 1, y + 1)
            && Outside(x, y) && Outside(x + 1, y + 1);

        Vector2I? FindMillBank()
        {
            Vector2I? best = null;
            int nearest = int.MaxValue;
            for (int y = 0; y + 1 < plan.Height; y += 2)
            {
                for (int x = 0; x + 1 < plan.Width; x += 2)
                {
                    if (!CanDressPatch(x, y) || !TouchesWater(x, y))
                    {
                        continue;
                    }

                    int dx = x + 1 - plan.CenterX;
                    int dy = y + 1 - plan.CenterY;
                    int distance = dx * dx + dy * dy;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        best = new Vector2I(x, y);
                    }
                }
            }
            return best;
        }

        bool TouchesWater(int x, int y)
        {
            for (int step = 0; step < 2; step++)
            {
                if (WaterAt(x + step, y - 1) || WaterAt(x + step, y + 2)
                    || WaterAt(x - 1, y + step) || WaterAt(x + 2, y + step))
                {
                    return true;
                }
            }
            return false;
        }
        bool WaterAt(int x, int y) => plan.InBounds(x, y) && plan[x, y] == TownTile.Water;

        // A wayside shrine beside the road out of each gate.
        for (int y = 1; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                if (plan[x, y] == TownTile.Gate)
                {
                    foreach ((int dx, int dy) in new[] { (2, 2), (-2, 2), (2, -2), (-2, -2) })
                    {
                        if (Free(plan, x + dx, y + dy) && Outside(x + dx, y + dy))
                        {
                            _dressed.Add((x + dx, y + dy));
                            Stand(props, "ok_shrine", (x + dx + 0.5f) * Tile, (y + dy + 1) * Tile - 2);
                            break;
                        }
                    }
                }
            }
        }
    }
}
