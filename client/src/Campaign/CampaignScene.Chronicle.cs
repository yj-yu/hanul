using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The map's chronicle: the full, folded chronicle opened from the short log or with Z.</summary>
public partial class CampaignScene
{
    private bool _openChronicle;

    private void ToggleChronicle()
    {
        if (_hudView?.ChronicleBook is not { } book)
        {
            return;
        }

        if (!book.Close())
        {
            book.Open(_run!.Chronicle, _run.DayOf);
        }
    }

    /// <summary>Wires the short log's click and opens the chronicle when asked on the command line.</summary>
    private void HookChronicle()
    {
        if (_hudView is null)
        {
            return;
        }

        _hudView.ChronicleClicked += ToggleChronicle;
        if (_openChronicle)
        {
            _openChronicle = false;
            ToggleChronicle();
        }
    }

    /// <summary>Keys the open chronicle answers first (Ctrl+F to search); true when taken.</summary>
    private bool ChronicleKey(InputEventKey key) => _hudView?.ChronicleBook?.HandleKey(key) ?? false;
}
