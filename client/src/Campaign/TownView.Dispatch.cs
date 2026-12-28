using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private string? _clerkLine;
    private float _clerkUntil;

    private void ClerkSays(string line)
    {
        if (!Inside) return;
        _clerkLine = line;
        _clerkUntil = _time + 3.5f;
    }

    private void PaintClerk(Node2D canvas)
    {
        if (_clerkLine == null || _time >= _clerkUntil || !Inside || !AcceptsWorldInput) return;
        Vector2 tip = CameraView is { } room
            ? room.ProjectRoomSpeech(_keeper, TownActorAtlasSize * RoomPersonScale)
            : ToView(_keeper) - Vector2.Down * SpriteSize * _zoom;
        if (tip.X < 0 || tip.X > Width || tip.Y < HeaderHeight || tip.Y > Height) return;
        _font ??= PixelFont.Small;
        _fontSize = PixelFont.SmallSize;
        canvas.DrawSetTransformMatrix(canvas.Transform.AffineInverse());
        DrawBubble(canvas, tip, _clerkLine, null, 174f, 1f, CaptionClock?.CaptionBoundsIn(this) ?? default);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }

    // The clerk and the street notice offer the same job. At the destination
    // only the clerk can accept the letter. Reading either costs no game time.
    internal void OfferDispatch(List<DoorChoice> choices, bool atOffice)
    {
        if (_run is not { Hero: { } hero } run || choices.Count >= DoorCard.MaxChoices) return;
        if (atOffice && run.LetterForOffice(_region) is { } letter)
        {
            string home = run.RegionName(_region);
            choices.Insert(0, new DoorChoice(Loc.IsEnglish ? $"Hand the letter to {home}" : $"{home} 관아에 봉서를 건넨다",
                null, () =>
                {
                    if (!run.DeliverDispatch(letter)) { DispatchChanged(); return; }
                    ClerkSays(Loc.IsEnglish ? "The seal is intact. Thank you." : "봉인이 온전하군. 잘 받았소.");
                    GameAudio.Play("bookFlip1", -8f, 100);
                    run.Note(Loc.IsEnglish ? $"{home} received the sealed letter." : $"{home} 관아가 봉서를 받았다.");
                }));
        }
        else if (run.CurrentMissionTrail() is { } trail && trail.From == _region)
            choices.Insert(0, ResumeMission(trail));
        else if (run.LetterFrom(_region) is { } offer)
        {
            string next = run.RegionName(offer.To);
            string time = TimeText.JourneyDuration(run.World.RideTicks(hero, _region, offer.To));
            string title = Loc.IsEnglish ? $"Carry a letter to {next}" : $"{next}행 봉서를 맡는다";
            string hint = Loc.IsEnglish ? $"{time} · Walk to the milestone" : $"{time} · 이정표까지 걷기";
            // Keep the existing first action on the same key.
            choices.Insert(Math.Min(1, choices.Count), new DoorChoice(title, null, () =>
            {
                if (!run.AcceptDispatch(offer)) { DispatchChanged(); return; }
                _boardEdition = null;
                ClerkSays(Loc.IsEnglish ? $"Straight to the clerk in {next}." : $"{next} 관원에게 직접 주시오.");
                GameAudio.Play("bookOpen", -9f, 110);
                if (run.CurrentMissionTrail() is { } route) BeginMissionWalk(route);
                else DispatchChanged();
            }, hint));
        }
    }

    private DoorChoice ResumeMission(MissionTrail trail)
    {
        string next = _run!.RegionName(trail.Next);
        string title = Loc.IsEnglish ? $"Walk to the {next} road" : $"{next} 방면 이정표로 걷기";
        return new DoorChoice(title, null, () => BeginMissionWalk(trail));
    }

    private void DispatchChanged()
    {
        string line = Loc.IsEnglish ? "The route has changed. Check the town guide." : "길이 달라졌다. 마을 길잡이를 살펴보자.";
        _run?.Note(line);
        SetBuilderFooter(line);
        _flash = 3f;
    }

    private void BeginMissionWalk(MissionTrail trail)
    {
        var run = _run!;
        BeginDeparture(new TownDirections(trail.From, trail.Next, run.HeroId, run.FactionName(trail.Faction),
            -1, null) { Mission = trail });
    }

    // Keep the same destination through the room, street and gate. Opening
    // the door and reaching the last street tile both recheck the order.
    private bool CanContinue(TownDirections trip) =>
        _run is { } run && trip.Hero == run.HeroId && trip.From == _region
        && (trip.News == null || (run.StillNews(trip.News) && (trip.Sortie.HasValue || CanWalkOutToRoad(trip.To))))
        && (trip.Sortie is int id ? TownCompany is { } army && army.Id == id && run.Commands(army)
                && run is { Autoplay: false, AwaitingBattle: null, AutoResolvingBattle: null }
                && run.PendingArmyManeuver(id) == null :
            trip.News != null || (trip.Market ? run.CanLeadMarketRoad(trip) :
            trip.Watch is { } watch ? run.CanLeadRally(watch) :
            trip.Mission is { } leg && run.CurrentMissionTrail() == leg));

    private void BeginDeparture(TownDirections trip)
    {
        if (!CanContinue(trip)) { DepartureBlocked(trip); return; }
        ClearWalk();
        if (Inside)
        {
            if (WalkDownSteps()) _outboundRoad = trip;
            else DepartureBlocked(trip);
        }
        else if (!WalkOutToRoad(trip)) DepartureBlocked(trip);
    }

    private void DepartureBlocked(TownDirections trip)
    {
        // A rebuilt town may lack a walkable exit. Keep command available.
        if (trip.Sortie.HasValue) SortieMap?.Invoke();
        else DispatchChanged();
    }

    private bool ShowMissionWalk()
    {
        if (_outboundRoad is not { Guided: true } trip || _walkPath.Count == 0 || InnOpen) return false;
        if (!CanContinue(trip))
        {
            ClearWalk();
            return false;
        }
        if (trip.News is { } news)
        {
            var goalName = _run!.RegionName(news.Destination);
            ShowTownAction(Loc.IsEnglish ? $"E Stop  ·  To the {goalName} road" : $"E 멈춤  ·  {goalName} 가는 길",
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return true;
        }
        if (SortieArmy is { } army)
        {
            string heading = Loc.IsEnglish ? $"To the gate · {army.Strength} troops" : $"성문으로 · {army.Strength}명";
            if (trip.To != trip.From)
                heading = Loc.IsEnglish ? $"{_run!.RegionName(trip.To)} road · {army.Strength} troops"
                    : $"{_run!.RegionName(trip.To)} 방면 · {army.Strength}명";
            ShowTownAction(heading + (Loc.IsEnglish ? "   E Stop   Esc Map" : "   E 멈춤   Esc 지도"),
                ToView(_hero) + Vector2.Down * 10f, below: true);
            return true;
        }
        string town = _run!.RegionName(trip.To);
        string goal = trip.Watch.HasValue
            ? Loc.IsEnglish ? $"Guard the {town} road" : $"{town} 길목 수레 호위"
            : Loc.IsEnglish ? $"{town} road" : $"{town} 가는 길";
        ShowTownAction(Loc.IsEnglish ? $"E Stop  ·  {goal}" : $"E 멈춤  ·  {goal}",
            ToView(_hero) + Vector2.Down * 10f, below: true);
        return true;
    }
}
