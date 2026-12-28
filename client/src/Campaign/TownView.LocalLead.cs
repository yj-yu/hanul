using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private sealed record LocalLead(Npc Speaker, int To, string Line, string? Venue = null, int Site = -1,
        RallyReport? Watch = null, int? Contact = null, StreetNews? Trail = null);

    private StreetNews? FreshSighting(LocalLead offer) =>
        offer.Trail is { } trail && _run is { NewsArrival.News: { } news } run
        && run.NextTalentNews(news, _region, offer.Speaker.Id) is { } next
        && next.Rumor.Other == trail.Rumor.Other && next.Destination == trail.Destination
        && next.Words == trail.Words && run.NewsRoad(_region, next) == offer.To ? next : null;

    // A passerby can volunteer directions, but never pull somebody away from
    // an appointment, a shift, or a greeting already owed to this traveller.
    private bool CanGiveLocalLead(Npc npc) => !npc.Indoors && npc != _searchShift?.Person && FreeForLocalLead(npc);

    private bool FreeForLocalLead(Npc npc) =>
        npc != RememberedWalker && npc != _cartPorter && _run is { } run && !InWatch(npc) && !npc.Homeward && !npc.PaidMarketShift
        && !npc.BringingNews && !npc.CarriesNewsLight && npc != _hearthNeighbour
        && npc != _fishVisit?.Cook && npc != _fishVisit?.Guest && npc != _lanternWalk?.Table?.Guest
        && npc != _lanternWalk?.Bearer && npc != _streetMeeting?.Left && npc != _streetMeeting?.Right
        && _npcs.Contains(npc)
        && (npc.Id < 0 || (run.World.CharacterById(npc.Id) is { Army: < 0 } person && !IsOurCompanion(person) && CanShowResident(person)
            && !run.World.IsAsleep(person) && !run.World.IsBusy(person) && !run.World.IsWorkingMarketShift(person)
            && !IsPassGuest(npc.Id) && FirstHomecomingGreeting(npc) == null));

    // Unlike a rumour, this invitation belongs to a particular person and a particular return.
    private bool LeadStillHere(LocalLead offer) => offer.Watch is { } report
        ? WatchSpeaker == offer.Speaker && WatchReport == report && !offer.Speaker.Indoors
            && (offer.Speaker.Id < 0 || ResidentStillHere(offer.Speaker))
        : !DueAtWork(offer.Speaker) && CanGiveLocalLead(offer.Speaker);

    private bool BesideRiceStall => _stall != null && _hero.DistanceSquaredTo(_stallStep) <= 64;

    private LocalLead? WatchInvitation()
    {
        if (WatchSpeaker is not { Indoors: false } speaker || WatchReport is not { } report
            || _run is not { Hero: { IsAlive: true, Army: < 0, TravelTo: < 0 } hero } run
            || report.Offer.Town != _region || run.StationaryTownOf(hero) != _region
            || (report.Won ? _stall == null && _marketDoor == null : !CanWalkOutToRoad(report.Offer.To)))
            return null;

        int to = report.Offer.To;
        bool en = Loc.IsEnglish;
        string line;
        if (report.Local && report.Won)
        {
            string captain = run.PersonName(report.Offer.Hero);
            line = speaker.Id == report.Offer.Hero
                ? en ? "I sent the watch. They got the cart through. The rice is safe."
                    : "제가 보낸 경비대가 수레를 지켰어요. 쌀은 좌판에 내렸습니다."
                : en ? $"{captain} sent the watch. They brought the rice in safely."
                    : $"{PeopleText.Subject(captain)} 보낸 경비대가 쌀을 지켰어요. 좌판에 다 내려놨어요.";
        }
        else if (report.Won && _watchTrail?.Settled == true)
            line = en ? "We brought the rice in. Shall I show you the stall?"
                : "쌀은 다 내려놨어요. 좌판으로 모실까요?";
        else if (report.Won)
            line = en ? "I'll carry this sack. Walk with us to the market?"
                : "이 자루는 제가 멜게요. 장터까지 같이 가실래요?";
        else
        {
            string road = run.RegionName(to);
            string missing = report.Losses switch
            {
                0 => en ? "The cart is gone." : "수레를 잃었어요.",
                1 => en ? "One guard is missing." : "한 명이 안 돌아왔어요.",
                int count => en ? $"{count} guards are missing." : $"{count}명이 안 돌아왔어요.",
            };
            if (report.Local)
            {
                string captain = run.PersonName(report.Offer.Hero);
                line = en ? $"{captain}'s patrol lost the cart. Bring a light to the {road} road?"
                    : $"{PeopleText.Subject(captain)} 보낸 경비대가 수레를 잃었어요. {road} 길목에 등불을 들고 가요.";
            }
            else line = en ? $"{missing} We're taking lanterns to the {road} road."
                : $"{missing} {road} 길목에 등을 밝히러 가요.";
        }
        return new LocalLead(speaker, to, line, Watch: report);
    }

    // Ask on arrival, outside the draw loop. Keep the chosen speaker and their
    // words together rather than rerolling a story as people cross the square.
    private LocalLead? FindLocalLead()
    {
        if (_run is not { HeroMode: true, Hero: { IsAlive: true, Army: < 0, TravelTo: < 0 } hero } run
            || run.StationaryTownOf(hero) != _region || Inside) return null;

        Npc? speaker = null;
        LocalLead? sighting = null;
        float witnessDistance = float.PositiveInfinity;
        float nearest = float.PositiveInfinity;
        var street = new Rect2(9, HeaderHeight + 14, Width - 18, Height - HeaderHeight - 24);
        if (WatchSpeaker is { } lead && street.HasPoint(ToView(lead.Position)) && WatchInvitation() is { } watch)
            return watch;
        foreach (Npc npc in _npcs)
        {
            if (npc.Indoors || !street.HasPoint(ToView(npc.Position))) continue;
            float score = npc.Position.DistanceTo(_hero) + (npc.Id < 0 ? 34f : 0f);
            if (Collecting(npc) != null || npc == _parted?.Person || npc == _hostTrip?.Walker || npc == _unloader || HasBasket(npc)
                || DueAtWork(npc) || !CanGiveLocalLead(npc)) continue;
            // A first-hand lead has to come from a witness in sight. An
            // ordinary market call is still available if nobody knows more.
            if (npc.Id >= 0 && score < witnessDistance && run.NewsArrival?.News is { } news
                && run.NextTalentNews(news, _region, npc.Id) is { } next
                && run.NewsRoad(_region, next) is >= 0 and var road
                && run.World.QuoteRoadDeparture(hero, road) != null)
            {
                witnessDistance = score;
                sighting = new LocalLead(npc, road, next.Words, Trail: next);
            }
            if (score >= nearest) continue;
            speaker = npc;
            nearest = score;
        }
        if (sighting != null) return sighting;
        if (speaker == null) return null;

        CampaignWorld world = run.World;
        var history = world.RecentRoadLegs(hero.Id);
        int from = history.Count > 0 && history[0].To == _region ? history[0].From : -1;
        var person = world.CharacterById(speaker.Id);
        bool en = Loc.IsEnglish;
        LocalLead? best = null;
        int priority = int.MinValue;
        foreach (int to in world.TravelLinksOf(_region))
        {
            if (!world.HasTown(to) || run.Explorer?.Regions[to] == RegionKnowledge.Unknown
                || world.QuoteRoadDeparture(hero, to) is not { } ride) continue;
            string town = run.RegionName(to);
            // A personal concern can still send someone back along the road
            // they just took. Otherwise prefer somewhere new.
            void Offer(int rank, string line, string? venue = null, int siteId = -1, int? contact = null)
            {
                int value = rank - (to == from ? 5 : 0);
                if (value <= priority) return;
                best = new LocalLead(speaker, to, line, venue, siteId, Contact: contact);
                priority = value;
            }

            if (person is { Spouse: >= 0 } && world.CharacterById(person.Spouse) is { } spouse
                && spouse.Id != hero.Id && run.StationaryTownOf(spouse) == to)
            {
                string name = run.PersonName(spouse.Id);
                Offer(12, en ? $"My love, {name}, is in {town}. I wonder how they’re doing."
                    : $"{town}에 제 짝이 있어요. {name}, 잘 지내려나…", contact: spouse.Id);
            }
            if (world.MarketFoodAt(to).InCrisis)
                Offer(11, en ? $"There’s barely any food in the market at {town}. Bring provisions."
                    : $"{town} 장터에 먹을 게 귀해요. 길양식은 챙겨 가세요.", "market");
            int arrivalDay = (int)(((long)world.Tick + ride.TravelTicks) / CampaignWorld.TicksPerDay);
            if (FestivalFor(world, to, arrivalDay) is { Festival: { } feast, Eve: false })
                Offer(5, en ? $"Leave now and you might catch {feast.Names.Local()} in {town}."
                    : $"지금 길을 나서면 {town}에서 {feast.Names.Local()}도 보겠어요.");
            // A region holding a shard for its court need not have a reachable
            // shrine. Only recommend a real landmark the traveller can find.
            if (run.Explorer is { } explorer)
            {
                foreach (int id in world.SitesIn(to))
                {
                    Site site = world.Sites[id];
                    if (world.LandmarkOf(site) is not { Shard: true } place || world.IsEmptied(site)
                        || explorer.Sites[id] == SiteKnowledge.Visited
                        || (explorer.Sites[id] == SiteKnowledge.Unknown && world.HiddenOf(site) > 0)) continue;
                    string shrine = place.Names.Local();
                    Offer(6, en ? $"See the star shard at {shrine} in {town}. They say it still shines."
                        : $"{town} {shrine}에 가 보세요. 천추의 별 조각이 아직 빛난대요.", siteId: id);
                    break;
                }
            }
            if (world.GoodsOf(to) is { Count: > 0 } goods)
            {
                string good = world.GoodsList[goods[0]].Names.Local();
                Offer(3, en ? $"Looking for {good}? Try the market in {town}."
                    : $"{good} 구하시면 {town} 장터에 가 보세요. 거기서 나는 거예요.", "market");
            }
            int price = world.InnPrice(to);
            Offer(price < world.InnPrice(_region) ? 2 : 1, en ? $"Need a bed? The inn in {town} asks {price} silver a night."
                : $"묵을 데를 찾으세요? {town} 주막은 하룻밤에 은 {price}예요.", "tavern");
        }
        return best;
    }
}
