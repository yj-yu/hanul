using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Two ranks each side. Keep the instructor's sightline and the entire walk
    // from the door open. The ranks do not block the visitor.
    private const int MusterPlaces = 16;

    private static Vector2 MusterPlace(int i)
    {
        float x = 38 + i % 4 * 23;
        return new Vector2(i % 8 < 4 ? x : RoomWidth - x, RoomWall + 58 + i / 8 * 25);
    }

    // Inlaid brass on timber, baked into the same floor in both renderers. The
    // marks stay when a file is missing. Only the people change during a levy.
    private static void PaintMusterRanks(Image floor)
    {
        Color brass = new("#c4985f");
        Color shadow = new("#503939");
        for (int i = 0; i < MusterPlaces; i++)
        {
            var p = (Vector2I)MusterPlace(i) - new Vector2I(0, RoomWall);
            for (int side = -1; side <= 1; side += 2)
            {
                int x = p.X + side * 7;
                int start = side < 0 ? x : x - 3;
                floor.FillRect(new Rect2I(start, p.Y + 4, 4, 1), shadow);
                floor.FillRect(new Rect2I(start, p.Y + 3, 4, 1), brass);
                floor.FillRect(new Rect2I(x, p.Y + 1, 1, 2), brass);
            }
        }
    }

    private static Vector2 HallDoorPost(int side) => RoomExitPoint + new Vector2(side * 40f, -13f);
    private static Vector2 HallStandardPost(Army army) => HallDoorPost(army.Strength >= 2 ? -1 : 1);

    // Both posts come from the same visible roll. A depleted company
    // cannot put a second copy of its sole survivor across the door.
    private static (int Bearer, int Sentry) HallPosts(Army army, Span<int> slots, HallEscort? file)
    {
        int shown = CompanyRanks.Fill(army, slots);
        if (shown == 0) return (-1, -1);
        int bearer = file?.Bearer(slots) ?? slots.IndexOfAnyExcept(-1);
        if (shown == 1 && army.Strength >= 2)
        {
            // Rounding a battered column down to one visible soldier must
            // not empty the second post if another real survivor can serve.
            int place = bearer == 2 ? 4 : 2;
            for (int i = army.Squads.Count - 1; i >= 0; i--)
            {
                if (army.Squads[i].Count <= (i == slots[bearer] ? 1 : 0)) continue;
                slots[place] = i;
                break;
            }
        }
        for (int i = slots.Length - 1; i >= 0; i--)
        {
            if (slots[i] < 0 || i == bearer) continue;
            // Prefer the right file in the last surviving squad.
            if ((i & 1) != 0 && i - 1 != bearer && slots[i - 1] == slots[i]) return (bearer, i - 1);
            return (bearer, i);
        }
        return (bearer, -1);
    }

    private static Vector2 HallRankFeet(int i, int bearer, int sentry, float progress, float duty)
    {
        Vector2 rank = HallFileFeet(i == 0 ? bearer : i, progress);
        if (i != sentry || duty == 0f) return rank;
        // Turn through the open aisle before approaching from the inside.
        var bend = RoomExitPoint + new Vector2(22f, -56f);
        return duty < .55f ? rank.Lerp(bend, duty / .55f)
            : bend.Lerp(HallDoorPost(1), (duty - .55f) / .45f);
    }

    private void MusterHall(TownSpatialView? view, Color tint, Node2D? canvas = null,
        List<(float Y, Action Draw)>? order = null)
    {
        if (_inside?.Venue != "barracks" || _run is null) return;
        var watch = _run.DutyAt(_region);
        var led = TownCompany;
        Army? army = led ?? watch.Company;
        var file = _hallEscort?.Company == army ? _hallEscort : null;
        bool posted = led == null && army is { State: ArmyState.Idle };
        float duty = file?.Duty ?? (posted ? 1f : 0f);
        float lastDuty = file?.PreviousDuty ?? duty;

        // The local relief waits near the tables while the regulars are
        // posted. Reverse the same walk on taking command again.
        GateDuty relief = watch;
        if (posted)
        {
            // Read reserves live. A former garrison can move away or lose
            // its last soldiers while the player remains in the room.
            Army? resting = file?.Relieved?.Company ?? (watch.IsLevy ? watch.Garrison : null);
            if (resting is not { State: ArmyState.Idle, AtSea: false, Strength: > 0 } || resting.Node != _region
                || _run.World.SideOf(resting) != _run.ViewFaction) resting = null;
            relief = watch with { Militia = null, Garrison = resting };
        }
        Army? standard = posted ? null : relief.Company;
        for (int side = -1; side <= 1; side += 2)
        {
            if (!relief.Posted(side)) continue;
            var place = HallDoorPost(side);
            var retreat = new Vector2(19f * side, -26f);
            float fraction = Mathf.Clamp(duty * 1.65f, 0f, 1f);
            var feet = place + retreat * fraction;
            var step = retreat * (fraction - Mathf.Clamp(lastDuty * 1.65f, 0f, 1f));
            var post = new DutyPost(feet, step == Vector2.Zero ? RoomExitPoint - feet : step,
                side, relief.UnitAt(side), standard, step == Vector2.Zero ? 0f : fraction * retreat.Length());
            if (view != null) DrawDutyPost(post, view, null, tint);
            else order!.Add((feet.Y, FlatDutyPost(canvas!, post)));
            standard = null;
        }

        if (army is not { State: ArmyState.Idle }) return;
        Span<int> slots = stackalloc int[CompanyLimit];
        var (bearer, sentry) = HallPosts(army, slots, file);
        if (bearer < 0) return;
        float progress = file?.Progress ?? 0f;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] < 0) continue;
            bool carrying = i == bearer;
            if (carrying && file is { Waiting: true }) continue;
            ContentId unit = army.Squads[slots[i]].Unit;
            int look = carrying && file?.StreetUnit == unit ? file.StreetLook : i;
            Vector2 feet = carrying ? file?.Feet ?? HallStandardPost(army)
                : HallRankFeet(i, bearer, sentry, progress, duty);
            Vector2 step = carrying ? (file is { Moving: true } ? file.Heading : Vector2.Zero)
                : file == null ? Vector2.Zero : feet - HallRankFeet(i, bearer, sentry, file.Previous, lastDuty);
            Vector2 heading = step != Vector2.Zero ? step
                : posted && (carrying || i == sentry) ? RoomExitPoint - feet
                : carrying && feet.Y > HallPost ? _hero - feet
                : progress > 0 ? RoomExitPoint - feet : _keeper - feet;
            Vector2 direction = view?.FieldDirection(heading) ?? heading;
            var (left, rear) = !carrying || file == null ? FacingAlong(direction, heading.X < 0, false)
                : ProjectedFacing(direction, heading.X < 0, ref file.Facing);
            float walked = carrying ? file?.Walked ?? 0f : progress * 76f + (i == sentry ? duty * 75f : 0f);
            Army? colours = carrying ? army : null;
            float shoulder = file?.Side ?? -1f;
            if (view is not null)
                DrawCompanySprite(colours, feet, unit, look, left, rear, step != Vector2.Zero, view, null, tint,
                    walked: walked, silkSide: shoulder);
            else
                order!.Add((feet.Y, FlatMusterFigure(canvas!, feet, unit, look, left, rear, colours, shoulder, step != Vector2.Zero, walked)));
        }
    }

    // Keep draw closures out of the spatial renderer's hot path.
    private Action FlatDutyPost(Node2D canvas, DutyPost post) =>
        () => DrawDutyPost(post, null, canvas, Colors.White);

    private Action FlatMusterFigure(Node2D canvas, Vector2 feet, ContentId unit, int index,
        bool left, bool rear, Army? colours, float shoulder, bool moving, float walked) =>
        () => DrawCompanySprite(colours, feet, unit, index, left, rear, moving,
            null, canvas, Colors.White, walked: walked, silkSide: shoulder);
}
