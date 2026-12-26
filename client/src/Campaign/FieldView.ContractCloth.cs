using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A contract can start and end between two ticks of the same day. Only
    // the actual band carries the employer's colours, even outside its land.
    internal ImageTexture CompanyBanner(Army army, bool royal = false)
    {
        if (royal || !army.Free) return ColumnBanner(army, royal);
        if (army.Outlaw)
        {
            int mark = Heraldry.Shared.ChargeOf(World, 100000 + army.Id, army.Culture);
            return Heraldry.Shared.Woven(mark, army.Culture, new Color("#3a1f1f"), 13, 15, new Color("#ef4931"));
        }
        if (army.Employer < 0 || army.Employer >= World.Factions.Count) return ColumnBanner(army, false);

        // Match the town standard. Even a tapered pennant has room for
        // a seven-pixel charge when the field runs all the way to the pole.
        var culture = World.Factions[army.Employer].Culture;
        var field = new Color(Content.GetCulture(culture).Palette.Base);
        return Heraldry.Shared.Banner(World, army.Employer, culture, field, 13, 15);
    }

    // Include the woven ink rim so the new colours stand off dark scenery.
    // The pole and the picking rectangle remain centred on the same hand.
    internal static Rect2 CompanyCloth(Army army) =>
        army.Free && (army.Outlaw || army.Employer >= 0) ? new Rect2(0, 0, 15, 17) : new Rect2(0, 0, 13, 15);
}
