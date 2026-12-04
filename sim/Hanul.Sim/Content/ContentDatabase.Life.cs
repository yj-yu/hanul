namespace Hanul.Sim.Content;

/// <summary>The town-life content: skills, activities, encounters, interactions and ventures.</summary>
public sealed partial class ContentDatabase
{
    private static readonly string[] AbilityNames = { "valour", "wisdom", "command", "governance", "charm" };

    private static readonly string[] PostNames = { "drifter", "child", "courtier", "general", "governor", "ruler", "prisoner", "captain", "chief", "companion" };

    private static readonly string[] TraitNames = { "brave", "cautious", "loyal", "ambitious", "greedy", "scholarly", "charming", "cruel", "pious", "wanderer", "stubborn", "kind" };

    private readonly SortedDictionary<ContentId, SkillDef> _skills = new();
    private readonly SortedDictionary<ContentId, ActivityDef> _activities = new();
    private readonly SortedDictionary<ContentId, EncounterDef> _encounters = new();
    private readonly SortedDictionary<ContentId, InteractionDef> _interactions = new();
    private readonly SortedDictionary<ContentId, VentureDef> _ventures = new();
    private readonly SortedDictionary<ContentId, CallingDef> _callings = new();
    private readonly SortedDictionary<ContentId, HardshipDef> _hardships = new();

    /// <summary>Hard times that may fall on a region, in id order.</summary>
    public IEnumerable<HardshipDef> Hardships => _hardships.Values;

    public bool TryGetHardship(ContentId id, out HardshipDef? def) => _hardships.TryGetValue(id, out def);

    /// <summary>Callings a person may follow, in id order.</summary>
    public IEnumerable<CallingDef> Callings => _callings.Values;

    public bool TryGetCalling(ContentId id, out CallingDef? def) => _callings.TryGetValue(id, out def);

    /// <summary>Crafts and callings in id order.</summary>
    public IEnumerable<SkillDef> Skills => _skills.Values;

    /// <summary>Things to do in a town, in id order.</summary>
    public IEnumerable<ActivityDef> Activities => _activities.Values;

    /// <summary>Branching scenes of the town life and the road, in id order.</summary>
    public IEnumerable<EncounterDef> Encounters => _encounters.Values;

    /// <summary>Things to do with another person, in id order.</summary>
    public IEnumerable<InteractionDef> Interactions => _interactions.Values;

    /// <summary>Houses, schools, shrines and lands a person may found, in id order.</summary>
    public IEnumerable<VentureDef> Ventures => _ventures.Values;

    public bool TryGetActivity(ContentId id, out ActivityDef? def) => _activities.TryGetValue(id, out def);

    public bool TryGetEncounter(ContentId id, out EncounterDef? def) => _encounters.TryGetValue(id, out def);

    public bool TryGetInteraction(ContentId id, out InteractionDef? def) => _interactions.TryGetValue(id, out def);

    public bool TryGetVenture(ContentId id, out VentureDef? def) => _ventures.TryGetValue(id, out def);

    public bool TryGetSkill(ContentId id, out SkillDef? def) => _skills.TryGetValue(id, out def);

    private void LoadLife(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "skills":
                Add(_skills, Parse<SkillDef>(file), d => d.Id, "skill");
                break;
            case "activities":
                Add(_activities, Parse<ActivityDef>(file), d => d.Id, "activity");
                break;
            case "encounters":
                Add(_encounters, Parse<EncounterDef>(file), d => d.Id, "encounter");
                break;
            case "interactions":
                Add(_interactions, Parse<InteractionDef>(file), d => d.Id, "interaction");
                break;
            case "ventures":
                Add(_ventures, Parse<VentureDef>(file), d => d.Id, "venture");
                break;
            case "callings":
                Add(_callings, Parse<CallingDef>(file), d => d.Id, "calling");
                break;
            case "hardships":
                Add(_hardships, Parse<HardshipDef>(file), d => d.Id, "hardship");
                break;
            default:
                LoadExplore(file, folder, ns, fileName);
                if (!LoadManor(file, folder, ns, fileName) && !LoadTown(file, folder, ns, fileName))
                {
                    LoadCity(file, folder, ns, fileName);
                    LoadSouls(file, folder, ns, fileName);
                }
                LoadSaga(file, folder, ns, fileName);

                break;
        }

        void Add<T>(SortedDictionary<ContentId, T> into, T value, Func<T, ContentId> id, string category)
        {
            CheckId(file, id(value), ns, category, fileName);
            if (!into.TryAdd(id(value), value))
            {
                throw new ContentException(file.RelativePath, $"duplicate {category} id {id(value)}.");
            }
        }
    }

    private void ValidateLife()
    {
        foreach (HardshipDef hardship in _hardships.Values)
        {
            if (hardship.MinDays < 1 || hardship.MaxDays < hardship.MinDays)
            {
                throw new ContentException(hardship.Id.Value, "days must be at least 1 and min no more than max.");
            }

            if (hardship.Delivery is { } profile && (profile.SupplySilver is < 0 or > 200 || profile.RewardSilver is < 0 or > 100
                || profile.Food is < 0 or > 100 || profile.Order is < 0 or > 10 || profile.ShortenDays is < 1 or > 30
                || profile.WindowDays is < 6 or > 45 || profile.FollowRiskPercent is < 0 or > 100))
            {
                throw new ContentException(hardship.Id.Value, "invalid relief delivery profile.");
            }

            foreach (HardshipFollow follow in hardship.Follows)
            {
                if (!_hardships.ContainsKey(follow.Hardship))
                {
                    throw new ContentException(hardship.Id.Value, $"follows unknown hardship {follow.Hardship}.");
                }
            }
        }

        foreach (SkillDef skill in _skills.Values)
        {
            CheckAbility(skill.Id, skill.Ability);
        }

        foreach (ActivityDef activity in _activities.Values)
        {
            CheckRequire(activity.Id, activity.Requires);
            CheckCheck(activity.Id, activity.Check);
            CheckEffects(activity.Id, activity.Success);
            CheckEffects(activity.Id, activity.Failure);
            if (activity.Hours is < 1 or > 72)
            {
                throw new ContentException(activity.Id.Value, $"hours {activity.Hours} are not in 1..72.");
            }

            if (activity.Check is null && activity.Failure.Count > 0)
            {
                throw new ContentException(activity.Id.Value, "an activity without a check never fails; drop the failure effects.");
            }
        }

        foreach (EncounterDef encounter in _encounters.Values)
        {
            CheckRequire(encounter.Id, encounter.Requires);
            if (encounter.Scenes.Count == 0)
            {
                throw new ContentException(encounter.Id.Value, "an encounter needs at least one scene.");
            }

            if (encounter.Tide is not (null or "low" or "high"))
            {
                throw new ContentException(encounter.Id.Value, $"unknown tide '{encounter.Tide}'.");
            }

            if (encounter.Other is not (null or "drifter"))
            {
                throw new ContentException(encounter.Id.Value, $"unknown other '{encounter.Other}'.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (EncounterScene scene in encounter.Scenes)
            {
                if (!ids.Add(scene.Id))
                {
                    throw new ContentException(encounter.Id.Value, $"duplicate scene '{scene.Id}'.");
                }
            }

            foreach (EncounterScene scene in encounter.Scenes)
            {
                if (scene.Options.Count is 0 or > 6)
                {
                    throw new ContentException(encounter.Id.Value, $"scene '{scene.Id}' needs one to six answers.");
                }

                foreach (EncounterOption option in scene.Options)
                {
                    if (option.Requires is { } requires)
                    {
                        CheckRequire(encounter.Id, requires);
                    }

                    if (option.Tide is not (null or "low" or "high"))
                    {
                        throw new ContentException(encounter.Id.Value, $"unknown answer tide '{option.Tide}'.");
                    }

                    CheckCheck(encounter.Id, option.Check);
                    CheckEffects(encounter.Id, option.Effects);
                    CheckEffects(encounter.Id, option.FailEffects);
                    foreach (string? next in new[] { option.Next, option.FailNext })
                    {
                        if (next is not null && !ids.Contains(next))
                        {
                            throw new ContentException(encounter.Id.Value, $"scene '{scene.Id}' leads to unknown scene '{next}'.");
                        }
                    }

                    if (option.Check is null && (option.FailEffects.Count > 0 || option.FailNext is not null))
                    {
                        throw new ContentException(encounter.Id.Value, $"an answer of scene '{scene.Id}' cannot fail without a check.");
                    }
                }
            }

            if (!encounter.Chained && encounter.Other == "drifter" && encounter.Venues.Count == 0)
            {
                throw new ContentException(encounter.Id.Value, "an encounter needs a venue unless it is chained.");
            }
        }

        foreach (InteractionDef interaction in _interactions.Values)
        {
            CheckRequire(interaction.Id, interaction.Requires);
            CheckAbility(interaction.Id, interaction.Ability);
            CheckAbility(interaction.Id, interaction.Against);
            CheckSkill(interaction.Id, interaction.Skill);
            CheckEffects(interaction.Id, interaction.Success);
            CheckEffects(interaction.Id, interaction.Failure);
            foreach (string post in interaction.Posts)
            {
                if (Array.IndexOf(PostNames, post) < 0)
                {
                    throw new ContentException(interaction.Id.Value, $"unknown post '{post}'.");
                }
            }

            foreach (string trait in interaction.Traits.Keys)
            {
                CheckTrait(interaction.Id, trait);
            }

            if (interaction.MinRelation > interaction.MaxRelation)
            {
                throw new ContentException(interaction.Id.Value, "minRelation is above maxRelation.");
            }
        }

        foreach (CallingDef calling in _callings.Values)
        {
            CheckRequire(calling.Id, calling.Requires);
            CheckSkill(calling.Id, calling.Skill);
            CheckAbility(calling.Id, calling.Ability);
            if (calling.Ranks.Count is < 2 or > 8)
            {
                throw new ContentException(calling.Id.Value, "a calling needs two to eight ranks.");
            }

            for (int r = 1; r < calling.Ranks.Count; r++)
            {
                if (calling.Ranks[r].SkillLevel < calling.Ranks[r - 1].SkillLevel)
                {
                    throw new ContentException(calling.Id.Value, $"rank {r} needs less skill than the rank below it.");
                }
            }
        }

        foreach (VentureDef venture in _ventures.Values)
        {
            CheckRequire(venture.Id, venture.Requires);
            CheckSkill(venture.Id, venture.Skill);
            if (venture.Cost <= 0 || venture.MaxLevel is < 1 or > 5)
            {
                throw new ContentException(venture.Id.Value, "a venture needs a cost and one to five levels.");
            }
        }
    }

    private static void CheckAbility(ContentId owner, string? ability)
    {
        if (ability is not null && Array.IndexOf(AbilityNames, ability) < 0)
        {
            throw new ContentException(owner.Value, $"unknown ability '{ability}'.");
        }
    }

    private static void CheckTrait(ContentId owner, string trait)
    {
        if (Array.IndexOf(TraitNames, trait) < 0)
        {
            throw new ContentException(owner.Value, $"unknown trait '{trait}'.");
        }
    }

    private void CheckSkill(ContentId owner, ContentId? skill)
    {
        if (skill is { } id && !_skills.ContainsKey(id))
        {
            throw new ContentException(owner.Value, $"unknown skill {id}.");
        }
    }

    private void CheckCheck(ContentId owner, LifeCheck? check)
    {
        if (check is null)
        {
            return;
        }

        if (check.Ability is null && check.Skill is null)
        {
            throw new ContentException(owner.Value, "a check needs an ability, a skill or both.");
        }

        CheckAbility(owner, check.Ability);
        CheckSkill(owner, check.Skill);
    }

    private void CheckRequire(ContentId owner, LifeRequire requires)
    {
        CheckAbility(owner, requires.Ability);
        CheckSkill(owner, requires.Skill);
        if (requires.Calling is { } calling && !_callings.ContainsKey(calling))
        {
            throw new ContentException(owner.Value, $"unknown calling {calling}.");
        }

        if (requires.Hardship is { } hardship && !_hardships.ContainsKey(hardship))
        {
            throw new ContentException(owner.Value, $"unknown hardship {hardship}.");
        }

        if (requires.Venture is { } venture && !_ventures.ContainsKey(venture))
        {
            throw new ContentException(owner.Value, $"unknown venture {venture}.");
        }

        foreach (string trait in requires.Traits)
        {
            CheckTrait(owner, trait);
        }

        foreach (ContentId building in requires.Buildings)
        {
            if (!_buildings.ContainsKey(building))
            {
                throw new ContentException(owner.Value, $"unknown building {building}.");
            }
        }

        foreach (string terrain in requires.Terrains)
        {
            if (!Enum.TryParse(terrain, ignoreCase: true, out Terrain _))
            {
                throw new ContentException(owner.Value, $"unknown terrain '{terrain}'.");
            }
        }

        foreach (ContentId culture in requires.Cultures)
        {
            if (!TryGetCulture(culture, out _))
            {
                throw new ContentException(owner.Value, $"unknown culture {culture}.");
            }
        }

        if (requires.Land is not (null or "held" or "wild"))
        {
            throw new ContentException(owner.Value, $"unknown land '{requires.Land}'; use held or wild.");
        }
    }

    private void CheckEffects(ContentId owner, IReadOnlyList<LifeEffect> effects)
    {
        foreach (LifeEffect effect in effects)
        {
            switch (effect.Kind)
            {
                case LifeEffectKind.Ability when effect.Ability is null:
                    throw new ContentException(owner.Value, "an ability effect names no ability.");
                case LifeEffectKind.Skill when effect.Skill is null:
                    throw new ContentException(owner.Value, "a skill effect names no skill.");
                case LifeEffectKind.Item when effect.Item is not { } item || !_items.ContainsKey(item):
                    throw new ContentException(owner.Value, $"an item effect names an unknown item {effect.Item}.");
                case LifeEffectKind.Encounter when effect.Encounter is not { } next || !_encounters.ContainsKey(next):
                    throw new ContentException(owner.Value, $"an encounter effect names an unknown encounter {effect.Encounter}.");
                case LifeEffectKind.Lore when effect.Lore is not { } lore || !_lore.ContainsKey(lore):
                    throw new ContentException(owner.Value, $"a lore effect names an unknown lore entry {effect.Lore}.");
                default:
                    break;
            }

            if (effect.Hardship is { } hardship &&
                (effect.Kind != LifeEffectKind.Relief || !_hardships.TryGetValue(hardship, out HardshipDef? target) || target.Boon))
            {
                throw new ContentException(owner.Value, $"a named hardship must be an adverse hardship on a relief effect ({hardship}).");
            }

            if (effect.Max is { } max && max <= effect.Amount)
            {
                throw new ContentException(owner.Value, $"a {effect.Kind} effect's max {max} is not above its amount {effect.Amount}.");
            }

            CheckAbility(owner, effect.Ability);
            CheckSkill(owner, effect.Skill);
        }
    }
}
