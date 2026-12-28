using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The map's chronicle: the full, folded chronicle opened from the short log or with Z.</summary>
public partial class CampaignScene
{
    private bool _openChronicle;
    private int _pingOnStart = -1;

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
    private void HookChronicle(CanvasLayer layer)
    {
        if (_hudView is null)
        {
            return;
        }

        _hudView.ChronicleClicked += ToggleChronicle;
        if (_hudView.ChronicleBook is { } book)
        {
            layer.AddChild(book);
            book.Build(MapFrame.GetCenter().X,
                region => region >= 0 && region < _regionPixels.Length ? _run?.RegionName(region) : null,
                person => _run?.World.CharacterById(person)?.Shown());
            book.FruitNames = () =>
            {
                if (_run is { HeroMode: true } run && run.World.FruitFor(run.HeroId) is { Stage: FruitStage.Delivered } fruit
                    && run.World.CharacterById(fruit.Guest) is { } sender && run.World.CharacterById(fruit.Carer) is { } carer)
                    return (sender, carer);
                return null;
            };
            book.MapRequested += region =>
            {
                book.Close();
                OpenRoadMap(region);
            };
            book.PersonRequested += (person, returnToRecord) =>
            {
                if (_run is { } run && _peoplePanel?.OpenRelations(run, person, returnToRecord) == true)
                {
                    book.Close();
                }
            };
        }
        if (_openChronicle)
        {
            _openChronicle = false;
            ToggleChronicle();
        }
    }

    /// <summary>Centres the map on a region and rings it for a moment, so the eye finds it.</summary>
    private void LookAtRegion(int region)
    {
        if (region < 0 || region >= _regionPixels.Length)
        {
            return;
        }

        _followedArmy = -1;
        _camera = _regionPixels[region];
        if (_zoom < 1.5f)
        {
            _zoom = 1.5f;
        }

        ClampCamera();
        _pingRegion = region;
        _pingStart = Time.GetTicksMsec();
    }

    private const float PingSeconds = 1.6f;
    private int _pingRegion = -1;
    private ulong _pingStart;

    /// <summary>Two rings that spread from the region looked at and fade.</summary>
    private void DrawPing(CanvasItem canvas)
    {
        if (_pingRegion < 0)
        {
            return;
        }

        float t = (Time.GetTicksMsec() - _pingStart) / 1000f / PingSeconds;
        if (t >= 1f)
        {
            _pingRegion = -1;
            return;
        }

        Vector2 at = Screen(_regionPixels[_pingRegion]);
        for (int i = 0; i < 2; i++)
        {
            float k = (t * 2f + i * 0.5f) % 1f;
            canvas.DrawArc(at, 6 + k * 22, 0, Mathf.Tau, 28, new Color(UiPalette.GoldHi, (1f - k) * (1f - t) * 0.9f), 2f);
        }
    }

    /// <summary>Keys the open chronicle answers first (Ctrl+F to search); true when taken.</summary>
    private bool ChronicleKey(InputEventKey key) => _hudView?.ChronicleBook?.HandleKey(key) ?? false;
}
