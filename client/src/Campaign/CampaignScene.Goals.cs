using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The goals screen (숙원, Shift+G) on the campaign map: opening it and its screenshot flag.</summary>
public partial class CampaignScene
{
    private GoalsScreen? _goals;

    /// <summary>Page to open the goals screen on for a screenshot (--goals=0..2), or -1.</summary>
    private int _openGoals = -1;

    private void CreateGoals(CanvasLayer layer)
    {
        _goals = new GoalsScreen();
        layer.AddChild(_goals);
        _goals.TravelGoalRequested += OpenGoalJourney;
    }

    private void OpenGoalJourney(AspirationTravelLead lead)
    {
        if (_run?.Hero is not { } hero || _goals is null)
        {
            return;
        }

        string reason = CampaignRun.GoalWord(lead.Goal);
        if (lead.Site >= 0)
        {
            reason = $"{reason} ({ExploreText.SiteName(World, World.Sites[lead.Site])})";
        }
        string caption = Loc.F("숙원 여정 ({0})", reason);
        if (World.LocationOf(hero) == lead.Region)
        {
            _goals.Close();
            EnterFields();
            _run.Note(caption);
        }
        else if (_peoplePanel?.OpenRoadDestination(_run, lead.Region, reason: caption) == true)
        {
            _goals.Close();
        }
    }

    private void OpenGoals()
    {
        if (_goals is null || _run is null)
        {
            return;
        }

        if (_goals.Visible)
        {
            _goals.Close();
            return;
        }

        _culture?.Close();
        _faith?.Close();
        _council?.Close();
        _court?.Close();
        _realm?.Close();
        _manorView?.Close();
        _city?.Close();
        _goals.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenGoalsForScreenshot()
    {
        if (_openGoals >= 0 && _goals is not null && _run is not null)
        {
            _goals.Open(_run);
            _goals.ShowPage(_openGoals);
            _openGoals = -1;
        }
    }
}
