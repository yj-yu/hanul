using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private enum TableStage { Waiting, Joining, Seated, Story }

    private sealed class TaleTable(Vector2 anchor, Vector2 heroSeat, Vector2? guestSeat)
    {
        public readonly Vector2 Anchor = anchor;
        public readonly Vector2 HeroSeat = heroSeat;
        public readonly Vector2? GuestSeat = guestSeat;
        public Npc? Guest;
        public List<Vector2I>? GuestRoute;
        public CampaignRun.InnTale? Offer;
        public CampaignRun.TaleResult? Story;
        public TableStage Stage;
        public int Tick = -1;
        public float Age;

        public void LetGuestGo()
        {
            if (Guest is { } guest && guest.Path == GuestRoute) guest.Path.Clear();
            Guest = null;
            GuestRoute = null;
        }
    }

    // A saved homecoming must not start the escort twice. The soldier waits at the inn
    // only while this town still has the actual storyteller encounter the player put aside.
    private void FindInnTable(CampaignRun run, Vector2I door)
    {
        if (run.InnTaleAt(_region) is not { } offer
            || run.GuardCompanyAt(_region, true) is not { GuardReturn: { } company } report) return;
        var road = PathTo(TileOf(_hero), door);
        if (road.Count < 3) return;
        var guard = new Npc(-1, run.Content.GetUnit(company.Unit).Culture, -1)
        {
            Position = TileCentre(road[^3]) + new Vector2(5, -2), Role = NpcRole.Watch,
        };
        var walk = new LanternWalk(report, guard, door) { Stage = WalkStage.Home };
        InviteStoryGuest(walk, run, guard.Position);
        if (walk.Table is not { } table) return;
        table.Offer = offer;
        guard.FaceAlong(table.Anchor - guard.Position);
        _lanternWalk = walk;
    }

    // Choose free paving stones around the lantern. Keep the three silhouettes apart in
    // the current projection, without pulling an off-duty or absent person into the scene.
    private void InviteStoryGuest(LanternWalk walk, CampaignRun run, Vector2 foot)
    {
        var world = run.World;
        if (world.EncounterOf(run.HeroId) is not { Scene: 0 } active || active.Region != _region
            || world.EncounterList[active.Def].Id.Value != "core:encounter/roadside_inn_tales"
            || _plan is not { } plan) return;
        Vector2I start = TileOf(foot);
        Vector2 look = ToView(foot);
        Vector2? FindSeat(Vector2 offset, Vector2 avoid)
        {
            float best = 24f * 24f;
            Vector2? seat = null;
            for (int y = start.Y - 4; y <= start.Y + 4; ++y)
            for (int x = start.X - 4; x <= start.X + 4; ++x)
            {
                if (!plan.InBounds(x, y)) continue;
                Vector2I at = new(x, y);
                if (_blocked[Index(at)] || at == walk.Door) continue;
                Vector2 p = TileCentre(at);
                if (HeroBlocked(p) || HeroBlocked(p.Lerp(foot, 0.25f))
                    || HeroBlocked(p.Lerp(foot, 0.5f)) || HeroBlocked(p.Lerp(foot, 0.75f))) continue;
                Vector2 projected = (ToView(p) - look) / _zoom;
                if (projected.LengthSquared() < 15 * 15 || p.DistanceTo(avoid) < 15) continue;
                float score = projected.DistanceSquaredTo(offset);
                if (score < best)
                {
                    best = score;
                    seat = p;
                }
            }
            return seat;
        }
        if (FindSeat(new Vector2(23, 14), foot) is not { } here) return;
        Vector2 there = FindSeat(new Vector2(41, -2), here) ?? foot;
        Vector2 centre = there == foot ? (here + foot) * 0.5f : (here + foot + there) / 3;
        walk.Table = new TaleTable(centre, here, there == foot ? null : there);
        if (walk.Stage == WalkStage.Leading) CallTableGuest(walk.Table, run);
    }

    private void CallTableGuest(TaleTable table, CampaignRun run)
    {
        var world = run.World;
        if (table.GuestSeat is not { } there || table.Guest is not null || world.LetterFor(run.HeroId) is not { } letter || letter.From != _region
            || _npcs.Find(p => p.Id == letter.Carer) is not { Indoors: false } guest
            || !FreeToHear(guest, run)) return;
        var path = PathTo(TileOf(guest.Position), TileOf(there), streetsOnly: false);
        if (path.Count == 0 && TileOf(guest.Position) != TileOf(there)) return;
        // A volunteer with old news may walk with the party, but the conversation
        // and the identity of the messenger are still theirs after the story.
        guest.OnNewsRoute = false;
        guest.NewsAtHand = false;
        guest.Jitter = Vector2.Zero;
        guest.Path = table.GuestRoute = path;
        guest.Wait = 0;
        table.Guest = guest;
    }

    private bool FreeToHear(Npc guest, CampaignRun run) =>
        _npcs.Contains(guest) && ResidentStillHere(guest) && guest != _chatNpc
        && guest != _streetMeeting?.Left && guest != _streetMeeting?.Right && guest != _hearthNeighbour
        && run.World.CharacterById(guest.Id) is { IsAlive: true, Army: < 0, HeldBy: < 0, TravelTo: < 0 } person
        && !run.World.IsWorkingMarketShift(person) && !run.World.IsAsleep(person) && !run.World.IsBusy(person);

    private bool WalkToTable(Npc npc, float delta)
    {
        if (_lanternWalk?.Table is not { } table || table.Guest != npc || _run is not { } run) return false;
        if (npc.Path != table.GuestRoute || !FreeToHear(npc, run)
            || _lanternWalk.Stage is not (WalkStage.Home or WalkStage.Leading)
            || (_lanternWalk.Stage == WalkStage.Leading && !_walkingWithGuard)
            || (_lanternWalk.Stage == WalkStage.Home && table.Stage == TableStage.Waiting && _lanternWalk.Clock >= 9f))
        {
            table.LetGuestGo();
            return false;
        }
        if (!AcceptsWorldInput || Chatting || InnOpen || Building) return true;
        if (npc.Path.Count != 0) WalkNpcRoute(npc, 60f * delta * (float)run.Time.LocalWalkMultiplier);
        else npc.FaceAlong(table.Anchor - npc.Position);
        return true;
    }

    private void OpenTaleTable(LanternWalk walk, CampaignRun run)
    {
        if (run.InnTaleAt(_region) is not { } offer)
        {
            walk.Table?.LetGuestGo();
            walk.Table = null;
            return;
        }
        if (walk.Table is null || walk.Table.Anchor.DistanceTo(walk.Bearer.Position) > 50)
            InviteStoryGuest(walk, run, walk.Bearer.Position);
        if (walk.Table is { } table) table.Offer = offer;
    }

    private bool AtTable(TaleTable table) => _hero.DistanceTo(table.Anchor) < 62 || _atDoor?.Venue == "tavern";
    private bool CanJoin(TaleTable table) => _atGate || AtTable(table);
    private string? TableHint(string? normal)
    {
        if (_lanternWalk is not { Stage: WalkStage.Home, Table: { Offer: { } offer } table }) return null;
        if (table.Stage == TableStage.Seated)
        {
            string hear = offer.CanListen ? Loc.F("1  한 잔 사고 듣기 (은 {0})", offer.Price) : Loc.T("잔값이 모자란다");
            return hear + "\n" + Loc.F("2  {0} 이야기 들려주기", _run!.RegionName(_lanternWalk.Report.Region));
        }
        if (table.Stage != TableStage.Waiting || !CanJoin(table)) return null;
        string join = "Shift+E  " + Loc.T("주막 이야기판");
        return normal is null ? join : normal + "    " + join;
    }

    private bool TableInput(InputEventKey key)
    {
        if (_lanternWalk is not { Stage: WalkStage.Home, Table: { Offer: not null } table }
            || key.CtrlPressed || key.AltPressed || key.MetaPressed || key.Echo) return false;
        if (key.Keycode == Key.Escape && table.Stage is TableStage.Joining or TableStage.Seated)
        {
            ClearWalk();
            table.Stage = TableStage.Waiting;
            return true;
        }
        if (table.Stage == TableStage.Seated && !key.ShiftPressed && key.Keycode is Key.Key1 or Key.Key2)
        {
            TellAtTable(table, key.Keycode == Key.Key2);
            return true;
        }
        if (key.Keycode != Key.E || !key.ShiftPressed || table.Stage != TableStage.Waiting || !CanJoin(table))
            return false;
        JoinTable(table);
        return true;
    }

    private bool ClickTable(Vector2 pointer)
    {
        if (_lanternWalk is not { Stage: WalkStage.Home, Table: { Offer: not null } table }) return false;
        // Only the two displayed rows are clickable. The larger sign-avoidance
        // bounds would allow a click on the paving stones to buy a drink.
        if (table.Stage == TableStage.Seated && _townActionCaption is { Visible: true } panel
            && _townActionText is { } label && label.Text == TableHint(null) && label.GetLineCount() == 2)
        {
            Vector2 local = (pointer - panel.Position) / panel.Scale - label.Position;
            if (!new Rect2(Vector2.Zero, label.Size).HasPoint(local)) return false;
            TellAtTable(table, local.Y >= label.Size.Y / 2);
            return true;
        }
        if (table.Stage != TableStage.Waiting || ToView(table.Anchor).DistanceTo(pointer) > 13 * _zoom) return false;
        JoinTable(table);
        return true;
    }

    private void JoinTable(TaleTable table)
    {
        ClearWalk();
        CallTableGuest(table, _run!);
        WalkTo(table.HeroSeat);
        _walkingWithGuard = _walkPath.Count > 0;
        table.Stage = TableStage.Joining;
    }

    private void TellAtTable(TaleTable table, bool tell)
    {
        if (_run is not { } run || table.Offer is not { } offer || table.Stage != TableStage.Seated
            || _hero.DistanceTo(table.HeroSeat) > 8f || run.AnswerInnTale(offer, tell) is not { } result)
        {
            GameAudio.Play("cloth2", -8f, 180);
            return;
        }
        table.Story = result;
        table.Stage = TableStage.Story;
        table.Age = 0;
        GameAudio.Play("bong_001", -5f, 300);
    }

    private void TendTable(LanternWalk walk, CampaignRun run, float delta)
    {
        var table = walk.Table!;
        table.Age += delta;
        if (table.Stage == TableStage.Story)
        {
            if (table.Age >= 8f || !AtTable(table))
            {
                table.LetGuestGo();
                _lanternWalk = null;
            }
            return;
        }
        if (table.Tick != run.World.Tick)
        {
            table.Tick = run.World.Tick;
            if (run.InnTaleAt(_region) is not { } offer || table.Offer?.Encounter != offer.Encounter
                || offer.Battle != walk.Report.BattleId)
            {
                if (_walkingWithGuard) ClearWalk();
                table.LetGuestGo();
                _lanternWalk = null;
                return;
            }
            table.Offer = offer;
        }
        if (table.Stage == TableStage.Joining && !_walkingWithGuard)
        {
            if (_hero.DistanceTo(table.HeroSeat) > 8f)
            {
                table.Stage = TableStage.Waiting;
                return;
            }
            table.Stage = TableStage.Seated;
            table.Age = 0;
            walk.Spoken = 0;
            FaceHero(table.Anchor - _hero);
            walk.Bearer.FaceAlong(table.Anchor - walk.Bearer.Position);
            GameAudio.Play("cloth2", -5f, 200);
        }
        if (table.Stage == TableStage.Seated && _hero.DistanceTo(table.HeroSeat) > 8f)
            table.Stage = TableStage.Waiting;
    }
}
