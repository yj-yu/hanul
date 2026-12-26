using System;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The hero's doings on the wild ways between towns: stopping on the road, hunting, gathering and selling the catch, and the chronicle's words for them.</summary>
public sealed partial class CampaignRun
{
    /// <summary>Raised for every event the world reports, as it is reported (the fields listen for the hero's).</summary>
    public event Action<CampaignEvent>? EventSeen;

    internal const string SeaFogHazard = "sea_fog";
    private (int Hero, int Way, int From, int To, int Start, int End)? _seaFog;

    internal float SeaFogOn(int way, Character hero)
    {
        if (_seaFog is not { } fog || fog.Way != way || fog.Hero != hero.Id ||
            fog.From != hero.Region || fog.To != hero.TravelTo || World.Tick >= fog.End)
        {
            return 0f;
        }

        float remaining = (fog.End - World.Tick) / (float)(fog.End - fog.Start);
        return Godot.Mathf.SmoothStep(0f, 0.55f, remaining);
    }

    private void ObserveSeaFog(CampaignEvent e)
    {
        if (e.Kind != CampaignEventKind.WildDanger || e.CharacterA != HeroId ||
            Hero is not { TravelTo: >= 0 } hero || (uint)e.Value >= (uint)World.Ways.Count)
        {
            return;
        }

        WildDef wild = World.WildOf(World.Ways[e.Value]);
        if (wild.Sea && (uint)e.Amount < (uint)wild.Hazards.Count &&
            wild.Hazards[e.Amount] is { Key: SeaFogHazard, Delay: > 0 } fog)
        {
            _seaFog = (hero.Id, e.Value, hero.Region, hero.TravelTo, e.Tick, e.Tick + fog.Delay * CampaignWorld.TicksPerHour);
        }
    }

    /// <summary>The hero stops on the road (or walks on again with <paramref name="halt"/> false).</summary>
    public void HaltOnWay(bool halt)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HaltOnWayCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Halt = halt });
        }
    }

    /// <summary>The hero hunts beast <paramref name="beast"/> of the way, or with <paramref name="spare"/> tries to let a spirit go.</summary>
    public void HuntWild(int way, int beast, bool spare)
    {
        if (HeroMode)
        {
            _simulation.Submit(new HuntWildCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Way = way, Beast = beast, Spare = spare });
        }
    }

    /// <summary>The hero gathers on the way (-1: picks over a battle's leavings).</summary>
    public void GatherWild(int way, int gather)
    {
        if (HeroMode)
        {
            _simulation.Submit(new GatherWildCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Way = way, Gather = gather });
        }
    }

    /// <summary>The hero sells the satchel's catch at the town's market.</summary>
    public void SellCatch()
    {
        if (HeroMode)
        {
            _simulation.Submit(new SellCatchCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++ });
        }
    }

    internal bool TradeAtRack(FishRack shown, bool collecting)
    {
        if (!HeroMode || !CanActAtTea || Hero is not { } hero || _campWait != null
            || (collecting ? World.FishRackOf(hero.Id) != shown || World.FishRackPickup(hero) == 0
                           : World.FishRackFor(hero) != shown)) return false;
        Hanul.Sim.Core.SimCommand order = collecting
            ? new CollectFishCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Rack = shown }
            : new DryFishCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = shown };
        _simulation.Submit(order);
        return StepOnce() && World.CityOrderApplied(order);
    }

    /// <summary>The hero deals with a traveller on the same way.</summary>
    public void GreetRoadRider(RoadGreeting greeting)
    {
        if (HeroMode)
        {
            _simulation.Submit(new GreetRoadRiderCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Greeting = greeting,
            });
        }
    }

    public void GiveRoadFood(RoadFoodGift gift)
    {
        if (HeroMode)
        {
            _simulation.Submit(new GiveRoadFoodCommand
            {
                Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Gift = gift,
            });
        }
    }

    internal bool TurnBackOnRoadReport(ReportedRoadRetreat offer, RoadItinerary? detour = null)
    {
        if (Hero is not { } hero || Time.Running || World.QuoteReportedRoadRetreat(hero) != offer)
            return false;

        int home = hero.Region;
        _simulation.Submit(new TurnBackOnRoadReportCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++,
            Way = offer.Way, Departure = offer.Departure, ReportDay = offer.ReportDay,
        });
        if (!StepOnce(wait: false) || hero.TravelTo != home)
            return false;

        if (detour is { Regions.Count: > 0 } route)
        {
            RoadPlan = RoadPlan is { } previous && previous.Hero == hero.Id && previous.Stops[^1] == route.Regions[^1]
                ? previous with { Origin = home, Stops = route.Regions, Shelter = null }
                : new CampaignRoadPlan(hero.Id, home, route.Regions, null);
        }

        return true;
    }

    internal string RequestBanditBounty(BanditComplaint offer)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || Hero is not { } hero
            || World.QuoteBanditComplaint(hero, offer.Way) != offer)
            return Loc.T("지금은 이 길의 산적을 제보할 수 없습니다.");

        int reportedOn = World.Day;
        _simulation.Submit(new SubmitBanditComplaintCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Complaint = offer,
        });
        if (Time.Running || !StepOnce(wait: false))
            return Loc.T("고을에 제보를 전합니다.");

        bool accepted = World.ExplorerOf(hero.Id)?.Journal.Any(entry => entry.Kind == JournalKind.BanditComplaint
            && entry.Day == reportedOn && entry.Region == offer.Town && entry.Value == offer.Way) == true;
        return accepted
            ? Loc.F("{0}에 제보했다. 고을에서 토벌 현상금으로 은 {1}을 걸었다.", RegionName(offer.Town), offer.Silver)
            : Loc.T("지금은 이 길의 산적을 제보할 수 없습니다.");
    }

    internal string BanditRoadCargoNewsLine(int town, int way, int units) =>
        Loc.F("{0}에서 들은 소식. 길손들이 내 경고를 듣고 {1}에서 짐 {2}개를 무사히 운반했다.", RegionName(town), WayName(way), units);

    internal string PostBanditRoadNotice(BanditRoadNotice notice)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || Hero is not { } hero
            || World.QuoteBanditRoadNotice(hero, notice.Way) != notice)
            return Loc.T("지금은 길손에게 산적 소식을 알릴 수 없다.");

        _simulation.Submit(new PostBanditRoadNoticeCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Notice = notice,
        });
        if (Time.Running || !StepOnce(wait: false))
            return Loc.T("길손에게 산적 소식을 전한다.");

        return World.BanditRoadNoticeUntil(notice.Way, notice.Town).HasValue
            ? Loc.F("{0}에서 이 길로 떠나는 사람들에게 알렸다.", RegionName(notice.Town))
            : Loc.T("지금은 길손에게 산적 소식을 알릴 수 없다.");
    }

    internal void AcceptRoadFoodRepayment(RoadFoodRepayment offer, RoadFoodReply reply = RoadFoodReply.Provisions)
    {
        _simulation.Submit(new AcceptRoadFoodRepaymentCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer, Reply = reply,
        });
    }

    internal void TellRoadGuideOnTheWay(RoadGuideReunion reunion, bool askAboutWell = false)
    {
        _simulation.Submit(new TellRoadGuideOnTheWayCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Reunion = reunion, AskAboutWell = askAboutWell,
        });
    }

    internal bool TakeGateDirections(GateGuide offer)
    {
        if (AwaitingBattle is not null || AutoResolvingBattle is not null || Hero is not { } hero
            || World.GateGuideFor(hero) != offer) return false;
        _simulation.Submit(new AcceptGateGuideCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Offer = offer,
        });
        if (!Time.Running) StepOnce(wait: false);
        return true;
    }

    internal bool TryTellRoadFoodReunion(RoadFoodReunion reunion)
    {
        if (InFields?.Invoke() == true || AwaitingBattle is not null || AutoResolvingBattle is not null
            || Hero is not { } hero || World.CharacterById(reunion.Recipient) is not { } recipient
            || World.RoadFoodReunionWith(hero, recipient) != reunion)
            return false;

        _simulation.Submit(new TellRoadFoodReunionCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Reunion = reunion,
        });
        if (!Time.Running)
            StepOnce();
        return true;
    }

    internal IEnumerable<RoadDirectionsReunion> RoadDirectionsReunionsHere() =>
        Hero is { } hero && InFields?.Invoke() != true && AwaitingBattle is null && AutoResolvingBattle is null
            ? World.RoadDirectionsReunions(hero)
            : [];

    internal bool TryTellRoadDirectionsReunion(RoadDirectionsReunion reunion)
    {
        if (!RoadDirectionsReunionsHere().Contains(reunion))
            return false;

        _simulation.Submit(new TellRoadDirectionsReunionCommand
        {
            Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Reunion = reunion,
        });
        if (!Time.Running)
            StepOnce();
        return true;
    }

    internal bool CanRestAtRoadStop(RoadRestStop stop) =>
        Hero is { } hero && InFields?.Invoke() != true && AwaitingBattle is null && AutoResolvingBattle is null
        && World.CanRestAtRoadStop(hero, stop);

    internal bool TryRestAtRoadStop(RoadRestStop stop)
    {
        if (!CanRestAtRoadStop(stop))
            return false;

        _simulation.Submit(new RestAtRoadStopCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Stop = stop });
        if (!Time.Running)
            StepOnce();
        return true;
    }

    internal bool CanRenewTeaWelcome(RoadRestStop stop) =>
        Hero is { } hero && InFields?.Invoke() != true && AwaitingBattle is null && AutoResolvingBattle is null
        && World.CanRenewTeaWelcome(hero, stop);

    internal bool TryRenewTeaWelcome(RoadRestStop stop)
    {
        if (!CanRenewTeaWelcome(stop))
            return false;

        _simulation.Submit(new RenewTeaWelcomeCommand { Tick = World.Tick, PlayerId = HeroPlayer, Sequence = _sequence++, Stop = stop });
        if (!Time.Running)
            StepOnce();
        return true;
    }

    public void MeetPasser(int passer, PasserAct act)
    {
        if (HeroMode)
        {
            _simulation.Submit(new MeetPasserCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Passer = passer, Act = act });
        }
    }

    /// <summary>The hero answers the bandits of a way.</summary>
    public void FaceBandits(int way, BanditAnswer answer)
    {
        if (HeroMode)
        {
            _simulation.Submit(new FaceBanditsCommand { Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++, Way = way, Answer = answer });
        }
    }

    /// <summary>The name of a way: the two towns it joins (from <paramref name="from"/> when given) and its kind.</summary>
    public string WayName(int way, int from = -1)
    {
        if (way < 0 || way >= World.Ways.Count)
        {
            return string.Empty;
        }

        Way w = World.Ways[way];
        int a = from == w.B ? w.B : w.A;
        return $"{RegionName(a)}→{RegionName(w.Other(a))} {World.WildOf(w).Names.Local()}";
    }

    private string? DescribeWilds(CampaignEvent e, string when)
    {
        if (e.Kind == CampaignEventKind.CatchSold)
        {
            return Loc.F("{0} {1}의 장터에 잡은 것 {2}개를 팔아 은 {3}을 받았다", when, RegionName(e.Region), e.Value, e.Amount);
        }

        if (e.Kind == CampaignEventKind.MarketFoodBought)
        {
            return $"{when} {MarketFoodBoughtLine(e)}";
        }

        if (e.Kind == CampaignEventKind.MarketFoodDonated)
        {
            return $"{when} {MarketFoodDonatedLine(e)}";
        }

        if (DescribeRoads(e, when) is { } road)
        {
            return road;
        }

        if (e.Kind is < CampaignEventKind.WildDanger or > CampaignEventKind.WildSpiritFled || e.Value < 0 || e.Value >= World.Ways.Count)
        {
            return null;
        }

        WildDef kind = World.WildOf(World.Ways[e.Value]);
        string way = WayName(e.Value, e.Region);
        string Beast() => e.Amount >= 0 && e.Amount < kind.Creatures.Count ? kind.Creatures[e.Amount].Names.Local() : string.Empty;
        string Hazard() => e.Amount >= 0 && e.Amount < kind.Hazards.Count ? kind.Hazards[e.Amount].Names.Local() : string.Empty;
        return e.Kind switch
        {
            CampaignEventKind.WildDanger => Loc.F("{0} {1}에서 {2}: {3}", when, way, Hazard(), e.Amount >= 0 && e.Amount < kind.Hazards.Count ? kind.Hazards[e.Amount].Text.Local() : string.Empty),
            CampaignEventKind.WildDangerWarded => Loc.F("{0} {1}에서 {2} 슬기롭게 피했다", when, way, PeopleText.Object(Hazard())),
            CampaignEventKind.WildHunted => Loc.F("{0} {1}에서 {2} 잡았다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildHuntFailed => Loc.F("{0} {1}에서 {2} 놓쳤다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildGathered => e.Amount < 0
                ? Loc.F("{0} {1}의 싸움터를 뒤져 쓸 만한 병장기를 챙겼다", when, way)
                : Loc.F("{0} {1}에서 {2}", when, way, e.Amount < kind.Gathers.Count ? kind.Gathers[e.Amount].Names.Local() : string.Empty),
            CampaignEventKind.WildSpiritSpared => Loc.F("{0} {1}에서 영물 {2} 살려 보냈다. 영물의 기운이 곁을 지킨다", when, way, PeopleText.Object(Beast())),
            CampaignEventKind.WildSpiritFled => Loc.F("{0} {1}의 영물 {2} 자취를 감췄다", when, way, PeopleText.Subject(Beast())),
            _ => null,
        };
    }

    internal string RoadGreetingLine(int person, int destination) =>
        Loc.F("{0}와 인사를 나눴다. {1}로 가는 길이라고 했다.", PersonName(person), RegionName(destination));

    internal string RoadFoodLine(int person, int commodity) =>
        Loc.F("{0}에게 {1} 한 몫을 건넸다.", PersonName(person), World.CommodityList[commodity].Names.Local());

    internal string RoadFoodRepaymentLine(int person, int rations) =>
        Loc.F("전에 끼니를 나눴던 {0}에게서 길양식 {1}끼를 받았다.", PersonName(person), rations);

    internal string RoadFoodWarningLine(int person, int way) =>
        Loc.F("전에 끼니를 나눴던 {0}에게 산적이 있다는 말을 들었다. 수첩에 적었다. ({1})", PersonName(person), WayName(way));

    internal string RoadFoodDirectionsLine(int person, int via, int destination) =>
        Loc.F("전에 끼니를 나눴던 길손 {0}의 안내로, {1} 너머 {2}까지 이어지는 길을 지도에 적었다.", PersonName(person), RegionName(via), RegionName(destination));

    internal string RoadDirectionsStoryLine(int guide, int destination, bool well) =>
        well ? Loc.F("{0}에게 들은 {1}의 우물 자리를 수첩에 적었다.", PersonName(guide), RegionName(destination))
            : Loc.F("{0}에게 {1}까지 다녀온 이야기를 들려주었다.", PersonName(guide), RegionName(destination));

    private ActionExecution RunRoadFoodGift(RoadFoodGift? chosen)
    {
        if (chosen is not { } gift || Hero is not { } hero || World.CharacterById(gift.Contact.Person) is not { } traveller ||
            World.QuoteRoadFoodGift(hero, traveller) != gift)
        {
            return new(Loc.T("식량을 나눌 조건이 바뀌었다."), Blocked: true);
        }

        GiveRoadFood(gift);
        if (Time.Running)
        {
            return new(Loc.T("식량 나누기를 요청했다."));
        }

        bool accepted = false;
        void Observe(CampaignEvent e)
        {
            accepted |= e.Kind == CampaignEventKind.RoadFoodGiven && e.CharacterA == hero.Id &&
                e.CharacterB == traveller.Id && e.Amount == gift.Commodity;
        }

        EventSeen += Observe;
        try
        {
            if (!StepOnce(wait: false))
            {
                return new(Loc.T("식량 나누기를 요청했다."));
            }
        }
        finally
        {
            EventSeen -= Observe;
        }

        return accepted
            ? new(RoadFoodLine(traveller.Id, gift.Commodity))
            : new(Loc.T("식량을 나눌 조건이 바뀌었다."), Blocked: true);
    }

    private string? DescribeRoads(CampaignEvent e, string when)
    {
        string Way() => e.Value >= 0 && e.Value < World.Ways.Count ? WayName(e.Value) : string.Empty;
        string Gang()
        {
            PasserDef? bandits = World.Bandits;
            int gang = e.Value >= 0 && e.Value < World.Ways.Count ? World.Ways[e.Value].Gang : 0;
            return bandits is not null && gang < bandits.Gangs.Count ? bandits.Gangs[gang].Local() : Loc.T("산적");
        }

        string Person() => e.CharacterA >= 0 && World.CharacterById(e.CharacterA) is { } who ? who.Shown() : Loc.T("누군가");
        return e.Kind switch
        {
            CampaignEventKind.PasserMet => e.Amount switch
            {
                (int)PasserAct.Buy => Loc.F("{0} 길에서 만난 장사꾼에게 은 {1}을 주고 물건을 샀다", when, e.People),
                (int)PasserAct.Provisions => Loc.F("{0} 길에서 은 {1}을 내고 여행 식량 한 끼를 마련했다", when, e.People),
                (int)PasserAct.Sell => Loc.F("{0} 길에서 만난 장사꾼에게 잡은 것을 넘기고 은 {1}을 받았다", when, e.People),
                (int)PasserAct.Escort when e.ReliefCargo.HasValue => Loc.F("{0} 구호 수레를 호위하기로 했다", when),
                (int)PasserAct.Escort => Loc.F("{0} 상단의 호위를 맡아 함께 길을 간다", when),
                (int)PasserAct.Alms => Loc.F("{0} 길에서 만난 이들에게 먹을 것을 나눴다", when),
                _ => null,
            },
            CampaignEventKind.PasserNews => Loc.F("{0} 길손에게 소식을 들었다: {1}", when, RoadText.News(this, e.Amount, e.Value, e.People)),
            CampaignEventKind.MarketWelcomeAccepted => $"{when} {MarketWelcomeLine(e)}",
            CampaignEventKind.MarketHomewardDelayed => e.Amount > 0
                ? Loc.F("{0} {1} {2}행 길이 막혀 {3}에서 기다린다.", when,
                    PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Value), RegionName(e.Region))
                : Loc.F("{0} {1} 고향 {2}의 사정이 다시 나빠져 {3}에 머문다.", when,
                    PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Value), RegionName(e.Region)),
            CampaignEventKind.MarketHomewardArrived =>
                Loc.F("{0} 알려 준 길을 따라 {1} 무사히 {2}에 돌아갔다.", when,
                    PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
            CampaignEventKind.NamedRoadGreeting => $"{when} {RoadGreetingLine(e.CharacterB, e.Region)}",
            CampaignEventKind.RoadFoodGiven => $"{when} {RoadFoodLine(e.CharacterB, e.Amount)}",
            CampaignEventKind.ReliefEscortLost => Loc.F("{0} {1}행 구호 수레와 헤어졌다. 수레는 호위 없이 길을 간다.", when, RegionName(e.Region)),
            CampaignEventKind.FrontierReliefDispatched or CampaignEventKind.MarketCargoPosted when e.ReliefCargo is { } cargo =>
                $"{when} {FrontierReliefChronicle(e, cargo)}",
            CampaignEventKind.RoadFoodRepaid => $"{when} {RoadFoodRepaymentLine(e.CharacterB, e.Amount)}",
            CampaignEventKind.RoadFoodWarningShared => $"{when} {RoadFoodWarningLine(e.CharacterB, e.Amount)}",
            CampaignEventKind.RoadFoodDirectionsShared => $"{when} {RoadFoodDirectionsLine(e.CharacterB, e.Amount, e.Region)}",
            CampaignEventKind.RoadDirectionsStoryShared => $"{when} {RoadDirectionsStoryLine(e.CharacterB, e.Region, e.Amount > 0)}",
            CampaignEventKind.EscortPaid when e.ReliefCargo.HasValue =>
                Loc.F("{0} 구호 수레를 {1}까지 호위했다. 품삯 은 {2}, 마을 은혜 {3}", when,
                    RegionName(e.Region), e.Amount, World.GratitudeOf(e.CharacterA, e.Region)),
            CampaignEventKind.EscortPaid => Loc.F("{0} 상단을 {1}까지 무사히 데려다주고 은 {2}을 받았다", when, RegionName(e.Region), e.Amount),
            CampaignEventKind.BanditsBarred => Loc.F("{0} {1}에서 {2} 길을 막아섰다", when, Way(), PeopleText.Subject(Gang())),
            CampaignEventKind.BanditsPaid => Loc.F("{0} {1}에게 길세 은 {2}을 냈다", when, Gang(), e.Amount),
            CampaignEventKind.BanditsBroken => Loc.F("{0} {1}의 소굴을 쳐부수고 은 {2}을 거뒀다", when, Gang(), e.Amount),
            CampaignEventKind.BanditsBeatHero => Loc.F("{0} {1}에게 져서 은 {2}과 망태를 빼앗겼다", when, Gang(), e.Amount),
            CampaignEventKind.BanditsSlipped => Loc.F("{0} {1}의 눈을 피해 몰래 지나갔다", when, Gang()),
            CampaignEventKind.TurnedBackOnBanditReport => Loc.F("{0} {1}의 산적 소식을 듣고 {2} 쪽으로 발길을 돌렸다.", when, Way(), RegionName(e.Region)),
            CampaignEventKind.TurnedBackFromBandits => Loc.F("{0} {1}에서 산적을 만나 {2} 쪽으로 발길을 돌렸다.", when, Way(), RegionName(e.Region)),
            CampaignEventKind.BanditsCamped => Loc.F("{0} {1}에 {2} 소굴을 틀었다는 소문이 돈다", when, Way(), PeopleText.Subject(Gang())),
            CampaignEventKind.BanditsGone => e.Amount == 1
                ? Loc.F("{0} 행군하는 군대에 {1}의 산적이 흩어졌다", when, Way())
                : Loc.F("{0} {1}의 산적이 털 것이 없어 흩어졌다", when, Way()),
            CampaignEventKind.HighwayLaid => Loc.F("{0} 오가는 발길이 굳어 {1}에 큰길이 났다", when, Way()),
            CampaignEventKind.HighwayLost => Loc.F("{0} 발길이 끊겨 {1}의 큰길이 풀숲에 묻혔다", when, Way()),
            CampaignEventKind.TollSet => e.Amount > 0
                ? Loc.F("{0} {1} {2}에 관문을 세우고 통행세를 걷는다", when, PeopleText.Subject(FactionName(e.Faction)), Way())
                : Loc.F("{0} {1} {2}의 관문을 걷었다", when, PeopleText.Subject(FactionName(e.Faction)), Way()),
            CampaignEventKind.TollPaid => Loc.F("{0} {1}의 관문에서 통행세 은 {2}을 냈다", when, Way(), e.Amount),
            CampaignEventKind.RewardPosted => Loc.F("{0} {1} {2}의 산적에 현상금 은 {3}을 걸었다", when, PeopleText.Subject(FactionName(e.Faction)), Way(), e.Amount),
            CampaignEventKind.BanditsHunted => Loc.F("{0} {1} {2}의 산적 소굴을 쳐부수고 은 {3}을 챙겼다", when, PeopleText.Subject(Person()), Way(), e.Amount),
            CampaignEventKind.BanditsRepelled => Loc.F("{0} {1} {2}의 산적을 치러 갔다가 쫓겨났다", when, PeopleText.Subject(Person()), Way()),
            _ => null,
        };
    }
}
