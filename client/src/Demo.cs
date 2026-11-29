using Godot;

namespace Hanul.Client;

/// <summary>
/// The playtest demo: a build exported with the "demo" feature (or run with --demo) offers only the border war and
/// skirmishes, and a campaign ends with a thank-you card after <see cref="CampaignDays"/> days, long enough to
/// march, fight, run a court or a hero's first contracts, short enough that people come back with impressions.
/// </summary>
public static class Demo
{
    /// <summary>Campaign days a demo war lasts before the closing card.</summary>
    public const int CampaignDays = 60;

    private static bool? _active;

    public static bool Active => _active ??= OS.HasFeature("demo") || OS.GetCmdlineUserArgs().Contains("--demo");

    /// <summary>Boards a demo may start: only the border war.</summary>
    public static bool AllowsScenario(string scenarioId) => !Active || scenarioId == Hanul.Sim.Campaign.CampaignSetup.BorderWarScenario.ToString();
}
