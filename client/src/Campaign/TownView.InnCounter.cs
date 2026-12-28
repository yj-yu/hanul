using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private InnOrder? _served;
    private float _servedAt;

    // ShowInn is also used by the direct town preview. Keep it on the town
    // card there. Only a keeper in reach owns the room counter and its props.
    public void ShowInn() => OpenInn();

    private bool AtInnKeeper => _inside?.Venue == "tavern"
        && _nearKeeperFeet is { } feet && KeeperInReach(feet);

    private bool WalkingToInnKeeper => _inside?.Venue == "tavern" && _pendingKeeper == _keeper;

    // An early number during the counter approach must neither unpause
    // the map nor buy an unseen item. Leave remapped clock controls alone.
    private bool EarlyInnOrder(InputEventKey key)
    {
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed
            || key.Keycode is not (>= Key.Key1 and <= Key.Key4 or >= Key.Kp1 and <= Key.Kp4)
            || _walkPath.Count == 0) return false;
        bool approaching = Inside ? WalkingToInnKeeper || _inside?.Venue == "tavern" && _steppingIn
            : _meetOnArrival && _pendingDoor?.Venue == "tavern" && NearGuidedDoor;
        return approaching && Hotkeys.Match(key, HotkeyScope.Map, HotkeyScope.HeroMap)
            is "map.speed1" or "map.speed2" or "map.speed3" or "map.speed4";
    }

    // Keep the non-spatial inn and settlements with no house on the
    // existing rest path. A real door, even a blocked one, needs a walk.
    private bool CanWalkHome => AtInnKeeper && _spatialDetails != null && _homeDoor?.Door != null;

    private void OpenInn()
    {
        if (_run?.Hero == null || InnOpen || Inside && !AtInnKeeper) return;
        // Enter used to open the rest of the tavern. Never select a purchase
        // by default when opening a conversation with the same key.
        Card.Open(InnChoices, selected: 5, requirePointerMotion: true);
    }

    private (string, string, IReadOnlyList<DoorChoice>) InnChoices()
    {
        if (_run is not { Hero: { } hero } run) return (string.Empty, string.Empty, []);
        var world = run.World;
        var daily = world.DailyOf(hero.Id);
        int food = daily?.Rations ?? 0;
        var terms = run.QuoteInn(hero, _region);
        int price = terms.InnPrice;
        bool home = terms.Home, room = terms.Room;
        bool en = Loc.IsEnglish;
        string fee(int silver) => en ? $"{silver} silver" : $"은 {silver}냥";
        string night = home ? en ? "At home" : "우리 집"
            : room ? en ? $"Paid to day {terms.PaidUntil + 1}" : $"{terms.PaidUntil + 1}일까지 숙박"
            : en ? "No room booked" : "빈방 있음";
        string sleep = home || room ? night : !terms.Outside ? fee(terms.SleepPrice) : en ? "Outside" : "야숙";
        Placed? offeredDoor = home && CanWalkHome ? _homeDoor : null;
        bool walkHome = offeredDoor != null;
        string sleepAction = walkHome
            ? en ? $"Walk home and sleep {CampaignWorld.NightHours}h" : $"집에 가서 {CampaignWorld.NightHours}시간 자기"
            : (en ? $"Sleep {CampaignWorld.NightHours}h" : $"지금 {CampaignWorld.NightHours}시간 자기") + "   " + sleep;
        string title = (en ? "Tavern" : "주막") + "   ·   " + fee(hero.Silver);
        string body = en
            ? $"Hunger {daily?.Hunger ?? 0}   Fatigue {daily?.Fatigue ?? 0}\nRations {food}/{CampaignWorld.MaxRations}   ·   {night}"
            : $"허기 {daily?.Hunger ?? 0}   피로 {daily?.Fatigue ?? 0}\n길양식 {food}/{CampaignWorld.MaxRations}   ·   {night}";
        DoorChoice Order(InnOrder order, string label, string hint)
        {
            string? why = run.InnObstacle(hero, _region, order);
            return new(label, why == null ? null : LifeText.Obstacle(why), () => OrderFromKeeper(order, terms, offeredDoor),
                hint, KeepOpen: true);
        }
        return (title, body, new DoorChoice[]
        {
            Order(InnOrder.Dine, (en ? "Hot soup" : "국밥 한 그릇") + "   " + fee(CampaignWorld.DinnerPrice),
                en ? "Eat for an hour. Ease hunger and fatigue." : "한 시간 식사한다. 허기가 가시고 피로가 풀린다."),
            Order(InnOrder.Lodge, (room ? en ? "One more night" : "하루 더 묵기" : en ? "Book a room" : "하룻밤 묵기") + "   " + fee(price),
                en ? $"Keep a bed for tonight. Bedtime is {CampaignWorld.BedHour}h." : $"방을 잡는다. 잠자리에 드는 시각은 {CampaignWorld.BedHour}시다."),
            Order(InnOrder.Sleep, sleepAction,
                walkHome ? en ? "Sleep for free at home. E stops the walk." : "집에서 돈을 내지 않고 잔다. 걷는 중 E로 멈춘다."
                : home || room ? en ? "Rest under a roof. No extra cost." : "지붕 아래서 잔다. 더 낼 돈은 없다."
                : !terms.Outside ? en ? "Pay for the room and sleep now." : "방값을 내고 바로 잠자리에 든다."
                : en ? "Sleep outside. Thieves may come." : "한데서 잔다. 도둑을 만날 수 있다."),
            Order(InnOrder.Pack, (en ? "Pack one meal" : "길양식 한 끼") + "   " + fee(CampaignWorld.MealPrice),
                en ? "One meal for the road or the campfire." : "길에서 먹거나 밤길에 불을 피울 때 쓴다."),
            Order(InnOrder.Home, (en ? "Buy a home" : "이 고을에 집 사기") + "   " + fee(terms.HomePrice),
                en ? "Make this your home. Sleep here for free." : "돌아올 집을 이 고을로 옮긴다. 잠자리가 무료다."),
            new(en ? "Around the tavern" : "주막 둘러보기", null, () => VenueEntered?.Invoke("tavern"),
                en ? "Enter to see what else is happening." : "Enter로 주막의 다른 일을 살펴본다."),
        });
    }

    private void ClearInnReply()
    {
        if (_inside?.Venue != "tavern") return;
        _served = null;
        _keeperLine = null;
    }

    private static string InnRefusal(string why) => why == "changed"
        ? Loc.IsEnglish ? "The terms have changed. Check again." : "조건이 바뀌었어요. 다시 확인해 주세요."
        : LifeText.Obstacle(why);

    private void ShowWalkHome()
    {
        string hint = InsideHome ? Loc.IsEnglish ? "E Stop  ·  To bed" : "E 멈춤  ·  잠자리로"
            : Loc.IsEnglish ? "E Stop  ·  Walk home" : "E 멈춤  ·  집으로";
        // On the way out the treads are directly below the walker.
        if (Inside && !InsideHome && CameraView is { } room)
            ShowTownAction(hint, room.ProjectRoomSpeech(_hero, TownActorAtlasSize * RoomPersonScale) - Vector2.Down * 2f);
        else ShowTownAction(hint, ToView(_hero) + Vector2.Down * 10f, below: true);
    }

    private void FinishHomeRest(InnTerms shown)
    {
        if (!Active || !InsideHome || _inside != _homeDoor || !AcceptsWorldInput || !shown.Home
            || _run is not { AwaitingBattle: null } run || !KeeperInReach(_keeper)) return;

        if (run.ServeAtInn(_region, InnOrder.Sleep, shown) is { } why)
        {
            SetBuilderFooter(InnRefusal(why));
            _flash = 3f;
            return;
        }
        SettleForNight();
        GameAudio.Play("cloth1", -12f, 100);
    }

    private void OrderFromKeeper(InnOrder order, InnTerms shown, Placed? offeredDoor = null)
    {
        if (!Active || !AcceptsWorldInput || !Card.IsOpen || _run == null) return;
        if (InsideHome)
        {
            if (order != InnOrder.Sleep || !shown.Home || !KeeperInReach(_keeper)) return;
        }
        else if (Inside && !AtInnKeeper) return;
        ClearInnReply();
        if (order == InnOrder.Sleep && shown.Home && AtInnKeeper)
        {
            RefreshHomeDoor();
            if (offeredDoor != (CanWalkHome ? _homeDoor : null))
            {
                Card.Notice(InnRefusal("changed"));
                return;
            }
            if (offeredDoor != null)
            {
                if (_run.CheckInnOrder(_region, order, shown) is { } blocked)
                    Card.Notice(InnRefusal(blocked));
                else if (TryWalkHomeToRest(shown))
                    Card.Close();
                else
                    Card.Notice(Loc.T("이곳까지 걸어서 갈 길을 찾지 못했다."));
                return;
            }
        }
        if (_run.ServeAtInn(_region, order, shown) is { } why)
        {
            Card.Notice(InnRefusal(why));
            return;
        }
        if (order == InnOrder.Home) RefreshHomeDoor();
        Card.Notice(string.Empty);
        if (order == InnOrder.Sleep)
        {
            Card.Close();
            GameAudio.Play("cloth1", -12f, 100);
            return;
        }

        GameAudio.Play(order == InnOrder.Pack ? "handleCoins1" : "handleCoins2", -12f, 100);
        bool en = Loc.IsEnglish;
        string reply = order switch
        {
            InnOrder.Dine => en ? "Careful, it's hot." : "뜨거우니 천천히 드세요.",
            InnOrder.Lodge => en ? "Your bed is ready." : "윗방에 이불을 펴 뒀어요.",
            InnOrder.Pack => en ? "I've tied it tight for the road." : "길에서 안 풀리게 묶었어요.",
            _ => en ? "Welcome home." : "문패를 달았어요. 잘 오셨어요.",
        };
        if (AtInnKeeper && _counterCard!.Visible)
        {
            KeeperSays(reply);
            _servedAt = _time;
            _served = order;
        }
        else Card.Notice(reply);
    }

    private void PassInnMeal(TownSpatialView view, Vector2? speaker, Color tint)
    {
        if (_served is not (InnOrder.Pack or InnOrder.Dine) || speaker is not { } at || !AtInnKeeper) return;
        float elapsed = _time - _servedAt;
        if (elapsed >= 3f) return;
        // Pass the same bundle or steaming bowl seen outside the inn from
        // sleeve to sleeve. Still mode shows the receipt in the hero's hands.
        float t = UiFx.Still ? 1f : Mathf.SmoothStep(.12f, .78f, elapsed);
        Vector2 heading = view.FieldDirection(_hero - at);
        float side = heading.X < 0 ? -1f : 1f;
        var grip = t is > .3f and < .7f ? BowlGrip.Both : (t > .5f) == (side > 0) ? BowlGrip.Right : BowlGrip.Left;
        var art = _served == InnOrder.Pack ? TravelMeal() : HotBowlInHand(grip);
        const float scale = RoomPersonScale;
        float reach = Mathf.Lerp(side * 6.5f, -side * 6.5f, t);
        float lift = 9f + 6f * t * (1 - t);
        view.StageHeldMeasure(art, at.Lerp(_hero, t), view.RiceGroundRight * reach, false, lift, scale, HandLoadTint(tint));
    }
}
