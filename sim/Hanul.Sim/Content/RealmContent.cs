namespace Hanul.Sim.Content;

/// <summary>What a realm modifier changes. Region stats apply to one region (a building) or every held region (a doctrine, an edict); realm stats apply once to the court.</summary>
public enum RealmStat
{
    /// <summary>Percent added to a region's silver income.</summary>
    Income,

    /// <summary>Flat silver a day (per region for region scope, once for the realm).</summary>
    Silver,

    /// <summary>Points added to the order a region settles toward.</summary>
    Order,

    /// <summary>Development points a day.</summary>
    Growth,

    /// <summary>Learning points a day for the court's doctrine work.</summary>
    Learning,

    /// <summary>Percent added to the recruits a region raises a day.</summary>
    Recruits,

    /// <summary>Percent added to a region's granary (its food cap and harvest).</summary>
    Food,

    /// <summary>Wall levels added to a region's city.</summary>
    Walls,

    /// <summary>Edicts the court may keep in force at once (realm only).</summary>
    EdictSlots,

    /// <summary>Building slots added to a region.</summary>
    Slots,

    /// <summary>Morale a day restored to the court's armies resting in a held region.</summary>
    Rest,

    /// <summary>Percent cut from the cost of buildings (realm only).</summary>
    BuildCost,

    /// <summary>Authority (권위) points a day the court gathers (realm only).</summary>
    Authority,

    /// <summary>Percent added to what the council's ministers achieve in their duties (realm only).</summary>
    Council,

    /// <summary>Percent faster the court's law reforms go (realm only).</summary>
    Reform,

    /// <summary>Order added in held regions whose own culture differs from the court's.</summary>
    ForeignOrder,

    /// <summary>Regions the court may hold before its sprawl costs order (realm only).</summary>
    Sprawl,

    /// <summary>Percent added to what a region's town merchants carry on its roads (its town trade).</summary>
    Commerce,

    /// <summary>Percent added to how eagerly a region's merchant houses buy up grain in a lean year.</summary>
    Hoarding,

    /// <summary>Conversion progress a day in the region of another faith the court's priests are working on (realm only).</summary>
    Conversion,

    /// <summary>Piety the ruler gains every ten days (realm only).</summary>
    Piety,

    /// <summary>Percent taken off the unrest of held regions of another faith (realm only).</summary>
    Tolerance,

    /// <summary>Percent faster the court comes to accept the foreign cultures it rules (realm only).</summary>
    Acceptance,
}

/// <summary>One number a building, doctrine, edict or affair adds to a realm; <see cref="Terrain"/> limits it to regions of that ground.</summary>
public sealed record RealmModifier
{
    public required RealmStat Stat { get; init; }

    public required int Value { get; init; }

    public Terrain? Terrain { get; init; }

    /// <summary>Only in the realm's seat (capital).</summary>
    public bool Seat { get; init; }
}

/// <summary>
/// A work a court raises in one of its regions: a market, a granary, walls, an academy, a great work. Data only; the
/// campaign keeps the building list and the project queue of every region.
/// </summary>
public sealed record BuildingDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Silver paid when the work starts.</summary>
    public required int Cost { get; init; }

    /// <summary>Days of work before it stands.</summary>
    public required int Days { get; init; }

    /// <summary>Silver a day the building costs to keep.</summary>
    public int Upkeep { get; init; }

    /// <summary>Only a court of this culture may raise it; null for any court.</summary>
    public ContentId? Culture { get; init; }

    /// <summary>Doctrine the court must know first.</summary>
    public ContentId? Doctrine { get; init; }

    /// <summary>Building the region must already have (it is replaced: an upgrade).</summary>
    public ContentId? Upgrades { get; init; }

    /// <summary>Good the region must produce.</summary>
    public ContentId? Good { get; init; }

    /// <summary>Ground the region must have; empty for any.</summary>
    public IReadOnlyList<Terrain> Terrain { get; init; } = Array.Empty<Terrain>();

    /// <summary>Development level the region needs.</summary>
    public int Development { get; init; }

    /// <summary>Only in the court's seat.</summary>
    public bool Seat { get; init; }

    /// <summary>A great work: one per world, and the culture's work counts toward the 천추 victory.</summary>
    public bool Wonder { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();
}

/// <summary>Which branch of the doctrine tree a doctrine belongs to; the AI leans to a branch by its situation and the UI lays the tree out by it.</summary>
public enum DoctrineBranch
{
    Statecraft,
    Economy,
    War,
    Learning,
}

/// <summary>A step of a court's doctrine tree, bought with learning points; shared doctrines have no culture, a culture's own names it.</summary>
public sealed record DoctrineDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required DoctrineBranch Branch { get; init; }

    /// <summary>Row of the tree, from 1; deeper rows cost more and need the rows before.</summary>
    public required int Tier { get; init; }

    /// <summary>Learning points it takes.</summary>
    public required int Cost { get; init; }

    public ContentId? Culture { get; init; }

    public IReadOnlyList<ContentId> Requires { get; init; } = Array.Empty<ContentId>();

    /// <summary>The culture's crowning doctrine: knowing it opens the great work of the 천추 victory.</summary>
    public bool Apex { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();
}

/// <summary>A standing order a court keeps in force for a daily price: lower taxes, a levy, a festival, martial law.</summary>
public sealed record EdictDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Silver a day while in force.</summary>
    public int Upkeep { get; init; }

    public ContentId? Culture { get; init; }

    public ContentId? Doctrine { get; init; }

    /// <summary>Days before an edict revoked may be proclaimed again.</summary>
    public int Cooldown { get; init; } = 30;

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();
}

/// <summary>What a court tells one region to put first (fields, markets, levies, schools, walls): its effects hold in that region only.</summary>
public sealed record FocusDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Doctrine the court must hold before it can set this focus.</summary>
    public ContentId? Doctrine { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();
}

/// <summary>Whether an affair comes to a court as a whole or to one of its regions.</summary>
public enum AffairScope
{
    Realm,
    Region,
}

/// <summary>When an affair may come up; every condition given must hold.</summary>
public sealed record AffairTrigger
{
    /// <summary>Chances in a thousand a day, per court (realm scope) or per eligible region (region scope, at most one region a day).</summary>
    public required int Chance { get; init; }

    public int MinDay { get; init; }

    public int? OrderBelow { get; init; }

    public int? OrderAbove { get; init; }

    public int? DevelopmentAtLeast { get; init; }

    public bool? AtWar { get; init; }

    public int? SilverAtLeast { get; init; }

    public int? SilverBelow { get; init; }

    /// <summary>Calendar season ids it may come in; empty for any.</summary>
    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    public IReadOnlyList<Terrain> Terrain { get; init; } = Array.Empty<Terrain>();

    public ContentId? Culture { get; init; }

    /// <summary>The region (or for realm scope, some held region) has this building.</summary>
    public ContentId? Building { get; init; }

    /// <summary>The region produces this good.</summary>
    public ContentId? Good { get; init; }

    /// <summary>The region was taken from another court within this many days.</summary>
    public int? ConqueredWithin { get; init; }

    /// <summary>The region's own culture differs from the court's.</summary>
    public bool? Foreign { get; init; }

    /// <summary>Days before the same affair may come to the same court again.</summary>
    public int Cooldown { get; init; } = 120;

    /// <summary>The estate of the realm whose approval <see cref="BlocBelow"/> and <see cref="BlocAbove"/> read.</summary>
    public ContentId? Bloc { get; init; }

    public int? BlocBelow { get; init; }

    public int? BlocAbove { get; init; }
}

/// <summary>How much an answer or a law moves one estate's approval.</summary>
public sealed record BlocShift
{
    public required ContentId Bloc { get; init; }

    public required int Value { get; init; }
}

/// <summary>What one answer to an affair does; region numbers act on the affair's region, or on the seat for a realm affair.</summary>
public sealed record AffairEffect
{
    public int Silver { get; init; }

    public int Order { get; init; }

    /// <summary>Order added in every held region.</summary>
    public int RealmOrder { get; init; }

    public int Development { get; init; }

    public int Learning { get; init; }

    public int Recruits { get; init; }

    public int Food { get; init; }

    public int Prestige { get; init; }

    public int Weariness { get; init; }

    /// <summary>Authority (권위) the court gains or spends.</summary>
    public int Authority { get; init; }

    /// <summary>Piety (신앙심) the ruler gains or spends.</summary>
    public int Piety { get; init; }

    /// <summary>Approval each named estate of the realm gains or loses at once.</summary>
    public IReadOnlyList<BlocShift> Blocs { get; init; } = Array.Empty<BlocShift>();

    /// <summary>Rebels rise in the region at once.</summary>
    public bool Rebels { get; init; }

    /// <summary>A building raised in the region at no cost.</summary>
    public ContentId? Building { get; init; }

    /// <summary>A passing condition on the realm: these modifiers hold for <see cref="Days"/>.</summary>
    public IReadOnlyList<RealmModifier> Modifiers { get; init; } = Array.Empty<RealmModifier>();

    public int Days { get; init; }

    /// <summary>A chance in a hundred that the answer works; when it fails, <see cref="Otherwise"/> applies instead.</summary>
    public int Chance { get; init; } = 100;

    public AffairEffect? Otherwise { get; init; }
}

/// <summary>One answer a court may give to an affair.</summary>
public sealed record AffairOption
{
    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required AffairEffect Effect { get; init; }

    /// <summary>How much an AI court likes this answer before it weighs its treasury and its order.</summary>
    public int Ai { get; init; }
}

/// <summary>
/// A matter that comes before a court with answers to choose from (나랏일): a flood, a petition, a rich vein, a
/// scholar at the gates. Data only; the campaign raises it, waits for the answer and applies the effects.
/// </summary>
public sealed record AffairDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Description { get; init; }

    public required AffairScope Scope { get; init; }

    public required AffairTrigger Trigger { get; init; }

    /// <summary>Two to four answers; the first is what happens if the court gives none before the deadline.</summary>
    public required IReadOnlyList<AffairOption> Options { get; init; }
}

/// <summary>When a campaign is won; a scenario may change the thresholds.</summary>
public sealed record VictoryRules
{
    public static VictoryRules Default { get; } = new();

    /// <summary>Percent of the land regions in play a court must hold.</summary>
    public int ConquestPercent { get; init; } = 60;

    /// <summary>Total development a court's land must reach; 0 reckons it from the map (six levels per region of an even share, plus forty).</summary>
    public int Prosperity { get; init; }

    /// <summary>Average order the court's land must keep for the prosperity victory.</summary>
    public int ProsperityOrder { get; init; } = 55;

    /// <summary>Days the great work must stand in the court's hands.</summary>
    public int WonderDays { get; init; } = 48;

    /// <summary>Days before any victory can be declared.</summary>
    public int MinDay { get; init; } = 48;
}
