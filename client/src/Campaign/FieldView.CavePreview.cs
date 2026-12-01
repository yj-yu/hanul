using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int StandardSiteCardWidth = 300;
    private const int CaveCardWidth = 480;
    private TownSpatialView? _cavePreview;
    private (int Site, int Room, bool Emptied, int Hero) _cavePreviewScene = (-1, -1, false, -1);

    private void UpdateCavePreview(Character hero, Site site, int room, bool emptied)
    {
        if (_card is null || _cardSite is not { Cave: true } || _run is null
            || GameOptions.LowGraphics || !TownSpatialView.ExplorationEnabled)
        {
            HideCavePreview();
            return;
        }

        if (_cavePreview is null)
        {
            _cavePreview = new TownSpatialView
            {
                PreviewSize = new Vector2I(173, 144),
                Position = new Vector2(300f, 8f),
                Visible = false,
            };
            _card.AddChild(_cavePreview);
        }
        if (!_cavePreview.Visible)
        {
            RefitSiteCard(CaveCardWidth);
            _cavePreview.SetActive(true);
        }
        var scene = (site.Id, room, emptied, hero.Id);
        if (_cavePreviewScene != scene)
        {
            _cavePreviewScene = scene;
            _cavePreview.PresentCavePreview(site.Id, room, emptied, _run.World.Seed);
            var (sheet, source) = FieldPersonArt(_run.World, hero.Culture, hero, 0f, moving: false);
            _cavePreview.StageCaveVisitor(sheet, source, room);
        }
        _cavePreview.LightCavePreview(_time);
    }

    private void HideCavePreview()
    {
        if (_cavePreview is not { Visible: true })
        {
            return;
        }
        _cavePreview.SetActive(false);
        RefitSiteCard(StandardSiteCardWidth);
    }

    private void RefitSiteCard(int width)
    {
        if (_card is { } card)
        {
            card.Size = new Vector2(width, card.Size.Y);
            card.Position = new Vector2((Width - width) * 0.5f, card.Position.Y);
        }
    }
}
