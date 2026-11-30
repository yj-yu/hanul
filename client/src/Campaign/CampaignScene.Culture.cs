using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The culture screen (문화, Shift+T) on the campaign map: opening it and its screenshot flag.</summary>
public partial class CampaignScene
{
    private CultureScreen? _culture;

    /// <summary>Page to open the culture screen on for a screenshot (--ways=0..2), or -1.</summary>
    private int _openCulture = -1;

    private void CreateCulture(CanvasLayer layer)
    {
        _culture = new CultureScreen();
        layer.AddChild(_culture);
    }

    private void OpenCulture()
    {
        if (_culture is null || _run is null || _run.ViewFaction < 0)
        {
            return;
        }

        if (_culture.Visible)
        {
            _culture.Close();
            return;
        }

        _faith?.Close();
        _council?.Close();
        _court?.Close();
        _realm?.Close();
        _manorView?.Close();
        _city?.Close();
        _culture.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenCultureForScreenshot()
    {
        if (_openCulture >= 0 && _culture is not null && _run is not null)
        {
            _culture.Open(_run);
            _culture.ShowPage(_openCulture);
            _openCulture = -1;
        }
    }
}
