using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>The scene's side of the interaction menu: building it, opening it on the hero, a person or a place, and dispatching the commands it hands back.</summary>
public partial class CampaignScene
{
    private ActionMenu? _actionMenu;

    private void BuildActionMenu(CanvasLayer layer)
    {
        _actionMenu = new ActionMenu();
        layer.AddChild(_actionMenu);
        if (_fieldView is { } field)
            field.PersonMet += person =>
            {
                OpenActionMenu(person);
                _actionMenu.SpeakOnRoad(field, person);
            };
        _actionMenu.VisibilityChanged += () =>
        {
            bool open = _actionMenu.Visible;
            _loreToast?.SetCovered(open);
            var pointer = open ? Control.MouseBehaviorRecursiveEnum.Disabled : Control.MouseBehaviorRecursiveEnum.Inherited;
            if (_hudView is { } hud)
            {
                hud.MouseBehaviorRecursive = pointer;
            }
            if (_timeBar is { } time)
            {
                time.MouseBehaviorRecursive = pointer;
            }

            // The walking town stands still under the menu, so the arrow keys pick cards instead of walking.
            if (_townView is not null)
            {
                _townView.ProcessMode = open ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
            }
        };
        _actionMenu.HotkeyChosen += ChooseMapCommand;
        _actionMenu.RetirementRequested += OpenRetirementReview;
    }

    /// <summary>Opens the interaction menu on the actor alone, a person, or a town place; with words, answers them at once.</summary>
    private void OpenActionMenu(int person = -1, string? venue = null, string? ask = null, string? offeredVerb = null)
    {
        if (_run is null || _actionMenu is null || _run.Actor is null)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        _town?.Close();
        _actionMenu.Open(_run, person, venue, ask, offeredVerb == null && person >= 0 ? _townView : null);
        if (offeredVerb is not null)
        {
            _actionMenu.ShowOfferedVerb(offeredVerb);
        }
    }
}

/// <summary>Screenshot tooling for the interaction menu: --act, --act=words, --act-person, --act-person=words, --act-venue=market.</summary>
public partial class CampaignScene
{
    private bool _actFlag;
    private bool _actPerson;
    private string? _actVenue;
    private string? _actAsk;

    private void ParseActFlag(string arg)
    {
        _actFlag = true;
        int eq = arg.IndexOf('=', System.StringComparison.Ordinal);
        string name = eq < 0 ? arg : arg[..eq];
        string? value = eq < 0 ? null : arg[(eq + 1)..];
        switch (name)
        {
            case "--act-person":
                _actPerson = true;
                _actAsk = value;
                break;
            case "--act-venue":
                _actVenue = value;
                break;
            default:
                _actAsk = value;
                break;
        }
    }

    private void OpenActionMenuForScreenshot()
    {
        if (!_actFlag || _run?.Actor is not { } actor)
        {
            return;
        }

        _actFlag = false;
        int person = -1;
        if (_actPerson)
        {
            int where = _run.World.LocationOf(actor);
            foreach (Hanul.Sim.Campaign.People.Character other in _run.World.People)
            {
                if (other.Id != actor.Id && other.IsAlive && _run.World.LocationOf(other) == where && other.IsAdultAt(_run.World.Day, _run.World.DaysPerYear))
                {
                    person = other.Id;
                    break;
                }
            }
        }

        OpenActionMenu(person, _actVenue, _actAsk);
    }
}
