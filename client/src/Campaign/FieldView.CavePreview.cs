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
    private CampaignWorld? _entranceTideWorld;
    private int _entranceTideTick = -1;
    private bool _entranceTideLow;
    private (int Site, int Room, bool Emptied, int Hero, bool EntranceFlooded) _cavePreviewScene =
        (-1, -1, false, -1, false);

    private void UpdateCavePreview(Character hero, Site site, string kind, int room, bool emptied, bool entranceFlooded)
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
                PreviewSize = new Vector2I(226, 144),
                Position = new Vector2(247f, 16f),
                Visible = false,
            };
            _card.AddChild(_cavePreview);
        }
        if (!_cavePreview.Visible)
        {
            RefitSiteCard(cave: true);
            _cavePreview.SetActive(true);
        }
        var scene = (site.Id, room, emptied, hero.Id, entranceFlooded);
        if (_cavePreviewScene != scene)
        {
            _cavePreviewScene = scene;
            _cavePreview.PresentCavePreview(site.Id, kind, room, emptied, _run.World.Seed, entranceFlooded);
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

    private string SiteTideText(CampaignWorld world, bool low)
    {
        if (_entranceTideWorld != world || _entranceTideLow != low || world.Tick >= _entranceTideTick)
        {
            _entranceTideWorld = world;
            _entranceTideLow = low;
            _entranceTideTick = world.NextTideChange(world.Tick, low);
        }

        int hour = CampaignWorld.TicksPerHour;
        int minutes = ((_entranceTideTick - world.Tick) * 60 + hour - 1) / hour;
        string duration = minutes >= 60 ? Loc.F("{0}시간 {1}분", minutes / 60, minutes % 60) : Loc.F("{0}분", minutes);
        if (low)
        {
            return world.IsLowTide(world.Tick) ? Loc.F("{0} 뒤 입구 닫힘", duration) : Loc.F("썰물까지 {0}", duration);
        }

        return world.IsHighTide(world.Tick) ? Loc.F("밀물은 {0} 뒤 물러난다", duration) : Loc.F("밀물까지 {0}", duration);
    }

    private void RefitSiteCard(bool cave)
    {
        bool detour = _cardDetour is { Visible: true };
        bool inscription = _inscriptionScroll is { Visible: true } && _cardSite != null
            && _run!.World.KindOf(_run.World.Sites[_cardSite.Id]).Id == CampaignWorld.AgeInscriptionKind;
        bool lore = !inscription && _inscriptionScroll is { Visible: true } && _cardSite != null;
        int width = cave ? CaveCardWidth : inscription || _cardSurvey is { Visible: true } || detour ? 400 : StandardSiteCardWidth;
        int textWidth = cave ? 222 : width - 24;
        int height = cave ? 196 : inscription ? 192 : 166;
        _card!.Size = new Vector2(width, height + (detour ? 28 : 0));
        if (detour)
        {
            _cardDetour!.Position = new Vector2(12f, height - 1);
            float captionX = 23f + _cardDetour.GetCombinedMinimumSize().X;
            _cardDetourTradeoff!.Position = new Vector2(captionX, height + 4);
            _cardDetourTradeoff.Size = new Vector2(width - captionX - 12f, 13f);
        }
        _card.Position = SiteBesideCard ? new Vector2(Width - width - 6f, Height - _card.Size.Y - 7f)
            : new Vector2((Width - width) * 0.5f, 26f);
        _cardTitle!.Size = new Vector2(textWidth, 16f);
        _cardSub!.Size = new Vector2(textWidth, 12f);
        _cardBody!.Size = new Vector2(textWidth, cave ? 49f : 40f);
        if (inscription || lore)
        {
            _inscriptionScroll!.Size = new Vector2(textWidth, lore ? 68f : 104f);
        }
        _cardState!.Position = new Vector2(12f, cave ? 92f : lore ? 110f : 82f);
        _cardState.Size = new Vector2(textWidth, cave ? 47f : lore ? 20f : 36f);
        _cardWhy!.Position = new Vector2(12f, cave ? 141f : inscription ? 146f : 118f);
        _cardWhy.Size = new Vector2(textWidth, 12f);
        _cardActions!.Position = new Vector2(12f, cave ? 162f : inscription ? 158f : 130f);
        _cardActions.Size = new Vector2(width - 24f, 31f);
    }
}
