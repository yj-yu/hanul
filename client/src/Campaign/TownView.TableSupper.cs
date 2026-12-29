using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const float BowlScale = .5f;

    // The serving moves from its own place to the diner's palm. No extra
    // bowl, action timer or saved state. A restored meal is already finished.
    private void ServeBowl(TownSpatialView? view, Node2D? flat, Color tint, TableSetting setting, bool hero)
    {
        Vector2 plate = SupperTableFoot + Vector2.Right * (hero ? -5.2f : 5.2f);
        Vector2 seat = hero ? GuestBench : TableSeat;
        bool still = TownSpatialView.SteadyCamera;
        int frame = setting == TableSetting.Finished ? 1
            : still || GameOptions.LowGraphics ? 2 : 2 + ((int)(_time * 4f) + (hero ? 1 : 0)) % 3;
        float reach = 0f;
        bool rear = false;
        Vector2 grip = Vector2.Zero;
        if (setting == TableSetting.Sharing && (!hero || TogetherAtBench))
        {
            // The guest tastes the rice first. Both hands return to the
            // table before the two empty bowls replace the hot servings.
            float elapsed = 7f - (_supperUntil - _time);
            float phase = (elapsed - (hero ? .91f : .14f)) % 3.5f;
            if (still) phase = hero ? .65f : 1.23f;
            reach = Mathf.SmoothStep(0f, .58f, phase) * (1f - Mathf.SmoothStep(1.83f, 2.52f, phase));
            if (reach > 0f)
            {
                Vector2 towards = hero ? Vector2.Right : Vector2.Left;
                Vector2 heading = view?.FieldDirection(towards) ?? towards;
                var facing = FacingAlong(heading, !hero, false);
                rear = facing.Rear;
                float taste = Mathf.SmoothStep(.69f, 1.14f, phase) * (1f - Mathf.SmoothStep(1.43f, 1.79f, phase));
                float side = Mathf.Lerp(6.1f, 8.1f, Mathf.Abs(heading.Normalized().X)) - taste * 1.7f;
                grip = new Vector2(facing.Left ? -side : side, -4.1f - .8f * taste);
                if (reach > .62f)
                {
                    int spoon = phase switch
                    {
                        < .79f => 0,
                        < 1.06f => 1,
                        < 1.4f => 2,
                        < 1.72f => 3,
                        _ => 0,
                    };
                    frame = 5 + spoon + (facing.Left ? 4 : 0);
                }
            }
        }

        float raise = 0f, scale = BowlScale;
        var art = BowlFrames[frame] ??= PaintTableBowl(frame);
        // Use the last second of the existing break, even if the player
        // has got up. Stack the actual place settings before lifting the
        // parcel. The stairs then take over at the same hand height.
        if (!still && setting == TableSetting.Finished && TableGuest is { Dining: true } diner
            && _hostTrip is { MealLeft: < 1.2f } trip && trip.Walker == diner)
        {
            if (trip.MealLeft <= .55f)
            {
                if (hero) return;
                var facing = FacingAlong(view?.FieldDirection(Vector2.Left) ?? Vector2.Left, true, false);
                rear = facing.Rear;
                float room = view == null ? 1f : WindowRiceScale;
                art = DishParcel();
                scale = HeldLoadScale * room;
                reach = 1f - Mathf.SmoothStep(.05f, .55f, trip.MealLeft);
                float bottom = HeldLoadHeight - art.GetHeight() * HeldLoadScale * .5f;
                grip = new Vector2((facing.Left ? -1f : 1f) * LoadReach(rear), -bottom) * WindowRiceScale;
            }
            else if (hero)
            {
                float stack = 1f - Mathf.SmoothStep(.65f, 1.2f, trip.MealLeft);
                plate.X += 10.4f * stack;
                raise = stack * (1.55f + 8f * (1f - stack));
            }
        }
        if (view != null)
        {
            _dishHits.Add(view.StageTableDish(art, plate, scale, tint, seat, grip, reach, rear, raise));
        }
        else if (flat != null)
        {
            var size = art.GetSize() * scale;
            var baseAt = (plate + Vector2.Up * (8f + raise)).Lerp(seat + grip * (PersonScale / RoomPersonScale), reach)
                + Vector2.Up * (reach * (1f - reach) * 8f);
            var corner = (baseAt - new Vector2(size.X * .5f, size.Y)).Round();
            if (reach == 0f) flat.DrawRect(new Rect2(baseAt.Round() - new Vector2(3, 1), new Vector2(6, 2)), Shadow);
            flat.DrawTextureRect(art, new Rect2(corner, size), false);
            _dishHits.Add((art, new Rect2(ToView(corner), size * _zoom), seat.Y + (hero ? .1f : 0f)));
        }
    }

    private static ImageTexture PaintTableSpoon(int frame)
    {
        // One thumb cradles the foot of the bowl. The other hand
        // turns the brass spoon and brings it back empty.
        int pose = (frame - 5) % 4;
        string[] rows =
        [
            ".............",
            ".............",
            ".............",
            pose == 2 ? ".ww.........." : ".............",
            pose == 2 ? "wwyw........." : pose == 3 ? ".gg.........." : ".............",
            pose == 2 ? ".ggggg......." : pose == 3 ? "..aggg......." : pose == 1 ? "...ww........" : ".............",
            pose >= 2 ? "..aaaggg....." : pose == 1 ? "..wwywg......" : "..........gk.",
            pose >= 2 ? ".....kaggffk." : pose == 1 ? "...ggggggffk." : "...kkkkkkgffk",
            pose >= 1 ? "..kwwwwwkffak" : "..kwwwgggffak",
            ".kwgyrrgkkaak",
            "kfwwyggwwwwk.",
            "kffwwwwwwwwk.",
            "kaacccccbbk..",
            ".kkbbbbbbk...",
            "...kkkkkk....",
            ".............",
        ];
        if (frame >= 9)
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new string(rows[i].Reverse().ToArray());
        return PaintHandLoad(rows, "kwcbygrfa",
            [new("#241931"), new("#fffae6"), new("#89d6dd"), new("#40618a"),
             new("#fff185"), new("#ffbd49"), new("#be4432"), new("#ffc59a"), new("#a65035")]);
    }
}
