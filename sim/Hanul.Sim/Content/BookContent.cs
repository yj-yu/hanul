namespace Hanul.Sim.Content;

/// <summary>
/// A book or document of the world: a chronicle, hymnal, travel log, treatise or a dead man's letters. Each is written by
/// someone with a side to take; read at the town houses that lend it, bought where it is sold, or carried out of the
/// ruins and tombs of its kind. Reading teaches the lore it tells and may point at a hidden place.
/// </summary>
public sealed record BookDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>Who wrote it, in the world's words (and what they wanted believed).</summary>
    public required LocalizedText Author { get; init; }

    /// <summary>What kind of writing it is: chronicle, scripture, hymn, travel, treatise, letter, log, verse, tale, ledger, manual or riddle.</summary>
    public required string Genre { get; init; }

    /// <summary>The pages, read one at a time; paragraphs are split by a blank line.</summary>
    public required IReadOnlyList<LocalizedText> Pages { get; init; }

    /// <summary>Town structures that lend it to read for nothing but the hours.</summary>
    public IReadOnlyList<ContentId> ReadAt { get; init; } = Array.Empty<ContentId>();

    /// <summary>Named copies a reader can ask for before the rotating lending stock in that place.</summary>
    public IReadOnlyList<BookArchiveCopy> ArchiveCopies { get; init; } = Array.Empty<BookArchiveCopy>();

    /// <summary>A personal story that must be resolved before this book is offered.</summary>
    public ContentId? AfterHeroStory { get; init; }

    /// <summary>Town structures that sell it for its price.</summary>
    public IReadOnlyList<ContentId> SoldAt { get; init; } = Array.Empty<ContentId>();

    /// <summary>Categories of wild sites (ruin, tomb, shrine, cave ...) whose hearts may give it up.</summary>
    public IReadOnlyList<SiteCategory> FoundIn { get; init; } = Array.Empty<SiteCategory>();

    /// <summary>Kept in the towns of these cultures only; empty for every town.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Silver where it is sold.</summary>
    public int Price { get; init; } = 10;

    /// <summary>Lore entries the reader learns.</summary>
    public IReadOnlyList<ContentId> Teaches { get; init; } = Array.Empty<ContentId>();

    /// <summary>Kinds of wild site it points at: the nearest unfound one comes to light for the reader.</summary>
    public IReadOnlyList<ContentId> Reveals { get; init; } = Array.Empty<ContentId>();
}

/// <summary>A particular town structure that keeps a copy available to read.</summary>
public readonly record struct BookArchiveCopy(ContentId Region, ContentId Structure);

/// <summary>
/// Books that belong together (the volumes of a work, the scattered notes of one riddle). Gathering them all answers
/// the riddle and wakes something in the reader: a small, lasting gift to an ability and a skill come into flower.
/// </summary>
public sealed record BookSetDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The riddle or the question the set poses, shown while it is incomplete.</summary>
    public required LocalizedText Riddle { get; init; }

    /// <summary>What the reader understands once every book is read.</summary>
    public required LocalizedText Answer { get; init; }

    public required IReadOnlyList<ContentId> Books { get; init; }

    /// <summary>Ability gifts (valour, wisdom, command, governance, charm), each 1 or 2.</summary>
    public IReadOnlyDictionary<string, int> Abilities { get; init; } = new Dictionary<string, int>();

    /// <summary>The skill that comes into flower (개화).</summary>
    public ContentId? Skill { get; init; }

    /// <summary>Levels the skill rises at once, 1 to 3, never past the top.</summary>
    public int Levels { get; init; } = 1;

    /// <summary>Renown for the reader.</summary>
    public int Fame { get; init; }
}
