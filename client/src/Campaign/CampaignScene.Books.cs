using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The hero's books and riddles (서책, Shift+U) on the campaign map: opening the screen and its screenshot flag.</summary>
public partial class CampaignScene
{
    private BookScreen? _books;

    /// <summary>Opens the book screen on the tab given (--books=0..1) for a screenshot, or -1.</summary>
    private int _openBooks = -1;

    private void CreateBooks(CanvasLayer layer)
    {
        _books = new BookScreen();
        layer.AddChild(_books);
        _books.LoreWanted += lore =>
        {
            _books.Close();
            OpenCodex(lore);
        };
    }

    private void OpenBooks()
    {
        if (_books is null || _run is null || !_run.HeroMode)
        {
            return;
        }

        if (_books.Visible)
        {
            _books.Close();
            return;
        }

        _faith?.Close();
        _culture?.Close();
        _council?.Close();
        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _books.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenBooksForScreenshot()
    {
        if (_openBooks >= 0 && _books is not null && _run is not null)
        {
            // Borrow whatever the temple lends, so the shot shows a page.
            _run.BrowseBooks(Hanul.Sim.Content.ContentId.Parse("core:structure/temple"));
            _books.Open(_run);
            if (_openBooks > 0)
            {
                _books.HandleKey(new InputEventKey { Keycode = Key.Tab, Pressed = true });
            }

            _openBooks = -1;
        }
    }
}
