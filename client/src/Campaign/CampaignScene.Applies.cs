using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// Which map commands apply right now (ui-principles 4). The dock hides the rest, so its menus hold only what can be
/// done; the keys still answer with a note on why not. A few commands that open up only now and then (founding a
/// manor, a contract for the band, merging armies) are also offered in the "다음 할 일" list when they become possible.
/// </summary>
public partial class CampaignScene
{
    private bool WalkingField => _fieldView is { Active: true, Visible: true };

    private bool CommandApplies(string id)
    {
        if (_run is not { } run)
        {
            return true;
        }

        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        bool mine = army is { IsAlive: true } && run.Commands(army);
        Character? hero = run.Hero;
        int at = hero is null ? -1 : World.LocationOf(hero);
        bool field = WalkingField;
        bool town = hero is not null && !field && run.StationaryTownOf(hero) >= 0;
        int owner = at >= 0 ? World.Regions[at].Owner : -1;
        return id switch
        {
            "map.act" => run.Actor is { IsAlive: true },
            "map.home" or "map.zoom_in" or "map.zoom_out" => !CanFocusExploration,
            "map.save" => !run.Autoplay && _screenshotPath is null,
            "map.load" => SaveSlots.HasFiles(SaveSlots.Quick),
            "map.halt" => (!field || ArmyRoad.Current(run) == null) && mine && (army!.State == ArmyState.Marching || army.Raiding),
            "map.march_target" => !ExploringLocally && CanPreviewArmy(army),
            "map.march_waypoint" => WaypointArmy() is not null,
            "map.raid" => mine && army!.Node >= 0 && (army.Raiding || World.Regions[army.Node].Owner != army.Faction),
            "map.merge" => !field && mine && StrongestCompanionOf(_selectedArmy) >= 0,
            "map.circle" => mine && World.WonderObstacleOf(army!, beasts: false) is null,
            "map.beasts" => !field && mine && World.WonderObstacleOf(army!, beasts: true) is null,
            "map.follow" => mine && !CanFocusExploration,
            "map.next_army" => !ExploringLocally && World.Armies.Any(a => a.IsAlive && run.Commands(a)),
            "map.realm" or "map.council" or "map.city" => run.ViewFaction >= 0 && run.RulesCourt,
            "map.delegation" => run.AvailableDelegation != CampaignDelegation.None,
            "map.manor" => !run.HeroMode || (hero is not null && World.ManorsOf(hero.Id).Any()),
            "map.found_manor" => CanFoundManor(run),
            "hero.town" => town && _townView is not { Active: true },
            "hero.town_guide" => _townView is { CanOpenTownGuide: true },
            "hero.fields" => !field && _townView is not { Active: true } && hero is { IsAlive: true } && (at >= 0 || World.WayOfTraveller(hero) >= 0),
            "hero.market" => town,
            "hero.food_market" => town && World.DailyObstacle(hero!) is null,
            "hero.relief_wagon" => town && World.LinksOf(at).Any(to => World.QuoteFrontierReliefWagon(hero!, to) is not null),
            "hero.camp_provisions" => hero is not null && (World.CampProvisionsOf(hero.Id) is not null
                || World.ArmyLedBy(hero.Id) is { State: ArmyState.Idle, Node: >= 0 } camp
                && World.LinksOf(camp.Node).Any(source => World.CityAt(source) is not null && World.QuoteCampProvisions(hero, camp.Id, source).Block == CampProvisionBlock.None)),
            "hero.focus_view" => CanFocusExploration,
            "hero.recruit" => town && hero?.Post is CharacterPost.Drifter or CharacterPost.Captain
                && CheapestFoot(World.RecruitsOf(at)) is { } foot && World.RaiseObstacle(hero, foot.Id, 1) is null,
            "hero.contract" => hero?.Post == CharacterPost.Captain && (World.ArmyById(hero.Army) is { Employer: >= 0 } || town && owner >= 0 && World.ContractObstacle(owner, hero) is null),
            "hero.serve" => town && owner >= 0 && hero?.Post is CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief && World.ServiceObstacle(hero, owner) is null,
            "hero.leave" => hero is { Faction: >= 0, Post: not (CharacterPost.Prisoner or CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief) },
            "hero.outlaw" => hero is not null && World.OutlawObstacle(hero) is null,
            "hero.oath_swear" => _oathPick >= 0 && hero is not null && World.Content.Oaths.ElementAtOrDefault(_oathPick) is { } oath && World.OathObstacle(hero, oath) is null,
            _ => true,
        };
    }

    private bool CanFoundManor(CampaignRun run)
    {
        int region = run.FoundingRegion(_hoverRegion);
        return region >= 0 && World.FoundObstacle(run.PlayerId, region) is null;
    }

    private NextUpManorOffer? ManorOpening(CampaignRun run)
    {
        // This recommendation spends silver immediately; do not bypass local exploration's input handlers.
        if (!run.HeroMode || run.Hero is not { IsAlive: true } hero || ExploringLocally
            || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
        {
            return null;
        }

        int region = run.FoundingRegion(_hoverRegion);
        return NextUpManorOffer.Create(hero.Id, run.PlayerId, region, run.World.ManorsOf(hero.Id).Any(),
            run.World.FoundObstacle(run.PlayerId, region));
    }

    private static NextUpContractOffer? ContractOpening(CampaignRun run)
    {
        CampaignWorld world = run.World;
        if (run.Hero is not { IsAlive: true, Post: CharacterPost.Captain } captain
            || world.ArmyById(captain.Army) is not { IsAlive: true, Employer: < 0 } band)
        {
            return null;
        }

        int at = world.LocationOf(captain);
        int owner = at >= 0 ? world.Regions[at].Owner : -1;
        return owner >= 0
            ? NextUpContractOffer.Create(captain.Id, band.Id, band.Employer, owner, world.ContractObstacle(owner, captain))
            : null;
    }

    /// <summary>Things that just became possible and are worth a nudge, as lines of the "다음 할 일" list.</summary>
    private void Openings(CampaignRun run)
    {
        string group = Loc.T("지금 할 수 있는 일");
        if (ManorOpening(run) is { } manorOffer)
        {
            _nextUp.Add(new NextUpItem(group, "crown", Loc.F("{0}에 장원을 세울 수 있다", run.RegionName(manorOffer.RegionId)), () =>
            {
                if (_run == run && !CampaignOverlayOpen && manorOffer.Matches(ManorOpening(run)))
                {
                    // Execute synchronously after validating the same region; a synthetic key could resolve a newer target.
                    OpenManor(found: true);
                }
            }, Identity: manorOffer.Identity));
        }

        if (ContractOpening(run) is { } offer)
        {
            _nextUp.Add(new NextUpItem(group, "scroll", Loc.F("{0}의 의뢰를 맡을 수 있다", run.FactionName(offer.FactionId)), () =>
            {
                // An invitation is not the K toggle: it must never cancel a contract acquired since the row was shown.
                if (_run == run && run.AwaitingBattle is null && !CampaignOverlayOpen
                    && offer.Matches(ContractOpening(run)))
                {
                    run.Contract(offer.FactionId);
                }
            }, Identity: $"contract:{offer.HeroId}:{offer.ArmyId}:{offer.FactionId}"));
        }

        foreach (Army army in World.Armies)
        {
            if (army.IsAlive && run.Commands(army) && army.State == ArmyState.Idle && StrongestCompanionOf(army.Id) is >= 0 and var host && host > army.Id)
            {
                int id = army.Id;
                _nextUp.Add(new NextUpItem(group, "men", Loc.F("{0} {1} 합칠 수 있다", PeopleText.Subject(run.ArmyName(id)), PeopleText.With(run.ArmyName(host))), () => LookAtArmy(id)));
            }
        }
    }
}
