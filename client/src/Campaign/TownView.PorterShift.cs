using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private readonly record struct StallJob(MarketShiftQuote? Pair, int Hours, int Low, int High);
    private StallJob? _porterOffer;
    private (CampaignWorld World, int Tick, int Hero, int Partner, bool English)? _porterStamp;
    private string _porterLine = "";

    // Keep the street sign and the offer the player actually saw separate.
    // A passer-by replacing a worker must never sign a different contract.
    private (int Tick, int Hero, int Watch, int Count, bool Convoy)? _crewStamp;
    private StallJob? _postedShift;
    private StallJob? _requestedShift;
    private List<Vector2I>? _handRoute;
    private Npc? _marketHand;
    private string? _shiftPrompt;
    private bool _carryingToHall;

    private bool CanAskForWork => _stall.HasValue && _marketReturn == null && _requestedShift == null
        && _run is { HeroMode: true, Autoplay: false, Sleeping: false, AwaitingBattle: null,
            AutoResolvingBattle: null, FightingElsewhere: false, Hero: { IsAlive: true } };

    private bool CanTakePorterShift => CanAskForWork && AtFoodStall && AcceptsWorldInput && _receiptLeft <= 0f
        && _stallOrdered != (_run!.World, _run.World.Tick);

    // Give an available local one of the ordinary resident slots, after guests
    // and people on duty. Don't manufacture anonymous partners or extra actors.
    private bool InviteMarketHand(CampaignWorld world)
    {
        if (!CanAskForWork || _run?.Hero is not { } hero) return false;
        if (StallCargo is { MarketSold: false } cargo
            && world.CharacterById(cargo.MarketBuyer) is { } receiver && CanShowResident(receiver)
            && world.MissionOf(receiver.Id) == null && world.QuoteMarketShift(hero, receiver) != null
            && !_npcs.Exists(n => n.Id == receiver.Id))
        {
            var side = TileOf(_stallStep) + Vector2I.Right;
            AddNamedResident(receiver, meeting: ClearOfResidents(TileCentre(side)) ? side : null);
            return true;
        }
        foreach (Npc npc in _npcs)
            if (npc.Id >= 0 && world.CharacterById(npc.Id) is { } here &&
                world.QuoteMarketShift(hero, here) != null) return false;
        foreach (var person in world.People)
        {
            if (person.Region != _region || !CanShowResident(person) || world.MissionOf(person.Id) != null
                || world.QuoteMarketShift(hero, person) == null) continue;
            AddNamedResident(person);
            return true;
        }
        return false;
    }

    private bool FreeForShift(Npc npc) => npc.Id >= 0 && npc != _parted?.Person && npc != _hostTrip?.Walker
        && npc != _unloader && npc != _rice?.Neighbour && (npc == MarketWatchPartner ||
        (CanWaitForVisitor(npc) && (JoinsStreetWalk(npc) || CanGiveLocalLead(npc))));

    // If nobody can take the second strap, use the existing solo activity.
    // Its variable pay, fatigue and chance of an encounter remain simulation-owned.
    private StallJob? SoloJob(CampaignRun run)
    {
        var world = run.World;
        if (CarryGrain || run.Hero is not { Army: < 0, Follows: < 0, IsAlive: true } hero
            || world.IsAsleep(hero) || run.StationaryTownOf(hero) != _region
            || world.CityAt(_region) is not { Peril: 0, Hard: 0 }
            || !world.Content.TryGetActivity(CampaignWorld.MarketShiftActivity, out var work)
            || work is not { Venue: "market", Hours: > 0, Crime: false, Check: null, Cost: 0 }
            || world.ActivityObstacle(hero, work) != null) return null;
        foreach (var effect in work.Success)
            if (effect.Kind == LifeEffectKind.Silver && effect.Amount > 0)
            {
                int high = effect.Max ?? effect.Amount;
                if (hero.Silver <= int.MaxValue - high)
                    return new StallJob(null, work.Hours, effect.Amount, high);
            }
        return null;
    }

    private bool HasShiftOffer()
    {
        if (!CanAskForWork || _run is not { Hero: { } hero } run) return false;
        var watch = MarketWatchPartner;
        var stamp = (run.World.Tick, hero.Id, watch?.Id ?? -1, _npcs.Count, CarryGrain);
        if (_crewStamp == stamp && (_marketHand == null || FreeForShift(_marketHand)))
            return _postedShift.HasValue;
        _crewStamp = stamp;
        _marketHand = null;
        _postedShift = null;
        int best = int.MinValue;
        int buyer = StallCargo?.MarketBuyer ?? -1;
        foreach (Npc npc in _npcs)
        {
            if (npc.Id < 0 || (CarryGrain && npc != watch) || !FreeForShift(npc)
                || run.World.CharacterById(npc.Id) is not { } person || run.World.MissionOf(npc.Id) != null
                || run.World.QuoteMarketShift(hero, person) is not { } job) continue;
            int priority = (job.Returning ? 1000 : 0) + (IsOurCompanion(person) ? 500 : 0) + person.RelationWith(hero.Id);
            if (npc.Id == buyer) priority += 250;
            if (priority <= best) continue;
            best = priority;
            _marketHand = npc;
            _postedShift = new StallJob(job, job.Hours, job.Wage, job.Wage);
        }
        _postedShift ??= SoloJob(run);
        return _postedShift.HasValue;
    }

    // A local comes to the open side of the stall. Their route yields to
    // conversations, errands, news and real shifts. Companions stay alongside.
    private bool MeetAtStall(Npc npc, float delta)
    {
        if (npc != _marketHand || !HasShiftOffer() || npc != _marketHand || InWatch(npc)
            || JoinsStreetWalk(npc) || npc == _approachingLead?.Speaker || npc == _chatNpc) return false;
        var shoulder = TileOf(_stallStep) + Vector2I.Right;
        if (TileOf(npc.Position) == shoulder && npc.Path.Count == 0)
        {
            npc.FaceAlong((_hero.DistanceTo(_stallStep) <= 44f ? _hero : _stallStep) - npc.Position);
            return true;
        }
        if (_handRoute != npc.Path || npc.Path.Count == 0)
        {
            var path = PathTo(TileOf(npc.Position), shoulder, streetsOnly: false);
            if (path.Count == 0 && TileOf(npc.Position) != shoulder) return false;
            _handRoute = npc.Path = path;
            npc.Jitter = Vector2.Zero;
            npc.Wait = 0;
        }
        WalkNpcRoute(npc, NpcSpeed * delta);
        return true;
    }

    private bool ShowShiftWalk(string? text)
    {
        if (_moving || _walkPath.Count != 0 || !CanOpenTownGuide || _plan is not { } plan
            || (text != null && _atDoor != _stallHall)
            || (_hero.DistanceSquaredTo(_stallStep) > 76f * 76f
                && _hero.DistanceSquaredTo(TileCentre(new Vector2I(plan.CenterX, plan.CenterY))) > 36f * 36f)
            || !HasShiftOffer()) return false;
        if (_nearNpc is { } npc)
        {
            if (_npcActionStamp != (npc, _run!.World.Tick, Loc.Language, npc.PaidMarketShift))
                UpdateNpcActionCaption();
            text = "E " + _npcActionText;
        }
        string hint = Loc.IsEnglish ? "F  Ask about work" : "F  노점 일손 구함";
        _shiftPrompt = text == null ? hint : text + "\n" + hint;
        PlaceTownAction(_shiftPrompt, ToView(_hero) + Vector2.Down * 10f, keyed: false, below: true);
        return true;
    }

    private bool PorterPromptAt(Vector2 screen) => _shiftPrompt != null && !AtFoodStall
        && _townActionLayout?.Text == _shiftPrompt && TownActionBounds()?.HasPoint(screen) == true;

    private string PorterShiftLine()
    {
        if (!CanTakePorterShift || !HasShiftOffer() || _postedShift is not { } job
            || _run is not { Hero: { } hero } run)
        {
            _porterStamp = null;
            _porterOffer = null;
            return "";
        }
        var stamp = (run.World, run.World.Tick, hero.Id, job.Pair?.Partner ?? -1, Loc.IsEnglish);
        if (_porterStamp == stamp) return _porterLine;
        _porterStamp = stamp;
        _porterOffer = job;
        // Keep the entire job on one line so its pointer target is unambiguous.
        if (job.Pair is not { } pair)
        {
            string wages = job.Low == job.High ? job.Low.ToString() : $"{job.Low}–{job.High}";
            return _porterLine = Loc.IsEnglish
                ? $"\nF  Haul alone · {job.Hours}h · {wages} silver"
                : $"\nF  혼자 짐 나르기 · {job.Hours}시간 · 은 {wages}";
        }
        string name = run.PersonName(pair.Partner);
        string pay = Loc.IsEnglish ? $"{job.Hours}h · {job.Low} silver each" : $"{job.Hours}시간 · 각자 은 {job.Low}";
        string action = Loc.IsEnglish ? $"Work with {name}" : $"{PeopleText.With(name)} 짐 나르기";
        string line = $"F  {action} · {pay}";
        if (PixelFont.Bold.GetStringSize(line, fontSize: UiTheme.JourneyDetailSize).X > 214f)
            line = (Loc.IsEnglish ? "F  Haul sacks · " : "F  함께 짐 나르기 · ") + pay;
        return _porterLine = "\n" + line;
    }

    private void AcceptPorterShift()
    {
        if (!CanTakePorterShift || _porterOffer is not { } job || _run is not { Hero: { } hero } run
            || !HasShiftOffer() || _postedShift != job) return;
        if (job.Pair is { } pair)
        {
            if (run.World.CharacterById(pair.Partner) is not { } partner
                || run.World.QuoteMarketShift(hero, partner) != pair) return;
            run.ShareMarketShift(pair);
        }
        else
        {
            if (SoloJob(run) != job) return;
            run.DoActivity(CampaignWorld.MarketShiftActivity);
        }

        _porterOffer = null;
        _porterStamp = null;
        _offerShown = false;
        _stallOrdered = (run.World, run.World.Tick);
        _requestedShift = job;
        _receiptLeft = 2.2f;
        if (run.Time.Running || !run.StepOnce(wait: false))
        {
            _stallReceipt = Loc.IsEnglish ? "Shift requested" : "장터 일 신청 중";
            return;
        }
        ResolvePorterShift();
    }

    private void ResolvePorterShift()
    {
        if (_requestedShift is not { } job || _run is not { Hero: { } hero } run ||
            _stallOrdered == (run.World, run.World.Tick)) return;
        _requestedShift = null;
        if (!AtFoodStall) return;
        if (job.Pair is { } pair ? run.World.ActiveMarketPartnerOf(hero) != pair.Partner : !WorkingSolo(run))
        {
            _stallReceipt = Loc.IsEnglish ? "Shift unavailable" : "지금은 일할 수 없다";
            return;
        }
        GameAudio.Play("handleCoins1", -9f, 100);
        WalkIntoMarketHall(allowRoad: false);
        _carryingToHall = _walkingToPlaza;
    }
}
