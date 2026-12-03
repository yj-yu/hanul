namespace Hanul.Sim.Content;

/// <summary>The content of people's own minds: the aims they take up and the lines the talk of the roads is told in.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, AimDef> _aims = new();
    private readonly SortedDictionary<ContentId, RumourDef> _rumours = new();
    private readonly SortedDictionary<ContentId, TalkDef> _talks = new();
    private readonly SortedDictionary<ContentId, FacetDef> _facets = new();
    private readonly SortedDictionary<ContentId, QuirkDef> _quirks = new();
    private readonly SortedDictionary<ContentId, VoiceDef> _voices = new();
    private readonly SortedDictionary<ContentId, ReactionDef> _reactions = new();
    private readonly SortedDictionary<ContentId, HabitDef> _habits = new();
    private readonly SortedDictionary<ContentId, AmbitionDef> _ambitions = new();
    private readonly SortedDictionary<ContentId, LifestyleDef> _lifestyles = new();
    private readonly SortedDictionary<ContentId, ReplyDef> _replies = new();
    private readonly Dictionary<string, SortedDictionary<ContentId, ReplyDef>> _repliesBySubject = new(StringComparer.Ordinal);
    private readonly SortedDictionary<ContentId, StratagemDef> _stratagems = new();
    private readonly SortedDictionary<ContentId, RumourTwistDef> _rumourTwists = new();
    private readonly SortedDictionary<ContentId, AspirationDef> _aspirations = new();

    /// <summary>Life goals in stable content ID order.</summary>
    public IEnumerable<AspirationDef> Aspirations => _aspirations.Values;

    /// <summary>Stratagems in ascending id order, one per kind at most.</summary>
    public IEnumerable<StratagemDef> Stratagems => _stratagems.Values;

    /// <summary>Rumour twists in ascending id order.</summary>
    public IEnumerable<RumourTwistDef> RumourTwists => _rumourTwists.Values;

    /// <summary>What people say back to the hero, in ascending id order.</summary>
    public IEnumerable<ReplyDef> Replies => _replies.Values;

    /// <summary>Replies that explicitly name this subject, in the same order as the full catalog.</summary>
    public IEnumerable<ReplyDef> RepliesOn(string subject) => _repliesBySubject.TryGetValue(subject, out var replies)
        ? replies.Values : Enumerable.Empty<ReplyDef>();

    /// <summary>Lifestyles in ascending id order; people name theirs by index in this order.</summary>
    public IEnumerable<LifestyleDef> Lifestyles => _lifestyles.Values;

    /// <summary>Rulers' ambitions in ascending id order; a court names its ruler's by index in this order.</summary>
    public IEnumerable<AmbitionDef> Ambitions => _ambitions.Values;

    /// <summary>Aims in ascending id order; people name theirs by index in this order.</summary>
    public IEnumerable<AimDef> Aims => _aims.Values;

    /// <summary>Rumour lines in ascending id order; rumours name theirs by index in this order.</summary>
    public IEnumerable<RumourDef> Rumours => _rumours.Values;

    /// <summary>Conversations in ascending id order; the talk log names them by index in this order.</summary>
    public IEnumerable<TalkDef> Talks => _talks.Values;

    /// <summary>The names of the facets of temperament, in ascending id order.</summary>
    public IEnumerable<FacetDef> Facets => _facets.Values;

    /// <summary>Quirks in ascending id order; people name theirs by index in this order.</summary>
    public IEnumerable<QuirkDef> Quirks => _quirks.Values;

    /// <summary>Voices in ascending id order; people name theirs by index in this order.</summary>
    public IEnumerable<VoiceDef> Voices => _voices.Values;

    /// <summary>Reactions in ascending id order; the reaction log names them by index in this order.</summary>
    public IEnumerable<ReactionDef> Reactions => _reactions.Values;

    /// <summary>Habits in ascending id order; souls name the day's habit by index in this order.</summary>
    public IEnumerable<HabitDef> Habits => _habits.Values;

    private void LoadSouls(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "lifestyles":
            {
                LifestyleDef lifestyle = Parse<LifestyleDef>(file);
                CheckId(file, lifestyle.Id, ns, "lifestyle", fileName);
                if (lifestyle.Perks.Count is 0 or > 16 || !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(lifestyle.Ability, ignoreCase: true, out _))
                {
                    throw new ContentException(file.RelativePath, "a lifestyle needs a known ability and one to sixteen perks.");
                }

                foreach (PerkDef perk in lifestyle.Perks)
                {
                    foreach (PerkEffect effect in perk.Effects)
                    {
                        if ((effect.Kind == PerkEffectKind.Ability && !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(effect.Ability, ignoreCase: true, out _))
                            || (effect.Kind == PerkEffectKind.Realm && effect.Stat is null))
                        {
                            throw new ContentException(file.RelativePath, $"perk {perk.Key} names no ability or realm number.");
                        }
                    }
                }

                if (!_lifestyles.TryAdd(lifestyle.Id, lifestyle))
                {
                    throw new ContentException(file.RelativePath, $"duplicate lifestyle id {lifestyle.Id}.");
                }

                break;
            }

            case "aspirations":
            {
                AspirationDef aspiration = Parse<AspirationDef>(file);
                CheckId(file, aspiration.Id, ns, "aspiration", fileName);
                if (aspiration.Stages.Count is 0 or > 6 || aspiration.Weight < 0 || !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(aspiration.Ability, ignoreCase: true, out _))
                {
                    throw new ContentException(file.RelativePath, "a life's work needs one to six stages, a weight and a known ability.");
                }

                foreach (AspirationStage stage in aspiration.Stages)
                {
                    if (stage.Goals.Count == 0)
                    {
                        throw new ContentException(file.RelativePath, "every stage of a life's work asks for something.");
                    }

                    foreach (AspirationGoal goal in stage.Goals)
                    {
                        if (goal.Amount <= 0 || (goal.Measure == AspirationMeasure.Ability && !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(goal.Ability, ignoreCase: true, out _)))
                        {
                            throw new ContentException(file.RelativePath, "a goal needs a positive amount, and an ability goal a known ability.");
                        }
                    }

                    if (stage.Raise is { } raise && !Enum.TryParse<Hanul.Sim.Campaign.People.Ability>(raise.Ability, ignoreCase: true, out _))
                    {
                        throw new ContentException(file.RelativePath, "a stage raises an unknown ability.");
                    }
                }

                if (!_aspirations.TryAdd(aspiration.Id, aspiration))
                {
                    throw new ContentException(file.RelativePath, $"duplicate life's work id {aspiration.Id}.");
                }

                break;
            }

            case "ambitions":
            {
                AmbitionDef ambition = Parse<AmbitionDef>(file);
                CheckId(file, ambition.Id, ns, "ambition", fileName);
                if (ambition.Days < 30 || ambition.Amount < 0 || ambition.Weight < 0)
                {
                    throw new ContentException(file.RelativePath, "an ambition needs at least 30 days, a whole amount and a weight.");
                }

                if (!_ambitions.TryAdd(ambition.Id, ambition))
                {
                    throw new ContentException(file.RelativePath, $"duplicate ambition id {ambition.Id}.");
                }

                break;
            }

            case "aims":
            {
                AimDef aim = Parse<AimDef>(file);
                CheckId(file, aim.Id, ns, "aim", fileName);
                if (!_aims.TryAdd(aim.Id, aim))
                {
                    throw new ContentException(file.RelativePath, $"duplicate aim id {aim.Id}.");
                }

                break;
            }

            case "rumours":
            {
                RumourDef rumour = Parse<RumourDef>(file);
                CheckId(file, rumour.Id, ns, "rumour", fileName);
                if (!_rumours.TryAdd(rumour.Id, rumour))
                {
                    throw new ContentException(file.RelativePath, $"duplicate rumour id {rumour.Id}.");
                }

                break;
            }

            case "replies":
            {
                ReplyDef reply = Parse<ReplyDef>(file);
                if (reply.Lines.Count == 0 || reply.Weight < 1)
                {
                    throw new ContentException(file.RelativePath, "a reply needs at least one line and a positive weight.");
                }

                if (reply.PreferRecentMemory && (reply.On.Count == 0 || reply.Recalls.Count == 0))
                {
                    throw new ContentException(file.RelativePath, "preferRecentMemory requires a subject and a memory cue.");
                }

                AddSoul(_replies, reply, d => d.Id, "reply");
                foreach (string subject in reply.On)
                {
                    if (!_repliesBySubject.TryGetValue(subject, out var group))
                    {
                        group = new SortedDictionary<ContentId, ReplyDef>();
                        _repliesBySubject.Add(subject, group);
                    }

                    group.TryAdd(reply.Id, reply);
                }
                break;
            }

            case "talks":
            {
                TalkDef talk = Parse<TalkDef>(file);
                CheckId(file, talk.Id, ns, "talk", fileName);
                if (!_talks.TryAdd(talk.Id, talk))
                {
                    throw new ContentException(file.RelativePath, $"duplicate talk id {talk.Id}.");
                }

                break;
            }

            case "facets":
                AddSoul(_facets, Parse<FacetDef>(file), d => d.Id, "facet");
                break;
            case "quirks":
                AddSoul(_quirks, Parse<QuirkDef>(file), d => d.Id, "quirk");
                break;
            case "voices":
                AddSoul(_voices, Parse<VoiceDef>(file), d => d.Id, "voice");
                break;
            case "reactions":
                AddSoul(_reactions, Parse<ReactionDef>(file), d => d.Id, "reaction");
                break;
            case "habits":
                AddSoul(_habits, Parse<HabitDef>(file), d => d.Id, "habit");
                break;
            case "stratagems":
                AddSoul(_stratagems, Parse<StratagemDef>(file), d => d.Id, "stratagem");
                break;
            case "rumourtwists":
                AddSoul(_rumourTwists, Parse<RumourTwistDef>(file), d => d.Id, "rumourtwist");
                break;
            default:
                break;
        }

        void AddSoul<T>(SortedDictionary<ContentId, T> into, T value, Func<T, ContentId> id, string category)
        {
            CheckId(file, id(value), ns, category, fileName);
            if (!into.TryAdd(id(value), value))
            {
                throw new ContentException(file.RelativePath, $"duplicate {category} id {id(value)}.");
            }
        }
    }

    private void ValidateSouls()
    {
        var stratagemKinds = new HashSet<WileKind>();
        foreach (StratagemDef stratagem in _stratagems.Values)
        {
            if (!stratagemKinds.Add(stratagem.Kind))
            {
                throw new ContentException(stratagem.Id.Value, $"a second stratagem of kind {stratagem.Kind}.");
            }

            if (stratagem.Cost < 0 || stratagem.Days is < 0 or > 60 || stratagem.Cunning is < 0 or > 100 || stratagem.Reach is < 0 or > 8)
            {
                throw new ContentException(stratagem.Id.Value, "a stratagem needs a cost of 0 or more, 0 to 60 days, 0 to 100 cunning and a reach of 0 to 8.");
            }

            if (stratagem.Ploy != (stratagem.Days == 0))
            {
                throw new ContentException(stratagem.Id.Value, "a rumour ploy is planted at once and a plot takes days.");
            }
        }

        foreach (RumourTwistDef twist in _rumourTwists.Values)
        {
            if (twist.Level is < 1 or > 3)
            {
                throw new ContentException(twist.Id.Value, "a rumour twist is of level 1 to 3.");
            }
        }

        foreach (AimDef aim in _aims.Values)
        {
            if (aim.Weight < 1 || aim.Days < 1)
            {
                throw new ContentException(aim.Id.Value, "an aim needs a weight and a day or more to be pursued.");
            }

            if (aim.Ability is not (null or "valour" or "wisdom" or "command" or "governance" or "charm"))
            {
                throw new ContentException(aim.Id.Value, $"aim raises unknown ability {aim.Ability}.");
            }

            if (aim.PreferHolySites && aim.Kind != AimKind.Pilgrimage)
            {
                throw new ContentException(aim.Id.Value, "only a pilgrimage can prefer holy sites.");
            }

            if (aim.PatronReferral is { } referral && (!aim.PreferHolySites || !TryGetQuest(referral, out QuestDef? letter)
                || letter is not { Kind: QuestKind.Courier, SequelOnly: true, Story: false }))
            {
                throw new ContentException(aim.Id.Value, "a pilgrimage referral requires a private follow-up courier quest and holy sites.");
            }

            if ((aim.Ability is null) != (aim.Gain == 0))
            {
                throw new ContentException(aim.Id.Value, "an aim names an ability exactly when it raises one.");
            }
        }

        foreach (TalkDef talk in _talks.Values)
        {
            if (talk.Weight < 1 || talk.Lines.Count == 0 || talk.Lines.Count > 8)
            {
                throw new ContentException(talk.Id.Value, "a talk needs a weight and one to eight lines.");
            }

            foreach (TalkLine line in talk.Lines)
            {
                if (line.Speaker is not ("a" or "b"))
                {
                    throw new ContentException(talk.Id.Value, $"a line is spoken by a or b, not {line.Speaker}.");
                }
            }

            if ((talk.Tone == TalkTone.Aim) != (talk.Aim is not null))
            {
                throw new ContentException(talk.Id.Value, "an aim talk names its aim, and only an aim talk does.");
            }
        }

        foreach (FacetDef facet in _facets.Values)
        {
            if (!Enum.TryParse(facet.Id.Name, ignoreCase: true, out Facet _))
            {
                throw new ContentException(facet.Id.Value, $"no facet of temperament is called {facet.Id.Name}.");
            }
        }

        foreach (QuirkDef quirk in _quirks.Values)
        {
            foreach (string like in quirk.Likes)
            {
                if (quirk.Dislikes.Contains(like))
                {
                    throw new ContentException(quirk.Id.Value, $"a quirk cannot both like and dislike {like}.");
                }
            }
        }

        foreach (HabitDef habit in _habits.Values)
        {
            if (!_quirks.ContainsKey(habit.Quirk))
            {
                throw new ContentException(habit.Id.Value, $"habit names unknown quirk {habit.Quirk}.");
            }
        }

        foreach (TalkDef talk in _talks.Values)
        {
            if ((talk.Tone == TalkTone.Taste) != (talk.Likes.Count > 0))
            {
                throw new ContentException(talk.Id.Value, "a taste talk names what is liked, and only a taste talk does.");
            }
        }

        foreach (RumourDef rumour in _rumours.Values)
        {
            if (rumour.Weight < 1)
            {
                throw new ContentException(rumour.Id.Value, "a rumour line needs a weight of one or more.");
            }
        }
    }
}
