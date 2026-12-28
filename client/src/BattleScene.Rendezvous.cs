using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private Button? _meetButton;
    private int _meetingId = -1, _meetingEnd, _joinedAt = -100;
    private FixVec2 _meetingOrigin;
    private bool _metWater, _metResistance;
    private (int Squad, bool Water, bool Engaged)? _firstReunion;
    private int _sightingTick = -1, _sightingSquad = -1;
    private GuardRendezvous _sighting;

    private GuardRendezvous SightGuard(Squad squad, General leader)
    {
        if (_sightingTick != World.Tick || _sightingSquad != squad.Id)
        {
            _sightingTick = World.Tick;
            _sightingSquad = squad.Id;
            _sighting = GuardRendezvous.Assess(World, squad, leader);
        }
        return _sighting;
    }

    private void MeetGuard()
    {
        if (!InVanguard || World.IsOver || LivingPlayerCommander() is not { InDuel: false } leader) return;
        if (_meetingId >= 0)
        {
            CancelMeeting();
            return;
        }
        if (GuardCandidate(leader, out bool following) is not { } squad || !following) return;
        GuardRendezvous sighting = SightGuard(squad, leader);
        if (sighting.Joined || sighting.Needed == 0) return;

        _meetingId = squad.Id;
        _meetingEnd = World.Tick + 6 * SimClock.BattleTicksPerSecond;
        _meetingOrigin = leader.Position;
        _metWater = World.GroundAt(leader.Position) is Ground.Ford or Ground.Water;
        _metResistance = sighting.Engaged;
        _guardReadoutTick = -1;
        _fx.Call(ToPixels(leader.Position) + new Vector2(0, -39).Rotated(_viewYawRadians), Loc.T("내가 가겠다!"), UiPalette.GoldHi, 1f);
        GameAudio.Play("cloth2", -5f, 300);
    }

    private void CancelMeeting()
    {
        _meetingId = -1;
        _guardReadoutTick = -1;
    }

    // The player walks back through the same ordinary input stream as WASD. Never move
    // the soldiers, override a manual step, or give credit for pressing a button alone.
    private FixVec2 MeetStep(General leader, FixVec2 manual, GeneralButtons buttons)
    {
        if (_meetingId < 0) return manual;
        if (!InVanguard || !leader.IsAlive || leader.InDuel || _escortId != _meetingId
            || (uint)_meetingId >= (uint)World.Squads.Count || !manual.IsZero
            || (buttons & (GeneralButtons.Dash | GeneralButtons.Duel)) != 0)
        {
            CancelMeeting();
            return manual;
        }

        Squad squad = World.Squads[_meetingId];
        if (!FollowingCommander(squad) || !GuardAvailable(squad))
        {
            CancelMeeting();
            return manual;
        }
        GuardRendezvous sighting = SightGuard(squad, leader);
        _metWater |= World.GroundAt(leader.Position) is Ground.Ford or Ground.Water;
        _metResistance |= sighting.Engaged;
        if (sighting.Joined)
        {
            // A formation can close up on its own while the general is standing still.
            if (FixVec2.DistanceSquared(_meetingOrigin, leader.Position) >= Fix64.One)
                _firstReunion ??= (squad.Id, _metWater, _metResistance);
            CancelMeeting();
            _joinedAt = World.Tick;
            GameAudio.Play("bong_001", -7f, 450);
            _fx.Call(ToPixels(leader.Position) + new Vector2(0, -39).Rotated(_viewYawRadians), Loc.T("함께 갑시다!"), UiPalette.Jade, 1.4f);
            return manual;
        }
        if (World.Tick >= _meetingEnd || sighting.Needed == 0)
        {
            CancelMeeting();
            _fx.Call(ToPixels(leader.Position) + new Vector2(0, -39).Rotated(_viewYawRadians), Loc.T("아직 닿지 못했다"), UiPalette.Cream);
            return manual;
        }
        return (sighting.MeetingPoint - leader.Position).Normalized();
    }

    private void RecordReunion()
    {
        if (_firstReunion is { } meeting && CampaignHandoff.Active)
            CampaignHandoff.RememberGuard(World, meeting.Squad, meeting.Water, meeting.Engaged);
        CancelMeeting();
    }

    // Three small, terrain-projected lights travel towards the men. Only the visible
    // player-owned escort contributes. Each step samples the same surface as the feet.
    private void DrawMeetingTrail()
    {
        if (!InVanguard || LivingPlayerCommander() is not { } leader) return;
        if (!UiFx.Still && World.Tick - _joinedAt is >= 0 and < 27)
        {
            // The three guides lift off together. Their flight follows the camera rather than terrain height.
            Vector2 foot = PresentedBattleFoot(_fx.GeneralAt(leader.Id, _session!.TickFraction));
            DrawSetTransform(foot, _viewYawRadians, Vector2.One);
            float age = (World.Tick - _joinedAt + _session.TickFraction) / 27f;
            for (int i = -1; i <= 1; i++)
            {
                float flap = MathF.Sin(18f * age + i * 1.3f);
                Vector2 bird = new(i * (7f + 18f * age), -4f - (i == 0 ? 40f : 32f) * age);
                Color wing = new(UiPalette.GoldHi, 1f - age * age);
                DrawCircle(bird, 3.4f, new Color(wing, wing.A * 0.15f));
                for (int side = -1; side <= 1; side += 2)
                    DrawLine(bird, bird + new Vector2(side * 3.5f, -1f + 2f * flap), wing, 1.05f);
            }
            DrawSetTransform(Vector2.Zero);
        }
        if (_meetingId < 0 || _meetingId != _escortId || (uint)_meetingId >= (uint)World.Squads.Count) return;
        Squad squad = World.Squads[_meetingId];
        if (!FollowingCommander(squad)) return;
        GuardRendezvous sighting = SightGuard(squad, leader);
        if (sighting.Joined || sighting.Needed == 0) return;
        Vector2 start = ToPixels(leader.Position);
        Vector2 path = (ToPixels(sighting.MeetingPoint) - start).LimitLength(76f);
        float phase = UiFx.Still ? 0f : (World.Tick % 15) / 15f;
        Color color = sighting.Engaged ? new Color("#ff9970") : UiPalette.GoldHi;
        for (int i = 0; i < 3; i++)
        {
            float t = (phase + i) / 3f;
            Vector2 at = PresentedBattleFoot(start + path * (0.21f + 0.79f * t));
            float size = 1.9f - 0.7f * t;
            DrawCircle(at, 2.2f * size, new Color(color, 0.14f));
            DrawCircle(at, size, new Color(color, 0.93f - 0.33f * t));
        }
    }
}
