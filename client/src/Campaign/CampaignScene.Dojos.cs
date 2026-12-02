using Godot;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DojoScreen? _dojos;

    private void CreateDojos(CanvasLayer layer)
    {
        _dojos = new DojoScreen();
        _dojos.RoadRequested += (region, ability) => _run is { } run && _peoplePanel?.OpenRoadDestination(run,
            region, reason: Loc.F("수련 · {0}", PeopleText.Ability(ability))) == true;
        layer.AddChild(_dojos);
    }

    private void OpenDojos() => OpenDojos(preferred: null);

    private void OpenDojos(Ability? preferred)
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
        _dojos.Open(_run, preferred);
        GameAudio.Play("bookOpen", -8f, 100);
    }
}
