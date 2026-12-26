using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town as the hero's hub: the office door (출사, the board, 내정 and the holder's town business) and the barracks
/// door (the war room's map, 출전 at the head of the court's army, handing it back, raising a new one). Each door opens a
/// <see cref="DoorCard"/> whose choices are asked of the world every time the card refreshes.
/// </summary>
public partial class CampaignScene
{
    /// <summary>
    /// The holder's town business screen (고을 살림), implemented by the city layer in its own file; sets
    /// <paramref name="opened"/> when it showed a screen, otherwise the office falls back to the realm panel.
    /// </summary>
    partial void OpenCityPanel(int region, ref bool opened);

    /// <summary>Opens the card of a door the hub handles itself; false leaves the door to the town screen.</summary>
    private bool OpenDoorCard(string venue)
    {
        if (_run is not { HeroMode: true } || _townView is not { Active: true } || _run.Hero is not { IsAlive: true } hero)
        {
            return false;
        }

        switch (venue)
        {
            case "market":
                _townView.Card.Open(MarketCounterCard());
                return true;
            case "harbour" when World.RegionData(_townView.Region).Port:
                _harbourRoutePage = 0;
                _townView.Card.Open(HarbourCounterCard);
                return true;
            case "office":
                _townView.Card.Open(OfficeCard);
                return true;
            case "barracks":
                _townView.Card.Open(BarracksCard);
                return true;
            case "yard" or "school" when World.DojosAt(_townView.Region).Count > 0:
                _townView.Card.Open(SchoolDoorCard(venue, hero));
                return true;
            case "temple" when hero.Post != CharacterPost.Ruler && World.FaithOf(hero) is >= 0 and var faith
                && World.PilgrimageSitesOf(faith).Contains(_townView.Region):
                _townView.Card.Open(PilgrimShrineCard);
                return true;
            default:
                return false;
        }
    }

    private (string, string, IReadOnlyList<DoorChoice>) PilgrimShrineCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int region = _townView!.Region;
        int faith = world.FaithOf(hero);
        string? blocked = world.PilgrimageObstacle(hero, region, hero: true);
        int relief = Math.Min(hero.Stress, CampaignWorld.PilgrimageStressRelief);
        string details = faith >= 0 ? Loc.F("신앙심 +{0}, 명성 +{1}", world.PilgrimagePietyOf(faith), CampaignWorld.PilgrimageFame) : string.Empty;
        if (relief > 0)
        {
            details += Loc.F(", 시름 −{0}", relief);
        }
        return (Loc.F("{0} 성지", run.RegionName(region)), run.FaithName(faith), new[]
        {
            new DoorChoice(Loc.F("예를 올린다 (은 {0})", CampaignWorld.PilgrimageSilver),
                blocked is null ? null : FaithScreen.PilgrimageWhy(blocked), () => run.Pilgrimage(world.RegionData(region).Id), details),
            new DoorChoice(Loc.T("사당에서 할 일을 본다"), null, () => OpenActionMenu(venue: "temple")),
            new DoorChoice(Loc.T("물러난다"), null, () => { }),
        });
    }

    private (string, string, IReadOnlyList<DoorChoice>) OfficeCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int region = _townView!.Region;
        int owner = world.Regions[region].Owner;
        Character? governor = world.GovernorOf(region);
        string keeper = governor is not null ? Loc.F("태수 {0}", governor.Shown()) : Loc.T("태수 자리가 비었다");
        string body = Loc.F("{0} 땅, {1}\n{2}, 공적 {3}, 은 {4}, 지금 {5}시",
            run.FactionName(owner), keeper, HeroScreen.StandingName(world.StandingOf(hero)), hero.Merit, hero.Silver, world.HourOfDay);
        var choices = new List<DoorChoice>();
        var serve = new AgendaSlot(AgendaKind.Serve);
        string? why = world.ActNowObstacle(hero, serve, run.AwaitingInitialClaim);
        choices.Add(new DoorChoice(Loc.T("출사한다"), why is null ? null : HeroScreen.ObstacleText(why), () =>
        {
            run.ActNow(serve);
            run.Note(Loc.F("{0} 관아에 출사했다", run.RegionName(region)));
            GameAudio.Play("bookFlip1", -10f, 100);
        }, Loc.F("여섯 시간, 공적과 녹봉 은 {0}", 1 + hero.Rank)));

        choices.Add(new DoorChoice(Loc.T("관아 일거리를 본다"), null, () => OpenVenueScreen("office"), Loc.T("관아에서 하는 일, 게시판")));
        if (owner >= 0)
        {
            choices.Add(new DoorChoice(Loc.T("이 고을의 임무판을 본다"), null, OpenTownMissionBoard));
        }

        if (hero.Faction < 0 && owner >= 0)
        {
            choices.Add(new DoorChoice(Loc.F("{0}에 입조한다", run.FactionName(owner)), null, EnterService, Loc.T("섬길 궁정을 찾는다")));
        }

        if (hero.Faction >= 0)
        {
            choices.Add(new DoorChoice(Loc.T("궁정, 임무"), null, () => HotkeyButtons.Press("map.court"), Loc.T("곁의 사람과 맡을 임무")));
        }

        bool holds = governor?.Id == hero.Id || (hero.Post == CharacterPost.Ruler && owner == hero.Faction) || run.ManorToShow(region)?.Region == region;
        if (holds)
        {
            choices.Add(new DoorChoice(Loc.T("고을 살림을 본다"), null, () =>
            {
                bool opened = false;
                OpenCityPanel(region, ref opened);
                if (!opened)
                {
                    OpenRealmOrNote();
                }
            }, Loc.T("내가 맡은 고을의 살림")));
        }

        if (hero.Post == CharacterPost.Ruler && hero.Faction >= 0)
        {
            choices.Add(new DoorChoice(Loc.T("나라의 내정"), null, OpenRealmOrNote, Loc.T("개발, 건물, 세금, 칙령")));
        }

        if (run.ManorToShow(region) is not null)
        {
            choices.Add(new DoorChoice(Loc.T("내 장원"), null, () => OpenManor(found: false)));
        }

        AddWatchCall(choices);
        _townView.OfferDispatch(choices, atOffice: true);
        return (Loc.F("{0} 관아", run.RegionName(region)), body, choices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) BarracksCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        int region = _townView!.Region;
        int owner = world.Regions[region].Owner;
        int court = hero.Faction >= 0 ? hero.Faction : owner;
        List<Army> muster = court >= 0 ? world.MusterAt(region, court) : new List<Army>();
        int recruits = world.Regions[region].Recruits;
        string leads = world.ArmyById(hero.Army) is { IsAlive: true } mine ? Loc.F("지금 {0}을 이끈다", run.ArmyName(mine.Id)) : Loc.T("이끄는 군사가 없다");
        if (hero.Army < 0 && _townView.MusterDestination is int goal)
            leads = Loc.IsEnglish ? $"Road to {run.RegionName(goal)}" : $"{run.RegionName(goal)} 방면";
        string body = Loc.F("{0}의 군영, 머무는 군대 {1}, 모병할 장정 {2}명\n{3}", run.FactionName(owner), muster.Count, recruits, leads);
        var choices = new List<DoorChoice>
        {
            new(Loc.T("작전 지도를 펼친다"), null, OpenWarMap, run.RulesCourt ? Loc.T("우리 군 모두에 진군, 추격, 약탈을 명한다") : Loc.T("내가 이끄는 군에 명한다")),
        };

        if (world.ArmyById(hero.Army) is { IsAlive: true } led && led.General == hero.Id)
        {
            if (led.Battles > 0 && led.Node == region && led.Faction == owner && led.State == ArmyState.Idle)
            {
                int minimum = CampaignWorld.MilitiaMinimum;
                body = Loc.IsEnglish
                    ? $"{run.ArmyName(led.Id)} · {muster.Count} here\n{recruits} locals · Militia needs {minimum}"
                    : $"{run.ArmyName(led.Id)} · 주둔 {muster.Count}개 군\n마을 장정 {recruits}명 · 향병은 {minimum}명부터";
                _townView.OfferHomecoming(choices, led);
            }
            bool canReturn = led.Node == region && !led.Free && led.Faction == hero.Faction && led.State != ArmyState.InBattle;
            choices.Add(new DoorChoice(Loc.T("군을 돌려주고 군영에 머문다"), canReturn ? null : Loc.T("돌려줄 군대가 여기 없다"), () =>
            {
                var before = run.DutyAt(region);
                if (!run.TryStandDownNow(led.Id, region))
                {
                    run.Note(Loc.IsEnglish ? "Command could not be handed back." : "지휘권을 돌려주지 못했다.");
                    return;
                }
                _townView.HandBackCompany(region, before, led);
                run.Note(Loc.F("{0}을 군영에 돌려주었다", run.ArmyName(led.Id)));
            }));
        }

        for (int i = 0; i < muster.Count && choices.Count < DoorCard.MaxChoices - 2; i++)
        {
            Army army = muster[i];
            if (army.General == hero.Id)
            {
                continue;
            }

            string? why = world.TakeFieldObstacle(hero, army, run.AwaitingInitialClaim);
            string under = world.CharacterById(army.General) is { IsAlive: true } general ? Loc.F("장수 {0}", general.Shown()) : Loc.T("장수 없음");
            int id = army.Id;
            // The barracks heading already names the court. Keep the same
            // number and headcount visible here and on the gate and road.
            string company = army.Free || army.Militia || army.Outlaw ? run.ArmyName(id)
                : Loc.F("{0}({1}명)", Loc.F("{0}군", id + 1), army.Strength);
            if (why == "busy" && world.IsBusy(hero) && world.LifeOf(hero.Id) is { } life)
            {
                string duration = TimeText.Duration(life.BusyUntil - world.Tick);
                if (hero.Army < 0 && hero.Post == CharacterPost.Ruler && !run.Sleeping && !run.Autoplay
                    && army.State == ArmyState.Idle && !army.Militia && !army.Free && army.Faction == owner
                    && owner == hero.Faction && run.OngoingConversation(hero.Id) >= 0)
                {
                    int until = life.BusyUntil;
                    choices.Add(new DoorChoice(Loc.IsEnglish ? $"Wait {duration} · {company}"
                        : $"{duration} 대기 · {company}", null, () => run.WaitForMuster(region, until),
                        Loc.IsEnglish ? "Finish your visit. Press E to check command again." : "교류를 마친 뒤 E로 다시 군을 고른다."));
                    continue;
                }
            }
            string? block = why == null ? null : why == "busy" && world.IsBusy(hero)
                ? LifeText.Obstacle("busy") : FieldObstacleText(why);
            choices.Add(new DoorChoice(Loc.F("출전: {0}", company), block, () =>
            {
                if (!run.TryTakeFieldNow(id))
                {
                    run.Note(Loc.IsEnglish ? "The command could not be transferred." : "군을 인수하지 못했다.");
                    return;
                }
                LeadOut(id);
            }, under));
        }

        // The court's armies a day's ride away: ride out to join them, then take the field there.
        if (hero.Faction >= 0 && hero.Army < 0)
        {
            foreach (int next in world.LinksOf(region))
            {
                if (choices.Count >= DoorCard.MaxChoices - 2)
                {
                    break;
                }

                List<Army> there = world.MusterAt(next, hero.Faction);
                if (there.Count == 0)
                {
                    continue;
                }

                int to = next;
                string? why = world.TravelObstacle(hero, to);
                choices.Add(new DoorChoice(Loc.F("{0}의 {1}에 합류하러 간다", run.RegionName(to), run.ArmyLabel(there[0].Id)), why is null ? null : LifeText.Obstacle(why), () =>
                {
                    run.RequestTravel(to, afterSubmit: () =>
                    {
                        run.Note(Loc.F("{0}의 군영으로 길을 나선다", run.RegionName(to)));
                        _townView?.Leave();
                    });
                }, Loc.F("{0}명", there.Sum(a => a.Strength))));
            }
        }

        if (hero.Post == CharacterPost.Ruler && hero.Faction >= 0 && owner == hero.Faction)
        {
            int price = world.RaisePrice(hero.Faction, region);
            choices.Add(new DoorChoice(Loc.F("군대를 일으킨다, 은 {0}", price), world.CanRaiseArmy(hero.Faction, region) ? null : Loc.T("장정이나 은이 모자란다"), () =>
            {
                run.RaiseArmy(region);
                run.Note(Loc.F("{0}에서 군대를 일으켰다", run.RegionName(region)));
            }, KeepOpen: true));
        }
        else if (hero.Faction < 0)
        {
            choices.Add(new DoorChoice(Loc.T("사람을 모은다"), null, () => HotkeyButtons.Press("hero.recruit"), Loc.T("내 무리를 꾸린다")));
        }

        // A returning commander can take the remaining company back out
        // without giving it up first. Keep levy and relief shortcuts stable.
        if (choices.Count < DoorCard.MaxChoices && world.ArmyById(hero.Army) is { } companyHere
            && CanLeadOut(companyHere))
        {
            choices.Add(choices[0]);
            string destination = _townView.MusterDestination is int road
                ? (Loc.IsEnglish ? $"the {run.RegionName(road)} road" : $"{run.RegionName(road)} 방면")
                : (Loc.IsEnglish ? "the gate" : "성문");
            choices[0] = new DoorChoice(Loc.IsEnglish
                ? $"Lead {companyHere.Strength} to {destination}"
                : $"{companyHere.Strength}명을 이끌고 {destination}으로", null, () =>
            {
                if (CanLeadOut(companyHere)) LeadOut(companyHere.Id);
                else run.Note(Loc.T("선택한 부대는 지금 행군할 수 없습니다."));
            });
        }
        AddWatchCall(choices);
        return (Loc.F("{0} 군영", run.RegionName(region)), body, choices);

        bool CanLeadOut(Army army) => army is { IsAlive: true, AtSea: false, State: ArmyState.Idle,
                Raiding: false, Pursuing: < 0, Path.Count: 0 }
            && army.Node == region && army.General == hero.Id && hero.Army == army.Id
            && run is { Autoplay: false, AwaitingBattle: null, AutoResolvingBattle: null }
            && run.Commands(army) && !world.IsDazed(army) && run.PendingArmyManeuver(army.Id) == null;

        void LeadOut(int id)
        {
            run.Time.Pause();
            CancelMarchTarget();
            SelectWarArmy();
            _townView.LeadToGate(id);
        }
    }

    /// <summary>The war room: the town gives way to the map with the hero's army (or the court's first) picked for orders.</summary>
    private void OpenWarMap()
    {
        if (_run is null)
        {
            return;
        }

        // Closing only the town resumes the field suspended at its gate. The
        // war table needs the map underneath both, with the new command in view.
        _run.Time.Pause();
        CancelMarchTarget();
        int town = _townView!.Region;
        OpenRoadMap(town);
        SelectWarArmy();
        if (World.ArmyById(_selectedArmy) is { IsAlive: true, Node: >= 0 } led)
        {
            _zoom = Math.Max(_zoom, CommandMapZoom);
            LookAtRegion(led.Node);
        }
        _run.Note(Loc.T("작전 지도, 군대를 골라 오른쪽 클릭으로 진군, H 정지, R 약탈, Tab 다음 부대, Space 로 시간을 흘린다"));
    }

    private void SelectWarArmy()
    {
        if (_run is null)
        {
            return;
        }

        int want = _run.Hero?.Army ?? -1;
        if (World.ArmyById(want) is { } army && _run.Commands(army))
        {
            _selectedArmy = army.Id;
            return;
        }

        SelectNextArmy();
    }

    private void OpenVenueScreen(string venue)
    {
        if (_town is null || _run is null)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        _town.VenueFilter = venue;
        _town.Open(_run, 0);
        _encounterCard?.Recall(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenRealmOrNote()
    {
        if (_realm is not null && _run is { ViewFaction: >= 0 } run && run.RulesCourt)
        {
            _court?.Close();
            _manorView?.Close();
            _realm.Open(run, affairs: World.PendingAffairs.Any(a => a.Faction == run.ViewFaction));
            GameAudio.Play("bookOpen", -8f, 100);
            return;
        }

        _run?.Note(Loc.T("고을 살림은 아직 볼 수 없다"));
    }

    /// <summary>The hub's home: after the month is planned, a hero standing in a town walks into it.</summary>
    private void EnterHubTown()
    {
        if (_run is not { HeroMode: true } run || _townView is null || _townView.Active || _fieldView is { Active: true }
            || run.Hero is not { IsAlive: true, TravelTo: < 0 } hero || World.LocationOf(hero) < 0 || World.IsSea(World.LocationOf(hero)))
        {
            return;
        }

        EnterTown();
    }

    private static string FieldObstacleText(string code) => code switch
    {
        "army" => Loc.T("이미 군을 이끈다"),
        "court" => Loc.T("섬기는 궁정의 군대가 아니다"),
        "post" => Loc.T("태수는 고을을 비울 수 없다"),
        "busy" => Loc.T("다른 장수가 맡고 있거나 움직이는 중"),
        "place" => Loc.T("군대가 이 고을에 없다"),
        "merit" => Loc.F("공적이 모자란다 (장수보다 높고 {0} 이상)", CampaignWorld.FieldMerit),
        _ => LifeText.Obstacle(code),
    };
}
