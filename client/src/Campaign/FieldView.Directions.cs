using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

// A pointer to a real place, carried by the selected guide and a single road leg.
// It cannot issue a travel order. Changing guides, retreating or replacing an order
// releases the directions. The speaker's actual words remain in the chronicle.
internal sealed record TownDirections(int From, int To, int Hero, string Who, int Site, string? Venue, int Searcher = -1)
{
    // -1 means no bearer. A household key is local to From and must never
    // be looked up as a campaign character or replaced by today's watch.
    internal bool HasSearcher => Searcher >= 0 || SearchNeighbour.TryRead(Searcher, out _);

    // Only alive for the current walk. A new route or manual movement
    // drops the order before the party can leave town.
    internal MissionTrail? Mission { get; init; }
    internal RallyOffer? Watch { get; init; }
    // A walker to the next market. No appointment, fare or travel order.
    internal bool Market { get; init; }
    // Where a passerby pointed, not a merchant escort or a paid assignment.
    internal int? LocalSpeaker { get; init; }
    internal bool WalkToSign => HasSearcher || Market || News != null || LocalSpeaker != null;
    // The company is walking to its own gate. It has no destination yet.
    internal int? Sortie { get; init; }
    internal StreetNews? News { get; init; }
    internal int? Contact { get; init; }
    internal static TownDirections ForNews(int from, int next, int army, StreetNews news) =>
        new(from, next, news.Rumor.Person, "", -1,
            (RumorKind)news.Rumor.Def == RumorKind.Wealth ? "market" : null)
        {
            Sortie = army >= 0 ? army : null, News = news,
        };

    internal bool Guided => Market || News != null || Mission.HasValue || Watch.HasValue || Sortie.HasValue;
}

public partial class FieldView
{
    private TownDirections? _directions;
    private FieldSite? _recommendedSite;
    private string? _recommendedVenue;

    internal void AttachDirections(TownDirections tip)
    {
        if (Active && _guide is { } guide && guide.Exit.Region == tip.To
            && _region == tip.From && _run?.HeroId == tip.Hero)
            guide.Directions = tip;
    }

    private void ClearDirections()
    {
        _directions = null;
        _recommendedSite = null;
        _recommendedVenue = null;
    }

    private void FollowDirections(bool wasOnJourney, RoadGuide? guide)
    {
        if (JourneyHeader)
        {
            if (!wasOnJourney)
            {
                ClearDirections();
                // The lantern belongs to the accepted road leg. It offers
                // nothing at the far gate and must not block a new field save.
                if (guide is { Landed: true, Returning: false, Directions: { } tip }
                    && !tip.HasSearcher && _wayFrom == tip.From && _wayTo == tip.To && _run!.HeroId == tip.Hero
                    && (tip.News == null || _run.FollowNewsLeg(tip))
                    && (!tip.Market || _run.FollowMarketLeg(tip)))
                {
                    _directions = tip;
                    if (tip.Market && guide.ResumeAfterTideChoice == _run.Time.Stops
                        && _run.Time.PlayerPaused && _run.Time.Holds == Hanul.Shared.Time.ClockHold.None
                        && !_run.Sleeping && !_run.Autoplay && _run.AwaitingBattle == null)
                        _run.Time.SetLevel(3);
                    _wayHeaderStamp = null;
                }
            }
            if (_directions is { } riding && (_wayFrom != riding.From || _wayTo != riding.To
                || (riding.News != null && _run!.TrackedNewsRoad != riding)))
            {
                ClearDirections();
                _wayHeaderStamp = null;
            }
            return;
        }
        if (_directions is not { } arrival) return;
        if (arrival.To != _region || arrival.Hero != _run!.HeroId) { ClearDirections(); return; }
        if (arrival.Market && (!_run.AtMarketDestination(arrival)
            || _run.LetterForOffice(_region) != null || _run.ReturningPorters(_region) != null))
        {
            ClearDirections();
            return;
        }
        if (!wasOnJourney) return;

        if (arrival.News is { } news)
        {
            if (_run.NewsArrival != arrival || !_run.StillNews(news)) { ClearDirections(); return; }
            // At the last town the named contact may have left. Preserve the
            // confirmed stop for asking residents, including across a reload.
            bool asking = news.Destination == _region && (RumorKind)news.Rumor.Def == RumorKind.Talent;
            if (!asking) _run.ForgetNewsLeg();
            if (Peek || _sea || !AcceptsWorldInput || InteractionOpen || _run.Autoplay || _run.Sleeping
                || _run.AwaitingBattle != null || _run.RoadPlan != null || _run.Hero?.Army != (arrival.Sortie ?? -1))
            {
                ClearDirections();
                return;
            }
            if (news.Destination == _region && (RumorKind)news.Rumor.Def == RumorKind.Cache && CacheMark is { } mark)
            {
                _run.Time.Pause();
                WalkToCache(mark);
                return;
            }
            if (news.Destination != _region)
            {
                // The next guide only walks to a sign. Each crossing still needs
                // a new order. Never replace an itinerary or turn a column back.
                ClearDirections();
                int next = _run.NewsRoad(_region, news);
                if (next < 0 || next == arrival.From) return;
                BeginSwallowRoad(next);
                AttachDirections(arrival with { From = _region, To = next });
                if (_guide?.Directions != null) _run.Time.Pause();
                return;
            }
        }

        _recommendedVenue = arrival.Venue;
        if (arrival.Site >= 0)
            _recommendedSite = _sites.Find(s => s.Id == arrival.Site && s.Shown(_run, Peek));
    }

    // The name is an observation. Do not promise the person is still here
    // or move them to the gate. Resolve their presence on crossing instead.
    private int? SoughtContact()
    {
        if (_directions is not { } lead || _run is not { } run || lead.To != _region || (lead.News == null && lead.Contact == null)
            || lead.Hero != run.HeroId || run.RoadPlan != null || run.Autoplay || run.AwaitingBattle != null
            || run.LetterForOffice(_region) != null || run.ReturningPorters(_region) != null) return null;
        if (lead.News is { } news)
            return run.NewsArrival == lead && news.Destination == _region && (RumorKind)news.Rumor.Def == RumorKind.Talent
                ? news.Rumor.Other : null;
        return lead.Contact;
    }

    private int? ContactAtGate(int? sought)
    {
        if (sought == null || sought != SoughtContact()) return null;
        // Carry the question through the gate even if only a witness is left.
        // TownView validates the actual resident before planning any walk.
        if (_directions!.News != null) return sought;
        return _run!.World.CharacterById(sought.Value) is { IsAlive: true } local
            && _run.IsNewsContact(local, _region) ? local.Id : null;
    }

    private string? SuggestedWalk()
    {
        if (_run?.LetterForOffice(_region) != null)
            return Loc.IsEnglish ? "E Take the letter to the office" : "E 봉서를 들고 관아까지 걷기";
        if (_directions is not { } lead || _run is not { } run) return null;
        if (SoughtContact() is int person)
        {
            string name = run.PersonName(person);
            return Loc.IsEnglish ? $"E Look for {name}" : $"E {name} 찾아가기";
        }
        string goal;
        if (_recommendedSite is { } site && run.Explorer?.Sites[site.Id] == SiteKnowledge.Found
            && !run.World.IsEmptied(run.World.Sites[site.Id]))
            goal = ExploreText.SiteName(run.World, run.World.Sites[site.Id]);
        else if (_recommendedVenue != null) goal = LifeText.Venue(_recommendedVenue);
        else return null;
        if (lead.Market)
            return Loc.IsEnglish ? "E Walk to the market" : "E 장터까지 걷기";
        if (lead.LocalSpeaker == -1 && lead.Who.Length == 0)
            return Loc.IsEnglish ? $"E Walk to the {goal}" : $"E {goal}까지 걷기";
        string who = lead.News is { } report ? run.PersonName(report.Speaker) : lead.Who;
        return Loc.IsEnglish ? $"E {who}’s directions  {goal}" : $"E {who}의 길안내  {goal}";
    }

    private void TakeSuggestedWalk()
    {
        if (_run?.LetterForOffice(_region) != null) { WalkToTownGate(square: true, venue: "office"); return; }
        if (SuggestedWalk() == null) { WalkToTownGate(square: true); return; }
        if (_recommendedSite is { } target)
        {
            if (!WalkToFieldPoint(target.Feet + new Vector2(0, 6), approach: true)) return;
            _onTownRoad = true;
            LightPlannedWalk();
            _fieldArrival = () =>
            {
                _onTownRoad = false;
                _townLook = Vector2.Zero;
                if (_hero.DistanceTo(target.Feet) < Reach + target.Hit.Size.X / 3) ClearDirections();
            };
        }
        else WalkToTownGate(square: true, venue: _recommendedVenue, seek: SoughtContact());
    }
}
