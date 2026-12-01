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
    private RoadRider? _nearRider;
    private bool _heldShown;

    private bool RoadCardOpen => _roadCard is { Visible: true };

    // ---------------------------------------------------------------- where they are

    /// <summary>Where a traveller stands on the strip: along the road from their start, a little off it by who they are.</summary>
    private Vector2 PasserPos(CampaignWorld world, Passer passer)
    {
        float t = world.PasserProgress(passer) / 1000f;
        if (passer.From != _wayFrom)
        {
            t = 1f - t;
        }

        float lateral = ((passer.Id * 37 % 13) - 6) * 1.6f;
        return RoadAt(Mathf.Clamp(t, FirstRoadPoint, LastRoadPoint)) + new Vector2(0, lateral);
    }

    private Vector2 CampPos => RoadAt(0.5f) + new Vector2(6, -30);

    private IEnumerable<Passer> PassersHere(CampaignWorld world)
    {
        foreach (Passer passer in world.Passers)
        {
            if (passer.Way == _way && world.OnTheRoad(passer))
            {
                yield return passer;
            }
        }
    }

    /// <summary>Each frame on the way: who is near enough to talk to, and the bandits' card when they bar the road.</summary>
    private void UpdateRoad(CampaignWorld world, Character hero)
    {
        RefreshRoadRiders(world, hero);
        _nearRider = NearbyRoadRider(world, hero, _hero, RiderNameReach);
        _nearPasser = null;
        float best = _nearRider is { } rider ? Math.Min(PasserReach, RoadRiderFeet(rider, world).DistanceTo(_hero)) : PasserReach;
        foreach (Passer passer in PassersHere(world))
        {
            float d = PasserPos(world, passer).DistanceTo(_hero);
            if (d < best)
            {
                best = d;
                _nearPasser = passer;
                _nearRider = null;
            }
        }

        bool held = world.WayfarerOf(hero.Id) is { Held: true };
        if (held && !_heldShown)
        {
            _heldShown = true;
            _walkTo = null;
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

    private string? RoadPrompt(CampaignWorld world, Character hero)
    {
        if (world.WayfarerOf(hero.Id) is { Held: true })
        {
            return Loc.T("E 산적과 마주한다");
        }

        return _nearPasser is { } passer ? Loc.F("E {0}에게 말을 건다", world.PasserKindOf(passer).Names.Local())
            : _nearRider is { } rider ? Loc.F("E {0}에게 말을 건다", rider.Person.Shown()) : null;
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

    private void SizeRoadCard(bool rider)
    {
        float width = rider ? 214f : 300f;
        _roadCard!.Size = new Vector2(width, rider ? 101f : 160f);
        _roadCard.Position = new Vector2(Width - width - 10f, 30f);
        foreach (Label label in new[] { _roadTitle!, _roadSub!, _roadBody! })
        {
            label.Size = new Vector2(width - 24f, label.Size.Y);
        }
        _roadTitle!.ClipText = _roadSub!.ClipText = rider;
        _roadButtons[0].Size = new Vector2(rider ? 120f : 136f, 20f);
        _roadButtons[0].PivotOffset = _roadButtons[0].Size / 2f;
        _roadClose!.Position = new Vector2(width - 70f, rider ? 70f : 134f);
    }

    private void OpenPasserCard(Passer passer)
    {
        if (_roadCard is null)
        {
            BuildRoadCard();
        }

        _card!.Visible = false;
        _run?.StopBanditDusk();
        _cardPasser = passer.Id;
        _cardRider = -1;
        _cardBandits = false;
        SizeRoadCard(rider: false);
        _roadCard!.Visible = true;
        UiFx.PopIn(_roadCard);
        GameAudio.Play("bookOpen", -10f, 100);
        RefreshRoadCard();
    }

    private void OpenRiderCard(RoadRider rider)
    {
        if (_roadCard is null)
        {
            BuildRoadCard();
        }

        _walkTo = null;
        _card!.Visible = false;
        _cardPasser = -1;
        _cardRider = rider.Person.Id;
        _cardBandits = false;
        SizeRoadCard(rider: true);
        _roadCard!.Visible = true;
        UiFx.PopIn(_roadCard);
        GameAudio.Play("bookOpen", -10f, 100);
        RefreshRoadCard();
    }

    private void OpenBanditCard()
    {
        if (_roadCard is null)
        {
            BuildRoadCard();
        }

        _card!.Visible = false;
        _cardPasser = -1;
        _cardRider = -1;
        _cardBandits = true;
        SizeRoadCard(rider: false);
        _roadCard!.Visible = true;
        UiFx.PopIn(_roadCard);
        GameAudio.Play("drop_002", -6f, 200);
        RefreshRoadCard();
    }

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
        if (_cardBandits)
        {
            Way way = world.Ways[_way];
            PasserDef? bandits = world.Bandits;
            string gang = bandits is not null && way.Gang < bandits.Gangs.Count ? bandits.Gangs[way.Gang].Local() : Loc.T("산적");
            _roadTitle!.Text = gang;
            _roadSub!.Text = Loc.F("산적 소굴 · 세력 {0} · 모은 은 {1}", way.Camp, way.Loot)
                + (way.Reward > 0 ? Loc.F(" · 현상금 은 {0}", way.Reward) : string.Empty);
            _roadBody!.Text = bandits is { Lines.Count: > 0 } ? bandits.Lines[(int)((uint)_way % (uint)bandits.Lines.Count)].Local() : string.Empty;
            int w = _way;
            AddBanditAnswer(Loc.F("길세를 낸다 · 은 {0}", world.BanditToll(w)), BanditAnswer.Pay);
            AddBanditAnswer(Loc.F("싸운다 · {0}%", world.BanditOdds(hero, w)), BanditAnswer.Fight);
            AddBanditAnswer(Loc.F("몰래 빠져나간다 · {0}%", world.BanditOdds(hero, w, sneak: true)), BanditAnswer.Sneak);
            if (_run.BanditDuskDue(w) is { } due)
            {
                Add(Loc.F("밤 대기 취소 · {0}", CampaignRun.HourOf(due)), null, () => _run.StopBanditDusk());
            }
            else if (world.ForecastBanditDusk(hero, w) is { } dusk)
            {
                Add(Loc.F("밤까지 대기 · {0} · {1}%", CampaignRun.HourOf(dusk.OpensAt), dusk.Odds),
                    null, () => _run.WaitForBanditDusk(w));
            }

            void AddBanditAnswer(string caption, BanditAnswer answer)
            {
                Add(caption, world.BanditObstacle(hero, w, answer), () =>
                {
                    _run.FaceBandits(w, answer);
                    _run.StopBanditDusk(pause: false);
                    CloseRoadCard();
                });
            }
        }
        else if (_cardRider >= 0 && world.CharacterById(_cardRider) is { } rider
            && world.CanGreetRoadTraveler(hero, rider))
        {
            bool greeted = world.RemembersRoadGreeting(rider.Id, hero.Id);
            _roadTitle!.Text = rider.Shown();
            _roadSub!.Text = Loc.F("{0}에서 {1}(으)로{2}", _run.RegionName(rider.Region), _run.RegionName(rider.TravelTo), string.Empty);
            _roadBody!.Text = greeted
                ? Loc.T("인사를 나눴다. 다음에 마주치면 기억할 것이다.")
                : Loc.F("이 여행자가 닿기까지 약 {0}시간 남았다.", world.TravelHoursLeft(rider));
            if (!greeted && _roadRiders.Exists(candidate => candidate.Person.Id == rider.Id
                && RoadRiderFeet(candidate, world).DistanceSquaredTo(_hero) < RiderNameReach * RiderNameReach))
            {
                Add(Loc.T("인사를 나눈다"), null, () => _run.GreetRoadTraveler(rider.Id));
            }
            else if (!greeted)
            {
                CloseRoadCard();
                return;
            }
        }
        else if (world.PasserById(_cardPasser) is { } passer)
        {
            PasserDef def = world.PasserKindOf(passer);
            _roadTitle!.Text = def.Names.Local();
            string goods = passer.Goods >= 0 && passer.Units > 0
                ? Loc.F(" · {0} {1}짐", world.CommodityList[passer.Goods].Names.Local(), passer.Units)
                : string.Empty;
            _roadSub!.Text = Loc.F("{0}에서 {1}(으)로{2}", _run.RegionName(passer.From), _run.RegionName(passer.To), goods);
            _roadBody!.Text = def.Lines.Count > 0 ? "“" + def.Lines[passer.Line % def.Lines.Count].Local() + "”" : string.Empty;
            int id = passer.Id;
            if (def.Offers.Contains("trade"))
            {
                if (passer.Goods >= 0)
                {
                    Add(Loc.F("{0} 산다 · 은 {1}", world.CommodityList[passer.Goods].Names.Local(), world.RoadPrice(passer)), world.PasserObstacle(hero, id, PasserAct.Buy), () => _run.MeetPasser(id, PasserAct.Buy));
                }

                if (world.PasserHasProvisions(passer))
                {
                    Add(Loc.F("식량 1 · 은 {0}", world.RoadPrice(passer)),
                        world.PasserObstacle(hero, id, PasserAct.Provisions), () => _run.MeetPasser(id, PasserAct.Provisions));
                }

                Add(Loc.F("잡은 것을 넘긴다 · 은 {0}", world.PeddlerOffer(hero, passer)), world.PasserObstacle(hero, id, PasserAct.Sell), () => _run.MeetPasser(id, PasserAct.Sell));
            }

            if (def.Offers.Contains("news"))
            {
                Add(Loc.T("소식을 묻는다"), world.PasserObstacle(hero, id, PasserAct.News), () => _run.MeetPasser(id, PasserAct.News));
            }

            if (def.Offers.Contains("escort"))
            {
                Add(Loc.F("호위해 함께 간다 · 은 {0}", Math.Max(5, passer.Silver / 2)), world.PasserObstacle(hero, id, PasserAct.Escort), () => _run.MeetPasser(id, PasserAct.Escort));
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

        string? firstWhy = null;
        for (int i = 0; i < _roadButtons.Count; i++)
        {
            Button button = _roadButtons[i];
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

        _roadWhy!.Text = firstWhy is null ? string.Empty : RoadText.Obstacle(firstWhy);

        void Add(string text, string? why, Action act)
        {
            labels.Add((text, why));
            _roadActions.Add(act);
        }
    }

    private void RoadChoose(int index)
    {
        if (index < 0 || index >= _roadActions.Count || index >= _roadButtons.Count || _roadButtons[index].Disabled)
        {
            return;
        }

        bool greetedRider = _cardRider >= 0;
        _roadActions[index]();
        if (greetedRider)
        {
            GameAudio.Play("select_001", -12f, 150);
        }
        else
        {
            GameAudio.PlayOneOf("handleCoins", 2, -8f, 200);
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
                case Key.E or Key.Enter or Key.KpEnter when _cardRider >= 0:
                    RoadChoose(0);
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

            if (_nearBeast is null && _nearNode is null && _nearPasser is { } passer)
            {
                OpenPasserCard(passer);
                return true;
            }

            if (_nearBeast is null && _nearNode is null && _nearRider is { } rider)
            {
                OpenRiderCard(rider);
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
        if (_run.Hero is { } actor && NearbyRoadRider(world, actor, at, 16f) is { } rider
            && RoadRiderFeet(rider, world).DistanceSquaredTo(_hero) < RiderNameReach * RiderNameReach)
        {
            OpenRiderCard(rider);
            return true;
        }

        foreach (Passer passer in PassersHere(world))
        {
            if (PasserPos(world, passer).DistanceTo(at) < 16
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
            case CampaignEventKind.PasserMet:
                Toast(e.Amount switch
                {
                    (int)PasserAct.Buy => Loc.F("값을 치르고 망태에 넣었다 · 은 {0}", e.People),
                    (int)PasserAct.Provisions => Loc.F("여행 식량을 샀다 · 식량 +1 · 은 -{0}", e.People),
                    (int)PasserAct.Sell => Loc.F("잡은 것을 넘겼다 · 은 {0}", e.People),
                    (int)PasserAct.Escort => Loc.T("상단과 발을 맞춰 걷는다. 무사히 닿으면 삯을 받는다"),
                    (int)PasserAct.Alms => Loc.T("고맙다며 몇 번이고 고개를 숙인다"),
                    _ => string.Empty,
                });
                break;
            case CampaignEventKind.PasserNews:
                Toast(RoadText.News(_run, e.Amount, e.Value));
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
            default:
                _ = world;
                break;
        }
    }

    // ---------------------------------------------------------------- drawing

    private readonly record struct RoadPose(Vector2 Heading, bool Left, bool Rear, float Walked, bool Moving);
    private readonly record struct RoadFolk(string Role, Vector2 Offset, int Variation, bool Female = false);

    private void AddRoadDrawables(List<(float Y, Action Draw)> order, Vector2 o, CampaignWorld world)
    {
        if (SpatialActive)
        {
            if (_nearPasser is { } near)
            {
                Vector2 feet = FieldPoint(PasserPos(world, near), o);
                order.Add((feet.Y, () => DrawPasserMarker(feet)));
            }
        }
        else
        {
            foreach (Passer passer in PassersHere(world))
            {
                Vector2 at = PasserPos(world, passer);
                if (InView(at, 68))
                {
                    order.Add((at.Y, () => DrawPasser(world, passer, at, o)));
                }
            }
        }

        AddRoadRiderDrawables(order, o, world);
        Way way = world.Ways[_way];
        if (way.Camp > 0 && InView(CampPos, 60))
        {
            order.Add((FieldDepth(CampPos), () => DrawCamp(world, way, FieldPoint(CampPos, o))));
        }
    }

    private RoadPose PasserPose(CampaignWorld world, Passer passer)
    {
        bool returning = passer.From != _wayFrom;
        float progress = world.PasserProgress(passer) / 1000f;
        return RoadTravellerPose(returning, returning ? 1f - progress : progress);
    }

    private RoadPose RoadTravellerPose(bool returning, float roadPosition)
    {
        Vector2 heading = (RoadAt(roadPosition + 0.01f) - RoadAt(roadPosition - 0.01f)).Normalized();
        heading = returning ? -heading : heading;
        Vector2 direction = FieldScreenDirection(heading);
        bool left = Math.Abs(direction.X) > 0.1f ? direction.X < 0f : returning;
        bool rear = direction.Y < -0.1f;
        float distance = RoadDistance(Mathf.Clamp(roadPosition, FirstRoadPoint, LastRoadPoint));
        float walked = returning ? RoadDistance(LastRoadPoint) - distance : distance - RoadDistance(FirstRoadPoint);
        bool moving = _run!.Time.Running && roadPosition is > FirstRoadPoint and < LastRoadPoint;
        return new RoadPose(heading, left, rear, walked, moving);
    }

    private static IEnumerable<RoadFolk> PasserParty(PasserDef def)
    {
        switch (def.Role)
        {
            case "caravan":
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

    private void DrawPasser(CampaignWorld world, Passer passer, Vector2 at, Vector2 offset)
    {
        PasserDef def = world.PasserKindOf(passer);
        ContentId culture = world.RegionData(passer.From).Culture;
        RoadPose pose = PasserPose(world, passer);
        if (def.Role == "caravan" && RoadCart() is { } wagon)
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

        WorldContactShadow.Draw(this, feet);
        if (faceLeft)
        {
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
        }

        var dest = new Rect2(Mathf.Round(feet.X - SpriteSize / 2f), Mathf.Round(feet.Y - SpriteSize + 3), SpriteSize, SpriteSize);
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

        foreach (Passer passer in PassersHere(world))
        {
            Vector2 at = PasserPos(world, passer);
            if (!InView(at, 68))
            {
                continue;
            }

            PasserDef def = world.PasserKindOf(passer);
            ContentId culture = world.RegionData(passer.From).Culture;
            RoadPose pose = PasserPose(world, passer);
            if (def.Role == "caravan")
            {
                Vector2 feet = RoadPartyPoint(at, pose.Heading, CartBehindLeader) + Vector2.Down * 8f;
                view.PlaceRoadCart(feet, pose.Heading, pose.Walked, passer.Id);
                _spatialRoadCarts.Add(passer.Id, feet);
            }
            foreach (RoadFolk member in PasserParty(def))
            {
                Vector2 feet = RoadPartyPoint(at, pose.Heading, member.Offset);
                var (sheet, frame) = RoadFolkFrame(culture, member.Role, pose.Rear, pose.Walked + member.Variation * 2,
                    passer.Id + member.Variation, member.Female, pose.Moving);
                if (sheet is not null)
                {
                    view.AddContact(feet, field: true);
                    view.AddSprite(sheet, frame, feet, new Vector2(0f, 3f - SpriteSize / 2f), tint, pose.Left);
                }
            }
        }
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
        view.SetDelveFire(fire, _time, hour);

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
                view.AddSprite(sheet, frame, CampMemberAt(i), new Vector2(0f, 3f - SpriteSize / 2f),
                    tint * CampTint, flip: i % 2 == 1);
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

    /// <summary>A highway's laid stones, or the broken ones of an old road the grass has taken back.</summary>
    private void DrawRoadRibbon(Vector2[] points, float width, Color dirt, float opacity, bool wheelTracks)
    {
        if (points.Length < 2)
        {
            return;
        }

        bool detailed = !GameOptions.LowGraphics;
        if (detailed)
        {
            DrawPolyline(points, new Color(RoadEdge.Darkened(0.15f), opacity * 0.37f), width + 6f);
        }
        DrawPolyline(points, new Color(RoadEdge, opacity * 0.86f), width + 3f);
        DrawPolyline(points, new Color(dirt, opacity), width);
        if (!detailed)
        {
            return;
        }

        // Short, staggered marks keep the wear aligned to the route on curves.
        var strokes = new List<Vector2>();
        var visible = new Rect2(0f, 0f, Width, Height).Grow(width);
        float travelled = 0f;
        float nextMark = 5f;
        bool left = false;
        for (int segment = 1; segment < points.Length && strokes.Count < 120; segment++)
        {
            Vector2 from = points[segment - 1];
            Vector2 delta = points[segment] - from;
            float length = delta.Length();
            if (length <= 0.001f)
            {
                continue;
            }
            Vector2 heading = delta / length;
            var cross = new Vector2(-heading.Y, heading.X);
            float end = travelled + length;
            while (nextMark < end && strokes.Count < 120)
            {
                Vector2 middle = from + heading * (nextMark - travelled);
                Vector2 side = cross * (width * 0.23f);
                Mark(middle + (left ? side : -side), heading);
                if (wheelTracks)
                {
                    Mark(middle + (left ? -side : side) + heading, heading);
                }
                left = !left;
                nextMark += 11f;
            }
            travelled = end;
        }
        if (strokes.Count > 0)
        {
            DrawMultiline(strokes.ToArray(), new Color(dirt.Darkened(0.29f), opacity * 0.48f), 1f);
        }

        void Mark(Vector2 at, Vector2 heading)
        {
            if (!visible.HasPoint(at))
            {
                return;
            }
            strokes.Add(at.Round());
            strokes.Add((at + heading * (wheelTracks ? 3f : 2f)).Round());
        }
    }

    private void DrawPaving(Vector2[] shifted, Way way, float width)
    {
        if (!way.Paved && !way.OldRoad)
        {
            return;
        }

        var stone = new Color("#c9bea6");
        var seam = new Color("#8f8470");
        for (int i = 0; i < shifted.Length - 1; i++)
        {
            if (way.OldRoad && (i * 7 % 5) < 2)
            {
                continue;
            }

            Vector2 a = shifted[i];
            Vector2 b = shifted[i + 1];
            Vector2 d = (b - a).Normalized();
            Vector2 n = new(-d.Y, d.X);
            for (int k = 0; k < 3; k++)
            {
                Vector2 c = a.Lerp(b, (k + 0.5f) / 3f) + (n * ((k % 2 == 0 ? -1 : 1) * width * 0.18f));
                DrawRect(new Rect2(c - new Vector2(width * 0.28f, 2), new Vector2(width * 0.56f, 4)), way.OldRoad ? stone.Darkened(0.2f) : stone);
                DrawRect(new Rect2(c - new Vector2(width * 0.28f, 2), new Vector2(width * 0.56f, 1)), seam);
            }
        }

        if (way.Paved)
        {
            // A milestone every so often.
            for (int i = 6; i < shifted.Length; i += 12)
            {
                Vector2 m = shifted[i] + new Vector2(0, -width - 4);
                DrawRect(new Rect2(m - new Vector2(2, 8), new Vector2(4, 9)), new Color("#9e978a"));
                DrawRect(new Rect2(m - new Vector2(2, 8), new Vector2(4, 1)), new Color("#c8c1b2"));
            }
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

        foreach (Passer passer in PassersHere(world))
        {
            _screenshotRoad = 0;
            _run!.HaltOnWay(true);
            _hero = PasserPos(world, passer) + new Vector2(-18, 6);
            OpenPasserCard(passer);
            return;
        }
    }

    /// <summary>The tide words for the header of a shore path: in or out, and spring or neap.</summary>
    private string TideTag(CampaignWorld world)
    {
        if (_way < 0 || !world.WildOf(world.Ways[_way]).Tidal)
        {
            return string.Empty;
        }

        string water = world.IsLowTide(world.Tick) ? Loc.T("썰물") : world.IsHighTide(world.Tick) ? Loc.T("밀물") : world.TideRising(world.Tick) ? Loc.T("들물") : Loc.T("날물");
        string moon = world.IsSpringTide(world.Day) ? Loc.T("사리") : Loc.T("조금");
        return Loc.F(" · 물때 {0}({1})", water, moon);
    }

    private string RoadTag(Way way) =>
        (way.Paved ? Loc.T(" · 큰길") : way.OldRoad ? Loc.T(" · 옛길") : string.Empty) + (_run!.World.HasActiveToll(way) ? Loc.F(" · 관문 통행세 {0}", way.Toll * 3) : string.Empty)
        + (way.Camp > 0 ? Loc.T(" · 산적 소굴") : string.Empty) + (way.Reward > 0 ? Loc.F(" · 현상금 은 {0}", way.Reward) : string.Empty);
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

    public static string News(CampaignRun run, int kind, int way) => kind switch
    {
        0 => Loc.F("“{0}에 산적이 진을 쳤다오. 조심하시오.”", run.WayName(way)),
        1 => Loc.F("“{0}에서 영물을 봤다는 사람이 있소.”", run.WayName(way)),
        2 => Loc.F("“짐승들이 {0}(으)로 몰려갔소.”", run.WayName(way)),
        3 => Loc.F("“{0}: 이제 큰길이 나서 다니기 편하오.”", run.WayName(way)),
        _ => Loc.T("“별다른 일은 없소. 길이나 조심하시오.”"),
    };
}
