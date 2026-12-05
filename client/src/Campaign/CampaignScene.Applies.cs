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
            "map.load" => Godot.FileAccess.FileExists(SaveSlots.PathOf(SaveSlots.Quick)),
            "map.halt" => mine && (army!.State == ArmyState.Marching || army.Raiding),
            "map.march_waypoint" => WaypointArmy() is not null,
            "map.raid" => mine && army!.Node >= 0 && (army.Raiding || World.Regions[army.Node].Owner != army.Faction),
            "map.merge" => !field && mine && StrongestCompanionOf(_selectedArmy) >= 0,
            "map.circle" => mine && World.WonderObstacleOf(army!, beasts: false) is null,
            "map.beasts" => !field && mine && World.WonderObstacleOf(army!, beasts: true) is null,
            "map.follow" => mine && !field,
            "map.next_army" => World.Armies.Count(a => a.IsAlive && run.Commands(a)) >= 2,
            "map.realm" or "map.council" or "map.city" => run.ViewFaction >= 0 && run.RulesCourt,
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

    /// <summary>Things that just became possible and are worth a nudge, as lines of the "다음 할 일" list.</summary>
    private void Openings(CampaignRun run)
    {
        string group = Loc.T("지금 할 수 있는 일");
        Character? hero = run.Hero;
        if (run.HeroMode && hero is not null && !World.ManorsOf(hero.Id).Any() && CanFoundManor(run))
        {
            _nextUp.Add(new NextUpItem(group, "crown", Loc.F("{0}에 장원을 세울 수 있다", run.RegionName(run.FoundingRegion(_hoverRegion))), () => HotkeyButtons.Press("map.found_manor")));
        }

        if (hero is { Post: CharacterPost.Captain } captain && World.ArmyById(captain.Army) is { Employer: < 0 })
        {
            int at = World.LocationOf(captain);
            int owner = at >= 0 ? World.Regions[at].Owner : -1;
            if (owner >= 0 && World.ContractObstacle(owner, captain) is null)
            {
                _nextUp.Add(new NextUpItem(group, "scroll", Loc.F("{0}의 의뢰를 맡을 수 있다", run.FactionName(owner)), () => HotkeyButtons.Press("hero.contract")));
            }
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
