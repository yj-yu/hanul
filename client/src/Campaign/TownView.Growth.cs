using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town seen growing: the view remembers what stood in each town when the hero last walked it, and on the next
/// visit every building that rose since then still has its scaffolding up, with timber, stone and a builder's cart
/// beside it, and the title counts the new buildings. Presentation only; the memory lasts for the session.
/// </summary>
public sealed partial class TownView
{
    private static readonly Dictionary<(ulong Seed, int Region), HashSet<string>> SeenTowns = new();
    private static readonly string[] Scaffolds = { "bs_frame_house", "bs_frame_tall", "bs_roofing", "bs_stone_wall" };
    private static readonly string[] Materials = { "bs_timber", "bs_stones", "bs_bricks", "bs_tiles", "bs_sand", "bs_sawhorse", "bs_handcart", "bs_mortar", "bs_lime" };

    private readonly HashSet<int> _fresh = new();

    private static string LotKey(TownLot lot) => $"{lot.Structure}:{lot.X}:{lot.Y}:{(int)lot.Facing}";

    /// <summary>
    /// Compares the plan with what stood at the last visit and marks the new buildings. When most of the town moved
    /// (the plan was drawn afresh after the town grew a size) nothing is marked, since nothing would read as new.
    /// </summary>
    private void NoteGrowth(TownPlan plan, bool entering)
    {
        var key = (_run!.World.Seed, _region);
        var now = new HashSet<string>();
        foreach (TownLot lot in plan.Lots)
        {
            now.Add(LotKey(lot));
        }

        if (entering)
        {
            _fresh.Clear();
        }

        if (SeenTowns.TryGetValue(key, out HashSet<string>? before))
        {
            var added = new List<TownLot>();
            foreach (TownLot lot in plan.Lots)
            {
                if (!before.Contains(LotKey(lot)) && !_defs[lot.Structure].Decor && !lot.ByHand)
                {
                    added.Add(lot);
                }
            }

            if (added.Count > 0 && added.Count <= Math.Max(6, plan.Lots.Count / 4))
            {
                foreach (TownLot lot in added)
                {
                    _fresh.Add(lot.Id);
                }
            }
        }

        SeenTowns[key] = now;
    }

    private string GrowthTitle() => _fresh.Count > 0 ? Loc.F(" · 새로 선 건물 {0}채", _fresh.Count) : string.Empty;

    /// <summary>Scaffolding over each new building and its materials stacked on the open ground beside it.</summary>
    private void DressBuilding(TownPlan plan, StreetProps props)
    {
        foreach (int id in _fresh)
        {
            if (plan.LotById(id) is not { } lot)
            {
                continue;
            }

            StructureDef def = _defs[lot.Structure];
            (int w, int h) = TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
            uint roll = TownGround.Hash(lot.X, lot.Y, (ulong)id * 2654435761UL);
            string scaffold = Scaffolds[(int)(roll % (uint)Scaffolds.Length)];
            if (props.Sprite(scaffold) is { } frame)
            {
                // The frame stands just in front of the building's face, so it reads as built round it.
                float feet = (lot.Y + h) * Tile + 0.5f;
                float cx = (lot.X + w / 2f) * Tile;
                _placed.Add(new Placed(frame, new Vector2(Mathf.Round(cx - frame.Width / 2f), feet - frame.Feet - 2), feet) { SpatialProp = "frame" });
            }

            // Materials on free open tiles round the lot.
            int laid = 0;
            for (int ring = 0; ring < 2 * (w + h) + 4 && laid < 2; ring++)
            {
                int x = ring % 2 == 0 ? lot.X - 1 - laid : lot.X + w + laid;
                int y = lot.Y + h - 1 - ring / 4;
                if (!plan.InBounds(x, y) || plan[x, y] != TownTile.Open || _occupancy[y * plan.Width + x] != 0 || _dressed.Contains((x, y)))
                {
                    continue;
                }

                string name = Materials[(int)((roll >> (laid * 4 + 3)) % (uint)Materials.Length)];
                _dressed.Add((x, y));
                Stand(props, name, (x + 0.5f) * Tile, (y + 1) * Tile - 2);
                laid++;
            }
        }
    }
}
