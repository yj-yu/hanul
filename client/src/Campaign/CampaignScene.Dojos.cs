using Godot;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DojoScreen? _dojos;

    private void CreateDojos(CanvasLayer layer)
    {
        _dojos = new DojoScreen();
        _dojos.RoadRequested += (region, hall) => _run is { } run && _peoplePanel?.OpenRoadDestination(run,
            region, reason: Loc.F("{0} 수련 살펴보기", hall.Names.Local()), school: hall.Id) == true;
        layer.AddChild(_dojos);
    }

    private void OpenDojos() => OpenDojos(preferred: null);

    private void OpenDojos(Ability? preferred, ContentId? school = null)
    {
        if (_dojos is null || _run?.Hero is not { IsAlive: true })
        {
            return;
        }
        if (_dojos.Visible)
        {
            _dojos.Close();
            return;
        }
        _peoplePanel?.Close();
        _goals?.Close();
        _faith?.Close();
        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _explorePanel?.DismissArrival();
        _dojos.Open(_run, preferred, school);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private int PlannedSchoolHere(CampaignRun run, Character hero)
    {
        if (WalkingField || _townView is { Active: true, InnOpen: true } || run.AwaitingBattle is not null
            || run.DojoVisit is not { } visit || visit.Hero != hero.Id || run.StationaryTownOf(hero) != visit.Region
            || World.CourseOf(hero.Id) is not null)
        {
            return -1;
        }

        int dojo = World.DojoIndexOf(visit.School);
        return dojo >= 0 && World.DojosAt(visit.Region).Contains(dojo) ? dojo : -1;
    }
}
