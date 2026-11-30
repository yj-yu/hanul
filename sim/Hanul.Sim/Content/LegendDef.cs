namespace Hanul.Sim.Content;

/// <summary>What a spreading legend sings of, which decides who may commission it and what it pays.</summary>
public enum LegendTheme : byte
{
    /// <summary>A deed of arms: needs renown and pays renown.</summary>
    Valour,

    /// <summary>The house's origin: needs a house and pays its prestige.</summary>
    Lineage,

    /// <summary>A plain folk tale with the subject's name in it: cheap and quick, pays a little renown.</summary>
    Folk,

    /// <summary>A tale of wisdom or a just judgement: pays renown and calms the subject.</summary>
    Wisdom,
}

/// <summary>
/// 퍼지는 전설: a kind of legend a person may pay to have told about themselves. It starts where they stand and spreads
/// from town to town, contending with other legends for each, pays its subject while it lives in the land, and once it
/// has reached enough towns it is complete and kept in the chronicle.
/// </summary>
public sealed record LegendDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The legend as the land tells it; {subject}, {house} and {place} are filled in.</summary>
    public required LocalizedText Text { get; init; }

    public LegendTheme Theme { get; init; }

    /// <summary>Silver the patron pays to have it told.</summary>
    public int Cost { get; init; } = 100;

    /// <summary>Renown the subject needs before anyone believes it.</summary>
    public int MinFame { get; init; }

    /// <summary>Base strength in the contest for a town; the subject's renown and the patron's ability add to it.</summary>
    public int Strength { get; init; } = 20;

    /// <summary>Ability (lowercase) of the patron whose quarter adds to the strength.</summary>
    public string Ability { get; init; } = "charm";

    /// <summary>Days between one town and the next.</summary>
    public int SpreadDays { get; init; } = 10;

    /// <summary>Towns it must reach to be complete.</summary>
    public int Regions { get; init; } = 8;

    /// <summary>Each month the subject gains one renown for every this many towns it holds (0 for none).</summary>
    public int FameEvery { get; init; }

    /// <summary>Each month the subject's house gains one prestige for every this many towns it holds (0 for none).</summary>
    public int PrestigeEvery { get; init; }

    /// <summary>Renown the subject gains when it is complete.</summary>
    public int CompleteFame { get; init; }

    /// <summary>Prestige the subject's house gains when it is complete.</summary>
    public int CompletePrestige { get; init; }
}
