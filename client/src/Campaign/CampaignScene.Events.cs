using Godot;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The event window and the treasury on the campaign map: building them, opening the window when an event waits and
/// holding the map still meanwhile, the Shift+B screen, the stratagems screen (Shift+R), and the screenshot flags (--fire-event=id, --treasury=0..1, --stratagems=0..1).
/// </summary>
public partial class CampaignScene
{
    private EventWindow? _eventWindow;
    private TreasuryScreen? _treasury;
    private StratagemScreen? _stratagems;
    private int _openStratagems = -1;
    private int _eventPaused;
    private int _openTreasury = -1;
    private string? _fireEvent;

    private void BuildEventWindow(CanvasLayer layer)
    {
        _treasury = new TreasuryScreen();
        layer.AddChild(_treasury);
        _stratagems = new StratagemScreen();
        layer.AddChild(_stratagems);
        _eventWindow = new EventWindow();
        layer.AddChild(_eventWindow);
        _eventWindow.Closed += () =>
        {
            if (_eventPaused > 0 && _run!.Speed == 0)
            {
                _run.Speed = _eventPaused;
            }

            _eventPaused = 0;
        };
    }

    private void WatchEventWindow()
    {
        _treasury?.Refresh();
        _stratagems?.Refresh();
        if (_eventWindow is null || _run is null || _encounterCard is { Visible: true })
        {
            return;
        }

        if (_quietEvents)
        {
            _eventWindow.Visible = false;
            return;
        }

        if (_eventWindow.Watch(_run) && _run.Speed > 0)
        {
            // An event waits for an answer: the map stands still until the window closes.
            _eventPaused = _run.Speed;
            _run.Speed = 0;
        }
    }

    private void OpenTreasury()
    {
        if (_treasury is null || _run is null)
        {
            return;
        }

        if (_treasury.Visible)
        {
            _treasury.Close();
            return;
        }

        _council?.Close();
        _court?.Close();
        _realm?.Close();
        _treasury.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenStratagems()
    {
        if (_stratagems is null || _run is null)
        {
            return;
        }

        if (_stratagems.Visible)
        {
            _stratagems.Close();
            return;
        }

        _council?.Close();
        _court?.Close();
        _realm?.Close();
        _treasury?.Close();
        _stratagems.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void EventsForScreenshot()
    {
        if (_run is null)
        {
            return;
        }

        if (_fireEvent is not null && _run.Patron is { } patron && (!_run.HeroMode || World.IsHero(patron.Id)))
        {
            ContentId id = ContentId.Parse(_fireEvent);
            _fireEvent = null;
            int other = -1;
            bool needsOther = World.Content.TryGetCourtEvent(id, out CourtEventDef? def) && def!.Other is not null;
            foreach (Character person in World.People)
            {
                if (needsOther && person.IsAlive && person.Id != patron.Id && ((patron.Faction >= 0 && person.Faction == patron.Faction) || person.Follows == patron.Id))
                {
                    other = person.Id;
                    break;
                }
            }

            World.FireEventForTools(id, patron, other);
        }

        if (_openTreasury >= 0 && _treasury is not null)
        {
            _treasury.Open(_run, _openTreasury);
            _openTreasury = -1;
        }

        if (_openStratagems >= 0 && _stratagems is not null)
        {
            _stratagems.Open(_run, _openStratagems);
            _openStratagems = -1;
        }
    }
}
