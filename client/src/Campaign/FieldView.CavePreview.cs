using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int StandardSiteCardWidth = 300;
    private const int CaveCardWidth = 480;
    private HBoxContainer? _cardActions;
    private TownSpatialView? _cavePreview;
    private (int Site, int Room, bool Emptied, int Hero) _cavePreviewScene = (-1, -1, false, -1);

    private void UpdateCavePreview(Character hero, Site site, string kind, int room, bool emptied)
    {
        if (_card is null || _cardSite is not { Cave: true } || _run is null
            || !UseSpatial)
        {
            HideCavePreview();
            return;
        }

        if (_cavePreview is null)
        {
            _cavePreview = new TownSpatialView
            {
                PreviewSize = new Vector2I(226, 152),
                Position = new Vector2(247f, 8f),
                Visible = false,
            };
            _card.AddChild(_cavePreview);
        }
        if (!_cavePreview.Visible)
        {
            RefitSiteCard(cave: true);
            _cavePreview.SetActive(true);
        }
        var scene = (site.Id, room, emptied, hero.Id);
        if (_cavePreviewScene != scene)
        {
            _cavePreviewScene = scene;
            _cavePreview.PresentCavePreview(site.Id, kind, room, emptied, _run.World.Seed);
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
        RefitSiteCard(cave: false);
    }

    private void RefitSiteCard(bool cave)
    {
        int width = cave ? CaveCardWidth : _cardSurvey is { Visible: true } ? 400 : StandardSiteCardWidth;
        int textWidth = cave ? 222 : width - 24;
        _card!.Size = new Vector2(width, cave ? 196 : 166);
        _card.Position = new Vector2((Width - width) * 0.5f, _card.Position.Y);
        _cardTitle!.Size = new Vector2(textWidth, 16f);
        _cardSub!.Size = new Vector2(textWidth, 12f);
        _cardBody!.Size = new Vector2(textWidth, cave ? 49f : 40f);
        _cardState!.Position = new Vector2(12f, cave ? 92f : 82f);
        _cardState.Size = new Vector2(textWidth, cave ? 47f : 36f);
        _cardWhy!.Position = new Vector2(12f, cave ? 141f : 118f);
        _cardWhy.Size = new Vector2(textWidth, 12f);
        _cardActions!.Position = new Vector2(12f, cave ? 162f : 130f);
        _cardActions.Size = new Vector2(width - 24f, 31f);
    }
}
