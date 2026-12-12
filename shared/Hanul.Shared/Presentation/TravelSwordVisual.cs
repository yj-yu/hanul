using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Presentation;

public enum StowedSwordStyle : byte
{
    None,
    Iron,
    Gilt,
    Jade,
}

/// <summary>Explicit visual mappings for the first travel equipment pilot. Unknown weapons never acquire an invented sword.</summary>
public static class TravelSwordVisual
{
    public static StowedSwordStyle Resolve(CampaignWorld world, Character person) =>
        world.EquippedIn(person, ItemSlot.Weapon) is { } weapon
            ? Of(world.ItemDefOf(weapon)) : StowedSwordStyle.None;

    public static StowedSwordStyle Of(ItemDef? def) =>
        def is null || def.Slot != ItemSlot.Weapon ? StowedSwordStyle.None : def.Id.Value switch
        {
            "core:item/iron_sword" or "core:item/sword_iron" => StowedSwordStyle.Iron,
            "core:item/sword_gilt" => StowedSwordStyle.Gilt,
            "core:item/sword_jade" => StowedSwordStyle.Jade,
            _ => StowedSwordStyle.None,
        };

    /// <summary>Only the authored Misttower travel pair and its derived idle poses have this geometry.</summary>
    public static bool FitsPilotFrame(int frameSize, int width, int height) =>
        frameSize == 40 && width > 0 && width % frameSize == 0 &&
        height == frameSize && (width / frameSize is 9 or 4);

    /// <summary>Independent hip anchors for the authored male and aligned female poses; rear shows the opposite side.</summary>
    public static int SheathX(bool rear, int step, bool female = false) => rear
        ? (female ? 22 : 14) - step / 2
        : (female ? 31 : 25) + step / 2;

    /// <summary>Keep the scabbard shaft three pixels wide, but taper its last row to a single fitted tip.</summary>
    public static int SheathHalfWidth(int step) => step == 9 ? 0 : 1;

    /// <summary>The male sleeve crosses the shaft at y=26–27; the female anchors avoid that sleeve band.
    /// In the male crossing, only paint empty pixels so the hand remains in front of the scabbard.</summary>
    public static bool CanPaintSheathPixel(int step, float sourceAlpha, bool female = false) =>
        female || step is not (2 or 3) || sourceAlpha <= 0f;
}
