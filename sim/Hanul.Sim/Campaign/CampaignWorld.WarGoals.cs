using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// War goals and war score: every war opens with each side naming the region it wants of the other, and a score from
/// -100 to 100 keeps the tally of battles won, regions taken and the goal held. The side ahead can press terms (tribute,
/// or the goal region itself) that the loser takes once the score is bad enough; peace asked for by the side behind is
/// heard sooner, by the side ahead later.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>The score's bounds: at the top the loser must take any fair term.</summary>
    public const int MaxWarScore = 100;

    /// <summary>Score a won battle brings.</summary>
    public const int BattleWarScore = 6;

    /// <summary>Score a region taken brings; a capital brings twice that and the goal itself half again.</summary>
    public const int RegionWarScore = 10;

    /// <summary>Score (with half the loser's weariness added) at which tribute is paid.</summary>
    public const int TributeScore = 45;

    /// <summary>Score (with half the loser's weariness added) at which the goal region is given up.</summary>
    public const int CessionScore = 60;

    /// <summary>The most silver a tribute can ask.</summary>
    public const int MaxTribute = 300;

    /// <summary>Prestige the house of the ruler who pressed terms gains, and the yielding ruler's house loses.</summary>
    public const int TermsPrestige = 30;

    private int[] _warScore = Array.Empty<int>();
    private int[] _warGoal = Array.Empty<int>();

    /// <summary>How the war between <paramref name="a"/> and <paramref name="b"/> stands for <paramref name="a"/>: -100..100, 0 at peace.</summary>
    public int WarScoreOf(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b || !AtWar(a, b))
        {
            return 0;
        }

        EnsureWarTables();
        return _warScore[a * _factions.Length + b];
    }

    /// <summary>The region <paramref name="a"/> went to war with <paramref name="b"/> for, or -1.</summary>
    public int WarGoalOf(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b || !AtWar(a, b))
        {
            return -1;
        }

        EnsureWarTables();
        return _warGoal[a * _factions.Length + b];
    }

    /// <summary>Whether <paramref name="a"/> holds the region it fights <paramref name="b"/> for.</summary>
    public bool HoldsWarGoal(int a, int b)
    {
        int goal = WarGoalOf(a, b);
        return goal >= 0 && _regions[goal].Owner == a;
    }

    /// <summary>The tribute <paramref name="winner"/> would ask of <paramref name="loser"/>: a third of the loser's silver, more the deeper the defeat.</summary>
    public int TributeAsked(int winner, int loser)
    {
        if (!ValidFaction(winner) || !ValidFaction(loser))
        {
            return 0;
        }

        int score = Math.Max(0, WarScoreOf(winner, loser));
        return Math.Clamp(_factions[loser].Silver * (20 + score / 4) / 100, 0, MaxTribute);
    }

    private void EnsureWarTables()
    {
        int n = _factions.Length;
        if (_warScore.Length != n * n)
        {
            _warScore = new int[n * n];
            _warGoal = new int[n * n];
            Array.Fill(_warGoal, -1);
        }
    }

    /// <summary>A war opens: the tally is clean and each side names what it wants.</summary>
    private void OpenWarScore(int a, int b)
    {
        EnsureWarTables();
        int n = _factions.Length;
        _warScore[a * n + b] = 0;
        _warScore[b * n + a] = 0;
        _warGoal[a * n + b] = ChooseWarGoal(a, b);
        _warGoal[b * n + a] = ChooseWarGoal(b, a);
    }

    private void CloseWarScore(int a, int b)
    {
        EnsureWarTables();
        int n = _factions.Length;
        _warScore[a * n + b] = 0;
        _warScore[b * n + a] = 0;
        _warGoal[a * n + b] = -1;
        _warGoal[b * n + a] = -1;
    }

    /// <summary>
    /// The region of <paramref name="b"/> that <paramref name="a"/> wants: one on the border where most of
    /// <paramref name="a"/>'s land presses, the richer the better, never the seat; the seat only when nothing borders.
    /// </summary>
    private int ChooseWarGoal(int a, int b)
    {
        int best = -1;
        int bestScore = int.MinValue;
        int seat = CapitalOf(b);
        for (int r = 0; r < _regions.Length; r++)
        {
            if (_regions[r].Owner != b || r == seat)
            {
                continue;
            }

            int touching = 0;
            int[] links = _links[r];
            for (int k = 0; k < links.Length; k++)
            {
                if (_regions[links[k]].Owner == a)
                {
                    touching++;
                }
            }

            if (touching == 0)
            {
                continue;
            }

            int development = _regionRealm.Length > r ? _regionRealm[r].Development : 0;
            int score = touching * 10 + development * 4;
            if (score > bestScore)
            {
                bestScore = score;
                best = r;
            }
        }

        return best >= 0 ? best : seat;
    }

    private void SetWarGoal(int a, int b, int region)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b || !AtWar(a, b) || region < 0 || region >= _regions.Length)
        {
            return;
        }

        EnsureWarTables();
        _warGoal[a * _factions.Length + b] = region;
    }

    internal void AddWarScore(int a, int b, int delta)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b || !AtWar(a, b) || delta == 0)
        {
            return;
        }

        EnsureWarTables();
        int n = _factions.Length;
        int score = Math.Clamp(_warScore[a * n + b] + delta, -MaxWarScore, MaxWarScore);
        _warScore[a * n + b] = score;
        _warScore[b * n + a] = -score;
    }

    /// <summary>A region changes hands in war: more for a seat, more again for the region the war is about.</summary>
    private void ScoreRegionTaken(int region, int from, int to)
    {
        if (!ValidFaction(from) || !ValidFaction(to) || !AtWar(from, to))
        {
            return;
        }

        int score = RegionWarScore;
        if (CapitalOf(from) == region)
        {
            score *= 2;
        }

        if (WarGoalOf(to, from) == region || WarGoalOf(from, to) == region)
        {
            score += RegionWarScore / 2;
        }

        AddWarScore(to, from, score);
    }

    /// <summary>Once a day: a side that holds its goal gains a point; a side that holds neither its goal nor the field loses ground slowly to time.</summary>
    private void WarScoreDaily(int day)
    {
        int n = _factions.Length;
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                if (!AtWar(a, b))
                {
                    continue;
                }

                if (HoldsWarGoal(a, b))
                {
                    AddWarScore(a, b, 1);
                }

                if (HoldsWarGoal(b, a))
                {
                    AddWarScore(b, a, 1);
                }

                // Time is on the defender's side: every eighth day of a war gone nowhere, the one who began it slips.
                int since = WarSince(a, b);
                if ((day - since) % 8 == 7 && !HoldsWarGoal(a, b) && !HoldsWarGoal(b, a))
                {
                    int score = WarScoreOf(a, b);
                    if (score > 0)
                    {
                        AddWarScore(a, b, -1);
                    }
                    else if (score < 0)
                    {
                        AddWarScore(b, a, -1);
                    }
                }
            }
        }
    }

    /// <summary>How hard the loser feels the war, as terms are weighed: the score plus half their weariness, all at the cap.</summary>
    private int TermsPressure(int winner, int loser)
    {
        int score = WarScoreOf(winner, loser);
        return score >= MaxWarScore ? int.MaxValue / 2 : score + WearinessOf(loser) / 2;
    }

    private bool WouldYield(DiplomaticOffer offer)
    {
        int from = offer.From;
        int to = offer.To;
        if (!AtWar(from, to) || WarScoreOf(from, to) <= 0)
        {
            return false;
        }

        int days = Day - WarSince(from, to);
        int pressure = TermsPressure(from, to) + OpinionOf(to, from) / 5;
        if (days < MinWarDays && WarScoreOf(from, to) < MaxWarScore)
        {
            return false;
        }

        if (offer.Action == DiplomaticAction.DemandCession)
        {
            int goal = WarGoalOf(from, to);
            return goal >= 0 && _regions[goal].Owner == to && pressure >= CessionScore;
        }

        return _factions[to].Silver >= offer.Silver && pressure >= TributeScore;
    }

    /// <summary>The loser takes the winner's terms: silver or the goal region passes over, the war ends in a truce, and the houses' standing moves.</summary>
    private void YieldTerms(DiplomaticOffer offer)
    {
        int winner = offer.From;
        int loser = offer.To;
        if (!WouldYieldStill(offer))
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.OfferRefused, CapitalOf(loser), -1, -1, loser, -1, -1, -1, winner, (int)offer.Action));
            return;
        }

        if (offer.Action == DiplomaticAction.DemandCession)
        {
            int goal = WarGoalOf(winner, loser);
            _defecting = true;
            OnRegionCaptured(goal, winner);
            _defecting = false;
            _regions[goal].Owner = winner;
            _regions[goal].CapturingFaction = -1;
            _regions[goal].CaptureTicks = 0;
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.RegionCeded, goal, -1, -1, winner, Value: loser));
            MakePeace(loser, winner, 0);
        }
        else
        {
            MakePeace(loser, winner, offer.Silver);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TributePaid, CapitalOf(loser), -1, -1, loser, -1, -1, -1, winner, offer.Silver));
        }

        if (RulerOf(winner) is { } victor)
        {
            AddPrestige(HouseOf(victor), TermsPrestige);
        }

        if (RulerOf(loser) is { } yielded)
        {
            AddPrestige(HouseOf(yielded), -TermsPrestige);
        }

        ChangeOpinion(loser, winner, -10);
    }

    // The offer may have waited days; the region may have changed hands or the treasury emptied since.
    private bool WouldYieldStill(DiplomaticOffer offer)
    {
        if (!AtWar(offer.From, offer.To))
        {
            return false;
        }

        if (offer.Action == DiplomaticAction.DemandCession)
        {
            int goal = WarGoalOf(offer.From, offer.To);
            return goal >= 0 && _regions[goal].Owner == offer.To;
        }

        return _factions[offer.To].Silver >= offer.Silver;
    }

    private void HashWarScore(StateHasher hasher)
    {
        EnsureWarTables();
        hasher.Add(_warScore.Length);
        for (int i = 0; i < _warScore.Length; i++)
        {
            hasher.Add(_warScore[i]);
            hasher.Add(_warGoal[i]);
        }
    }

    private void SaveWarScore(SimWriter writer)
    {
        EnsureWarTables();
        writer.WriteInt32(_warScore.Length);
        for (int i = 0; i < _warScore.Length; i++)
        {
            writer.WriteInt32(_warScore[i]);
            writer.WriteInt32(_warGoal[i]);
        }
    }

    private void LoadWarScore(SimReader reader)
    {
        int count = reader.ReadInt32();
        _warScore = new int[count];
        _warGoal = new int[count];
        for (int i = 0; i < count; i++)
        {
            _warScore[i] = reader.ReadInt32();
            _warGoal[i] = reader.ReadInt32();
        }
    }
}
