using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum WalkStage { Meeting, Waiting, Leading, Returning, Home }

    private sealed class LanternWalk(SavedBattleReview report, Npc bearer, Vector2I door)
    {
        public readonly SavedBattleReview Report = report;
        public readonly Npc Bearer = bearer;
        public readonly Vector2I Door = door;
        public WalkStage Stage;
        public float Clock;
        public string? Words;
        public float Spoken;
        public bool Turned;
        public int CheckedAt = -1;
        public TaleTable? Table;
    }

    private LanternWalk? _lanternWalk;
    private bool _walkingWithGuard;

    private void MeetLantern(CampaignRun run)
    {
        _lanternWalk = null;
        _walkingWithGuard = false;
        if (_tavernDoor is not { } door || _sprites is null) return;
        if (run.ReturningGuardAt(_region) is not { GuardReturn: { } guard } report)
        {
            FindInnTable(run, door);
            return;
        }

        // Approach from the actual way to the inn, stopping one paving stone short of the player.
        var road = PathTo(TileOf(_hero), door);
        if (road.Count < 2) return;
        int start = Math.Min(4, road.Count - 2);
        var bearer = new Npc(-1, run.Content.GetUnit(guard.Unit).Culture, -1)
        {
            Position = TileCentre(road[start]), Role = NpcRole.Watch,
            Path = road.GetRange(0, start),
        };
        bearer.Path.Reverse();
        bearer.FaceAlong(_hero - bearer.Position);
        _lanternWalk = new LanternWalk(report, bearer, door);
    }

    private bool BesideLantern => _lanternWalk is { Stage: WalkStage.Waiting } walk
        && walk.Bearer.Position.DistanceSquaredTo(_hero) <= 24 * 24;

    private bool PointsToLantern(Vector2 pointer) => BesideLantern && _lanternWalk is { } walk
        && (ToView(walk.Bearer.Position) - Vector2.Down * (10 * _zoom)).DistanceTo(pointer) <= 14f * _zoom;

    private static void SayAtLantern(LanternWalk walk, string words)
    {
        walk.Words = words;
        walk.Spoken = 3.8f;
    }

    private bool FollowLantern()
    {
        if (!BesideLantern || _lanternWalk is not { } walk || _run is not { } run
            || !ReferenceEquals(run.ReturningGuardAt(_region), walk.Report)) return false;

        // Follow the same street, not the shorter route through an open yard. Never open the inn automatically.
        var here = TileOf(_hero);
        var beside = TileOf(walk.Bearer.Position);
        var road = PathTo(here, beside, streetsOnly: false);
        var lead = PathTo(beside, walk.Door);
        if (lead.Count == 0 && beside != walk.Door)
            lead = PathTo(beside, walk.Door, streetsOnly: false);
        if ((road.Count == 0 && here != beside) || (lead.Count == 0 && beside != walk.Door)) return false;
        ClearWalk();
        foreach (var step in road) _walkPath.Add(TileCentre(step));
        foreach (var step in lead) _walkPath.Add(TileCentre(step));
        // Yield the last two stones. The guard turns to greet the hero from the street
        // instead of vanishing under the inn's eaves on top of the hero.
        if (lead.Count >= 3) lead.RemoveRange(lead.Count - 2, 2);
        _walkingWithGuard = true;
        walk.Stage = WalkStage.Leading;
        walk.Bearer.Path = lead;
        if (lead.Count > 0 && !walk.Turned)
            InviteStoryGuest(walk, _run!, TileCentre(lead[^1]) + new Vector2(5, -2));
        walk.Bearer.Jitter = new Vector2(5, -2);
        walk.Clock = 0;
        SayAtLantern(walk, walk.Turned ? Loc.T("천천히 가십시다.") : Loc.T("주막에 장수님 자리도 비워 뒀습니다."));
        GameAudio.Play("cloth2", -6f, 200);
        return true;
    }

    private void WalkLantern(float delta)
    {
        if (_lanternWalk is not { } walk || _run is not { } run || Building || !AcceptsWorldInput
            || Chatting || InnOpen || Card.Visible) return;
        Npc guard = walk.Bearer;
        guard.Moving = false;
        if (walk.CheckedAt != run.World.Tick || _tavernDoor != walk.Door)
        {
            walk.CheckedAt = run.World.Tick;
            if (_tavernDoor != walk.Door || (walk.Stage != WalkStage.Home && !ReferenceEquals(run.ReturningGuardAt(_region), walk.Report)))
            {
                if (_walkingWithGuard) ClearWalk();
                walk.Table?.LetGuestGo();
                _lanternWalk = null;
                return;
            }
        }
        walk.Clock += delta;
        walk.Spoken -= delta;
        float gap = guard.Position.DistanceTo(_hero);
        switch (walk.Stage)
        {
            case WalkStage.Meeting:
            case WalkStage.Returning:
                WalkNpcRoute(guard, 32f * delta);
                if (guard.Path.Count != 0) break;
                guard.FaceAlong(_hero - guard.Position);
                string place = run.RegionName(walk.Report.Region);
                if (walk.Stage == WalkStage.Returning)
                    SayAtLantern(walk, Loc.T("뒤에 남은 분이 계시면 돌아가야죠."));
                else
                    SayAtLantern(walk, walk.Report.GuardReturn!.Value.AtWater
                        ? Loc.F("{0} 물가에서 저흴 데리러 오셨죠.\n이번엔 제가 마중 왔습니다.", place)
                        : Loc.F("{0}에서 저희를 기다려 주셨죠.\n이번엔 제가 마중 왔습니다.", place));
                GameAudio.Play("bong_001", -8f, 300);
                walk.Stage = WalkStage.Waiting;
                walk.Clock = 0;
                break;
            case WalkStage.Waiting:
                guard.FaceAlong(_hero - guard.Position);
                break;
            case WalkStage.Leading:
                if (guard.Path.Count > 0 && gap < 42f)
                    WalkNpcRoute(guard, 58f * delta * (float)run.Time.LocalWalkMultiplier);
                else guard.FaceAlong(_hero - guard.Position);
                if (guard.Path.Count == 0 && gap < 48f && _hero.DistanceTo(TileCentre(walk.Door)) <= 10f
                    && run.CompleteGuardWalk(_region, walk.Report))
                {
                    walk.Stage = WalkStage.Home;
                    walk.Clock = 0;
                    OpenTaleTable(walk, run);
                    GameAudio.Play("bong_001", -5f, 300);
                    SayAtLantern(walk, walk.Report.GuardReturn!.Value.Wounded > 0
                        ? Loc.T("다친 동무들 몫은 제가 싸 갈게요.")
                        : Loc.T("주모, 한 그릇 더요! 우리 장수님 오셨어요."));
                }
                else if (!_walkingWithGuard && !_moving && gap > 24f)
                {
                    // Wait for the player to stop before choosing a meeting point. Allow courtyards
                    // but never cross a wall or stop a whole street away on the wrong side of one.
                    guard.Path = PathTo(TileOf(guard.Position), TileOf(_hero), streetsOnly: false);
                    if (guard.Path.Count > 1 && TileCentre(guard.Path[^2]).DistanceTo(_hero) <= 24f)
                        guard.Path.RemoveAt(guard.Path.Count - 1);
                    guard.Jitter = Vector2.Zero;
                    walk.Turned = true;
                    walk.Stage = WalkStage.Returning;
                    walk.Clock = 0;
                }
                else if (!_walkingWithGuard && guard.Path.Count == 0 && gap <= 24f && _hero.DistanceTo(TileCentre(walk.Door)) > 10f)
                    walk.Stage = WalkStage.Waiting;
                break;
            case WalkStage.Home:
                if (walk.Table is not null) TendTable(walk, run, delta);
                else if (walk.Clock >= 5f) _lanternWalk = null;
                break;
        }
    }

    private bool PaintGuardGreeting(Node2D canvas)
    {
        if (Building || Chatting || InnOpen || Card.Visible || _lanternWalk is not { } walk) return false;
        if (PaintTableTalk(canvas, walk)) return true;
        if (walk is not { Spoken: > 0, Words: { } line }) return false;
        Vector2 at = ToView(walk.Bearer.Position);
        if (at.X < 0 || at.Y < 0 || at.X > Width || at.Y > Height) return false;
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        string name = Loc.Of(_run!.Content.GetUnit(walk.Report.GuardReturn!.Value.Unit).Names);
        Rect2? bounds = DrawBubble(canvas, at - Vector2.Down * (SpriteSize + 2) * _zoom,
            line, name, 178f, Mathf.Min(1f, walk.Spoken * 4), CaptionClock?.CaptionBoundsIn(this) ?? default);
        if (SpatialActive) PaintSpatialSigns(canvas, _spatial!.VisibleGround(36f), bounds);
        return true;
    }

    private void PaintLantern(Node2D canvas)
    {
        if (Building || _lanternWalk is not { } walk) return;
        Npc guard = walk.Bearer;
        Vector2 foot = ToView(guard.Position);
        if (foot.X < -18 || foot.Y < -12 || foot.X > Width + 18 || foot.Y > Height + 32) return;
        float turn = WatchFacesLeft(guard) ? -1f : 1f;
        float bob = UiFx.Still ? 0 : Mathf.Sin(guard.Walked * 0.31f) * 0.9f;
        Vector2 lamp = foot + new Vector2(turn * 10, -17 + bob) * _zoom;
        canvas.DrawLine(foot + new Vector2(turn * 5, -9) * _zoom, lamp - Vector2.Down * 4 * _zoom, PoleColor, _zoom);
        float radius = 19f * _zoom;
        canvas.DrawTextureRect(WorldLight.Glow, new Rect2(lamp - Vector2.One * radius, Vector2.One * (radius * 2f)),
            false, new Color(1, 0.57f, 0.19f, 0.82f));
        canvas.DrawRect(new Rect2(lamp - new Vector2(3, 4) * _zoom, new Vector2(6, 8) * _zoom), new Color("#68381e"));
        canvas.DrawRect(new Rect2(lamp - new Vector2(2, 3) * _zoom, new Vector2(4, 6) * _zoom), new Color("#ffac36"));
        canvas.DrawRect(new Rect2(lamp - new Vector2(1, 2) * _zoom, new Vector2(2, 4) * _zoom), new Color("#fff4b2"));
        PaintTaleTable(canvas, walk);
        // The lights that flew up at the ford come to rest on the pole. Three birds fly again at the inn.
        float age = walk.Stage == WalkStage.Home && !UiFx.Still ? Math.Min(1f, walk.Clock / 2f) : 0f;
        for (int i = -1; i <= 1; i++)
        {
            float phase = UiFx.Still ? 0f : _time * 3f + i * 1.7f;
            Vector2 p = lamp + new Vector2(i * (6 + age * 21), -8 - 24 * age + 1.5f * Mathf.Sin(phase)) * _zoom;
            var wings = new Color(UiPalette.GoldHi, 1f - age);
            float lift = (1 + age * 2) * Mathf.Sin(phase * 2);
            for (int side = -1; side <= 1; side += 2)
                canvas.DrawLine(p, p + new Vector2(side * (2 + age * 2), lift) * _zoom, wings, _zoom);
        }
    }
}
