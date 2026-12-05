using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Content;

/// <summary>
/// A campaign to start, loaded from <c>content/&lt;pack&gt;/scenarios/</c>: which regions are in play, which cultures
/// take the field as factions and how many armies each begins with. Null lists mean "all": every region of the
/// content, or every culture that holds a capital among the regions.
/// </summary>
public sealed record Scenario
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Regions in play, or null for the whole map; links to regions outside the list are ignored.</summary>
    public IReadOnlyList<ContentId>? Regions { get; init; }

    /// <summary>
    /// Continents in play when <see cref="Regions"/> is null: only regions on these landmasses and oceans count.
    /// Null with no region list means every region of the content.
    /// </summary>
    public IReadOnlyList<ContentId>? Continents { get; init; }

    /// <summary>Cultures that take the field in faction order, or null for every culture with a capital in play.</summary>
    public IReadOnlyList<ContentId>? Factions { get; init; }

    /// <summary>Half-strength armies each faction starts with at its first frontier regions, besides the full army at its capital.</summary>
    public int FrontierArmies { get; init; } = 2;

    /// <summary>Share of each region's recruit cap standing ready when the war starts, in percent.</summary>
    public int Levy { get; init; }

    /// <summary>Calendar the seasons turn on, or null for the content's first calendar (no calendar at all means no seasons).</summary>
    public ContentId? Calendar { get; init; }

    /// <summary>Id of the calendar season the war opens in, or null for the first.</summary>
    public string? Season { get; init; }

    /// <summary>How the scenario opens: "everyone" at war with everyone, "neighbours" at war where borders touch, or "none".</summary>
    public string Wars { get; init; } = "everyone";

    /// <summary>When the campaign is won, or null for the default rules.</summary>
    public VictoryRules? Victory { get; init; }

    /// <summary>Lesser lords and free cities carved out of each culture's land as courts of their own, or null for none.</summary>
    public MinorLordRules? MinorLords { get; init; }

    /// <summary>A named heir and caretaker who open a historical year.</summary>
    public OpeningRegencyDef? OpeningRegency { get; init; }
}

public sealed record OpeningRegencyDef(ContentId Culture, int Year, RegencyRule Rule, OpeningCourtPerson Heir, OpeningCourtPerson Regent);

public sealed record OpeningCourtPerson(string Family, string Given, int Age, Sex Sex);

/// <summary>
/// How a scenario seats minor lords: each big enough culture gives up to <see cref="PerCulture"/> walled towns far
/// from its capital, each with a few neighbouring regions, to lords of their own who open the war at peace.
/// </summary>
public sealed record MinorLordRules
{
    /// <summary>Most minor lords one culture yields.</summary>
    public int PerCulture { get; init; } = 2;

    /// <summary>Land regions a culture needs per minor lord it yields (a culture of 12 regions at 5 yields two).</summary>
    public int RegionsPerLord { get; init; } = 5;

    /// <summary>Regions each minor lord holds, the seat included.</summary>
    public int Holds { get; init; } = 2;

    /// <summary>The court's name; <c>{0}</c> is the seat's name in the same language.</summary>
    public required LocalizedText Names { get; init; }
}
