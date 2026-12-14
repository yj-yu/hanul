using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The folk of the road on the walkable way: peddlers, caravans, pilgrims, hunters, couriers and refugees walking it at
/// their own pace (the hero can stop them to trade, ask the news, walk as a caravan's guard or give alms), the bandit
/// camp halfway along a way they hold (it bars the road until paid, fought or slipped by), the paving of a highway or
/// the broken stones of an old road, and the tide on a shore path.
/// </summary>
public partial class FieldView
{
    private const float PasserReach = 24f;
    private const float FirstRoadPoint = 0.02f;
    private const float LastRoadPoint = 0.98f;
    private const int RoadWalkCacheSize = 128;
    private readonly RoadWalkSample?[] _roadWalkSamples = new RoadWalkSample?[RoadWalkCacheSize];
    private float _firstRoadDistance;
    private float _lastRoadDistance;
    private static readonly Vector2 CartBehindLeader = new(-23f, 0f);
    private readonly Dictionary<int, Vector2> _spatialRoadCarts = new();
    private readonly List<Button> _roadButtons = new();
    private readonly List<Action> _roadActions = new();
    private Panel? _roadCard;
    private Label? _roadTitle;
    private Label? _roadSub;
    private Label? _roadBody;
    private Label? _roadWhy;
    private Button? _roadClose;
    private int _cardPasser = -1;
    private int _cardRider = -1;
    private bool _cardBandits;
    private Passer? _nearPasser;
    private readonly List<RoadPasser> _activeRoadPassers = new();
    private (CampaignWorld World, int Way, Vector2[] Road, int Tick, int Count, int LastId)? _roadPasserStamp;
    private bool _heldShown;

    private bool RoadCardOpen => _roadCard is { Visible: true };

    // ---------------------------------------------------------------- where they are

    private readonly record struct RoadPasser(Passer Person, Vector2 Feet, float Progress);

    private float PasserRoadPosition(CampaignWorld world, Passer passer)
    {
        float progress = world.PasserProgress(passer) / 1000f;
        return passer.From == _wayFrom ? progress : 1f - progress;
    }

    /// <summary>Places the traveller a little to the side of the road so groups do not walk in single file.</summary>
    private Vector2 PasserFeet(Passer passer, float position)
    {
        float lateral = ((passer.Id * 37 % 13) - 6) * 1.6f;
        return RoadAt(Mathf.Clamp(position, FirstRoadPoint, LastRoadPoint)) + new Vector2(0, lateral);
    }

    private Vector2 CampPos => RoadAt(0.5f) + new Vector2(6, -30);

    private List<RoadPasser> PassersHere(CampaignWorld world)
    {
        IReadOnlyList<Passer> traffic = world.Passers;
        int count = traffic.Count;
        // IDs arrive in order. The tail also catches replacements at the same tick, including new relief wagons.
        var stamp = (world, _way, _wayRoad, world.Tick, count, count == 0 ? -1 : traffic[count - 1].Id);
        if (_roadPasserStamp is { } previous && previous == stamp)
        {
            return _activeRoadPassers;
        }

        _roadPasserStamp = stamp;
        // Rendering and interaction can share positions until the world tick or route changes.
        _activeRoadPassers.Clear();
        for (int i = 0; i < count; i++)
        {
            Passer passer = traffic[i];
            if (passer.Way == _way && world.OnTheRoad(passer))
            {
                float position = PasserRoadPosition(world, passer);
                _activeRoadPassers.Add(new RoadPasser(passer, PasserFeet(passer, position), position));
            }
        }
        return _activeRoadPassers;
    }

    /// <summary>Each frame on the way: who is near enough to talk to, and the bandits' card when they bar the road.</summary>
    private void UpdateRoad(CampaignWorld world, Character hero)
    {
        RefreshRoadRiders(world, hero);
        _nearPasser = null;
        float best = PasserReach;
        foreach (RoadPasser traveller in PassersHere(world))
        {
            float d = traveller.Feet.DistanceTo(_hero);
            if (d < best)
            {
                best = d;
                _nearPasser = traveller.Person;
            }
        }

        bool held = world.WayfarerOf(hero.Id) is { Held: true };
        if (held && !_heldShown)
        {
            _heldShown = true;
            OpenBanditCard();
        }
        else if (!held)
        {
            _heldShown = false;
            if (_cardBandits && RoadCardOpen && world.Ways[_way].Camp <= 0)
            {
                CloseRoadCard();
            }
        }

        if (RoadCardOpen)
        {
            RefreshRoadCard();
        }
    }

    private string? RoadPrompt(CampaignWorld world, Character hero, out int? namedRider)
    {
        namedRider = null;
        if (NearbyRoadRider(world) is { } rider)
        {
            if (HasRoadRiderConversation(world, hero, rider.Person))
            {
                namedRider = rider.Person.Id;
                return Loc.F("E {0}에게 말을 건다", rider.Person.Shown());
            }
            if (world.QuoteRoadGreeting(hero, rider.Person) is not null)
            {
                namedRider = rider.Person.Id;
                return Loc.F("E {0}에게 인사한다", rider.Person.Shown());
            }
        }

        return _nearPasser is { } passer ? Loc.F("E {0}에게 말을 건다", world.PasserKindOf(passer).Names.Local()) : null;
    }

    // ---------------------------------------------------------------- the card

    private void BuildRoadCard()
    {
        _roadCard = Widgets.Panel("panel_title", new Vector2(Width - 310, 30), new Vector2(300, 170));
        _roadCard.MouseFilter = MouseFilterEnum.Stop;
        _roadTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 7), new Vector2(276, 16), UiPalette.GoldHi);
        _roadCard.AddChild(_roadTitle);
        _roadSub = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 26), new Vector2(276, 12), UiPalette.CreamLo);
        _roadCard.AddChild(_roadSub);
        _roadBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 40), new Vector2(276, 28), UiPalette.Cream);
        _roadBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _roadCard.AddChild(_roadBody);
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            Button button = Widgets.Button(string.Empty, new Vector2(12 + (i % 2 * 139), 70 + (i / 2 * 22)), new Vector2(136, 20), primary: i == 0, small: true);
            button.ClipText = true;
            button.Pressed += () => RoadChoose(index);
            _roadCard.AddChild(button);
            _roadButtons.Add(button);
        }

        _roadWhy = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 138), new Vector2(210, 12), UiPalette.Vermilion);
        _roadCard.AddChild(_roadWhy);
        _roadClose = Widgets.Button(Loc.T("닫기"), new Vector2(230, 134), new Vector2(58, 20), small: true);
        _roadClose.Pressed += CloseRoadCard;
        _roadCard.AddChild(_roadClose);
        _roadCard.Visible = false;
        AddChild(_roadCard);
    }

    private void OpenRoadCard(int passer = -1, int rider = -1, bool bandits = false)
    {
        if (bandits || _resuming)
        {
            CancelFieldWalk();
        }
        if (_roadCard is null)
        {
            BuildRoadCard();
        }

        _card!.Visible = false;
        if (passer >= 0)
        {
            _run?.StopBanditDusk();
        }
        _cardPasser = passer;
        _cardRider = rider;
        _cardBandits = bandits;
        _roadCard!.Position = new Vector2(Width - 310, rider >= 0 ? 48 : 30);
        _roadCard.Size = new Vector2(300, rider >= 0 ? 126 : 170);
        _roadClose!.Position = new Vector2(230, rider >= 0 ? 94 : 134);
        _roadCard.Visible = true;
        UiFx.PopIn(_roadCard);
        if (bandits)
        {
            GameAudio.Play("drop_002", -6f, 200);
        }
        else
        {
            GameAudio.Play("bookOpen", -10f, 100);
        }
        RefreshRoadCard();
    }

    private void OpenPasserCard(Passer passer) => OpenRoadCard(passer: passer.Id);

    private void OpenBanditCard() => OpenRoadCard(bandits: true);

    private void CloseRoadCard()
    {
        if (_cardBandits)
        {
            _run?.StopBanditDusk();
        }
        if (_roadCard is not null)
        {
            _roadCard.Visible = false;
        }

        _cardPasser = -1;
        _cardRider = -1;
        _cardBandits = false;
    }

    private void RefreshRoadCard()
    {
        if (_run?.Hero is not { } hero || _way < 0)
        {
            return;
        }

        CampaignWorld world = _run.World;
        _roadActions.Clear();
        var labels = new List<(string Text, string? Why)>();
        float extraBodyHeight = 0;
        if (_cardBandits)
        {
            Way way = world.Ways[_way];
            PasserDef? bandits = world.Bandits;
            string gang = bandits is not null && way.Gang < bandits.Gangs.Count ? bandits.Gangs[way.Gang].Local() : Loc.T("산적");
            _roadTitle!.Text = gang;
            _roadSub!.Text = Loc.F("산적 소굴, 세력 {0}, 모은 은 {1}", way.Camp, way.Loot)
                + (way.Reward > 0 ? Loc.F(", 현상금 은 {0}", way.Reward) : string.Empty);
            _roadBody!.Text = bandits is { Lines.Count: > 0 } ? bandits.Lines[(int)((uint)_way % (uint)bandits.Lines.Count)].Local() : string.Empty;
            int w = _way;
            AddBanditAnswer(Loc.F("길세를 낸다, 은 {0}", world.BanditToll(w)), BanditAnswer.Pay);
            AddBanditAnswer(Loc.F("싸운다, {0}%", world.BanditOdds(hero, w)), BanditAnswer.Fight);
            AddBanditAnswer(Loc.F("몰래 빠져나간다, {0}%", world.BanditOdds(hero, w, sneak: true)), BanditAnswer.Sneak);
            if (world.BanditRetreatTicks(hero, w) is int back)
            {
                int hours = (back + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
                AddBanditAnswer(Loc.F("되돌아가기, 약 {0}시간", hours), BanditAnswer.TurnBack);
            }
            if (_run.BanditDuskDue(w) is { } due)
            {
                Add(Loc.F("밤 대기 취소, {0}", CampaignRun.HourOf(due)), null, () => _run.StopBanditDusk());
            }
            else if (world.ForecastBanditDusk(hero, w) is { } dusk)
            {
                Add(Loc.F("밤까지 대기, {0}, {1}%", CampaignRun.HourOf(dusk.OpensAt), dusk.Odds),
                    null, () => _run.WaitForBanditDusk(w));
            }

            void AddBanditAnswer(string caption, BanditAnswer answer)
            {
                Add(caption, world.BanditObstacle(hero, w, answer), () =>
                {
                    _run.FaceBandits(w, answer);
                    _run.StopBanditDusk(pause: false);
                    CloseRoadCard();
                    if (answer == BanditAnswer.TurnBack && !_run.Time.Running)
                        _run.StepOnce(wait: false);
                });
            }
        }
        else if (world.CharacterById(_cardRider) is { } rider)
        {
            RoadGreeting? greeting = world.QuoteRoadGreeting(hero, rider);
            RoadFoodGift? gift = world.QuoteRoadFoodGift(hero, rider);
            RoadFoodRepayment? repayment = world.QuoteRoadFoodRepayment(hero, rider);
            RoadGreeting? reunion = world.QuoteSiblingReunionOnRoad(hero, rider);
            RoadGuideReunion? roadGuide = world.QuoteRoadGuideReunion(hero, rider);
            if (greeting is null && gift is null && repayment is null && reunion is null && roadGuide is null)
            {
                CloseRoadCard();
                return;
            }

            _roadTitle!.Text = rider.Shown();
            _roadSub!.Text = Loc.F("{0}로 가는 길", _run.RegionName(rider.TravelTo));
            if (reunion is { } meeting)
            {
                Add(Loc.T("그날 이야기 나누기"), null,
                    () => CommitRiderChoice(() => _run.RememberSiblingOnRoad(meeting)));
            }
            if (roadGuide is { } guide)
            {
                Add(Loc.T("다녀온 이야기"), null,
                    () => CommitRiderChoice(() => _run.TellRoadGuideOnTheWay(guide)));
                if (guide.CanAskAboutWell)
                    Add(Loc.T("우물 위치 묻기"), null,
                        () => CommitRiderChoice(() => _run.TellRoadGuideOnTheWay(guide, askAboutWell: true)));
            }

            int home = world.RefugeeReturnDestination(rider);
            if (repayment is { } thanks)
            {
                bool witnessed = thanks.WarningWay == thanks.Contact.Way;
                _roadBody!.Text = witnessed
                    ? Loc.T("“아까 저 앞에서 산적을 봤어요. 마을에 닿거든 이쪽으로 오는 사람들한테도 알려 주세요.”")
                    : thanks.DirectionsTo >= 0
                    ? Loc.F("“그날 나눠 주신 한 끼 덕에 버텼어요. {0} 너머에 제가 아는 길이 있는데, 지도에 짚어 드릴까요?”",
                        _run.RegionName(rider.Region))
                    : thanks.WarningWay < 0
                        ? Loc.T("“그날 얻어먹은 한 끼를 잊지 않았어요. 이번엔 제 몫에서 가져가세요.”")
                        : thanks.Provisions
                            ? Loc.T("“그날은 그 한 끼로 버텼어요. 양식을 드릴까요, 아니면 산적 얘기를 들으실래요?”")
                            : Loc.T("“그날은 그 한 끼로 버텼어요. 앞길 어디에 산적이 있는지 알려 드릴게요.”");
                if (thanks.Provisions)
                {
                    Add(Loc.F("길양식 {0}끼 받기", CampaignWorld.RoadFoodRepaymentRations), null,
                        () => CommitRiderChoice(() => _run.AcceptRoadFoodRepayment(thanks)));
                }
                if (thanks.WarningWay >= 0)
                {
                    string label = witnessed ? Loc.T("산적 목격담 듣기") : Loc.T("산적 소식 듣기");
                    Add(label, null, () => CommitRiderChoice(() => _run.AcceptRoadFoodRepayment(thanks, RoadFoodReply.Warning)));
                }
                if (thanks.DirectionsTo >= 0)
                {
                    Add(Loc.T("지도에 길 표시하기"), null,
                        () => CommitRiderChoice(() => _run.AcceptRoadFoodRepayment(thanks, RoadFoodReply.Directions)));
                }
                if (roadGuide is null)
                    Add(Loc.T("다음에 이야기한다"), null, CloseRoadCard);
            }
            else
            {
                _roadBody!.Text = home >= 0 ? Loc.F("{0}에 구호가 닿았다는 소식을 듣고 고향으로 돌아간다.", _run.RegionName(home))
                    : gift is null ? string.Empty : Loc.T("먹을 것을 나누면 이 길손이 기억한다.");
                if (reunion is not null && world.SharedSiblingLesson(hero, rider) is { } lesson)
                    _roadBody.Text = SoulText.SiblingLessonGreeting(world, rider, hero, lesson);
                if (roadGuide is { } guideMeeting && reunion is null)
                {
                    string destination = _run.RegionName(guideMeeting.Destination);
                    _roadBody.Text = guideMeeting.CanAskAboutWell
                        ? Loc.F("“{0}까지 다녀오셨어요? 길은 어땠어요? 그쪽 우물 자리도 알려 드릴 수 있어요.”", destination)
                        : Loc.F("“{0}까지 가 보셨군요. 제가 알려 드린 길은 어땠습니까?”", destination);
                    extraBodyHeight = 12;
                }
                if (greeting is { } hello)
                {
                    Add(Loc.T("인사를 나눈다"), null, () => CommitRiderChoice(() => _run.GreetRoadRider(hello)));
                }
                if (gift is { } offer)
                {
                    Add(Loc.F("{0} 한 몫 나누기", world.CommodityList[offer.Commodity].Names.Local()), null, () =>
                        CommitRiderChoice(() => _run.GiveRoadFood(offer)));
                }
            }
        }
        else if (world.PasserById(_cardPasser) is { } passer)
        {
            PasserDef def = world.PasserKindOf(passer);
            _roadTitle!.Text = def.Names.Local();
            string goods = passer.Goods >= 0 && passer.Units > 0
                ? Loc.F(", {0} {1}짐", world.CommodityList[passer.Goods].Names.Local(), passer.Units)
                : string.Empty;
            _roadSub!.Text = Loc.F("{0}에서 {1}(으)로{2}", _run.RegionName(passer.From), _run.RegionName(passer.To), goods);
            _roadBody!.Text = def.Lines.Count > 0 ? "“" + def.Lines[passer.Line % def.Lines.Count].Local() + "”" : string.Empty;
            if (def.Role == "relief")
            {
                int day = CampaignWorld.RoadPostingTick(passer) / CampaignWorld.TicksPerDay;
                _roadBody.Text = Loc.F("{0} 장터 입고 예정, {1}", _run.RegionName(passer.To), _run.DayText(day));
            }
            if (world.PasserHeardBanditWarning(passer))
            {
                string warning = Loc.F("“{0}에서 나오기 전에 산적 얘길 들었어요. 주위를 살피면서 가는 중이에요.”",
                    _run.RegionName(passer.From));
                _roadBody.Text = def.Role == "relief" ? _roadBody.Text + "\n" + warning : warning;
                extraBodyHeight = Math.Max(0, _roadBody.GetMinimumSize().Y - 28);
            }
            int id = passer.Id;
            if (world.PasserObstacle(hero, id, PasserAct.HearBanditWarning) is null)
                Add(Loc.T("이 길의 산적 소식"), null, () => AskPasser(id, PasserAct.HearBanditWarning));
            if (def.Offers.Contains("trade"))
            {
                if (passer.Goods >= 0)
                {
                    Add(Loc.F("{0} 산다, 은 {1}", world.CommodityList[passer.Goods].Names.Local(), world.RoadPrice(passer)), world.PasserObstacle(hero, id, PasserAct.Buy), () => _run.MeetPasser(id, PasserAct.Buy));
                }

                if (world.PasserHasProvisions(passer))
                {
                    Add(Loc.F("식량 1, 은 {0}", world.RoadPrice(passer)),
                        world.PasserObstacle(hero, id, PasserAct.Provisions), () => _run.MeetPasser(id, PasserAct.Provisions));
                }

                Add(Loc.F("잡은 것을 넘긴다, 은 {0}", world.PeddlerOffer(hero, passer)), world.PasserObstacle(hero, id, PasserAct.Sell), () => _run.MeetPasser(id, PasserAct.Sell));
            }

            if (def.Offers.Contains("news"))
            {
                Add(Loc.T("소식을 묻는다"), world.PasserObstacle(hero, id, PasserAct.News), () => AskPasser(id, PasserAct.News));
            }

            if (def.Offers.Contains("escort"))
            {
                string label = def.Role == "relief" ? Loc.T("구호 수레를 호위한다")
                    : Loc.F("호위해 함께 간다, 은 {0}", world.ForecastEscortPay(passer));
                Add(label, world.PasserObstacle(hero, id, PasserAct.Escort), () => _run.MeetPasser(id, PasserAct.Escort));
            }

            if (def.Offers.Contains("alms"))
            {
                Add(Loc.T("먹을 것을 나눈다"), world.PasserObstacle(hero, id, PasserAct.Alms), () => _run.MeetPasser(id, PasserAct.Alms));
            }
        }
        else
        {
            CloseRoadCard();
            return;
        }

        _roadBody!.Size = new Vector2(276, 28 + extraBodyHeight);
        string? firstWhy = null;
        for (int i = 0; i < _roadButtons.Count; i++)
        {
            Button button = _roadButtons[i];
            button.Position = new Vector2(button.Position.X, 70 + (i / 2 * 22) + extraBodyHeight);
            button.Visible = i < labels.Count;
            if (i < labels.Count)
            {
                button.Text = $"{labels[i].Text} ({i + 1})";
                string? why = labels[i].Why;
                button.Disabled = why is not null;
                button.TooltipText = why is not null ? RoadText.Obstacle(why) : labels[i].Text;
                firstWhy ??= why;
            }
        }

        if (_cardRider >= 0)
        {
            int rows = (Math.Min(labels.Count, _roadButtons.Count) + 1) / 2;
            float footerTop = 72 + rows * 22 + extraBodyHeight;
            _roadClose!.Position = new Vector2(230, footerTop);
            _roadCard!.Size = new Vector2(300, footerTop + 32);
        }
        else
        {
            _roadClose!.Position = new Vector2(230, 134 + extraBodyHeight);
            _roadCard!.Size = new Vector2(300, 170 + extraBodyHeight);
        }

        _roadWhy!.Visible = firstWhy is not null;
        _roadWhy.Position = new Vector2(12, 138 + extraBodyHeight);
        _roadWhy.Text = firstWhy is null ? string.Empty : RoadText.Obstacle(firstWhy);

        void Add(string text, string? why, Action act)
        {
            labels.Add((text, why));
            _roadActions.Add(act);
        }

        void AskPasser(int id, PasserAct act)
        {
            CloseRoadCard();
            _run.MeetPasser(id, act);
            if (!_run.Time.Running)
                _run.StepOnce();
        }
    }

    private void RoadChoose(int index)
    {
        if (index < 0 || index >= _roadActions.Count || index >= _roadButtons.Count || _roadButtons[index].Disabled)
        {
            return;
        }

        bool riderChoice = _cardRider >= 0;
        _roadActions[index]();
        if (riderChoice)
        {
            GameAudio.UiConfirm();
        }
        else
        {
            GameAudio.PlayOneOf("handleCoins", 2, -8f, 200);
        }
    }

    private void CommitRiderChoice(Action submit)
    {
        CloseRoadCard();
        submit();
        if (!_run!.Time.Running)
        {
            _run.StepOnce(wait: false);
        }
    }

    private bool HandleRoadKey(InputEventKey key)
    {
        if (RoadCardOpen)
        {
            switch (key.Keycode)
            {
                case >= Key.Key1 and <= Key.Key6:
                    RoadChoose((int)(key.Keycode - Key.Key1));
                    return true;
                case Key.Escape:
                    CloseRoadCard();
                    return true;
                default:
                    return true;
            }
        }

        if (key.Keycode is Key.E or Key.Enter or Key.KpEnter && _run?.Hero is { } hero)
        {
            if (_run.World.WayfarerOf(hero.Id) is { Held: true })
            {
                OpenBanditCard();
                return true;
            }

            if (_nearBeast is null && _nearNode is null && NearbyRoadRider(_run.World) is { } rider &&
                UseRoadRider(_run, hero, rider.Person))
            {
                return true;
            }

            if (_nearBeast is null && _nearNode is null && _nearPasser is { } passer)
            {
                OpenPasserCard(passer);
                return true;
            }
        }

        if (key.Keycode is Key.R or Key.Space && _run?.Hero is { } held && _run.World.WayfarerOf(held.Id) is { Held: true })
        {
            Toast(Loc.T("산적이 길을 막고 있다"));
            OpenBanditCard();
            return true;
        }

        return false;
    }

    /// <summary>Clicking a traveller walks up to them and opens their card.</summary>
    private bool RoadClick(Vector2 at)
    {
        CampaignWorld world = _run!.World;
        foreach (RoadPasser traveller in PassersHere(world))
        {
            Passer passer = traveller.Person;
            if (traveller.Feet.DistanceTo(at) < 16
                || (SpatialActive && _spatialRoadCarts.TryGetValue(passer.Id, out Vector2 cart) && cart.DistanceTo(at) < 17f))
            {
                OpenPasserCard(passer);
                return true;
            }
        }

        if (world.Ways[_way].Camp > 0 && CampPos.DistanceTo(at) < 30 && _run.Hero is { } hero && world.WayfarerOf(hero.Id) is { Held: true })
        {
            OpenBanditCard();
            return true;
        }

        return false;
    }

    private void OnRoadEvent(CampaignEvent e)
    {
        if (_run is null || _way < 0 || e.CharacterA != _run.HeroId)
        {
            return;
        }

        CampaignWorld world = _run.World;
        switch (e.Kind)
        {
            case CampaignEventKind.NamedRoadGreeting when e.Value == _way:
                Toast(_run.RoadGreetingLine(e.CharacterB, e.Region));
                break;
            case CampaignEventKind.RoadFoodGiven when e.Value == _way:
                Toast(_run.RoadFoodLine(e.CharacterB, e.Amount));
                break;
            case CampaignEventKind.RoadFoodRepaid when e.Value == _way:
                _fieldReceipt = _run.RoadFoodRepaymentLine(e.CharacterB, e.Amount);
                break;
            case CampaignEventKind.RoadFoodWarningShared when e.Value == _way:
                _fieldReceipt = _run.RoadFoodWarningLine(e.CharacterB, e.Amount);
                break;
            case CampaignEventKind.RoadFoodDirectionsShared when e.Value == _way:
                _fieldReceipt = _run.RoadFoodDirectionsLine(e.CharacterB, e.Amount, e.Region);
                break;
            case CampaignEventKind.RoadDirectionsStoryShared when e.Value == _way:
                _fieldReceipt = _run.RoadDirectionsStoryLine(e.CharacterB, e.Region, e.Amount > 0);
                break;
            case CampaignEventKind.PasserMet when e.Amount != (int)PasserAct.News:
                Toast(e.Amount switch
                {
                    (int)PasserAct.Buy => Loc.F("값을 치르고 망태에 넣었다, 은 {0}", e.People),
                    (int)PasserAct.Provisions => Loc.F("여행 식량을 샀다, 식량 +1, 은 -{0}", e.People),
                    (int)PasserAct.Sell => Loc.F("잡은 것을 넘겼다, 은 {0}", e.People),
                    (int)PasserAct.Escort => Loc.T("상단과 발을 맞춰 걷는다. 무사히 닿으면 삯을 받는다"),
                    (int)PasserAct.Alms => Loc.T("고맙다며 몇 번이고 고개를 숙인다"),
                    _ => string.Empty,
                });
                break;
            case CampaignEventKind.ReliefEscortLost:
                _fieldReceipt = Loc.F("{0}행 구호 수레가 호위 없이 길을 간다.", _run.RegionName(e.Region));
                break;
            case CampaignEventKind.PasserNews:
                string news = RoadText.News(_run, e.Amount, e.Value, e.People);
                if (e.Amount == (int)PasserNewsKind.CarriedBanditWarning && _run.Hero is { } traveler
                    && world.QuoteReportedRoadRetreat(traveler) is not null)
                    news += "\n" + Loc.T("아직 돌아갈 수 있다. ‘산적 제보와 우회로’에서 길을 비교할 수 있다.");
                else if (e.Amount == (int)PasserNewsKind.Bandits && _run.Hero is { TravelTo: >= 0 } rider
                    && _run.PinnedRoadBandits(rider) is { } report && report.Way == e.Value && report.From != rider.Region)
                    news += "\n" + Loc.F("예정 경로에 있다. {0}에 닿으면 우회로를 비교할 수 있다.", _run.RegionName(rider.TravelTo));
                _fieldReceipt = _fieldReceipt is { } earlier ? $"{earlier}\n{news}" : news;
                break;
            case CampaignEventKind.BanditsPaid when e.Value == _way:
                Toast(Loc.F("길세 은 {0}을 냈다. 산적들이 길을 비킨다", e.Amount));
                break;
            case CampaignEventKind.BanditsBroken when e.Value == _way:
                Toast(Loc.F("소굴을 쳐부쉈다! 숨겨 둔 은 {0}을 챙겼다", e.Amount));
                GameAudio.Play("confirmation_002", -6f, 300);
                break;
            case CampaignEventKind.BanditsBeatHero when e.Value == _way:
                Toast(Loc.F("산적에게 졌다. 은 {0}과 망태를 빼앗겼다", e.Amount));
                GameAudio.Play("drop_002", -6f, 200);
                break;
            case CampaignEventKind.TollPaid when e.Value == _way:
                Toast(Loc.F("관문에서 통행세 은 {0}을 냈다", e.Amount));
                break;
            case CampaignEventKind.BanditsSlipped when e.Value == _way:
                Toast(Loc.T("풀숲에 숨어 소굴을 지나쳤다"));
                break;
            case CampaignEventKind.SiblingLessonReunionOnRoad when e.Value == _way:
                _fieldReceipt = Loc.F("{0} 길에서 어릴 적 이야기를 나눴다.", PeopleText.With(_run.PersonName(e.CharacterB)));
                break;
            case CampaignEventKind.TurnedBackOnBanditReport when e.Value == _way:
                _fieldReceipt = Loc.F("산적 제보를 듣고 {0} 쪽으로 발길을 돌렸다.", _run.RegionName(e.Region));
                break;
            case CampaignEventKind.TurnedBackFromBandits when e.Value == _way:
                _fieldReceipt = Loc.F("산적을 피해 {0} 쪽으로 발길을 돌렸다.", _run.RegionName(e.Region));
                break;
            default:
                _ = world;
                break;
        }
    }

    // ---------------------------------------------------------------- drawing

    private readonly record struct RoadWalkSample(float Progress, Vector2 Heading, float Distance);
    private readonly record struct RoadPose(Vector2 Heading, bool Left, bool Rear, float Walked, bool Moving);
    private readonly record struct RoadFolk(string Role, Vector2 Offset, int Variation, bool Female = false);

    private void AddRoadDrawables(List<(float Y, Action Draw)> order, Vector2 o, CampaignWorld world)
    {
        if (SpatialActive)
        {
            if (_nearPasser is { } near)
            {
                Vector2 feet = FieldPoint(PasserFeet(near, PasserRoadPosition(world, near)), o);
                order.Add((feet.Y, () => DrawPasserMarker(feet)));
            }
        }
        else
        {
            foreach (RoadPasser traveller in PassersHere(world))
            {
                Vector2 at = traveller.Feet;
                if (InView(at, 68))
                {
                    order.Add((at.Y, () => DrawPasser(world, traveller, o)));
                }
            }
        }

        AddConsignmentCartDrawables(order, o, world);
        AddRoadRiderDrawables(order, o, world);
        Way way = world.Ways[_way];
        if (way.Camp > 0 && InView(CampPos, 60))
        {
            order.Add((FieldDepth(CampPos), () => DrawCamp(world, way, FieldPoint(CampPos, o))));
        }
    }

    private RoadPose PasserPose(RoadPasser traveller) =>
        RoadTravellerPose(traveller.Person.From != _wayFrom, traveller.Progress);

    private RoadPose RoadTravellerPose(bool returning, float roadPosition)
    {
        bool running = _run!.Time.Running;
        RoadWalkSample sample = running ? SampleRoadWalk(roadPosition) : CachedRoadWalk(roadPosition);
        Vector2 heading = returning ? -sample.Heading : sample.Heading;
        Vector2 direction = FieldScreenDirection(heading);
        bool left = Math.Abs(direction.X) > 0.1f ? direction.X < 0f : returning;
        bool rear = direction.Y < -0.1f;
        float walked = returning ? _lastRoadDistance - sample.Distance : sample.Distance - _firstRoadDistance;
        bool moving = running && roadPosition is > FirstRoadPoint and < LastRoadPoint;
        return new RoadPose(heading, left, rear, walked, moving);
    }

    private RoadWalkSample CachedRoadWalk(float progress)
    {
        // The path stays fixed when the camera or animation clock changes.
        int slot = HashCode.Combine(progress) & (RoadWalkCacheSize - 1);
        if (_roadWalkSamples[slot] is { } cached && cached.Progress == progress)
        {
            return cached;
        }

        var sample = SampleRoadWalk(progress);
        _roadWalkSamples[slot] = sample;
        return sample;
    }

    private RoadWalkSample SampleRoadWalk(float progress)
    {
        Vector2 heading = (RoadAt(progress + 0.01f) - RoadAt(progress - 0.01f)).Normalized();
        float distance = RoadDistance(Mathf.Clamp(progress, FirstRoadPoint, LastRoadPoint));
        return new RoadWalkSample(progress, heading, distance);
    }

    private static IEnumerable<RoadFolk> PasserParty(PasserDef def)
    {
        switch (def.Role)
        {
            case "caravan":
            case "relief":
                yield return new("merchant", Vector2.Zero, 0);
                yield return new("porter", new Vector2(-46, 4), 1);
                break;
            case "refugee":
                yield return new("farmwife", Vector2.Zero, 0, Female: true);
                yield return new("elder", new Vector2(-12, 4), 1);
                yield return new("youth", new Vector2(-23, -2), 2);
                break;
            default:
                string role = def.Look switch
                {
                    "peddler" => "peddler",
                    "monk" => "monk",
                    "rider" => "courier",
                    "hunter" => "hunter",
                    "bandit" => "bandit",
                    _ => "farmer",
                };
                yield return new(role, Vector2.Zero, 0);
                break;
        }
    }

    private static Vector2 RoadPartyPoint(Vector2 leader, Vector2 heading, Vector2 offset) =>
        leader + heading * offset.X + heading.Orthogonal() * offset.Y;

    private void DrawPasser(CampaignWorld world, RoadPasser traveller, Vector2 offset)
    {
        Passer passer = traveller.Person;
        Vector2 at = traveller.Feet;
        PasserDef def = world.PasserKindOf(passer);
        ContentId culture = world.RegionData(passer.From).Culture;
        RoadPose pose = PasserPose(traveller);
        if (def.Role is "caravan" or "relief" && RoadCart() is { } wagon)
        {
            Vector2 feet = FieldPoint(RoadPartyPoint(at, pose.Heading, CartBehindLeader), offset);
            DrawCart(wagon, feet, pose.Left);
        }
        foreach (RoadFolk member in PasserParty(def))
        {
            Vector2 feet = FieldPoint(RoadPartyPoint(at, pose.Heading, member.Offset), offset);
            DrawFolk(culture, member.Role, feet, pose.Left, pose.Rear, pose.Walked + member.Variation * 2,
                passer.Id + member.Variation, female: member.Female, moving: pose.Moving);
        }
        if (_nearPasser == passer)
        {
            DrawPasserMarker(FieldPoint(at, offset));
        }
    }

    private void DrawPasserMarker(Vector2 feet) =>
        DrawArc(feet - new Vector2(0, 1), 9f, 0, Mathf.Tau, 16, new Color(1f, 0.9f, 0.5f, 0.65f), 1f);

    private void DrawFolk(ContentId culture, string role, Vector2 feet, bool faceLeft, bool rear, float walked,
        int lookSeed, Color? tint = null, bool female = false, bool moving = true)
    {
        var (sheet, src) = RoadFolkFrame(culture, role, rear, walked, lookSeed, female, moving);
        if (sheet is null)
        {
            return;
        }

        WorldContactShadow.Draw(this, feet, PersonScale);
        if (faceLeft)
        {
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
        }

        Rect2 dest = PersonDestination(feet);
        DrawTextureRectRegion(sheet, dest, src, tint ?? Colors.White);
    }

    private (ImageTexture? Sheet, Rect2 Frame) RoadFolkFrame(ContentId culture, string role, bool rear, float walked,
        int lookSeed, bool female = false, bool moving = true)
    {
        if (_sprites is not { } sprites || sprites.ForDirectionalFolk(culture, role, rear, female) is not { } sheet)
        {
            return default;
        }

        int frame = moving ? UnitSprites.WalkFrame(walked, directional: true) : 0;
        return (sheet, sprites.CivilianFrameRect(frame, sheet, culture, lookSeed));
    }

    private static TownSprite? RoadCart() => StreetProps.Load().Sprite("st_felt_wagon");

    private void DrawCart(TownSprite wagon, Vector2 feet, bool faceLeft)
    {
        Rect2 source = wagon.Source;
        if (faceLeft)
        {
            source = new Rect2(source.Position.X + source.Size.X, source.Position.Y, -source.Size.X, source.Size.Y);
        }
        WorldContactShadow.Draw(this, feet);
        DrawTextureRectRegion(wagon.Sheet, new Rect2((feet - new Vector2(wagon.Width / 2f, wagon.Feet)).Round(), wagon.Source.Size), source);
    }

    private void StageRoadPassers(TownSpatialView view, CampaignWorld world, Color tint)
    {
        _spatialRoadCarts.Clear();
        view.BeginRoadTraffic();
        if (_way < 0 || _waySea || _sprites is null)
        {
            view.EndRoadTraffic();
            return;
        }

        foreach (RoadPasser traveller in PassersHere(world))
        {
            Vector2 at = traveller.Feet;
            if (!InView(at, 68))
            {
                continue;
            }

            Passer passer = traveller.Person;
            PasserDef def = world.PasserKindOf(passer);
            ContentId culture = world.RegionData(passer.From).Culture;
            RoadPose pose = PasserPose(traveller);
            if (def.Role is "caravan" or "relief")
            {
                Vector2 feet = RoadPartyPoint(at, pose.Heading, CartBehindLeader) + Vector2.Down * 8f;
                var cargo = (uint)passer.Goods >= (uint)world.CommodityList.Count ? TownSpatialView.RoadCargo.Empty
                    : world.CommodityList[passer.Goods].Kind == CommodityKind.Staple ? TownSpatialView.RoadCargo.Sacks
                    : TownSpatialView.RoadCargo.Crates;
                view.PlaceRoadCart(feet, pose.Heading, pose.Walked, passer.Id, cargo, passer.Units, relief: def.Role == "relief");
                _spatialRoadCarts.Add(passer.Id, feet);
            }
            foreach (RoadFolk member in PasserParty(def))
            {
                Vector2 feet = RoadPartyPoint(at, pose.Heading, member.Offset);
                var (sheet, frame) = RoadFolkFrame(culture, member.Role, pose.Rear, pose.Walked + member.Variation * 2,
                    passer.Id + member.Variation, member.Female, pose.Moving);
                if (sheet is not null)
                {
                    view.AddContact(feet, field: true, scale: PersonScale);
                    view.AddSprite(sheet, frame, feet, PersonSpriteOffset, tint, pose.Left, pixelSize: PersonScale);
                }
            }
        }
        StageConsignmentCarts(view, world);
        StageRoadRiders(view, world, tint);
        view.EndRoadTraffic();
    }

    private void StageTravelCamps(TownSpatialView view, CampaignWorld world, Color tint, float hour)
    {
        Way? way = _way >= 0 ? world.Ways[_way] : null;
        bool camp = way is { Camp: > 0 } && InView(CampPos, 84);
        view.SetWayCamp(camp ? CampPos : null, _time, hour);
        FieldSite? delve = _run?.Explorer is { DelveSite: >= 0 } explorer
            ? _sites.Find(site => site.Id == explorer.DelveSite) : null;
        Vector2? fire = delve is not null && InView(delve.Feet, 52)
            ? delve.Feet + new Vector2(delve.Hit.Size.X * 0.5f + 4f, 1f) : null;
        view.SetTrailFire(fire ?? TrailFireAt(world), _time, hour);
        view.SetRoadBedding(RoadBeddingAt(world));

        if (!camp || way is null || _sprites is null)
        {
            return;
        }
        ContentId culture = world.RegionData(way.A).Culture;
        for (int i = 0; i < CampMembers(way); i++)
        {
            string look = i % 2 == 0 ? "porter" : "youth";
            var (sheet, frame) = RoadFolkFrame(culture, look, false, 0f, i, moving: false);
            if (sheet is not null)
            {
                view.AddSprite(sheet, frame, CampMemberAt(i), PersonSpriteOffset,
                    tint * CampTint, flip: i % 2 == 1, pixelSize: PersonScale);
            }
        }
    }

    private static readonly Color CampTint = new(0.78f, 0.62f, 0.6f);
    private static int CampMembers(Way way) => Math.Min(5, 1 + way.Camp / 3);
    private Vector2 CampMemberAt(int index) => CampPos + new Vector2(-20 + index * 12, 14 + index % 2 * 4);

    private void DrawCamp(CampaignWorld world, Way way, Vector2 at)
    {
        if (SpatialActive)
        {
            for (int i = 0; i < CampMembers(way); i++)
            {
                DrawCampMemberBar(FieldPoint(CampMemberAt(i), -_camera));
            }
            return;
        }

        DrawTent(at + new Vector2(-18, 0), 13, 19, new Color("#b39a72"));
        DrawTent(at + new Vector2(28, 3), 11, 16, new Color("#9c8562"));
        float flick = Mathf.Sin(_time * 13f) * 1.5f;
        WorldLight.Draw(this, at + new Vector2(4, 4), 18f, new Color(1f, 0.6f, 0.2f, 0.27f + flick * 0.02f));
        DrawCircle(at + new Vector2(4, 6), 4f, new Color("#3a2e24"));
        DrawColoredPolygon(new[] { at + new Vector2(1, 6), at + new Vector2(4, -3 + flick), at + new Vector2(7, 6) }, new Color("#f08a2a"));
        DrawColoredPolygon(new[] { at + new Vector2(2.5f, 6), at + new Vector2(4, 1 + flick), at + new Vector2(5.5f, 6) }, new Color("#ffd35a"));
        ContentId culture = world.RegionData(way.A).Culture;
        for (int i = 0; i < CampMembers(way); i++)
        {
            Vector2 feet = at + CampMemberAt(i) - CampPos;
            DrawFolk(culture, i % 2 == 0 ? "porter" : "youth", feet, i % 2 == 1, false, 0f, i, CampTint, moving: false);
            DrawCampMemberBar(feet);
        }
    }

    private void DrawCampMemberBar(Vector2 feet) =>
        DrawRect(new Rect2(feet + new Vector2(-4, -21), new Vector2(8, 2)), new Color("#a52a2a"));

    private void DrawTent(Vector2 foot, float half, float height, Color hide)
    {
        DrawRect(new Rect2(foot.X - half - 1, foot.Y - 1, (half * 2) + 2, 3), Shadow);
        DrawColoredPolygon(new[] { foot + new Vector2(-half - 1, 1), foot + new Vector2(0, -height - 1), foot + new Vector2(half + 1, 1) }, new Color("#3a2d20"));
        DrawColoredPolygon(new[] { foot + new Vector2(-half, 0), foot + new Vector2(0, -height), foot + new Vector2(half, 0) }, hide);
        DrawColoredPolygon(new[] { foot + new Vector2(0, -height), foot + new Vector2(half, 0), foot + new Vector2(half * 0.4f, 0) }, hide.Darkened(0.25f));
        DrawColoredPolygon(new[] { foot + new Vector2(-3, 0), foot + new Vector2(0, -height * 0.5f), foot + new Vector2(3, 0) }, new Color("#241a12"));
        DrawLine(foot + new Vector2(0, -height), foot + new Vector2(-2, -height - 4), new Color("#5a4630"), 1f);
        DrawLine(foot + new Vector2(0, -height), foot + new Vector2(2, -height - 4), new Color("#5a4630"), 1f);
    }

    private PavingStrip? _flatPaving;
    private sealed record PavingStrip(Vector2[] Road, float Width, bool Broken, Color Ground, List<PavingSection> Sections);
    private readonly record struct PavingSection(Rect2 Bounds, ArrayMesh Mesh);

    /// <summary>A highway's laid stones, or the broken ones of an old road the grass has taken back.</summary>
    private void DrawPaving(Vector2[] road, Vector2 offset, Way way, float width)
    {
        if (!way.Paved && !way.OldRoad)
        {
            return;
        }

        if (_flatPaving is not { } paving || paving.Road != road || paving.Width != width
            || paving.Broken != way.OldRoad || paving.Ground != _decorationGround)
        {
            _flatPaving = paving = BakePaving(road, width, way.OldRoad, _decorationGround);
        }

        var visible = new Rect2(-offset, new Vector2(Width, Height)).Grow(1f);
        var translation = new Transform2D(0f, offset);
        foreach (PavingSection section in paving.Sections)
        {
            if (section.Bounds.Intersects(visible))
            {
                DrawMesh(section.Mesh, texture: null, transform: translation);
            }
        }

        if (way.Paved)
        {
            // A milestone every so often.
            var marker = new Color(paving.Ground.Lerp(new Color("#8c8270"), 0.62f), 0.90f);
            Color crown = marker.Lightened(0.26f);
            for (int i = 6; i < road.Length; i += 12)
            {
                Vector2 m = road[i] + offset + new Vector2(0, -width - 4);
                if (m.X < -3f || m.X > Width + 3f || m.Y < -2f || m.Y > Height + 9f)
                {
                    continue;
                }
                DrawRect(new Rect2(m - new Vector2(2, 8), new Vector2(4, 9)), marker);
                DrawRect(new Rect2(m - new Vector2(2, 8), new Vector2(4, 1)), crown);
            }
        }
    }

    private static PavingStrip BakePaving(Vector2[] road, float width, bool broken, Color ground)
    {
        const int segmentsPerSection = 8;
        const int rowsPerSegment = 3;
        const int quadsPerSection = segmentsPerSection * rowsPerSegment * 2;
        var sections = new List<PavingSection>();
        var points = new List<Vector2>(quadsPerSection * 4);
        var colors = new List<Color>(quadsPerSection * 4);
        var indices = new List<int>(quadsPerSection * 6);
        Color stone = ground.Lerp(new Color("#918878"), broken ? 0.43f : 0.67f);
        float opacity = broken ? 0.48f : 0.63f;
        ulong salt = road.Length == 0 ? 0UL : TownGround.Hash(road.Length, (int)road[0].Y, 417UL);
        Rect2 bounds = default;

        for (int start = 0; start < road.Length - 1; start += segmentsPerSection)
        {
            int end = Math.Min(start + segmentsPerSection, road.Length - 1);
            for (int i = start; i < end; i++)
            {
                if (broken && (TownGround.Hash(i / 3, 0, salt) & 7u) < 2u)
                {
                    continue;
                }

                Vector2 a = road[i];
                Vector2 b = road[i + 1];
                Vector2 segment = b - a;
                float cellLength = segment.Length() / rowsPerSegment;
                if (cellLength <= 0.01f)
                {
                    continue;
                }

                Vector2 d = segment.Normalized();
                Vector2 n = new(-d.Y, d.X);
                for (int row = 0; row < rowsPerSegment; row++)
                {
                    bool broad = (TownGround.Hash(i, row, salt ^ 654UL) & 3u) == 0u;
                    int slabs = broad ? 1 : 2;
                    for (int lane = 0; lane < slabs; lane++)
                    {
                        uint seed = TownGround.Hash(i, row * 2 + lane, salt);
                        if ((seed & 15u) < (broken ? 6u : 1u))
                        {
                            continue;
                        }

                        // Alternate broad stones with pairs, leaving earth visible in the joints.
                        float shift = ((seed >> 4) & 15u) / 15f;
                        float length = ((seed >> 8) & 15u) / 15f;
                        float tone = ((seed >> 12) & 15u) / 15f;
                        float along = (row + (lane == 0 ? 0.39f : 0.61f) + (shift - 0.5f) * 0.18f) / rowsPerSegment;
                        float across = width * ((broad ? 0f : lane == 0 ? -0.18f : 0.18f) + (tone - 0.5f) * 0.12f);
                        Vector2 at = a.Lerp(b, along) + n * across;
                        Vector2 halfLength = d * (cellLength * Mathf.Lerp(broken ? 0.23f : 0.28f, 0.44f, length));
                        Vector2 halfWidth = n * (width * Mathf.Lerp(broad ? 0.26f : 0.12f, broad ? 0.38f : 0.22f, shift));
                        Vector2 skew = halfLength * ((tone - 0.5f) * 0.32f);
                        Color cap = ground.Lerp(stone, 0.72f + tone * 0.28f).Lightened(tone * 0.08f);
                        AddSlab(at - halfLength - halfWidth, at + halfLength - halfWidth + skew,
                            at - halfLength + halfWidth - skew, at + halfLength + halfWidth,
                            new Color(cap.Lightened(0.08f), opacity), new Color(cap.Darkened(0.14f), opacity));
                    }
                }
            }

            if (points.Count > 0)
            {
                sections.Add(new PavingSection(bounds, ShoreMesh(points.ToArray(), colors.ToArray(), indices.ToArray())));
                points.Clear();
                colors.Clear();
                indices.Clear();
            }
        }

        return new PavingStrip(road, width, broken, ground, sections);

        void AddSlab(Vector2 backLeft, Vector2 backRight, Vector2 frontLeft, Vector2 frontRight, Color light, Color shade)
        {
            int v = points.Count;
            if (v == 0)
            {
                bounds = new Rect2(backLeft, Vector2.Zero);
            }
            bounds = bounds.Expand(backLeft).Expand(backRight).Expand(frontLeft).Expand(frontRight);
            points.Add(backLeft);
            points.Add(backRight);
            points.Add(frontLeft);
            points.Add(frontRight);
            colors.Add(light);
            colors.Add(light);
            colors.Add(shade);
            colors.Add(shade);
            indices.Add(v);
            indices.Add(v + 1);
            indices.Add(v + 2);
            indices.Add(v + 2);
            indices.Add(v + 1);
            indices.Add(v + 3);
        }
    }

    /// <summary>Screenshot tooling: stop beside the first traveller on the way and open their card (1), or before the bandit camp and open its card (2) or just look at it (3).</summary>
    private void ScreenshotRoad(CampaignWorld world)
    {
        if (_screenshotRoad >= 2)
        {
            bool card = _screenshotRoad == 2;
            _screenshotRoad = 0;
            _run!.HaltOnWay(true);
            _hero = CampPos + new Vector2(-44, 30);
            if (card)
            {
                OpenBanditCard();
            }

            return;
        }

        foreach (RoadPasser traveller in PassersHere(world))
        {
            _screenshotRoad = 0;
            _run!.HaltOnWay(true);
            _hero = traveller.Feet + new Vector2(-18, 6);
            OpenPasserCard(traveller.Person);
            return;
        }
    }

    /// <summary>The tide words for the header of a shore path: in or out, and spring or neap.</summary>
    private static string? TideNote(CampaignWorld world, WildDef kind)
    {
        if (!kind.Tidal)
        {
            return null;
        }

        string water = world.IsLowTide(world.Tick) ? Loc.T("썰물") : world.IsHighTide(world.Tick) ? Loc.T("밀물") : world.TideRising(world.Tick) ? Loc.T("들물") : Loc.T("날물");
        string moon = world.IsSpringTide(world.Day) ? Loc.T("사리") : Loc.T("조금");
        return Loc.F("물때 {0} ({1})", water, moon);
    }
}

/// <summary>Words for the folk of the road: why the hero cannot deal with them, and the news they bring.</summary>
public static class RoadText
{
    public static string Obstacle(string why) => why switch
    {
        "passer" => Loc.T("벌써 길을 떠났다"),
        "far" => Loc.T("같은 길 위에 있지 않다"),
        "busy" => Loc.T("하던 일을 마저 끝내야 한다"),
        "offer" => Loc.T("그런 일은 하지 않는다"),
        "done" => Loc.T("이미 한 일이다"),
        "goods" => Loc.T("팔 물건이 떨어졌다"),
        "empty" => Loc.T("망태가 비었다"),
        "full" => Loc.T("망태가 가득 찼다"),
        "rations_full" => Loc.T("여행 식량이 가득 찼다"),
        "silver" => Loc.T("은이 모자란다"),
        "way" => Loc.T("가는 방향이 다르다"),
        "food" => Loc.T("나눌 먹을 것도 은도 없다"),
        "camp" => Loc.T("소굴이 없다"),
        "held" => Loc.T("산적과 마주쳐야 할 수 있다"),
        _ => WildText.Obstacle(why),
    };

    public static string News(CampaignRun run, int kind, int about, int sourceTown) => (PasserNewsKind)kind switch
    {
        PasserNewsKind.Bandits => Loc.F("“{0}에 산적이 진을 쳤다오. 조심하시오.”", run.WayName(about)),
        PasserNewsKind.CarriedBanditWarning => Loc.F("“{0}에서 떠나기 전에 이 길에 산적이 있다는 말을 들었어요.”", run.RegionName(sourceTown)),
        PasserNewsKind.Spirit => Loc.F("“{0}에서 영물을 봤다는 사람이 있소.”", run.WayName(about)),
        PasserNewsKind.Game => Loc.F("“짐승들이 {0}(으)로 몰려갔소.”", run.WayName(about)),
        PasserNewsKind.Highway => Loc.F("“{0}: 이제 큰길이 나서 다니기 편하오.”", run.WayName(about)),
        PasserNewsKind.MarketShortage => Loc.F("“{0} 장터에 먹을 것이 모자라오.”", run.RegionName(about)),
        PasserNewsKind.MarketShortageWithClosures => Loc.F("“{0} 장터에 먹을 것이 모자라오. 전쟁으로 막힌 길도 있소.”", run.RegionName(about)),
        _ => Loc.T("“별다른 일은 없소. 길이나 조심하시오.”"),
    };
}
