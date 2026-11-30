namespace Hanul.Sim.Content;

/// <summary>The court's state content (조정·국법·신분): council seats, law groups, laws and estates, with their cross-checks.</summary>
public sealed partial class ContentDatabase
{
    private readonly SortedDictionary<ContentId, SeatDef> _seats = new();
    private readonly SortedDictionary<ContentId, LawGroupDef> _lawGroups = new();
    private readonly SortedDictionary<ContentId, LawDef> _laws = new();
    private readonly SortedDictionary<ContentId, BlocDef> _blocs = new();

    /// <summary>Council seats in ascending id order.</summary>
    public IEnumerable<SeatDef> Seats => _seats.Values;

    /// <summary>Law groups in ascending id order.</summary>
    public IEnumerable<LawGroupDef> LawGroups => _lawGroups.Values;

    /// <summary>Laws in ascending id order.</summary>
    public IEnumerable<LawDef> Laws => _laws.Values;

    /// <summary>Estates of the realm in ascending id order.</summary>
    public IEnumerable<BlocDef> Blocs => _blocs.Values;

    private bool LoadState(ContentFile file, string folder, string ns, string fileName)
    {
        switch (folder)
        {
            case "seats":
                Add(_seats, Parse<SeatDef>(file), s => s.Id, "seat");
                return true;
            case "lawgroups":
                Add(_lawGroups, Parse<LawGroupDef>(file), g => g.Id, "lawgroup");
                return true;
            case "laws":
                Add(_laws, Parse<LawDef>(file), l => l.Id, "law");
                return true;
            case "blocs":
                Add(_blocs, Parse<BlocDef>(file), b => b.Id, "bloc");
                return true;
            default:
                return LoadArtifacts(file, folder, ns, fileName);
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

    private void ValidateState()
    {
        ValidateArtifacts();
        foreach (SeatDef seat in _seats.Values)
        {
            if (seat.Duties.Count == 0 || seat.Duties.Select(d => d.Key).Distinct().Count() != seat.Duties.Count)
            {
                throw new ContentException(seat.Id.Value, "a seat has one or more duties, each with its own key.");
            }

            foreach (DutyDef duty in seat.Duties)
            {
                CheckPlain(seat.Id, duty.Effects);
            }
        }

        foreach (LawDef law in _laws.Values)
        {
            if (!_lawGroups.ContainsKey(law.Group))
            {
                throw new ContentException(law.Id.Value, $"belongs to unknown law group {law.Group}.");
            }

            if (law.Cost < 0 || law.Days <= 0 || law.Level < 0)
            {
                throw new ContentException(law.Id.Value, "a law's reform takes a day or more and no negative authority.");
            }

            CheckDoctrine(law.Id, law.Doctrine);
            foreach (ContentId culture in law.StartCultures)
            {
                CheckCulture(law.Id, culture);
            }

            foreach (BlocShift shift in law.Blocs)
            {
                CheckBloc(law.Id, shift.Bloc);
            }

            CheckPlain(law.Id, law.Effects);
        }

        foreach (LawGroupDef group in _lawGroups.Values)
        {
            List<LawDef> rungs = _laws.Values.Where(l => l.Group == group.Id).OrderBy(l => l.Level).ToList();
            if (rungs.Count == 0 || rungs.Where((l, i) => l.Level != i).Any())
            {
                throw new ContentException(group.Id.Value, "a law group has laws on the levels 0, 1, 2 ... once each.");
            }

            if (rungs.Count(l => l.Default) != 1)
            {
                throw new ContentException(group.Id.Value, "a law group has exactly one default law.");
            }
        }

        foreach (BlocDef bloc in _blocs.Values)
        {
            if (bloc.Base is < 0 or > 100)
            {
                throw new ContentException(bloc.Id.Value, "a bloc's base approval is 0 to 100.");
            }

            CheckPlain(bloc.Id, bloc.Pleased);
            CheckPlain(bloc.Id, bloc.Angry);
        }

        foreach (AffairDef affair in _affairs.Values)
        {
            if (affair.Trigger.Bloc is { } b)
            {
                CheckBloc(affair.Id, b);
            }
            else if (affair.Trigger.BlocBelow is not null || affair.Trigger.BlocAbove is not null)
            {
                throw new ContentException(affair.Id.Value, "a bloc threshold names its bloc.");
            }

            foreach (AffairOption option in affair.Options)
            {
                for (AffairEffect? effect = option.Effect; effect is not null; effect = effect.Otherwise)
                {
                    foreach (BlocShift shift in effect.Blocs)
                    {
                        CheckBloc(affair.Id, shift.Bloc);
                    }
                }
            }
        }
    }

    /// <summary>The state's modifiers hold for the whole realm alike, so they name no ground and no seat.</summary>
    private static void CheckPlain(ContentId owner, IReadOnlyList<RealmModifier> modifiers)
    {
        CheckModifiers(owner, modifiers, realmScope: true);
        if (modifiers.Any(m => m.Terrain is not null || m.Seat))
        {
            throw new ContentException(owner.Value, "council, law and estate effects hold for the whole realm and name no ground or seat.");
        }
    }

    private void CheckBloc(ContentId owner, ContentId bloc)
    {
        if (!_blocs.ContainsKey(bloc))
        {
            throw new ContentException(owner.Value, $"names unknown bloc {bloc}.");
        }
    }
}
