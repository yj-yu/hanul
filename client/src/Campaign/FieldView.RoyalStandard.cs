using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private (CampaignWorld World, int Hero, int Count, bool Raised)? _bannerHistory;

    // A successor has to raise a banner in their own name. Recheck command
    // and rank immediately, even if the day's chronicle hasn't changed.
    internal bool HasRoyalStandard(Army? army)
    {
        if (army is not { IsAlive: true } || Hero is not
            { IsAlive: true, Post: CharacterPost.Ruler or CharacterPost.Chief } hero
            || army.General != hero.Id || hero.Army != army.Id) return false;

        var world = World;
        var log = world.SagaLog;
        int start = 0;
        if (_bannerHistory is { } prior && prior.World == world && prior.Hero == hero.Id && prior.Count <= log.Count)
        {
            if (prior.Raised || prior.Count == log.Count) return prior.Raised;
            start = prior.Count;
        }
        for (int i = log.Count - 1; i >= start; i--)
        {
            var entry = log[i];
            if (entry.Hero != hero.Id || world.SagaBeats[entry.Beat].Id.Value != "core:saga/h05_banner") continue;
            _bannerHistory = (world, hero.Id, log.Count, true);
            return true;
        }
        _bannerHistory = (world, hero.Id, log.Count, false);
        return false;
    }

    internal ImageTexture ColumnBanner(Army army, bool royal)
    {
        Color realm = new(Content.GetCulture(army.Culture).Palette.Accent1);
        return Heraldry.Shared.ArmyBanner(World, army, realm, royal ? 16 : 13, royal ? 17 : 15);
    }
}

public partial class FieldView
{
    private bool _columnRoyal;
    private bool HasRoyalStandard(Army? army) => _run?.HasRoyalStandard(army) == true;

    // Includes Heraldry's ink rim. The silk rises and grows outwards from
    // the same hand, within the 23 x 26 picking area centred on FlagOffset.
    private const int RoyalWidth = 18;
    private const int RoyalHeight = 19;
    private static ImageTexture? _royalPole;
    internal static ImageTexture RoyalStaff => _royalPole ??= RoyalPole();

    private void DrawRoyalStandard(TownSpatialView? view, List<(float Y, Action Draw)>? order,
        Texture2D cloth, Vector2 bearer, float side, Color light)
    {
        var pole = RoyalStaff;
        if (view != null)
        {
            view.AddSprite(cloth, new Rect2(0, 0, RoyalWidth, RoyalHeight), bearer,
                new Vector2(side * 16f, -25.5f), light, side < 0);
            view.AddSprite(pole, new Rect2(0, 0, 7, 31), bearer, new Vector2(side * 7f, -21.5f), light);
            return;
        }
        order!.Add((FieldDepth(bearer), () =>
        {
            Vector2 mast = (bearer - _camera + new Vector2(side * 7f, -37)).Round();
            Heraldry.DrawFlying(this, cloth, mast + new Vector2(side, 3), UiFx.Still ? 0 : _time, 1f, side < 0);
            DrawTexture(pole, mast + Vector2.Left * 3);
        }));
    }

    private static ImageTexture RoyalPole()
    {
        using var pole = Image.CreateEmpty(7, 31, false, Image.Format.Rgba8);
        var ink = new Color("#241d32");
        var gilt = new Color("#eda545");
        var glint = new Color("#fff2a6");
        pole.FillRect(new Rect2I(2, 5, 2, 26), ink);
        pole.FillRect(new Rect2I(3, 5, 1, 26), new Color("#ae7342"));
        // A forked gold finial, with a ruby between the two upturned horns.
        pole.FillRect(new Rect2I(0, 2, 7, 3), ink);
        pole.FillRect(new Rect2I(1, 4, 5, 2), ink);
        pole.FillRect(new Rect2I(1, 3, 5, 2), gilt);
        pole.FillRect(new Rect2I(2, 1, 3, 3), gilt);
        pole.FillRect(new Rect2I(3, 0, 1, 2), glint);
        pole.FillRect(new Rect2I(3, 2, 1, 2), new Color("#af2433"));
        pole.FillRect(new Rect2I(0, 1, 1, 2), glint);
        pole.FillRect(new Rect2I(6, 1, 1, 2), glint);
        pole.FillRect(new Rect2I(2, 6, 2, 1), glint);
        return ImageTexture.CreateFromImage(pole);
    }
}
