using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private DoorCard? _shoreDepartureCard;

    internal bool ShoreDepartureOpen => _shoreDepartureCard is { IsOpen: true };

    // Only advertise an immediate departure when the trader has reached
    // this sign and high water leaves just one passable route. E still
    // opens the tide forecast, including the option to wait or turn back.
    private (RoadGuide Guide, RoadDepartureQuote Fare)? _cliffOffer;
    private Rect2 _cliffHint;

    private (RoadGuide, RoadDepartureQuote)? TraderCliffFare()
    {
        if (_guide is not { Landed: true, Returning: false, Directions: { Market: true } tip } guide
            || _marketWalk?.Guide != guide || _nearExit != guide.Exit || _followingSwallow || _walkTo != null
            || _moving || _postcardFrame || !TownWalkAllowed || _fieldActionCaption is not { Visible: true }
            || _fieldActionCommand != Key.E || _run is not { Hero: { IsAlive: true } hero } run
            || !run.World.IsHighTide(run.World.Tick) || !run.CanLeadMarketRoad(tip)
            || ExitObstacle(run, hero, guide.Exit.Region) != null
            || run.World.QuoteRoadDeparture(hero, guide.Exit.Region, cliffPath: true) is not { } fare)
            return null;
        return (guide, fare);
    }

    private void DrawTraderCliff()
    {
        _cliffOffer = null;
        _cliffHint = default;
        if (!_marketBody.HasArea() || TraderCliffFare() is not { } offer) return;

        var (_, fare) = offer;
        int cost = fare.RationSilver + fare.GateSilver;
        string label = (Loc.IsEnglish ? "Ctrl+B  Take cliff path" : "Ctrl+B  절벽길 출발")
            + "  ·  " + RoadDuration(fare) + (Loc.IsEnglish ? $"  ·  {cost} silver" : $"  ·  은 {cost}");
        var font = PixelFont.Small;
        int size = PixelFont.SmallSize;
        float w = Mathf.Ceil(font.GetStringSize(label, fontSize: size).X) + 14f;
        float h = Mathf.Ceil(font.GetHeight(size)) + 8f;
        if (w > Width - 12f) return;
        var pack = _marketBody.GetCenter();
        // A northbound sign often puts the swallow beside the pack.
        // Try both shoulders before giving up the direct offer.
        var top = new Vector2(pack.X, _marketBody.Position.Y);
        for (int side = 0; side < 3; ++side)
        {
            float offset = side == 0 ? 0f : (side == 1 ? -1 : 1) * (_marketBody.Size.X / 2f + 8f);
            var centre = side == 0 ? top - new Vector2(0, h / 2f + 6f)
                : pack + new Vector2(offset + Mathf.Sign(offset) * w / 2f, -4f);
            centre.X = Mathf.Clamp(centre.X, w / 2 + 6f, Width - w / 2 - 6f);
            var bounds = new Rect2(centre - new Vector2(w, h) / 2f, new Vector2(w, h)).Grow(2f);
            if (bounds.Position.Y < FieldHeaderHeight || bounds.End.Y > Height - 5f || bounds.Intersects(_marketBody)
                || _captionClockBounds.Intersects(bounds)
                || FieldActionOverlaps(bounds) || SwallowOverlaps(bounds)) continue;
            _cliffOffer = offer;
            _cliffHint = BirdCaption(centre, label);
            _regionalPlaques.Add(_cliffHint.Grow(3f));
            var edge = pack.Clamp(_cliffHint.Position, _cliffHint.End);
            DrawLine(edge, edge.Clamp(_marketBody.Position, _marketBody.End), UiPalette.GoldHi);
            break;
        }
    }

    private bool TakeTraderCliff(bool repeat)
    {
        if (_cliffOffer is not { } shown || _guide != shown.Guide || OnWay) return false;
        if (!repeat && TraderCliffFare() == shown)
        {
            _cliffOffer = null;
            StartShoreRide(shown.Guide.Exit, cliffPath: true);
        }
        return true;
    }

    private void OpenShoreDeparture(Exit exit)
    {
        if (_shoreDepartureCard is null)
        {
            _shoreDepartureCard = new DoorCard
            {
                Name = "ShoreDepartureCard",
                Position = new Vector2((Width - 320f) * 0.5f, 12f),
                ZIndex = 5,
            };
            AddChild(_shoreDepartureCard);
        }
        CancelFieldWalk();
        _moving = false;
        _shoreDepartureCard.Open(() => ShoreDepartureChoices(exit));
    }

    private (string, string, IReadOnlyList<DoorChoice>) ShoreDepartureChoices(Exit exit)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        string destination = run.RegionName(exit.Region);
        string title = Loc.F("{0} 방면, 해안길", destination);
        string body = Loc.T("해안길은 물때에 따라 소요 시간이 달라진다. 절벽길은 조수에 잠기지 않는다.");
        if (run.Hero is not { IsAlive: true } hero || ExitObstacle(run, hero, exit.Region) is not null
            || world.QuoteRoadDeparture(hero, exit.Region) is not { } straight
            || world.QuoteRoadDeparture(hero, exit.Region, cliffPath: true) is not { } detour)
        {
            return (title, Loc.T("지금은 길을 떠날 수 없다"), new[]
            {
                new DoorChoice(Loc.T("닫기"), null, () => { }),
            });
        }

        var choices = new List<DoorChoice>();
        bool high = world.IsHighTide(world.Tick);
        if (high)
        {
            body = Loc.F("만조라 해안길이 잠겼다. 다음 썰물은 {0} 무렵이다.",
                run.Clock(world.NextLowTideChange(world.Tick)));
        }
        else
        {
            int way = world.WayBetween(_region, exit.Region);
            bool floods = world.FloodOvertakes(world.Ways[way], world.Tick, world.Tick + straight.TravelTicks);
            choices.Add(new DoorChoice(Loc.T("해안길로 간다"), null, () => StartShoreRide(exit, cliffPath: false),
                QuoteText(straight, floods ? Loc.T("도중 밀물 가능") : null)));
        }
        choices.Add(new DoorChoice(Loc.T("절벽길로 돌아간다"), null, () => StartShoreRide(exit, cliffPath: true), QuoteText(detour, null)));
        if (high && OpenFieldRoadPlan is { } openPlan
            && run.Explorer?.Regions[exit.Region] is { } known && known != RegionKnowledge.Unknown)
        {
            choices.Add(new DoorChoice(Loc.T("썰물에 떠나는 길 살피기"), null, () => openPlan(exit.Region)));
        }
        choices.Add(new DoorChoice(Loc.T("물러난다"), null, () => { }));
        return (title, body, choices);
    }

    private static string RoadDuration(RoadDepartureQuote quote)
    {
        long minutes = ((long)quote.TravelTicks * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        return minutes < 60 ? Loc.F("약 {0}분", minutes) : minutes % 60 == 0
            ? Loc.F("약 {0}시간", minutes / 60) : Loc.F("약 {0}시간 {1}분", minutes / 60, minutes % 60);
    }

    private static string QuoteText(RoadDepartureQuote quote, string? risk)
    {
        string details = RoadDuration(quote);
        if (quote.RationSilver > 0)
        {
            details += ", " + Loc.F("식량값 은 {0}", quote.RationSilver);
        }
        if (quote.GateSilver > 0)
        {
            details += ", " + Loc.F("통행료 은 {0}", quote.GateSilver);
        }
        if (quote.GivenRations > 0)
        {
            details += ", " + LifeText.GivenRoadMeal(quote);
        }

        if (quote.RouteMarking is { } marking)
        {
            details += ", " + LifeText.MarkedRoad(marking);
        }
        return risk is null ? details : details + ", " + risk;
    }

    private void StartShoreRide(Exit exit, bool cliffPath)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        if (run.Hero is not { IsAlive: true } hero || ExitObstacle(run, hero, exit.Region) is not null
            || world.QuoteRoadDeparture(hero, exit.Region, cliffPath) is null ||
            (!cliffPath && world.IsHighTide(world.Tick)))
        {
            Toast(Loc.T("지금은 길을 떠날 수 없다"));
            return;
        }

        // The card's clock hold clears on the next campaign frame. Only
        // resume a confirmed crossing if nothing has intervened meanwhile.
        if (run.Time.PlayerPaused && _guide is { Landed: true, Returning: false, Directions.Market: true } road
            && road.Exit == exit) road.ResumeAfterTideChoice = run.Time.Stops;
        StartFieldRide(run, hero, exit, cliffPath);
    }
}
