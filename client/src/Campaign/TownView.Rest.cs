using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Time;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The daily record is authoritative, also on a save resumed after
    // midnight when the booking itself may already have expired.
    private (int Hero, int Wake)? _settled;
    private string _wakingAt = string.Empty;
    private bool RestingInTown => !Building && _run?.SleepingInTown(_region) == true;
    internal bool CanReadAtRest => Active && Visible && RestingInTown && !Chatting && !InnOpen;

    private Vector2? RoomQuilt => InsideHome ? _keeper
        : _inside?.Venue == "tavern" && (_settled.HasValue || _run is { Hero: { } hero } run
            && run.World.DailyOf(hero.Id) is { } day
            && day.LodgedRegion == _region && day.LodgedUntilDay >= run.World.Day)
            ? new Vector2(RoomWidth - 39f, RoomWall + 68f) : null;

    private void SettleForNight()
    {
        if (!RestingInTown || _run is not { Hero: { } person } run
            || run.World.DailyOf(person.Id) is not { } daily)
        {
            if (_settled.HasValue && Inside)
            {
                // Stand beside the mat, leaving the aisle to the street free.
                Vector2 side = _hero + Vector2.Down * 14f;
                if (!RoomBlocked(side)) _hero = side;
                _nearKeeperFeet = null;
                FaceHero(Vector2.Down);
            }
            _settled = null;
            return;
        }
        if (_settled == (person.Id, daily.SleepUntil)) return;

        _settled = (person.Id, daily.SleepUntil);
        _wakingAt = TimeText.HourName(WorldDate.Of(run.World, daily.SleepUntil));
        if (Chatting) EndChat();
        if (InnOpen) Card.Close();
        ClearWalk();
        _nearKeeperFeet = null;
        _fixture = -1;
        // Reuse the real door so waking and walking back out always land
        // at the right house, not at the inn that suggested going home.
        Placed? shelter = null;
        if (!daily.RoughSleep && _spatialDetails != null)
        {
            if (HeroHasHomeHere())
            {
                // Buying a home and sleeping can happen within one refresh.
                RefreshHomeDoor();
                shelter = _homeDoor;
            }
            else shelter = _inside?.Venue == "tavern" ? _inside : _townDoors.Find(p => p.Venue == "tavern");
        }
        if (Inside && _inside != shelter) LeaveInterior(bedtime: true);
        if (shelter != null && !Inside)
        {
            // When the first frame is indoors, the next street frame belongs
            // to the bedroom door at dawn, not to last night's town gate.
            IncomingGate = null;
            EnterInterior(shelter);
            _streetLens = null;
            ClearWalk();
        }
        _steppingIn = false;
        if (Inside && RoomQuilt is { } mat) _hero = mat;
    }

    private void ShowTownRest()
    {
        bool en = Loc.IsEnglish;
        string bed = InsideHome ? Loc.T("내 집") : Inside ? (en ? "Guest room" : "객실")
            : _run?.World.DailyOf(_run.HeroId)?.RoughSleep == true ? (en ? "Outdoors" : "야숙")
            : en ? "Asleep" : "잠든 중";
        string when = en ? $"Wake at {_wakingAt}" : $"{_wakingAt} 기상";
        string hint = _run!.Time.PlayerPaused
            ? (en ? "    Space to resume" : "    Space 시간 재개") : string.Empty;
        ShowTownAction($"{bed}    {when}{hint}", ToView(_hero) + Vector2.Down * 15f, below: true);
    }

    private readonly int[] _atHome = new int[3];
    private int _atHomeCount;

    private void GatherHousehold()
    {
        _atHomeCount = InsideHome && _run is { Hero: { } person } run
            ? Math.Min(_atHome.Length, run.World.FamilyAtHome(person, _atHome)) : 0;
    }

    private static Vector2 HouseholdFeet(int seat) => new Vector2(RoomWidth / 2 + 48, RoomWall + 74) + (seat switch
    {
        0 => new Vector2(20, 6), 1 => new Vector2(-19, 6), _ => new Vector2(0, -10),
    });

    private void StageHousehold(TownSpatialView view, Color tint)
    {
        for (int i = 0; i < _atHomeCount; i++)
        {
            if (_run!.World.CharacterById(_atHome[i]) is not { IsAlive: true } person) continue;
            AddSpatialPerson(view, person.Culture, HouseholdFeet(i), i != 1, 0f, false, tint, -1, person, false);
        }
    }
}
