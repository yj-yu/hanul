namespace Hanul.Sim.Content;

/// <summary>
/// A craft or calling a person gets better at by doing it: smithing, medicine, trade, letters, the arts, thievery, dice,
/// faith, hunting, seafaring. Levels come from practice; checks of the town life add the level on top of the ability it leans on.
/// </summary>
public sealed record SkillDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    /// <summary>The ability the craft leans on: valour, wisdom, command, governance or charm.</summary>
    public required string Ability { get; init; }

    /// <summary>What the rules use the skill for, if anything: "gambling" (dice and cards) or "arms" (bouts and duels).</summary>
    public string? Role { get; init; }
}

/// <summary>What a person, a place or a moment must offer before something of the town life can be done.</summary>
public sealed record LifeRequire
{
    /// <summary>Renown at least.</summary>
    public int MinFame { get; init; }

    /// <summary>Notoriety at most; a wanted face is turned away from honest doors.</summary>
    public int MaxHeat { get; init; } = 100;

    /// <summary>Notoriety at least: the underworld only deals with those it already knows.</summary>
    public int MinHeat { get; init; }

    /// <summary>A skill and the level the person must have reached in it.</summary>
    public ContentId? Skill { get; init; }

    public int SkillLevel { get; init; }

    /// <summary>An ability (valour, wisdom, command, governance, charm) and the least the person must have of it.</summary>
    public string? Ability { get; init; }

    public int AbilityMin { get; init; }

    /// <summary>The most the person may have of <see cref="Ability"/>; 0 for no limit. Plain drills teach only those still short of mastery.</summary>
    public int AbilityMax { get; init; }

    /// <summary>The person must stand where a cache they heard of lies hidden.</summary>
    public bool Cache { get; init; }

    /// <summary>The person must bear one of these traits (lowercase names), when any are listed.</summary>
    public IReadOnlyList<string> Traits { get; init; } = Array.Empty<string>();

    /// <summary>The region must be at least this developed (1 a hamlet, 10 a great city).</summary>
    public int MinDevelopment { get; init; }

    /// <summary>The region must be at most this developed; 0 for no limit.</summary>
    public int MaxDevelopment { get; init; }

    /// <summary>The region must have one of these works standing (building ids), when any are listed.</summary>
    public IReadOnlyList<ContentId> Buildings { get; init; } = Array.Empty<ContentId>();

    /// <summary>The region's ground must be one of these (plains, hills, forest, ...), when any are listed.</summary>
    public IReadOnlyList<string> Terrains { get; init; } = Array.Empty<string>();

    /// <summary>The region's culture must be one of these, when any are listed.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>The region must have a harbour.</summary>
    public bool Port { get; init; }

    /// <summary>"held": the region must be held by a court; "wild": by nobody; null: either.</summary>
    public string? Land { get; init; }

    /// <summary>The person must be married.</summary>
    public bool Married { get; init; }

    /// <summary>The person must have at least this much silver.</summary>
    public int MinSilver { get; init; }

    /// <summary>The season (by the calendar's season id) must be one of these, when any are listed.</summary>
    public IReadOnlyList<string> Seasons { get; init; } = Array.Empty<string>();

    /// <summary>The region must lie on one of these continents, when any are listed.</summary>
    public IReadOnlyList<ContentId> Continents { get; init; } = Array.Empty<ContentId>();

    /// <summary>"road": the person came in by a road; "wild": by the open country (or the sea); null: either. Only arrivals know the way they came.</summary>
    public string? Ground { get; init; }

    /// <summary>The hour of the day must lie in this range (0..23, wrapping past midnight when From is above To); null for any hour.</summary>
    public int? HourFrom { get; init; }

    public int? HourTo { get; init; }

    /// <summary>A calling the person must follow, at <see cref="CallingRank"/> or above.</summary>
    public ContentId? Calling { get; init; }

    /// <summary>The least rank (counted from 0) of the calling.</summary>
    public int CallingRank { get; init; }

    /// <summary>The person's good name in the town where they stand (-100..100) must be at least this, when set.</summary>
    public int? MinRepute { get; init; }

    /// <summary>The person's good name in the town where they stand must be at most this, when set.</summary>
    public int? MaxRepute { get; init; }

    /// <summary>The region where the person stands must be suffering this hard time.</summary>
    public ContentId? Hardship { get; init; }

    /// <summary>The person must keep a venture of this kind (anywhere).</summary>
    public ContentId? Venture { get; init; }
}

/// <summary>A roll against an ability and a skill: the chance is 50% when they meet the difficulty, ±3% for each point either way, and never surer than 95% or hopeless below 5%.</summary>
public sealed record LifeCheck
{
    public string? Ability { get; init; }

    public ContentId? Skill { get; init; }

    public int Difficulty { get; init; } = 40;
}

/// <summary>What one effect of the town life touches.</summary>
public enum LifeEffectKind : byte
{
    /// <summary>The person's purse.</summary>
    Silver,

    /// <summary>Renown.</summary>
    Fame,

    /// <summary>Stress (a negative amount eases it).</summary>
    Stress,

    /// <summary>One ability, named by <see cref="LifeEffect.Ability"/>.</summary>
    Ability,

    /// <summary>Practice in a skill, named by <see cref="LifeEffect.Skill"/>.</summary>
    Skill,

    /// <summary>Notoriety: the watch's memory of the person.</summary>
    Heat,

    /// <summary>How the person and the other one of the scene feel about each other, both ways.</summary>
    Relation,

    /// <summary>Prestige of the person's house.</summary>
    Prestige,

    /// <summary>An item of the named kind (<see cref="LifeEffect.Item"/>) comes into the person's hands.</summary>
    Item,

    /// <summary>Hours the person is kept busy.</summary>
    Busy,

    /// <summary>Days in the lockup of the region's holder.</summary>
    Jail,

    /// <summary>Opens the named encounter (<see cref="LifeEffect.Encounter"/>) at once.</summary>
    Encounter,

    /// <summary>Overhears something true about the world.</summary>
    Rumor,

    /// <summary>Silver paid into the treasury of the region's holder (the amount is taken from the person when positive).</summary>
    Bribe,

    /// <summary>The other one of the scene joins the person's company for nothing, if a drifter and there is room.</summary>
    Companion,

    /// <summary>The other one of the scene: their purse.</summary>
    OtherSilver,

    /// <summary>The other one of the scene: their stress.</summary>
    OtherStress,

    /// <summary>The other one of the scene: their renown.</summary>
    OtherFame,

    /// <summary>How the person and the ruler of the region feel about each other.</summary>
    RelationRuler,

    /// <summary>Learns where a cache lies hidden, in a region near where they stand.</summary>
    Cache,

    /// <summary>Order in the region (the holder's grip on it).</summary>
    Order,

    /// <summary>Heals every affliction.</summary>
    Cure,

    /// <summary>Hears where a site no one has told the person of lies, within a few days' ride (as many as the amount, at least one).</summary>
    Reveal,

    /// <summary>Learns the lie of the land: the regions within the amount of links (at least one) become known on the person's map.</summary>
    Chart,
    /// <summary>Sells the person's spare plain and fine wares (not worn, not heirlooms) at Amount percent of their value, two more per level of the trade skill.</summary>
    SellWares,

    /// <summary>The person's good name in the town where they stand (a negative amount sullies it).</summary>
    Repute,

    /// <summary>Hears a tale of the codex (<see cref="LifeEffect.Lore"/>), which the hero then knows.</summary>
    Lore,

    /// <summary>Hands for the venture in question (the business the scene is about, else the person's own in the town where they stand); never past its cap or below none.</summary>
    VentureMembers,

    /// <summary>Raises or lowers the level of the venture in question, within 1 and its kind's top level.</summary>
    VentureLevel,

    /// <summary>Renown of the venture in question: the amount times its level is added to the owner's fame.</summary>
    VentureFame,

    /// <summary>Relief: every hard time of the region where the person stands ends the amount of days sooner (at least one).</summary>
    Relief,
}

/// <summary>One effect, with a whole amount or a range <see cref="Amount"/>..<see cref="Max"/> rolled when it applies.</summary>
public sealed record LifeEffect
{
    public required LifeEffectKind Kind { get; init; }

    public int Amount { get; init; }

    /// <summary>Upper end of the amount when it is a range; null for a fixed amount.</summary>
    public int? Max { get; init; }

    public string? Ability { get; init; }

    public ContentId? Skill { get; init; }

    public ContentId? Item { get; init; }

    public ContentId? Encounter { get; init; }

    /// <summary>The codex entry a <see cref="LifeEffectKind.Lore"/> effect tells.</summary>
    public ContentId? Lore { get; init; }

    /// <summary>When set, a relief effect shortens only this hardship.</summary>
    public ContentId? Hardship { get; init; }
}

/// <summary>
/// Something a person can do in the place they stand: drink at the tavern, haul sacks at the market, hammer at the
/// smithy, copy sutras, pick a pocket, dive for pearls. Data only; the campaign checks the place and the person,
/// takes the hours and the silver, rolls the check and applies what came of it.
/// </summary>
public sealed record ActivityDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    /// <summary>Where in a town it is done (tavern, market, smithy, temple, school, yard, den, alley, office, harbour, wilds, bathhouse); encounters of the same venue may follow it.</summary>
    public required string Venue { get; init; }

    /// <summary>Hours it keeps the person busy.</summary>
    public int Hours { get; init; } = 4;

    /// <summary>Silver paid up front.</summary>
    public int Cost { get; init; }

    public LifeRequire Requires { get; init; } = new();

    /// <summary>The roll, or null for something that always comes off.</summary>
    public LifeCheck? Check { get; init; }

    public IReadOnlyList<LifeEffect> Success { get; init; } = Array.Empty<LifeEffect>();

    public IReadOnlyList<LifeEffect> Failure { get; init; } = Array.Empty<LifeEffect>();

    public LocalizedText? SuccessText { get; init; }

    public LocalizedText? FailureText { get; init; }

    /// <summary>Practice the skill of the check gains whatever happens.</summary>
    public int Practice { get; init; } = 1;

    /// <summary>Possible uncapped changes in this skill over the outcomes the activity can roll.</summary>
    public (int Min, int Max) PracticeGain(ContentId skill)
    {
        int onCompletion = Check?.Skill == skill ? Practice : 0;
        var success = FromEffects(Success);
        if (Check is null)
        {
            return success;
        }

        var failure = FromEffects(Failure);
        return (Math.Min(success.Min, failure.Min), Math.Max(success.Max, failure.Max));

        (int Min, int Max) FromEffects(IReadOnlyList<LifeEffect> effects)
        {
            int min = onCompletion;
            int max = onCompletion;
            foreach (LifeEffect effect in effects)
            {
                if (effect.Kind == LifeEffectKind.Skill && effect.Skill == skill)
                {
                    min += effect.Amount;
                    max += Math.Max(effect.Amount, effect.Max ?? effect.Amount);
                }
            }

            return (min, max);
        }
    }

    /// <summary>Odds in a hundred that an encounter of the venue follows.</summary>
    public int EncounterOdds { get; init; }

    /// <summary>Only offered where a pending hero story asks for this work.</summary>
    public bool Story { get; init; }

    /// <summary>A crime: the region's holder's watch remembers it, and it cannot be done in a land the person serves.</summary>
    public bool Crime { get; init; }
}

/// <summary>One answer in a scene of an encounter.</summary>
public sealed record EncounterOption
{
    public required LocalizedText Names { get; init; }

    /// <summary>The answer is open only when these are met; it is shown greyed otherwise.</summary>
    public LifeRequire? Requires { get; init; }

    /// <summary>The water level at which the answer may be chosen in the encounter's region.</summary>
    public string? Tide { get; init; }

    /// <summary>Silver paid on choosing it.</summary>
    public int Cost { get; init; }

    public LifeCheck? Check { get; init; }

    public IReadOnlyList<LifeEffect> Effects { get; init; } = Array.Empty<LifeEffect>();

    /// <summary>What came of it (on success, when there is a check).</summary>
    public LocalizedText? Text { get; init; }

    /// <summary>Scene that follows, by id; the encounter ends when there is none.</summary>
    public string? Next { get; init; }

    public IReadOnlyList<LifeEffect> FailEffects { get; init; } = Array.Empty<LifeEffect>();

    public LocalizedText? FailText { get; init; }

    public string? FailNext { get; init; }
}

/// <summary>One page of an encounter: what is seen, and the answers.</summary>
public sealed record EncounterScene
{
    public required string Id { get; init; }

    /// <summary>With {hero}, {other}, {region} and {court} standing for the person, the other one, the place and its holder.</summary>
    public required LocalizedText Text { get; init; }

    public required IReadOnlyList<EncounterOption> Options { get; init; }
}

/// <summary>
/// A branching scene of the town life or the road: a drunk picking a fight, a widow selling a sword, a fox spirit at the
/// well. It opens after an activity at its venue or on arrival in a region, runs from scene to scene by the answers
/// and the rolls, and ends where an answer leads nowhere. Data only.
/// </summary>
public sealed record EncounterDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>Venues it can happen at ("road" for arriving in a region after a ride).</summary>
    public required IReadOnlyList<string> Venues { get; init; }

    public int Weight { get; init; } = 10;

    public LifeRequire Requires { get; init; } = new();

    /// <summary>The water level at which this encounter may be drawn: "low", "high", or any tide by default.</summary>
    public string? Tide { get; init; }

    /// <summary>"drifter": needs a grown drifter standing in the same place to play the other part; null for strangers of no name.</summary>
    public string? Other { get; init; }

    /// <summary>Opened only by another encounter or an activity naming it, never drawn on its own.</summary>
    public bool Chained { get; init; }

    public required IReadOnlyList<EncounterScene> Scenes { get; init; }
}

/// <summary>What is special about an interaction beyond its effects.</summary>
public enum InteractionSpecial : byte
{
    None,

    /// <summary>A friendly bout: valour against valour, both learn.</summary>
    Spar,

    /// <summary>A duel of honour: renown passes to the winner, the loser may be scarred.</summary>
    Duel,

    /// <summary>A duel to the death.</summary>
    DeathDuel,

    /// <summary>The other teaches the person the ability they are most ahead in.</summary>
    Teach,
    PersonalSupport,
    DeclinePersonalSupport,
    AcceptFavorProvisions,
}

/// <summary>
/// Something a person can do with another person standing in the same place: share a cup, flatter, give a gift, insult,
/// spar, duel, ask a favour, swear brotherhood. Data only; the campaign checks the two people, rolls the
/// interaction's opposed check and applies its effects (the relation ones both ways).
/// </summary>
public sealed record InteractionDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    /// <summary>Silver it costs (a drink, a gift).</summary>
    public int Cost { get; init; }

    /// <summary>Days before the same person can be asked the same again.</summary>
    public int CooldownDays { get; init; } = 3;

    public LifeRequire Requires { get; init; } = new();

    /// <summary>How the other must feel about the person, at least and at most.</summary>
    public int MinRelation { get; init; } = -100;

    public int MaxRelation { get; init; } = 100;

    /// <summary>Posts the other may hold (drifter, courtier, general, governor, ruler, captain, chief, companion, prisoner); any when empty.</summary>
    public IReadOnlyList<string> Posts { get; init; } = Array.Empty<string>();

    /// <summary>The person's ability rolled against the other's (<see cref="Against"/>); no roll when null.</summary>
    public string? Ability { get; init; }

    /// <summary>The other's ability set against the person's; their relation helps when it is warm.</summary>
    public string? Against { get; init; }

    public ContentId? Skill { get; init; }

    /// <summary>Added to the chance (in hundredths) before clamping.</summary>
    public int Bonus { get; init; }

    public InteractionSpecial Special { get; init; }

    public IReadOnlyList<LifeEffect> Success { get; init; } = Array.Empty<LifeEffect>();

    public IReadOnlyList<LifeEffect> Failure { get; init; } = Array.Empty<LifeEffect>();

    public LocalizedText? SuccessText { get; init; }

    public LocalizedText? FailureText { get; init; }

    /// <summary>A crime when done in a land with a watch.</summary>
    public bool Crime { get; init; }

    /// <summary>How each trait (lowercase name) of the other moves the chance, in hundredths.</summary>
    public IReadOnlyDictionary<string, int> Traits { get; init; } = new Dictionary<string, int>();
}

/// <summary>
/// Something a person can found in a region and keep: a trading house, an inn, a school of the sword, a shrine, an
/// estate of land. It costs silver once, pays the owner every day by the region's wealth, its level and its members,
/// and lends them renown. Data only.
/// </summary>
public sealed record VentureDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    public required int Cost { get; init; }

    public LifeRequire Requires { get; init; } = new();

    /// <summary>Silver a day at the first level.</summary>
    public int Income { get; init; } = 1;

    /// <summary>Extra silver a day for every three points of the region's development.</summary>
    public int PerDevelopment { get; init; }

    /// <summary>Extra silver a day for every ten members.</summary>
    public int PerTenMembers { get; init; }

    /// <summary>Highest level it can be raised to; each level after the first costs <see cref="Cost"/> times the level reached and doubles the base income.</summary>
    public int MaxLevel { get; init; } = 3;

    /// <summary>Members (disciples, the faithful, hands) it can gather per level; 0 for none.</summary>
    public int MembersPerLevel { get; init; }

    /// <summary>Renown it lends its owner every ten days, per level.</summary>
    public int Fame { get; init; }

    /// <summary>Practice the owner gains in this skill every ten days, and the skill whose level adds a tenth to the income per level.</summary>
    public ContentId? Skill { get; init; }

    /// <summary>The founding silver goes to the treasury of the region's holder (land is bought from someone).</summary>
    public bool PaysHolder { get; init; }

    /// <summary>Notoriety it adds to its owner every ten days (a gambling house, a fence).</summary>
    public int Heat { get; init; }
}

/// <summary>One step of a calling: its title, what it takes to reach it and what it pays.</summary>
public sealed record CallingRankDef
{
    /// <summary>The title of the rank.</summary>
    public required LocalizedText Names { get; init; }

    /// <summary>The level of the calling's skill the rank needs.</summary>
    public int SkillLevel { get; init; }

    /// <summary>The fame the rank needs.</summary>
    public int MinFame { get; init; }

    /// <summary>Silver paid to sit the test for the rank.</summary>
    public int Fee { get; init; }

    /// <summary>How hard the test for the rank is.</summary>
    public int Difficulty { get; init; } = 40;

    /// <summary>Silver the rank earns a day.</summary>
    public int Wage { get; init; }

    /// <summary>Fame granted on reaching the rank.</summary>
    public int Fame { get; init; }
}

/// <summary>A calling a person may follow (smith, physician, merchant…): ranks with titles and wages, climbed by tests of its skill.</summary>
public sealed record CallingDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Text { get; init; }

    /// <summary>The skill the calling lives by; its checks go better the higher the rank.</summary>
    public required ContentId Skill { get; init; }

    /// <summary>The ability its tests weigh with the skill.</summary>
    public required string Ability { get; init; }

    /// <summary>What it takes to take up the calling at all.</summary>
    public LifeRequire Requires { get; init; } = new();

    /// <summary>The ranks from the first, taken on joining, upward.</summary>
    public required IReadOnlyList<CallingRankDef> Ranks { get; init; }
}
