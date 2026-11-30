using System.Collections.Generic;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>The painted story scenes of client/assets/story: loading them once, and choosing the one a saga beat shows.</summary>
public static class StoryScenes
{
    private static readonly Dictionary<string, Texture2D?> Cache = new();

    /// <summary>The scene a court of each culture is pictured by when its beat names none.</summary>
    private static readonly Dictionary<string, string> CultureScenes = new()
    {
        ["cheonwon"] = "cheonwon_city", ["hanmoe"] = "hanmoe_peaks", ["amanagi"] = "amanagi_isles",
        ["karamsar"] = "karamsar_domes", ["eldmark"] = "eldmark_rainwood", ["jargai"] = "jargai_steppe",
        ["mahadipa"] = "mahadipa_temple", ["misttower"] = "misttower_peaks", ["seorihol"] = "seorihol_fjord",
        ["byeotnuri"] = "byeotnuri_savanna", ["hornwind"] = "hornwind_plain", ["black_sails"] = "black_sails_sea",
    };

    /// <summary>The painted scene by name, or null when it was never painted.</summary>
    public static Texture2D? Get(string name)
    {
        if (Cache.TryGetValue(name, out Texture2D? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        byte[] bytes = Godot.FileAccess.GetFileAsBytes($"res://assets/story/{name}.png");
        var image = new Image();
        if (bytes.Length > 0 && image.LoadPngFromBuffer(bytes) == Error.Ok)
        {
            texture = ImageTexture.CreateFromImage(image);
        }

        Cache[name] = texture;
        return texture;
    }

    /// <summary>The scene of a beat: its own, else its chain's, else its court's land, the road for a hero, the age of strife for the world.</summary>
    public static string Of(CampaignRun run, SagaEntry entry)
    {
        CampaignWorld world = run.World;
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        if (beat.Scene is { } own)
        {
            return own;
        }

        if (beat.Chain is { } chainId && world.Content.TryGetSagaChain(chainId, out SagaChainDef? chain) && chain!.Scene is { } chainScene)
        {
            return chainScene;
        }

        if (beat.Scope == SagaScope.Court && entry.Court >= 0 && entry.Court < world.Factions.Count
            && CultureScenes.TryGetValue(world.Factions[entry.Court].Culture.Name, out string? land))
        {
            return land;
        }

        return beat.Scope == SagaScope.Hero ? "road" : "strife";
    }
}
