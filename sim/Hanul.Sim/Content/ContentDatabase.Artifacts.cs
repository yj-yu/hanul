namespace Hanul.Sim.Content;

/// <summary>The artifact content (공방 도안·명호): the patterns artisans make and the titles famous pieces earn, with their checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, CraftDef> _crafts = new();
    private readonly SortedDictionary<ContentId, RelicTitleDef> _relicTitles = new();

    /// <summary>Patterns in ascending id order.</summary>
    public IEnumerable<CraftDef> Crafts => _crafts.Values;

    /// <summary>Relic titles in ascending id order.</summary>
    public IEnumerable<RelicTitleDef> RelicTitles => _relicTitles.Values;

    public bool TryGetCraft(ContentId id, out CraftDef? craft) => _crafts.TryGetValue(id, out craft);

    private bool LoadArtifacts(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "crafts":
                Add(_crafts, Parse<CraftDef>(file), c => c.Id, "craft");
                return true;
            case "relictitles":
                Add(_relicTitles, Parse<RelicTitleDef>(file), t => t.Id, "relictitle");
                return true;
            default:
                return false;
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

    private void ValidateArtifacts()
    {
        foreach (CraftDef craft in _crafts.Values)
        {
            if (!_items.TryGetValue(craft.Item, out ItemDef? item) || !item.Crafted)
            {
                throw new ContentException(craft.Id.Value, $"makes {craft.Item}, which must be an item marked crafted.");
            }

            if (craft.Silver <= 0 || craft.Days <= 0 || !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(craft.Ability, ignoreCase: true, out _) || int.TryParse(craft.Ability, out _))
            {
                throw new ContentException(craft.Id.Value, "a craft costs silver, takes a day or more and names an ability.");
            }
        }

        foreach (RelicTitleDef title in _relicTitles.Values)
        {
            string token = title.When switch
            {
                RelicTitleWhen.Victory => "{region}",
                RelicTitleWhen.Crafted => "{maker}",
                RelicTitleWhen.Heirloom => "{house}",
                _ => "{holder}",
            };
            if (!title.Names.Ko.Contains(token, StringComparison.Ordinal) || !title.Names.En.Contains(token, StringComparison.Ordinal))
            {
                throw new ContentException(title.Id.Value, $"a {title.When} title names its subject with {token} in both languages.");
            }
        }

        foreach (CourtEventDef def in _courtEvents.Values)
        {
            foreach (CourtEventOption option in def.Options)
            {
                if (option.Check is { } check && (!Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(check.Ability, ignoreCase: true, out _) || int.TryParse(check.Ability, out _)))
                {
                    throw new ContentException(def.Id.Value, $"a test names unknown ability '{check.Ability}'.");
                }

                if (option.Check is null && option.Failure.Count > 0)
                {
                    throw new ContentException(def.Id.Value, "an option with failure effects needs a test.");
                }

                foreach (CourtEffect effect in option.Effects.Concat(option.Failure))
                {
                    bool needsArtifact = effect.Kind is CourtEffectKind.ArtifactRenown or CourtEffectKind.ArtifactTitle or CourtEffectKind.ArtifactGive or CourtEffectKind.ArtifactLose or CourtEffectKind.ArtifactRecover;
                    if (needsArtifact && !def.Artifact)
                    {
                        throw new ContentException(def.Id.Value, "an artifact effect belongs to an event marked artifact.");
                    }

                    if (effect.Kind == CourtEffectKind.ArtifactRecover && !def.Recovery)
                    {
                        throw new ContentException(def.Id.Value, "recovering an artifact belongs to an event marked recovery.");
                    }

                    if (effect.Kind is CourtEffectKind.ArtifactGive or CourtEffectKind.Commission && def.Other is null && !def.Artifact)
                    {
                        throw new ContentException(def.Id.Value, "giving an artifact or commissioning needs an other person.");
                    }
                }
            }
        }
    }
}
