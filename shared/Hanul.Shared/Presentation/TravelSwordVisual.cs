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

    /// <summary>Pixel anchor for the authored Misttower male travel pair only. Rear view shows the opposite side.</summary>
    public static bool FitsPilotFrame(int frameSize, int width, int height) =>
        frameSize == 40 && width > 0 && width % frameSize == 0 &&
        height == frameSize && (width / frameSize is 9 or 4);

    public static int SheathX(bool rear, int step) => rear ? 14 - step / 2 : 25 + step / 2;

    /// <summary>Keep the scabbard shaft three pixels wide, but taper its last row to a single fitted tip.</summary>
    public static int SheathHalfWidth(int step) => step == 9 ? 0 : 1;

    /// <summary>In the pilot's hand band (y=26–27), the authored sleeve and hand sit in front of the scabbard.
    /// Only paint empty pixels there; outside the band the scabbard is drawn over the robe.</summary>
    public static bool CanPaintSheathPixel(int step, float sourceAlpha) =>
        step is not (2 or 3) || sourceAlpha <= 0f;
}
