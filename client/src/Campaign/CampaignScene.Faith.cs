using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The faith screen (신앙, Shift+F) on the campaign map: opening it and its screenshot flag.</summary>
public partial class CampaignScene
{
    private FaithScreen? _faith;

    /// <summary>Page to open the faith screen on for a screenshot (--faith=0..2), or -1.</summary>
    private int _openFaith = -1;

    private void CreateFaith(CanvasLayer layer)
    {
        _faith = new FaithScreen();
        layer.AddChild(_faith);
        _faith.LoreRequested += OpenCodex;
        _faith.PilgrimageRouteRequested += OpenPilgrimageRoute;
    }

    private bool OpenPilgrimageRoute(int site)
    {
        if (_run is not { } run || _peoplePanel?.OpenRoadDestination(run, site) != true)
        {
            return false;
        }

        _explorePanel?.DismissArrival();
        OpenRoadMap(site);
        return true;
    }

    private void OpenFaith()
    {
        if (_faith is null || _run is null || (_run.ViewFaction < 0 && _run.HeroId < 0))
        {
            return;
        }

        if (_faith.Visible)
        {
            _faith.Close();
            return;
        }

        _council?.Close();
        _culture?.Close();
        _court?.Close();
        _realm?.Close();
        _manorView?.Close();
        _city?.Close();
        _faith.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenFaithForScreenshot()
    {
        if (_openFaith >= 0 && _faith is not null && _run is not null)
        {
            _faith.Open(_run);
            _faith.ShowPage(_openFaith);
            _openFaith = -1;
        }
    }
}
