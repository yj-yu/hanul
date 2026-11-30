using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The court's state (조정·국법·신분), over the realm layer: a council of ministers whose duties act on the whole realm by
/// their skill and loyalty; ladders of laws reformed one rung at a time with authority (권위), sped or slowed by how the
/// council speaks; and estates of the realm whose approval the laws, taxes, war and council move, which pay the court
/// when pleased and cost it when angry, and bring their own affairs before it. The ministers also advise (진언): a list
/// of what the court should do next, read by the council screen and the AI.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Authority a court may bank.</summary>
    public const int MaxAuthority = 400;

    /// <summary>Authority every court starts with.</summary>
    public const int StartAuthority = 60;

    /// <summary>Ability at which a minister's duty is worth its face value; twice this doubles it.</summary>
    public const int DutySkill = 50;

    /// <summary>Below this loyalty a minister works at half strength.</summary>
    public const int SulkingLoyalty = 30;

    /// <summary>At or above this approval an estate is pleased; at or below <see cref="AngryApproval"/> it is angry.</summary>
    public const int PleasedApproval = 65;

    public const int AngryApproval = 35;

    /// <summary>An estate that falls below this is in unrest: the chronicle hears of it.</summary>
    public const int UnrestApproval = 20;

    /// <summary>Order lost in every held region while a reform is under way (the pains of change).</summary>
    public const int ReformStrain = 2;

    /// <summary>Approval an estate gains for each minister at court who speaks for it (two at most count).</summary>
    public const int VoiceAtCourt = 4;

    private SeatDef[] _seatDefs = Array.Empty<SeatDef>();
    private LawGroupDef[] _lawGroupDefs = Array.Empty<LawGroupDef>();
    private LawDef[] _lawDefs = Array.Empty<LawDef>();
    private BlocDef[] _blocDefs = Array.Empty<BlocDef>();
    private int[] _lawGroupOf = Array.Empty<int>();
    private readonly Dictionary<ContentId, int> _seatIndex = new();
    private readonly Dictionary<ContentId, int> _lawIndex = new();
    private readonly Dictionary<ContentId, int> _blocIndex = new();
    private FactionState[] _factionState = Array.Empty<FactionState>();

    public IReadOnlyList<SeatDef> SeatList => _seatDefs;

    public IReadOnlyList<LawGroupDef> LawGroupList => _lawGroupDefs;

    public IReadOnlyList<LawDef> LawList => _lawDefs;

    public IReadOnlyList<BlocDef> BlocList => _blocDefs;

    public FactionState StateOf(int faction) => _factionState[faction];

    public int SeatIndexOf(ContentId id) => _seatIndex.TryGetValue(id, out int i) ? i : -1;

    public int LawIndexOf(ContentId id) => _lawIndex.TryGetValue(id, out int i) ? i : -1;

    public int BlocIndexOf(ContentId id) => _blocIndex.TryGetValue(id, out int i) ? i : -1;

    /// <summary>Index of the law group a law belongs to.</summary>
    public int GroupOfLaw(int law) => _lawGroupOf[law];

    /// <summary>The laws of a group, by rung.</summary>
    public List<int> LawsOfGroup(int group)
    {
        var laws = new List<int>();
        for (int l = 0; l < _lawDefs.Length; l++)
        {
            if (_lawGroupOf[l] == group)
            {
                laws.Add(l);
            }
        }

        laws.Sort((a, b) => _lawDefs[a].Level.CompareTo(_lawDefs[b].Level));
        return laws;
    }

    // ---------------------------------------------------------------- setup

    private void InitState()
    {
        _seatDefs = _content.Seats.OrderBy(s => s.Order).ThenBy(s => s.Id).ToArray();
        _lawGroupDefs = _content.LawGroups.OrderBy(g => g.Order).ThenBy(g => g.Id).ToArray();
        _lawDefs = _content.Laws.ToArray();
        _blocDefs = _content.Blocs.OrderBy(b => b.Order).ThenBy(b => b.Id).ToArray();
        _seatIndex.Clear();
        _lawIndex.Clear();
        _blocIndex.Clear();
        for (int i = 0; i < _seatDefs.Length; i++)
        {
            _seatIndex[_seatDefs[i].Id] = i;
        }

        var groupIndex = new Dictionary<ContentId, int>();
        for (int i = 0; i < _lawGroupDefs.Length; i++)
        {
            groupIndex[_lawGroupDefs[i].Id] = i;
        }

        _lawGroupOf = new int[_lawDefs.Length];
        for (int i = 0; i < _lawDefs.Length; i++)
        {
            _lawIndex[_lawDefs[i].Id] = i;
            _lawGroupOf[i] = groupIndex[_lawDefs[i].Group];
        }

        for (int i = 0; i < _blocDefs.Length; i++)
        {
            _blocIndex[_blocDefs[i].Id] = i;
        }

        _factionState = new FactionState[_factions.Length];
        for (int f = 0; f < _factions.Length; f++)
        {
            var state = new FactionState(_seatDefs.Length, _lawGroupDefs.Length, _blocDefs.Length) { Authority = StartAuthority };
            _factionState[f] = state;
            for (int l = 0; l < _lawDefs.Length; l++)
            {
                LawDef def = _lawDefs[l];
                int g = _lawGroupOf[l];
                if (def.StartCultures.Contains(_factions[f].Culture) || (def.Default && state.Laws[g] < 0))
                {
                    state.Laws[g] = l;
                }
            }

            FillCouncil(f);
            for (int b = 0; b < _blocDefs.Length; b++)
            {
                state.Approval[b] = ApprovalTargetOf(f, b);
            }
        }
    }

    /// <summary>Seats the fittest free court member in every empty seat (a new court's clerks do this once).</summary>
    private void FillCouncil(int f)
    {
        FactionState state = _factionState[f];
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (state.Ministers[s] < 0 && BestCandidate(f, s) is { } best)
            {
                state.Ministers[s] = best.Id;
            }
        }
    }

    // ---------------------------------------------------------------- ministers

    /// <summary>The minister in a seat, or null when it stands empty or its holder can no longer serve.</summary>
    public Character? MinisterOf(int faction, int seat)
    {
        if (!ValidFaction(faction) || _factionState.Length == 0 || seat < 0 || seat >= _seatDefs.Length)
        {
            return null;
        }

        Character? person = CharacterById(_factionState[faction].Ministers[seat]);
        return person is not null && MayCouncil(person, faction) ? person : null;
    }

    /// <summary>The seat the person sits in at their court, or -1.</summary>
    public int SeatOf(Character person)
    {
        if (person.Faction < 0 || _factionState.Length == 0 || person.Faction >= _factionState.Length)
        {
            return -1;
        }

        return Array.IndexOf(_factionState[person.Faction].Ministers, person.Id);
    }

    /// <summary>Whether the person may sit in a council seat of the court: grown, serving it, not its ruler and not its spymaster.</summary>
    public bool MayCouncil(Character person, int faction) =>
        Eligible(person, faction) && (faction >= _spymasters.Length || _spymasters[faction] != person.Id);

    /// <summary>The person's skill in a seat: the seat's ability, with the council bonus, halved while they sulk.</summary>
    public int SkillIn(Character person, int seat, int faction)
    {
        int skill = person.Get(_seatDefs[seat].Ability);
        skill = skill * (100 + Math.Clamp(CouncilBonus(faction), -50, 100)) / 100;
        if (person.Loyalty < SulkingLoyalty)
        {
            skill /= 2;
        }

        return Math.Clamp(skill, 0, DutySkill * 3);
    }

    /// <summary>The free court member best fitted to a seat (highest ability, then loyalty, then id), or null.</summary>
    public Character? BestCandidate(int faction, int seat)
    {
        Character? best = null;
        int bestScore = int.MinValue;
        Ability ability = _seatDefs[seat].Ability;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!MayCouncil(person, faction) || (SeatOf(person) >= 0 && SeatOf(person) != seat))
            {
                continue;
            }

            int score = person.Get(ability) * 4 + person.Loyalty;
            if (score > bestScore)
            {
                best = person;
                bestScore = score;
            }
        }

        return best;
    }

    private void AppointMinister(AppointMinisterCommand command)
    {
        int f = command.PlayerId;
        int s = SeatIndexOf(command.Seat);
        if (!ValidFaction(f) || s < 0 || _factionState.Length == 0)
        {
            return;
        }

        FactionState state = _factionState[f];
        Character? sitting = MinisterOf(f, s);
        if (command.CharacterId < 0)
        {
            if (sitting is not null)
            {
                Dismiss(f, s, sitting);
            }

            return;
        }

        Character? person = CharacterById(command.CharacterId);
        if (person is null || !MayCouncil(person, f) || person == sitting)
        {
            return;
        }

        int other = SeatOf(person);
        if (other >= 0)
        {
            state.Ministers[other] = -1;
        }

        if (sitting is not null)
        {
            Dismiss(f, s, sitting);
        }

        state.Ministers[s] = person.Id;
        state.Duties[s] = Math.Clamp(state.Duties[s], 0, _seatDefs[s].Duties.Count - 1);
        person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MinisterAppointed, CapitalOf(f), -1, -1, f, person.Id, Value: s));
    }

    /// <summary>A minister sent from their seat takes it ill if they served well and loyally.</summary>
    private void Dismiss(int f, int s, Character minister)
    {
        _factionState[f].Ministers[s] = -1;
        if (minister.Loyalty >= 50)
        {
            minister.Loyalty -= 15;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MinisterDismissed, CapitalOf(f), -1, -1, f, minister.Id, Value: s));
    }

    private void SetDuty(SetDutyCommand command)
    {
        int f = command.PlayerId;
        int s = SeatIndexOf(command.Seat);
        if (!ValidFaction(f) || s < 0 || _factionState.Length == 0)
        {
            return;
        }

        IReadOnlyList<DutyDef> duties = _seatDefs[s].Duties;
        for (int d = 0; d < duties.Count; d++)
        {
            if (duties[d].Key == command.Duty)
            {
                _factionState[f].Duties[s] = d;
                return;
            }
        }
    }

    // ---------------------------------------------------------------- what the state adds to the realm

    /// <summary>
    /// What the court's council, laws and estates add to a realm stat. These modifiers name no ground and no seat, so they
    /// count alike for the realm and for every region; <see cref="FactionStat"/> adds them beside doctrines and edicts.
    /// </summary>
    private int StateStat(int faction, RealmStat stat)
    {
        if (_factionState.Length == 0)
        {
            return 0;
        }

        FactionState state = _factionState[faction];
        int sum = 0;
        for (int g = 0; g < state.Laws.Length; g++)
        {
            if (state.Laws[g] >= 0)
            {
                sum += Sum(_lawDefs[state.Laws[g]].Effects, stat);
            }
        }

        for (int b = 0; b < _blocDefs.Length; b++)
        {
            int approval = state.Approval[b];
            if (approval >= PleasedApproval)
            {
                sum += Sum(_blocDefs[b].Pleased, stat);
            }
            else if (approval <= AngryApproval)
            {
                sum += Sum(_blocDefs[b].Angry, stat);
            }
        }

        sum += stat == RealmStat.Council ? CouncilDuties(faction, RealmStat.Council, withBonus: false) : CouncilDuties(faction, stat, withBonus: true);
        sum += FaithStat(faction, stat);
        return sum;

        static int Sum(IReadOnlyList<RealmModifier> effects, RealmStat stat)
        {
            int s = 0;
            for (int k = 0; k < effects.Count; k++)
            {
                if (effects[k].Stat == stat)
                {
                    s += effects[k].Value;
                }
            }

            return s;
        }
    }

    /// <summary>What the ministers' duties add to a stat; the council bonus itself is reckoned without the bonus, so it cannot feed on itself.</summary>
    private int CouncilDuties(int faction, RealmStat stat, bool withBonus)
    {
        FactionState state = _factionState[faction];
        int sum = 0;
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            IReadOnlyList<RealmModifier> effects = _seatDefs[s].Duties[state.Duties[s]].Effects;
            int face = 0;
            for (int k = 0; k < effects.Count; k++)
            {
                face += effects[k].Stat == stat ? effects[k].Value : 0;
            }

            if (face == 0 || MinisterOf(faction, s) is not { } minister)
            {
                continue;
            }

            int skill = withBonus ? SkillIn(minister, s, faction) : Math.Min(DutySkill * 3, minister.Get(_seatDefs[s].Ability) / (minister.Loyalty < SulkingLoyalty ? 2 : 1));
            sum += face * skill / DutySkill;
        }

        return sum;
    }

    /// <summary>Percent the council's work is raised by (the selection law, the chancellor seeking talent, doctrines).</summary>
    public int CouncilBonus(int faction) => ValidFaction(faction) && _factionRealm.Length > 0 ? FactionStat(faction, RealmStat.Council, null, false) : 0;

    /// <summary>What one seat's minister brings to the realm today, effect by effect (for the screens).</summary>
    public List<RealmModifier> DutyYield(int faction, int seat)
    {
        var list = new List<RealmModifier>();
        if (MinisterOf(faction, seat) is not { } minister)
        {
            return list;
        }

        int skill = SkillIn(minister, seat, faction);
        foreach (RealmModifier m in _seatDefs[seat].Duties[_factionState[faction].Duties[seat]].Effects)
        {
            int v = m.Value * (m.Stat == RealmStat.Council ? Math.Min(DutySkill * 3, minister.Get(_seatDefs[seat].Ability)) : skill) / DutySkill;
            if (v != 0)
            {
                list.Add(m with { Value = v });
            }
        }

        return list;
    }

    /// <summary>Authority a court gathers a day: one, more for a ruler of charm and governance, plus what its state and doctrines add.</summary>
    public int AuthorityPerDay(int faction)
    {
        if (!ValidFaction(faction) || _factionState.Length == 0)
        {
            return 0;
        }

        Character? ruler = RulerOf(faction);
        int gain = 1 + (ruler is null ? 0 : (ruler.Charm + ruler.Governance) / 80) + RealmStatOf(faction, RealmStat.Authority) + FaithAuthority(faction);
        if (AverageOrder(faction) < 30)
        {
            gain--;
        }

        return gain;
    }

    /// <summary>Order the state adds in a region: what its customs earn under the court's faith and watch, less the strain of a reform.</summary>
    private int StateOrder(int region)
    {
        int owner = _regions[region].Owner;
        if (owner < 0 || _factionState.Length == 0)
        {
            return 0;
        }

        int order = _factionState[owner].Reform >= 0 ? -ReformStrain : 0;
        if (_regionData[region].Culture != _factions[owner].Culture)
        {
            order += RegionStat(region, RealmStat.ForeignOrder);
        }

        return order;
    }

    /// <summary>Regions a court may hold before sprawl begins to cost order.</summary>
    public int SprawlFreeOf(int faction) => Math.Max(1, SprawlFreeRegions + RealmStatOf(faction, RealmStat.Sprawl));

    // ---------------------------------------------------------------- laws and reform

    /// <summary>The law of the group a law belongs to that is in force now.</summary>
    public int LawInForce(int faction, int group) => _factionState[faction].Laws[group];

    /// <summary>How one minister speaks on reforming to a law: for (+) or against (-), by their traits and the estates they speak for.</summary>
    public int StanceOn(Character minister, int faction, int law)
    {
        LawDef def = _lawDefs[law];
        int current = _factionState[faction].Laws[_lawGroupOf[law]];
        int stance = 0;
        if (def.Favoured.Contains(minister.TraitA) || def.Favoured.Contains(minister.TraitB))
        {
            stance++;
        }

        if (def.Opposed.Contains(minister.TraitA) || def.Opposed.Contains(minister.TraitB))
        {
            stance--;
        }

        for (int b = 0; b < _blocDefs.Length; b++)
        {
            if (SpeaksFor(minister, b))
            {
                stance += Math.Sign(LawBloc(law, b) - (current >= 0 ? LawBloc(current, b) : 0));
            }
        }

        return Math.Clamp(stance, -2, 2);
    }

    /// <summary>The council's voice on a reform: the sum of every seated minister's stance.</summary>
    public int SupportFor(int faction, int law)
    {
        int support = 0;
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (MinisterOf(faction, s) is { } minister)
            {
                support += StanceOn(minister, faction, law);
            }
        }

        return support;
    }

    /// <summary>Authority a reform toward the law costs: dearer the more the council speaks against it, cheaper with its blessing.</summary>
    public int ReformCost(int faction, int law)
    {
        int face = _lawDefs[law].Cost;
        int support = SupportFor(faction, law);
        int cost = face + (support < 0 ? face * -support / 4 : -face * support / 10);
        return Math.Max(face / 2, cost);
    }

    /// <summary>Days a reform toward the law takes, cut by the reform stat and by the council's support.</summary>
    public int ReformDaysOf(int faction, int law)
    {
        int days = _lawDefs[law].Days * 100 / (100 + Math.Clamp(RealmStatOf(faction, RealmStat.Reform), -50, 200));
        int support = Math.Clamp(SupportFor(faction, law), -3, 3);
        days = days * (100 - support * 10) / 100;
        return Math.Max(5, days);
    }

    /// <summary>Why the court cannot reform toward the law now, or null when it can.</summary>
    public string? ReformObstacle(int faction, int law)
    {
        if (!ValidFaction(faction) || law < 0 || law >= _lawDefs.Length || _factionState.Length == 0)
        {
            return "unknown";
        }

        FactionState state = _factionState[faction];
        int current = state.Laws[_lawGroupOf[law]];
        if (state.Reform >= 0)
        {
            return "reforming";
        }

        if (current == law)
        {
            return "in_force";
        }

        if (current >= 0 && Math.Abs(_lawDefs[current].Level - _lawDefs[law].Level) != 1)
        {
            return "far";
        }

        if (_lawDefs[law].Doctrine is { } doctrine && !HoldsDoctrine(faction, doctrine))
        {
            return "doctrine";
        }

        return state.Authority < ReformCost(faction, law) ? "authority" : null;
    }

    private void Reform(ReformCommand command)
    {
        int f = command.PlayerId;
        if (!ValidFaction(f) || _factionState.Length == 0)
        {
            return;
        }

        FactionState state = _factionState[f];
        if (command.Law is null)
        {
            if (state.Reform >= 0)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ReformAbandoned, CapitalOf(f), -1, -1, f, Value: state.Reform));
                state.Reform = -1;
                state.ReformLeft = 0;
            }

            return;
        }

        int law = LawIndexOf(command.Law.Value);
        if (ReformObstacle(f, law) is not null)
        {
            return;
        }

        state.Authority -= ReformCost(f, law);
        state.Reform = law;
        state.ReformDays = ReformDaysOf(f, law);
        state.ReformLeft = state.ReformDays;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ReformBegun, CapitalOf(f), -1, -1, f, Value: law, Amount: SupportFor(f, law)));
    }

    /// <summary>The reform is done: the law stands, the estates feel half the change at once, and ministers who spoke for or against it remember.</summary>
    private void Enact(int f, int law)
    {
        FactionState state = _factionState[f];
        int group = _lawGroupOf[law];
        int before = state.Laws[group];
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (MinisterOf(f, s) is { } minister)
            {
                int stance = StanceOn(minister, f, law);
                minister.Loyalty = Math.Clamp(minister.Loyalty + (stance > 0 ? 8 : stance < 0 ? -10 : 0), 0, Character.MaxLoyalty);
            }
        }

        state.Laws[group] = law;
        for (int b = 0; b < _blocDefs.Length; b++)
        {
            int shift = LawBloc(law, b) - (before >= 0 ? LawBloc(before, b) : 0);
            state.Approval[b] = Math.Clamp(state.Approval[b] + shift / 2, 0, 100);
        }

        state.Reform = -1;
        state.ReformLeft = 0;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.LawEnacted, CapitalOf(f), -1, -1, f, Value: law, Amount: before));
    }

    /// <summary>How the law leans the estate's approval while it is in force.</summary>
    public int LawBloc(int law, int bloc)
    {
        ContentId id = _blocDefs[bloc].Id;
        foreach (BlocShift shift in _lawDefs[law].Blocs)
        {
            if (shift.Bloc == id)
            {
                return shift.Value;
            }
        }

        return 0;
    }

    // ---------------------------------------------------------------- estates

    /// <summary>Whether a minister speaks for the estate at court (they bear one of its traits).</summary>
    public bool SpeaksFor(Character minister, int bloc)
    {
        IReadOnlyList<CharacterTrait> traits = _blocDefs[bloc].Traits;
        return traits.Contains(minister.TraitA) || traits.Contains(minister.TraitB);
    }

    /// <summary>The approval an estate drifts toward, with each part named for the screens.</summary>
    public BlocBreakdown BlocBreakdownOf(int faction, int bloc)
    {
        BlocDef def = _blocDefs[bloc];
        FactionState state = _factionState[faction];
        int laws = 0;
        for (int g = 0; g < state.Laws.Length; g++)
        {
            laws += state.Laws[g] >= 0 ? LawBloc(state.Laws[g], bloc) : 0;
        }

        int voices = 0;
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (MinisterOf(faction, s) is { } minister && SpeaksFor(minister, bloc))
            {
                voices++;
            }
        }

        TaxLevel tax = _factionRealm.Length > 0 ? _factionRealm[faction].Tax : TaxLevel.Normal;
        return new BlocBreakdown
        {
            Base = def.Base,
            Laws = laws,
            Tax = tax == TaxLevel.Low ? def.TaxLow : tax == TaxLevel.High ? def.TaxHigh : 0,
            War = AtWarWithAnyone(faction) ? def.War : 0,
            Council = Math.Min(2, voices) * VoiceAtCourt,
            Order = RegionsHeld(faction) > 0 ? (AverageOrder(faction) - 50) / 5 : 0,
            Faith = BlocFaith(faction, def),
            Renown = BlocRenown(faction, def),
            Nature = NatureApproval(faction, bloc),
            Market = MarketApproval(faction, def),
        };
    }

    /// <summary>The most a market mood moves an estate's approval either way.</summary>
    public const int MarketMoodCap = 15;

    /// <summary>What dear bread and the crown's debts to the merchant houses do to an estate's approval.</summary>
    private int MarketApproval(int faction, BlocDef def)
    {
        int mood = 0;
        if (def.Bread != 0)
        {
            mood += Math.Clamp(def.Bread * (BreadPriceOf(faction) - 100) / 10, -MarketMoodCap, MarketMoodCap);
        }

        if (def.Debt != 0)
        {
            mood += Math.Clamp((int)(def.Debt * (DebtOf(faction) / 100) / 100), -MarketMoodCap, MarketMoodCap);
        }

        return mood;
    }

    /// <summary>Moves one estate's approval (by its name) at once; it then drifts back toward its target as usual.</summary>
    internal void ShiftApproval(int faction, string? bloc, int amount)
    {
        if (faction < 0 || faction >= _factionState.Length || bloc is null)
        {
            return;
        }

        for (int b = 0; b < _blocDefs.Length; b++)
        {
            if (_blocDefs[b].Id.Name == bloc)
            {
                int[] approval = _factionState[faction].Approval;
                approval[b] = Math.Clamp(approval[b] + amount, 0, 100);
                return;
            }
        }
    }

    public int ApprovalTargetOf(int faction, int bloc) => Math.Clamp(BlocBreakdownOf(faction, bloc).Total, 0, 100);

    // ---------------------------------------------------------------- the day

    private void StateDaily()
    {
        if (_factionState.Length == 0)
        {
            return;
        }

        for (int f = 0; f < _factionState.Length; f++)
        {
            FactionState state = _factionState[f];
            for (int s = 0; s < _seatDefs.Length; s++)
            {
                if (state.Ministers[s] >= 0 && MinisterOf(f, s) is null)
                {
                    state.Ministers[s] = -1;
                }
            }

            if (RegionsHeld(f) == 0)
            {
                continue;
            }

            int gain = AuthorityPerDay(f);
            state.LastAuthority = gain;
            state.Authority = Math.Clamp(state.Authority + gain, 0, MaxAuthority);
            if (state.Reform >= 0)
            {
                if (_lawDefs[state.Reform].Doctrine is { } doctrine && !HoldsDoctrine(f, doctrine))
                {
                    state.Reform = -1;
                    state.ReformLeft = 0;
                }
                else if (--state.ReformLeft <= 0)
                {
                    Enact(f, state.Reform);
                }
            }

            for (int b = 0; b < _blocDefs.Length; b++)
            {
                int target = ApprovalTargetOf(f, b);
                int now = state.Approval[b];
                int step = Math.Abs(target - now) > 20 ? 2 : 1;
                state.Approval[b] = now < target ? Math.Min(target, now + step) : Math.Max(target, now - step);
                if (state.Approval[b] < UnrestApproval && !state.Unrest[b])
                {
                    state.Unrest[b] = true;
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.BlocUnrest, CapitalOf(f), -1, -1, f, Value: b, Amount: state.Approval[b]));
                }
                else if (state.Approval[b] > AngryApproval)
                {
                    state.Unrest[b] = false;
                }
            }

            // A law that took away an edict slot sends the newest edicts out of force.
            FactionRealm realm = _factionRealm[f];
            while (realm.Edicts.Count > Math.Max(0, EdictSlotsOf(f)))
            {
                int e = realm.Edicts[^1];
                realm.Edicts.RemoveAt(realm.Edicts.Count - 1);
                realm.EdictReadyDay[e] = Day + _edictDefs[e].Cooldown;
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.EdictLapsed, CapitalOf(f), -1, -1, f, Value: e));
            }
        }
    }

    /// <summary>The state's conditions on an affair: an estate's approval below or above a mark.</summary>
    private bool StateFits(int f, AffairTrigger t)
    {
        if (t.Bloc is not { } id || _factionState.Length == 0)
        {
            return true;
        }

        int b = BlocIndexOf(id);
        int approval = _factionState[f].Approval[b];
        return (t.BlocBelow is null || approval < t.BlocBelow) && (t.BlocAbove is null || approval > t.BlocAbove);
    }

    /// <summary>An affair's answer moves authority and the estates.</summary>
    private void StateApply(int f, AffairEffect effect)
    {
        if (_factionState.Length == 0)
        {
            return;
        }

        FactionState state = _factionState[f];
        state.Authority = Math.Clamp(state.Authority + effect.Authority, 0, MaxAuthority);
        foreach (BlocShift shift in effect.Blocs)
        {
            int b = BlocIndexOf(shift.Bloc);
            state.Approval[b] = Math.Clamp(state.Approval[b] + shift.Value, 0, 100);
        }

        AddPiety(RulerOf(f), effect.Piety);
    }

    // ---------------------------------------------------------------- advice (진언)

    /// <summary>
    /// What the council would have the court do next, most pressing first: empty or ill-filled seats, ministers who
    /// sulk, duties that fit the moment, reforms within reach, angry estates, the tax, idle learning and idle silver,
    /// and affairs waiting. A query; nothing changes.
    /// </summary>
    public List<CouncilAdvice> AdviceFor(int faction)
    {
        var advice = new List<CouncilAdvice>();
        if (!ValidFaction(faction) || _factionState.Length == 0 || RegionsHeld(faction) == 0)
        {
            return advice;
        }

        FactionState state = _factionState[faction];
        FactionRealm realm = _factionRealm[faction];
        int chancellor = 0;
        int order = AverageOrder(faction);
        bool war = AtWarWithAnyone(faction);
        int silver = _factions[faction].Silver;
        int balance = realm.LastIncome - realm.LastUpkeep - realm.LastWages;

        for (int s = 0; s < _seatDefs.Length; s++)
        {
            Character? minister = MinisterOf(faction, s);
            Character? best = BestCandidate(faction, s);
            if (minister is null)
            {
                if (best is not null)
                {
                    advice.Add(new CouncilAdvice(AdviceKind.FillSeat, s == chancellor ? -1 : chancellor, 90, best.Id, s, best.Get(_seatDefs[s].Ability)));
                }

                continue;
            }

            if (best is not null && best != minister && best.Get(_seatDefs[s].Ability) >= minister.Get(_seatDefs[s].Ability) + 20)
            {
                advice.Add(new CouncilAdvice(AdviceKind.BetterMinister, s == chancellor ? -1 : chancellor, 45, best.Id, s, best.Get(_seatDefs[s].Ability) - minister.Get(_seatDefs[s].Ability)));
            }

            if (minister.Loyalty < SulkingLoyalty)
            {
                advice.Add(new CouncilAdvice(AdviceKind.Disloyal, s == chancellor ? -1 : chancellor, 60, minister.Id, s, minister.Loyalty));
            }

            int duty = DutyFor(faction, s, order, war, balance);
            if (duty >= 0 && duty != state.Duties[s])
            {
                advice.Add(new CouncilAdvice(AdviceKind.ChangeDuty, s, 40, duty));
            }
        }

        // Reforms within reach that some minister asks for, the warmest first.
        int bestLaw = -1;
        int bestSupport = 0;
        int speaker = -1;
        for (int l = 0; l < _lawDefs.Length; l++)
        {
            string? why = ReformObstacle(faction, l);
            if (why is not (null or "authority"))
            {
                continue;
            }

            int support = SupportFor(faction, l);
            if (support > bestSupport)
            {
                bestSupport = support;
                bestLaw = l;
                speaker = WarmestMinister(faction, l);
            }
        }

        if (bestLaw >= 0)
        {
            advice.Add(new CouncilAdvice(AdviceKind.Reform, speaker, ReformObstacle(faction, bestLaw) is null ? 55 : 20, bestLaw, -1, bestSupport));
        }

        for (int b = 0; b < _blocDefs.Length; b++)
        {
            if (state.Approval[b] > AngryApproval)
            {
                continue;
            }

            int remedy = -1;
            int lift = 0;
            for (int l = 0; l < _lawDefs.Length; l++)
            {
                string? why = ReformObstacle(faction, l);
                int current = state.Laws[_lawGroupOf[l]];
                int gain = LawBloc(l, b) - (current >= 0 ? LawBloc(current, b) : 0);
                if ((why is null || why == "authority") && gain > lift)
                {
                    lift = gain;
                    remedy = l;
                }
            }

            advice.Add(new CouncilAdvice(AdviceKind.BlocAngry, VoiceOf(faction, b), state.Approval[b] < UnrestApproval ? 80 : 50, b, remedy, state.Approval[b]));
        }

        int treasurer = SeatOfAbility(Ability.Governance);
        if (order < 38 && realm.Tax != TaxLevel.Low)
        {
            advice.Add(new CouncilAdvice(AdviceKind.Tax, treasurer, 70, (int)TaxLevel.Low));
        }
        else if (silver < 100 && balance < 0 && order > 52 && realm.Tax != TaxLevel.High)
        {
            advice.Add(new CouncilAdvice(AdviceKind.Tax, treasurer, 65, (int)TaxLevel.High));
        }

        if (realm.Researching < 0)
        {
            for (int d = 0; d < _doctrineDefs.Length; d++)
            {
                if (CanResearch(faction, d))
                {
                    advice.Add(new CouncilAdvice(AdviceKind.Research, SeatOfAbility(Ability.Wisdom), 50, d));
                    break;
                }
            }
        }

        if (silver > 400)
        {
            int seat = CapitalOf(faction);
            for (int b = 0; seat >= 0 && b < _buildingDefs.Length; b++)
            {
                if (CanBuild(faction, seat, b) == BuildCheck.Ok && BuildPrice(faction, b) <= silver / 2)
                {
                    advice.Add(new CouncilAdvice(AdviceKind.Build, SeatOfAbility(Ability.Governance, skip: treasurer), 35, seat, b));
                    break;
                }
            }
        }

        foreach (PendingAffair pending in _pendingAffairs)
        {
            if (pending.Faction == faction)
            {
                advice.Add(new CouncilAdvice(AdviceKind.Affair, chancellor, 75, pending.Id, pending.Affair, pending.DueDay - Day));
            }
        }

        advice.Sort((a, b) => b.Priority != a.Priority ? b.Priority.CompareTo(a.Priority) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Subject.CompareTo(b.Subject));
        return advice;
    }

    /// <summary>The duty a seat's minister should be on now, or -1 when any will do.</summary>
    public int DutyFor(int faction, int seat, int order, bool war, int balance)
    {
        IReadOnlyList<DutyDef> duties = _seatDefs[seat].Duties;
        int best = -1;
        int bestValue = 0;
        for (int d = 0; d < duties.Count; d++)
        {
            int value = 0;
            foreach (RealmModifier m in duties[d].Effects)
            {
                value += m.Stat switch
                {
                    RealmStat.Income or RealmStat.Silver => m.Value * (balance < 0 ? 4 : 2) * (m.Stat == RealmStat.Silver ? 3 : 1),
                    RealmStat.BuildCost => m.Value * 2,
                    RealmStat.Order => m.Value * (order < 40 ? 12 : order < 55 ? 5 : 1),
                    RealmStat.ForeignOrder => m.Value * ForeignShare(faction) / 25,
                    RealmStat.Growth => m.Value * 14,
                    RealmStat.Learning => m.Value * 9,
                    RealmStat.Recruits => m.Value * (war ? 3 : 1),
                    RealmStat.Rest => m.Value * (war ? 10 : 2),
                    RealmStat.Walls => m.Value * (war ? 30 : 6),
                    RealmStat.Food => m.Value,
                    RealmStat.Authority => m.Value * 16,
                    RealmStat.Council => m.Value,
                    RealmStat.Reform => _factionState[faction].Reform >= 0 ? m.Value : m.Value / 5,
                    RealmStat.Conversion => m.Value * (ConversionTargetOf(faction) >= 0 ? 4 : 0),
                    RealmStat.Piety => m.Value * 8,
                    RealmStat.Tolerance => m.Value * OtherFaithShare(faction) / 20,
                    _ => 0,
                };
            }

            if (value > bestValue)
            {
                best = d;
                bestValue = value;
            }
        }

        return best;
    }

    /// <summary>Percent of the court's land whose own culture is not the court's.</summary>
    public int ForeignShare(int faction)
    {
        int held = 0;
        int foreign = 0;
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner == faction && !_regionData[r].IsSea)
            {
                held++;
                foreign += _regionData[r].Culture != _factions[faction].Culture ? 1 : 0;
            }
        }

        return held == 0 ? 0 : foreign * 100 / held;
    }

    private int WarmestMinister(int faction, int law)
    {
        int seat = -1;
        int warmest = 0;
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (MinisterOf(faction, s) is { } minister && StanceOn(minister, faction, law) > warmest)
            {
                warmest = StanceOn(minister, faction, law);
                seat = s;
            }
        }

        return seat;
    }

    private int VoiceOf(int faction, int bloc)
    {
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (MinisterOf(faction, s) is { } minister && SpeaksFor(minister, bloc))
            {
                return s;
            }
        }

        return -1;
    }

    private int SeatOfAbility(Ability ability, int skip = -1)
    {
        for (int s = 0; s < _seatDefs.Length; s++)
        {
            if (_seatDefs[s].Ability == ability && s != skip)
            {
                return s;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- for tests

    internal void ForceDoctrine(int faction, ContentId doctrine)
    {
        int d = DoctrineIndexOf(doctrine);
        FactionRealm realm = _factionRealm[faction];
        if (!realm.Known[d])
        {
            realm.Known[d] = true;
            realm.Doctrines.Add(d);
        }
    }

    internal void ApplyAffairEffect(int faction, int region, AffairEffect effect, int affair) => Apply(faction, region, effect, affair);

    internal bool AffairFits(int faction, AffairTrigger trigger) => CourtFits(faction, trigger);

    // ---------------------------------------------------------------- hash and snapshot

    private void WriteStateHash(StateHasher hasher)
    {
        hasher.Add(_factionState.Length);
        for (int f = 0; f < _factionState.Length; f++)
        {
            FactionState state = _factionState[f];
            hasher.Add(state.Authority);
            hasher.Add(state.Reform);
            hasher.Add(state.ReformLeft);
            hasher.Add(state.ReformDays);
            hasher.Add(state.LastAuthority);
            for (int s = 0; s < state.Ministers.Length; s++)
            {
                hasher.Add(state.Ministers[s]);
                hasher.Add(state.Duties[s]);
            }

            for (int g = 0; g < state.Laws.Length; g++)
            {
                hasher.Add(state.Laws[g]);
            }

            for (int b = 0; b < state.Approval.Length; b++)
            {
                hasher.Add(state.Approval[b]);
                hasher.Add(state.Unrest[b]);
            }
        }
    }

    private void SaveState(SimWriter writer)
    {
        writer.WriteInt32(_factionState.Length);
        writer.WriteInt32(_seatDefs.Length);
        writer.WriteInt32(_lawGroupDefs.Length);
        writer.WriteInt32(_blocDefs.Length);
        for (int f = 0; f < _factionState.Length; f++)
        {
            FactionState state = _factionState[f];
            writer.WriteInt32(state.Authority);
            writer.WriteInt32(state.Reform);
            writer.WriteInt32(state.ReformLeft);
            writer.WriteInt32(state.ReformDays);
            writer.WriteInt32(state.LastAuthority);
            for (int s = 0; s < state.Ministers.Length; s++)
            {
                writer.WriteInt32(state.Ministers[s]);
                writer.WriteInt32(state.Duties[s]);
            }

            for (int g = 0; g < state.Laws.Length; g++)
            {
                writer.WriteInt32(state.Laws[g]);
            }

            for (int b = 0; b < state.Approval.Length; b++)
            {
                writer.WriteInt32(state.Approval[b]);
                writer.WriteBool(state.Unrest[b]);
            }
        }
    }

    private void LoadState(SimReader reader)
    {
        int factions = reader.ReadInt32();
        int seats = reader.ReadInt32();
        int groups = reader.ReadInt32();
        int blocs = reader.ReadInt32();
        if (factions != _factionState.Length || seats != _seatDefs.Length || groups != _lawGroupDefs.Length || blocs != _blocDefs.Length)
        {
            throw new InvalidDataException("Snapshot's council, laws or estates do not match this content.");
        }

        for (int f = 0; f < factions; f++)
        {
            var state = new FactionState(seats, groups, blocs)
            {
                Authority = reader.ReadInt32(),
                Reform = reader.ReadInt32(),
                ReformLeft = reader.ReadInt32(),
                ReformDays = reader.ReadInt32(),
                LastAuthority = reader.ReadInt32(),
            };
            for (int s = 0; s < seats; s++)
            {
                state.Ministers[s] = reader.ReadInt32();
                state.Duties[s] = reader.ReadInt32();
            }

            for (int g = 0; g < groups; g++)
            {
                state.Laws[g] = reader.ReadInt32();
            }

            for (int b = 0; b < blocs; b++)
            {
                state.Approval[b] = reader.ReadInt32();
                state.Unrest[b] = reader.ReadBool();
            }

            _factionState[f] = state;
        }
    }
}

/// <summary>The parts of the approval an estate drifts toward.</summary>
public sealed record BlocBreakdown
{
    public int Base { get; init; }

    public int Laws { get; init; }

    public int Tax { get; init; }

    public int War { get; init; }

    public int Council { get; init; }

    public int Order { get; init; }

    /// <summary>The ruler's piety and the crown's faith, for an estate that minds them.</summary>
    public int Faith { get; init; }

    /// <summary>The ruler's renown, for an estate that minds it.</summary>
    public int Renown { get; init; }

    /// <summary>What the estate makes of the ruler's nature (and of a ruler at odds with the realm's ways).</summary>
    public int Nature { get; init; }

    /// <summary>What the markets do to the estate: dear bread, the crown's debts to the merchant houses.</summary>
    public int Market { get; init; }

    public int Total => Base + Laws + Tax + War + Council + Order + Faith + Renown + Nature + Market;
}
