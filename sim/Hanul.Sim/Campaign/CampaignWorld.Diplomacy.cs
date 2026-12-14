using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Diplomacy between the courts: a stance for every pair (war, peace, alliance), what each court thinks of the
/// others, how weary of war each has grown, and the offers waiting for an answer. Wars start by declaration and end
/// by an accepted peace that brings a year of truce; marriages between courts bring peace too.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days an offer waits for an answer.</summary>
    public const int OfferDays = 3;

    /// <summary>Days a war runs before a court will hear of peace short of ruin.</summary>
    public const int MinWarDays = 12;

    /// <summary>Score at which a court accepts peace (see <see cref="WouldAccept"/>).</summary>
    public const int PeaceScore = 40;

    /// <summary>Score at which a court accepts an alliance.</summary>
    public const int AllianceScore = 55;

    private byte[] _stance = Array.Empty<byte>();
    private int[] _opinion = Array.Empty<int>();
    private int[] _warSince = Array.Empty<int>();
    private int[] _weariness = Array.Empty<int>();
    private readonly List<DiplomaticOffer> _offers = new();
    private int _nextOfferId;

    /// <summary>Offers waiting for an answer, oldest first.</summary>
    public IReadOnlyList<DiplomaticOffer> Offers => _offers;

    public DiplomaticOffer? OfferById(int id)
    {
        for (int i = 0; i < _offers.Count; i++)
        {
            if (_offers[i].Id == id)
            {
                return _offers[i];
            }
        }

        return null;
    }

    /// <summary>How two factions stand; a faction is at peace with itself and the wild (-1) is at war with all.</summary>
    public Stance StanceOf(int a, int b)
    {
        if (a == b)
        {
            return Stance.Peace;
        }

        if (!ValidFaction(a) || !ValidFaction(b))
        {
            return Stance.War;
        }

        EnsureDiplomacyTables();
        return (Stance)_stance[a * _factions.Length + b];
    }

    public bool AtWar(int a, int b) => StanceOf(a, b) == Stance.War;

    public bool Allied(int a, int b) => a != b && StanceOf(a, b) == Stance.Alliance;

    /// <summary>What faction <paramref name="a"/> thinks of <paramref name="b"/>, -100..100.</summary>
    public int OpinionOf(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return 0;
        }

        EnsureDiplomacyTables();
        return _opinion[a * _factions.Length + b];
    }

    /// <summary>Day the war between two factions began, meaningful while they are at war.</summary>
    public int WarSince(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return 0;
        }

        EnsureDiplomacyTables();
        return _warSince[a * _factions.Length + b];
    }

    /// <summary>How tired of war a court is, 0..100: it grows with lost battles, armies and regions and fades a point a day.</summary>
    public int WearinessOf(int f)
    {
        if (!ValidFaction(f))
        {
            return 0;
        }

        EnsureDiplomacyTables();
        return _weariness[f];
    }

    /// <summary>Field strength as courts weigh each other: the men under arms plus twenty-five for every region held.</summary>
    public int Strength(int f)
    {
        if (!ValidFaction(f))
        {
            return 0;
        }

        int total = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Faction == f)
            {
                total += army.Strength;
            }
        }

        return total + OwnedRegions(f) * 25;
    }

    /// <summary>Whether two factions hold regions that border each other.</summary>
    public bool Neighbours(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return false;
        }

        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != a)
            {
                continue;
            }

            int[] links = _links[r];
            for (int k = 0; k < links.Length; k++)
            {
                if (_regions[links[k]].Owner == b)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether some third faction is at war with both.</summary>
    public bool SharedEnemy(int a, int b)
    {
        for (int c = 0; c < _factions.Length; c++)
        {
            if (c != a && c != b && AtWar(a, c) && AtWar(b, c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Silver a court asks for a prisoner: more for fame, ability and a great house.</summary>
    public int RansomPrice(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int rank = (int)(HouseOf(person)?.Rank ?? HouseRank.Common);
        return 80 + person.Fame * 3 + person.AbilitySum / 2 + rank * 60;
    }

    /// <summary>
    /// How the receiving court would answer, the same rule for every court so the AI and the player's advisers agree:
    /// peace when weary, outmatched, long at war or paid enough; an alliance when well liked with an enemy in
    /// common; a ransom when the prisoner is worth the silver and the treasury can bear it.
    /// </summary>
    public (int Trust, HouseSupportMemory? Aid)? AllianceHousePact(DiplomaticOffer offer)
    {
        if (offer.Action != DiplomaticAction.ProposeAlliance || !CanAcceptDiplomaticOffer(offer)
            || RulerOf(offer.From) is not { IsAlive: true } proposer || RulerOf(offer.To) is not { IsAlive: true } recipient)
            return null;

        return AllianceHousePact(proposer, recipient);
    }

    private (int Trust, HouseSupportMemory? Aid)? AllianceHousePact(Character proposer, Character recipient)
    {
        if (HousePactEndOf(proposer, recipient) == 0)
            return null;

        HouseSupportMatch aid = RememberedHouseSupportMatch(recipient, proposer);
        return (15 + aid.Credit, aid.Memory);
    }

    public bool WouldAccept(DiplomaticOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        int from = offer.From;
        int to = offer.To;
        if (!ValidFaction(from) || !ValidFaction(to) || from == to)
        {
            return false;
        }

        switch (offer.Action)
        {
            case DiplomaticAction.OfferPeace:
            {
                if (!AtWar(from, to))
                {
                    return false;
                }

                int mine = Math.Max(1, Strength(to));
                int theirs = Strength(from);
                int days = Day - WarSince(from, to);
                // The side ahead on the war score hears of plain peace later, the side behind sooner.
                int score = WearinessOf(to) + OpinionOf(to, from) / 2 + (theirs - mine) * 40 / mine + days / 8 + offer.Silver / 50 - WarScoreOf(to, from) / 2;
                return days >= MinWarDays ? score >= PeaceScore : score >= 2 * PeaceScore;
            }

            case DiplomaticAction.DemandTribute:
            case DiplomaticAction.DemandCession:
                return WouldYield(offer);

            case DiplomaticAction.ProposeAlliance:
            {
                if (StanceOf(from, to) != Stance.Peace)
                {
                    return false;
                }

                int score = OpinionOf(to, from) + (SharedEnemy(from, to) ? 25 : 0) + (Neighbours(from, to) ? -5 : 5)
                    + offer.Silver / 50 + CourtReferralBonus(from, to);
                if (RulerOf(from) is { IsAlive: true } proposer && RulerOf(to) is { IsAlive: true } recipient)
                {
                    score += AllianceHousePact(proposer, recipient)?.Trust ?? 0;
                }

                return score >= AllianceScore;
            }

            case DiplomaticAction.Ransom:
            {
                Character? prisoner = CharacterById(offer.Character);
                if (prisoner is null || !prisoner.IsAlive || prisoner.Post != CharacterPost.Prisoner || prisoner.HeldBy != from || prisoner.Faction != to)
                {
                    return false;
                }

                if (_factions[to].Silver < offer.Silver + 100)
                {
                    return false;
                }

                return prisoner.AbilitySum + prisoner.Fame * 2 >= 150 || HouseOf(prisoner)?.Rank >= HouseRank.Great;
            }

            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- the start

    private void EnsureDiplomacyTables()
    {
        int n = _factions.Length;
        if (_stance.Length != n * n)
        {
            _stance = new byte[n * n];
            _opinion = new int[n * n];
            _warSince = new int[n * n];
            for (int i = 0; i < _stance.Length; i++)
            {
                _stance[i] = (byte)Stance.Peace;
            }
        }

        if (_weariness.Length != n)
        {
            _weariness = new int[n];
        }
    }

    /// <summary>
    /// How the scenario opens: "everyone" at war with everyone, "neighbours" at war where borders touch, or "none".
    /// Minor lords open at peace with everyone and on good terms with the courts of their own culture.
    /// </summary>
    private void OpenWars(string? wars)
    {
        EnsureDiplomacyTables();
        for (int a = 0; a < _factions.Length; a++)
        {
            for (int b = a + 1; b < _factions.Length; b++)
            {
                if (_factions[a].Minor || _factions[b].Minor)
                {
                    if (_factions[a].Culture == _factions[b].Culture)
                    {
                        ChangeOpinion(a, b, 15);
                        ChangeOpinion(b, a, 15);
                    }

                    continue;
                }

                bool war = wars switch
                {
                    "none" => false,
                    "neighbours" => Neighbours(a, b),
                    _ => true,
                };
                if (war)
                {
                    SetStance(a, b, Stance.War);
                    ChangeOpinion(a, b, -20);
                    ChangeOpinion(b, a, -20);
                }
            }
        }
    }

    // ---------------------------------------------------------------- changes

    internal void SetStance(int a, int b, Stance stance)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return;
        }

        EnsureDiplomacyTables();
        int n = _factions.Length;
        bool wasWar = _stance[a * n + b] == (byte)Stance.War;
        _stance[a * n + b] = (byte)stance;
        _stance[b * n + a] = (byte)stance;
        if (stance == Stance.War && !wasWar)
        {
            OpenWarScore(a, b);
        }
        else if (stance != Stance.War && wasWar)
        {
            CloseWarScore(a, b);
        }

        if (stance == Stance.War)
        {
            _warSince[a * n + b] = Day;
            _warSince[b * n + a] = Day;
        }
    }

    internal void SetWeariness(int f, int value)
    {
        EnsureDiplomacyTables();
        if (ValidFaction(f))
        {
            _weariness[f] = Math.Clamp(value, 0, 100);
        }
    }

    /// <summary>Moves what <paramref name="a"/> thinks of <paramref name="b"/>.</summary>
    private void ChangeOpinion(int a, int b, int delta)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return;
        }

        EnsureDiplomacyTables();
        int at = a * _factions.Length + b;
        _opinion[at] = Math.Clamp(_opinion[at] + delta, -100, 100);
    }

    /// <summary>Every other court's view of <paramref name="b"/> moves; a cruelty or a conquest is seen by all.</summary>
    private void ChangeOpinionOfAll(int b, int delta, int except)
    {
        for (int a = 0; a < _factions.Length; a++)
        {
            if (a != b && a != except)
            {
                ChangeOpinion(a, b, delta);
            }
        }
    }

    private void AddWeariness(int f, int delta)
    {
        if (ValidFaction(f))
        {
            EnsureDiplomacyTables();
            _weariness[f] = Math.Clamp(_weariness[f] + delta, 0, 100);
        }
    }

    /// <summary>A battle lost is a battle remembered: the loser's court tires and resents the winner's.</summary>
    private void WarScore(int winner, int loser)
    {
        AddWarScore(winner, loser, BattleWarScore);
        ChangeOpinion(loser, winner, -4);
        AddWeariness(loser, 6);
        AddWeariness(winner, -2);
    }

    /// <summary>A region changing hands sours the loser and worries the rest.</summary>
    private void RegionLost(int from, int to)
    {
        if (!ValidFaction(from) || from == to)
        {
            return;
        }

        ChangeOpinion(from, to, -15);
        AddWeariness(from, 12);
        ChangeOpinionOfAll(to, -2, from);
    }

    /// <summary>
    /// War is declared: the two fight on sight, the attacked court and its allies take it badly, and every ally of the
    /// attacked not bound to the attacker by truce joins the war. An ally that is so bound drops its pact instead.
    /// </summary>
    internal void DeclareWar(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b || AtWar(a, b))
        {
            return;
        }

        if (Allied(a, b))
        {
            BreakAlliance(a, b);
        }

        SetStance(a, b, Stance.War);
        ChangeOpinion(b, a, -25);
        ChangeOpinionOfAll(a, -3, b);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.WarDeclared, CapitalOf(a), -1, -1, a, -1, -1, -1, b));
        for (int c = 0; c < _factions.Length; c++)
        {
            if (c == a || c == b || !Allied(b, c) || AtWar(a, c))
            {
                continue;
            }

            if (AtTruce(a, c))
            {
                SetStance(b, c, Stance.Peace);
                ChangeOpinion(b, c, -30);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.AllianceBroken, CapitalOf(c), -1, -1, c, -1, -1, -1, b));
                continue;
            }

            if (Allied(a, c))
            {
                BreakAlliance(c, a);
            }

            SetStance(a, c, Stance.War);
            ChangeOpinion(c, a, -15);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.WarDeclared, CapitalOf(c), -1, -1, c, -1, -1, -1, a));
        }
    }

    /// <summary>Peace: a year of truce, half the weariness forgotten, the silver promised paid over.</summary>
    private void MakePeace(int a, int b, int silver)
    {
        if (!AtWar(a, b))
        {
            return;
        }

        SetStance(a, b, Stance.Peace);
        SignTruce(a, b, Day + DaysPerYear);
        EnsureDiplomacyTables();
        _weariness[a] /= 2;
        _weariness[b] /= 2;
        int paid = Math.Clamp(silver, 0, _factions[a].Silver);
        _factions[a].Silver -= paid;
        _factions[b].Silver += paid;
        ChangeOpinion(a, b, 10);
        ChangeOpinion(b, a, 10);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.PeaceMade, CapitalOf(a), -1, -1, a, -1, -1, -1, b, paid));
    }

    private void FormAlliance(int a, int b)
    {
        if (StanceOf(a, b) != Stance.Peace)
        {
            return;
        }

        SetStance(a, b, Stance.Alliance);
        ChangeOpinion(a, b, 15);
        ChangeOpinion(b, a, 15);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AllianceFormed, CapitalOf(a), -1, -1, a, -1, -1, -1, b));
    }

    /// <summary><paramref name="a"/> walks out on the pact; <paramref name="b"/> remembers.</summary>
    private void BreakAlliance(int a, int b)
    {
        if (!Allied(a, b))
        {
            return;
        }

        SetStance(a, b, Stance.Peace);
        ChangeOpinion(b, a, -30);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AllianceBroken, CapitalOf(a), -1, -1, a, -1, -1, -1, b));
    }

    /// <summary>A prisoner killed in cold blood: their court hates the captor, every court thinks less of it.</summary>
    private void PrisonerKilled(int home, int captor)
    {
        ChangeOpinion(home, captor, -20);
        ChangeOpinionOfAll(captor, -5, home);
    }

    private void PrisonerFreed(int home, int captor) => ChangeOpinion(home, captor, 10);

    /// <summary>A marriage between courts warms both.</summary>
    private void CourtsWed(int a, int b)
    {
        ChangeOpinion(a, b, 25);
        ChangeOpinion(b, a, 25);
        if (RulerOf(a) is { } first && RulerOf(b) is { } second)
        {
            RememberHouseDeed(first, second, 8);
        }
    }

    /// <summary>The prisoner goes home a courtier, or to the road if their court holds nothing.</summary>
    private void ReturnHome(Character prisoner, int home, int captor)
    {
        prisoner.HeldBy = -1;
        int seat = CapitalOf(home);
        if (seat < 0)
        {
            Leave(prisoner, Day);
            return;
        }

        prisoner.Post = CharacterPost.Courtier;
        prisoner.Region = seat;
        prisoner.Loyalty = Math.Min(Character.MaxLoyalty, prisoner.Loyalty + 15);
        Record(prisoner, DeedKind.Freed, captor);
    }

    // ---------------------------------------------------------------- offers and commands

    private DiplomaticOffer? PendingOffer(int from, int to, DiplomaticAction action, int character = -1)
    {
        for (int i = 0; i < _offers.Count; i++)
        {
            DiplomaticOffer offer = _offers[i];
            if (offer.From == from && offer.To == to && offer.Action == action && offer.Character == character)
            {
                return offer;
            }
        }

        return null;
    }

    private DiplomaticOffer MakeOffer(int from, int to, DiplomaticAction action, int silver, int character)
    {
        var offer = new DiplomaticOffer(_nextOfferId++, from, to, action, silver, character, Day, Day + OfferDays);
        _offers.Add(offer);
        return offer;
    }

    public bool CanSendDiplomaticAction(int from, int to, DiplomaticAction action)
    {
        if (!ValidFaction(from) || !ValidFaction(to) || from == to)
        {
            return false;
        }

        if (action is DiplomaticAction.DemandTribute or DiplomaticAction.DemandCession)
        {
            if (!AtWar(from, to) || WarScoreOf(from, to) <= 0
                || PendingOffer(from, to, DiplomaticAction.DemandTribute) is not null
                || PendingOffer(from, to, DiplomaticAction.DemandCession) is not null)
            {
                return false;
            }

            int goal = WarGoalOf(from, to);
            return action == DiplomaticAction.DemandTribute ? TributeAsked(from, to) > 0
                : goal >= 0 && _regions[goal].Owner == to;
        }

        return action switch
        {
            DiplomaticAction.DeclareWar => !AtWar(from, to) && !AtTruce(from, to),
            DiplomaticAction.OfferPeace => AtWar(from, to) && PendingOffer(from, to, action) is null,
            DiplomaticAction.ProposeAlliance => StanceOf(from, to) == Stance.Peace && PendingOffer(from, to, action) is null,
            DiplomaticAction.BreakAlliance => Allied(from, to),
            DiplomaticAction.SendGift => _factions[from].Silver > 0,
            _ => false,
        };
    }

    private void Diplomacy(DiplomacyCommand command)
    {
        int f = command.PlayerId;
        int t = command.Target;
        if (!CanSendDiplomaticAction(f, t, command.Action))
        {
            return;
        }

        switch (command.Action)
        {
            case DiplomaticAction.DeclareWar:
                DeclareWar(f, t);
                UnjustWar(f);
                AgainstNature(RulerOf(f), NatureAct.War);
                break;

            case DiplomaticAction.OfferPeace:
            case DiplomaticAction.ProposeAlliance:
            {
                int silver = Math.Clamp(command.Silver, 0, _factions[f].Silver);
                DiplomaticOffer offer = MakeOffer(f, t, command.Action, silver, -1);
                CampaignEventKind kind = command.Action == DiplomaticAction.OfferPeace
                    ? CampaignEventKind.PeaceOffered : CampaignEventKind.AllianceOffered;
                _events.Add(new CampaignEvent(Tick, kind, CapitalOf(f), -1, -1, f, -1, -1, -1, t, offer.Silver));
                break;
            }

            case DiplomaticAction.DemandTribute:
            case DiplomaticAction.DemandCession:
            {
                bool cession = command.Action == DiplomaticAction.DemandCession;
                int silver = cession ? 0 : TributeAsked(f, t);
                MakeOffer(f, t, command.Action, silver, -1);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.TermsDemanded, CapitalOf(f), -1, -1, f,
                    cession ? WarGoalOf(f, t) : -1, -1, -1, t, silver));
                break;
            }

            case DiplomaticAction.BreakAlliance:
                BreakAlliance(f, t);
                break;

            case DiplomaticAction.SendGift:
            {
                int silver = Math.Clamp(command.Silver, 0, _factions[f].Silver);
                if (silver <= 0)
                {
                    break;
                }

                _factions[f].Silver -= silver;
                _factions[t].Silver += silver;
                ChangeOpinion(t, f, Math.Min(30, silver / 10));
                if (silver >= 100 && !AtWar(f, t) && RulerOf(f) is { } giver && RulerOf(t) is { } recipient)
                {
                    RememberHouseDeed(giver, recipient, 8);
                }

                _events.Add(new CampaignEvent(Tick, CampaignEventKind.GiftSent, CapitalOf(f), -1, -1, f, -1, -1, -1, t, silver));
                AgainstNature(RulerOf(f), NatureAct.Gift);
                break;
            }
        }
    }

    /// <summary>The captor offers a prisoner back for silver; the prisoner's court answers like any other offer.</summary>
    private void OfferRansom(int captor, Character prisoner)
    {
        int home = prisoner.Faction;
        if (!ValidFaction(home) || home == captor || PendingOffer(captor, home, DiplomaticAction.Ransom, prisoner.Id) is not null)
        {
            return;
        }

        DiplomaticOffer offer = MakeOffer(captor, home, DiplomaticAction.Ransom, RansomPrice(prisoner), prisoner.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RansomOffered, prisoner.Region, -1, -1, captor, prisoner.Id, -1, -1, home, offer.Silver));
    }

    public bool CanAcceptDiplomaticOffer(DiplomaticOffer offer)
    {
        if (!ValidFaction(offer.From) || !ValidFaction(offer.To) || offer.From == offer.To || offer.ExpiresDay <= Day)
        {
            return false;
        }

        return offer.Action switch
        {
            DiplomaticAction.OfferPeace => AtWar(offer.From, offer.To),
            DiplomaticAction.ProposeAlliance => StanceOf(offer.From, offer.To) == Stance.Peace,
            DiplomaticAction.DemandTribute or DiplomaticAction.DemandCession => WouldYieldStill(offer),
            DiplomaticAction.Ransom => PayablePrisoner(offer) is not null,
            _ => false,
        };
    }

    private Character? PayablePrisoner(DiplomaticOffer offer) =>
        CharacterById(offer.Character) is { IsAlive: true, Post: CharacterPost.Prisoner } prisoner
        && prisoner.HeldBy == offer.From && prisoner.Faction == offer.To && _factions[offer.To].Silver >= offer.Silver
            ? prisoner : null;

    private void AnswerOffer(AnswerOfferCommand command)
    {
        DiplomaticOffer? offer = OfferById(command.OfferId);
        if (offer is null || offer.To != command.PlayerId || offer.ExpiresDay <= Day)
        {
            return;
        }

        _offers.Remove(offer);
        int from = offer.From;
        int to = offer.To;
        if (!command.Accept)
        {
            ChangeOpinion(from, to, -3);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfferRefused, CapitalOf(to), -1, -1, to, offer.Character, -1, -1, from, (int)offer.Action));
            return;
        }

        switch (offer.Action)
        {
            case DiplomaticAction.OfferPeace:
                MakePeace(from, to, offer.Silver);
                break;

            case DiplomaticAction.DemandTribute:
            case DiplomaticAction.DemandCession:
                YieldTerms(offer);
                break;

            case DiplomaticAction.ProposeAlliance:
                FormAlliance(from, to);
                break;

            case DiplomaticAction.Ransom:
            {
                Character? prisoner = PayablePrisoner(offer);
                if (prisoner is null)
                {
                    _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfferRefused, CapitalOf(to), -1, -1, to, offer.Character, -1, -1, from, (int)offer.Action));
                    return;
                }

                _factions[to].Silver -= offer.Silver;
                _factions[from].Silver += offer.Silver;
                ReturnHome(prisoner, to, from);
                ChangeOpinion(to, from, 5);
                ChangeOpinion(from, to, 5);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RansomPaid, prisoner.Region, -1, -1, to, prisoner.Id, -1, -1, from, offer.Silver));
                break;
            }

            default:
                break;
        }
    }

    /// <summary>Once a day: unanswered offers lapse, weariness fades, and once a year old feelings soften while pacts and wars harden.</summary>
    private void DiplomacyDaily(int day)
    {
        EnsureDiplomacyTables();
        for (int i = _offers.Count - 1; i >= 0; i--)
        {
            DiplomaticOffer offer = _offers[i];
            if (offer.ExpiresDay <= day)
            {
                _offers.RemoveAt(i);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfferLapsed, CapitalOf(offer.To), -1, -1, offer.To, offer.Character, -1, -1, offer.From, (int)offer.Action));
            }
        }

        for (int f = 0; f < _weariness.Length; f++)
        {
            _weariness[f] = Math.Max(0, _weariness[f] - 1);
        }

        WarScoreDaily(day);

        if (day <= 0 || day % DaysPerYear != 0)
        {
            return;
        }

        int n = _factions.Length;
        for (int a = 0; a < n; a++)
        {
            for (int b = 0; b < n; b++)
            {
                if (a == b)
                {
                    continue;
                }

                int at = a * n + b;
                _opinion[at] -= _opinion[at] / 10;
                _opinion[at] += (Stance)_stance[at] switch { Stance.Alliance => 5, Stance.War => -3, _ => 0 };
                _opinion[at] = Math.Clamp(_opinion[at], -100, 100);
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteDiplomacyHash(StateHasher hasher)
    {
        EnsureDiplomacyTables();
        hasher.Add(_stance.Length);
        for (int i = 0; i < _stance.Length; i++)
        {
            hasher.Add(_stance[i]);
            hasher.Add(_opinion[i]);
            hasher.Add(_warSince[i]);
        }

        for (int f = 0; f < _weariness.Length; f++)
        {
            hasher.Add(_weariness[f]);
        }

        hasher.Add(_offers.Count);
        for (int i = 0; i < _offers.Count; i++)
        {
            DiplomaticOffer offer = _offers[i];
            hasher.Add(offer.Id);
            hasher.Add(offer.From);
            hasher.Add(offer.To);
            hasher.Add((int)offer.Action);
            hasher.Add(offer.Silver);
            hasher.Add(offer.Character);
            hasher.Add(offer.MadeDay);
            hasher.Add(offer.ExpiresDay);
        }

        hasher.Add(_nextOfferId);
        HashWarScore(hasher);
    }

    private void SaveDiplomacy(SimWriter writer)
    {
        EnsureDiplomacyTables();
        writer.WriteInt32(_stance.Length);
        for (int i = 0; i < _stance.Length; i++)
        {
            writer.WriteByte(_stance[i]);
            writer.WriteInt32(_opinion[i]);
            writer.WriteInt32(_warSince[i]);
        }

        writer.WriteInt32(_weariness.Length);
        for (int f = 0; f < _weariness.Length; f++)
        {
            writer.WriteInt32(_weariness[f]);
        }

        writer.WriteInt32(_offers.Count);
        for (int i = 0; i < _offers.Count; i++)
        {
            DiplomaticOffer offer = _offers[i];
            writer.WriteInt32(offer.Id);
            writer.WriteInt32(offer.From);
            writer.WriteInt32(offer.To);
            writer.WriteInt32((int)offer.Action);
            writer.WriteInt32(offer.Silver);
            writer.WriteInt32(offer.Character);
            writer.WriteInt32(offer.MadeDay);
            writer.WriteInt32(offer.ExpiresDay);
        }

        writer.WriteInt32(_nextOfferId);
        SaveWarScore(writer);
    }

    private void LoadDiplomacy(SimReader reader)
    {
        int pairs = reader.ReadInt32();
        _stance = new byte[pairs];
        _opinion = new int[pairs];
        _warSince = new int[pairs];
        for (int i = 0; i < pairs; i++)
        {
            _stance[i] = reader.ReadByte();
            _opinion[i] = reader.ReadInt32();
            _warSince[i] = reader.ReadInt32();
        }

        int count = reader.ReadInt32();
        _weariness = new int[count];
        for (int f = 0; f < count; f++)
        {
            _weariness[f] = reader.ReadInt32();
        }

        _offers.Clear();
        int offers = reader.ReadInt32();
        for (int i = 0; i < offers; i++)
        {
            int id = reader.ReadInt32();
            int from = reader.ReadInt32();
            int to = reader.ReadInt32();
            var action = (DiplomaticAction)reader.ReadInt32();
            int silver = reader.ReadInt32();
            int character = reader.ReadInt32();
            int made = reader.ReadInt32();
            int expires = reader.ReadInt32();
            _offers.Add(new DiplomaticOffer(id, from, to, action, silver, character, made, expires));
        }

        _nextOfferId = reader.ReadInt32();
        LoadWarScore(reader);
    }
}
