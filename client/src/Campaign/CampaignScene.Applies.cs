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
        return id switch
        {
            "map.halt" => mine && (army!.State == ArmyState.Marching || army.Raiding),
            "map.march_waypoint" => WaypointArmy() is not null,
            "map.raid" => mine && army!.Node >= 0 && (army.Raiding || World.Regions[army.Node].Owner != army.Faction),
            "map.merge" => mine && StrongestCompanionOf(_selectedArmy) >= 0,
            "map.circle" => mine && World.WonderObstacleOf(army!, beasts: false) is not WonderObstacle.NoWonder,
            "map.beasts" => mine && World.WonderObstacleOf(army!, beasts: true) is not WonderObstacle.NoWonder,
            "map.follow" => mine,
            "map.next_army" => World.Armies.Count(a => a.IsAlive && run.Commands(a)) >= 2,
            "map.realm" or "map.council" or "map.city" => run.ViewFaction >= 0 && run.RulesCourt,
            "map.manor" => !run.HeroMode || (hero is not null && World.ManorsOf(hero.Id).Any()),
            "map.found_manor" => !run.HeroMode || CanFoundManor(run),
            "hero.town" => hero is { IsAlive: true, TravelTo: < 0 } && at >= 0 && !World.IsSea(at),
            "hero.focus_view" => CanFocusExploration,
            "hero.recruit" => hero?.Post is CharacterPost.Drifter or CharacterPost.Captain && at >= 0,
            "hero.contract" => hero?.Post == CharacterPost.Captain,
            "hero.serve" => hero?.Post is CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief && at >= 0 && World.Regions[at].Owner >= 0,
            "hero.leave" => hero is { Faction: >= 0, Post: not (CharacterPost.Prisoner or CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief) },
            "hero.outlaw" => hero is not null && World.OutlawObstacle(hero) is null,
            "hero.oath_swear" => _oathPick >= 0 && hero is not null && World.OathOf(hero.Id) is null,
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
