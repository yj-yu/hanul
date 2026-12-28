using System.Runtime.CompilerServices;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal static partial class AtlasTown
{
    internal enum RoofForm : byte { Tile, Gable, Tent, Flat, Dome, Thatch, Sail, Shell }
    internal enum GateForm : byte { Court, Pass, Highway, Mountain, Landing, Harbour }

    internal readonly record struct Paint(Color Roof, Color Wall, Color Trim, Color Accent,
        Color Light, Color Ink, Color Shade, Color Crest);

    // Colour identity is shared by every town in the culture, including the
    // flat map. Keep the region, owner, roads and time out of the model key.
    internal sealed class Pigments(TownStyleDef? source)
    {
        internal readonly Paint Day = Mix(source, false);
        internal readonly Paint Night = Mix(source, true);
    }

    private static readonly ConditionalWeakTable<TownStyleDef, Pigments> Colours = new();
    private static readonly Pigments DefaultColours = new(null);

    internal readonly record struct Style(RoofForm Roof, GateForm Gate, WallShape Shape, Pigments Colours)
    {
        // Below one pixel per unit there is no room for small steps or a
        // second timber lintel. The pass towers and the sail are still clear.
        internal Style ForScale(bool compact) =>
            compact && Gate is not (GateForm.Pass or GateForm.Harbour) ? this with { Gate = GateForm.Court } : this;
    }

    internal static Style ForRegion(CampaignWorld world, int region)
    {
        var place = world.RegionData(region);
        var local = world.Content.TownStyleOf(place.Culture);
        RoofForm roof = local?.Roof switch
        {
            "curved_tile" or "tile" => RoofForm.Tile,
            "felt" or "hide" => RoofForm.Tent,
            "dome" => RoofForm.Dome,
            "flat" or "terrace" => RoofForm.Flat,
            "reed" or "palm" or "thatch" or "leaf" => RoofForm.Thatch,
            "sail" => RoofForm.Sail,
            "shell" => RoofForm.Shell,
            _ => RoofForm.Gable,
        };
        // Use the settlement's own construction and geography. Never inspect
        // who owns it or what the player has discovered across the border.
        GateForm gate = place.Port ? GateForm.Harbour
            : place.SeasonalLinks.Count > 0 ? GateForm.Pass
            : place.Terrain == Terrain.Mountain ? GateForm.Mountain
            : place.Terrain is Terrain.River or Terrain.Coast ? GateForm.Landing
            : place.Neighbours.Any(static link => link.Road) ? GateForm.Highway : GateForm.Court;
        return new Style(roof, gate, local?.WallShape ?? WallShape.Irregular,
            local == null ? DefaultColours : Colours.GetValue(local, static s => new Pigments(s)));
    }

    internal static Paint Palette(Style style, bool night)
    {
        var colours = style.Colours ?? DefaultColours;
        return night ? colours.Night : colours.Day;
    }

    private static Paint Mix(TownStyleDef? style, bool night)
    {
        var paints = style?.Colors;
        Color roof = new(paints?.Roof ?? "#496885");
        Color wall = new(paints?.Wall ?? "#d8b888");
        Color trim = new(paints?.Trim ?? "#984533");
        Color accent = new(paints?.Accent ?? "#e0ac50");
        Color light = new(style?.Ambience?.Light ?? "#ffb860");
        Color ink = new("#121526");
        // Small roofs need a light-catching edge even on a moonlit ridge.
        // Keep snow-white felt apart from the warm limestone under it.
        roof = roof.Lerp(new Color("#7eb1d6"), night ? .22f : .08f);
        wall = wall.Lerp(night ? new Color("#534e72") : new Color("#a47a5b"), night ? .59f : .28f);
        trim = trim.Lerp(ink, night ? .24f : .11f);
        Color shade = wall.Lerp(night ? new Color("#23253d") : new Color("#39283b"), .69f);
        Color crest = roof.Lerp(night ? new Color("#d3e9ff") : new Color("#fff5ce"), .51f);
        light = light.Lerp(new Color("#fff4bd"), night ? .56f : .25f);
        return new Paint(roof, wall, trim, accent, light, ink, shade, crest);
    }
}
