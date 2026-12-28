using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private CampaignAi? _heroCourtAide;
    private readonly HashSet<int> _manualMarches = new();
    private int _delegatedRoutineMonth = -1;

    public CampaignDelegation Delegation { get; private set; }

    public CampaignDelegation AvailableDelegation
    {
        get
        {
            if (Autoplay || LineEnded || (!HeroMode && PlayerFaction < 0))
                return CampaignDelegation.None;

            return CampaignDelegation.Battles
                | (Hero is { IsAlive: true } ? CampaignDelegation.Routine : CampaignDelegation.None)
                | (OrderFaction >= 0 ? CampaignDelegation.Government : CampaignDelegation.None);
        }
    }

    public int StewardId { get; private set; } = -1;
    internal int PreferredFieldAdvisor { get; set; } = -1;
    internal (int Person, StewardAdvice Advice)? LatestStewardReport { get; private set; }

    internal Character? Steward => World.CharacterById(StewardId) is { } person
        && CanAdvise(person, OrderFaction, World.RulerOf(OrderFaction)?.Id ?? -1, field: false) ? person : null;

    private CampaignDelegation ActiveDelegation => StewardId >= 0 && Steward is null
        ? Delegation & AvailableDelegation & ~CampaignDelegation.Realm
        : Delegation & AvailableDelegation;

    internal IEnumerable<Character> StewardCandidates() => Advisors(OrderFaction,
        World.RulerOf(OrderFaction)?.Id ?? -1, Ability.Governance);

    internal IEnumerable<Character> FieldAdvisorCandidates(Army army) =>
        Advisors(army.Faction, army.General, Ability.Command);

    private IEnumerable<Character> Advisors(int faction, int leader, Ability ability) => World.People
        .Where(person => CanAdvise(person, faction, leader, field: ability == Ability.Command))
        .OrderByDescending(person => person.Get(ability)).ThenByDescending(person => person.Loyalty).ThenBy(person => person.Id);

    private bool CanAdvise(Character person, int faction, int leader, bool field) =>
        person.Id != leader && person.IsAlive && person.IsAdultAt(World.Day, World.DaysPerYear) && !World.IsJailed(person)
        && ((faction >= 0 && person.Faction == faction && person.Post is CharacterPost.Courtier or CharacterPost.General or CharacterPost.Governor)
            || (field && leader >= 0 && person.Follows == leader && person.Post == CharacterPost.Companion));

    internal bool CanAppointSteward(int personId) => OrderFaction >= 0
        && (personId < 0 || (World.CharacterById(personId) is { } person
            && CanAdvise(person, OrderFaction, World.RulerOf(OrderFaction)?.Id ?? -1, field: false)));

    internal void AppointSteward(int personId)
    {
        if (!CanAppointSteward(personId))
            return;

        StewardId = personId;
        LatestStewardReport = null;
        SetDelegation(Delegation | CampaignDelegation.Realm);
    }

    public bool Delegates(CampaignDelegation scope) => (ActiveDelegation & scope) == scope;

    public void SetDelegation(CampaignDelegation scope)
    {
        CampaignDelegation next = scope & AvailableDelegation;
        if (((Delegation ^ next) & CampaignDelegation.Routine) != 0)
            _delegatedRoutineMonth = -1;
        Delegation = next;
    }

    private void SubmitCourtOrders(CampaignAi ai)
    {
        Character? steward = null;
        if (ai.DelegatedOnly)
        {
            ai.Delegation = ActiveDelegation & CampaignDelegation.Government;
            if ((ai.Delegation & CampaignDelegation.Realm) != 0)
                steward = Steward;
            ai.Steward = steward is null ? null : AdvisorProfile.From(steward, Ability.Governance);
        }
        IReadOnlySet<int>? manual = ai.DelegatedOnly && _manualMarches.Count > 0 ? _manualMarches : null;
        foreach (SimCommand command in ai.Think(World, manual))
        {
            // One ordered stream for orders from the player's court and their aide.
            _simulation.Submit(command.PlayerId == PlayerId ? command with { Sequence = _sequence++ } : command);
        }
        if (steward is not null && ai.LatestStewardAdvice is { } advice)
            LatestStewardReport = (steward.Id, advice);
    }

    private void TakeBackMarch(int armyId, bool revokeIndividual = true, bool revokeScope = true)
    {
        if (World.ArmyById(armyId) is not { } army || !Commands(army))
            return;

        if (_newsLeg?.Army == armyId) ForgetNewsLeg();
        bool stoodDown = Delegates(CampaignDelegation.Armies);
        if (stoodDown && revokeScope)
            SetDelegation(Delegation & ~CampaignDelegation.Armies);

        if (stoodDown || army.Delegated)
            _manualMarches.Add(armyId);
        if (revokeIndividual && army.Delegated)
            SubmitArmyDelegation(armyId, delegated: false);
    }

    private void ApplyDelegatedRoutine()
    {
        if (!Delegates(CampaignDelegation.Routine) || Hero is not { IsAlive: true } hero
            || World.LocationOf(hero) < 0 || hero.Army >= 0)
            return;

        int month = World.MonthIndex(World.Day);
        if (month != _delegatedRoutineMonth)
        {
            SubmitAgenda(HeroAgendaAdvice.Recommend(World, hero));
            _delegatedRoutineMonth = month;
        }
    }
}
