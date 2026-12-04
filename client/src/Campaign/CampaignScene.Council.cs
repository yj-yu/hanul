using System.Linq;
using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The court's state screen (조정과 국법, 신분, Shift+C) on the campaign map: opening it, its screenshot flag and the way back to the affairs.</summary>
public partial class CampaignScene
{
    private CouncilScreen? _council;

    /// <summary>Page to open the council screen on for a screenshot (--council=0..2), or -1.</summary>
    private int _openCouncil = -1;

    private void CreateCouncil(CanvasLayer layer)
    {
        _council = new CouncilScreen();
        layer.AddChild(_council);
        _council.AffairsWanted += () =>
        {
            _council.Close();
            if (_realm is not null && _run is { ViewFaction: >= 0 } run)
            {
                _realm.Open(run, affairs: World.PendingAffairs.Any(a => a.Faction == run.ViewFaction));
            }
        };
    }

    private void OpenCouncil()
    {
        if (_council is null || _run is not { ViewFaction: >= 0 } run)
        {
            return;
        }

        if (_council.Visible)
        {
            _council.Close();
            return;
        }

        _faith?.Close();
        _culture?.Close();
        _court?.Close();
        _realm?.Close();
        _manorView?.Close();
        _city?.Close();
        _council.Open(run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenCouncilForScreenshot()
    {
        if (_openCouncil >= 0 && _council is not null && _run is { ViewFaction: >= 0 } run)
        {
            _council.Open(run);
            _council.ShowPage(_openCouncil);
            _openCouncil = -1;
        }
    }
}
