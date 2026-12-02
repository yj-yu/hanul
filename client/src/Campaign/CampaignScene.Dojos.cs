using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DojoScreen? _dojos;

    private void CreateDojos(CanvasLayer layer)
    {
        _dojos = new DojoScreen();
        layer.AddChild(_dojos);
    }

    private void OpenDojos()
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
        _dojos.Open(_run);
        GameAudio.Play("bookOpen", -8f, 100);
    }
}
