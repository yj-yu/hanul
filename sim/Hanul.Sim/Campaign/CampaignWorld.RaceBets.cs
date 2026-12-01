using Hanul.Sim.Campaign.People;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A hero's stake on one local runner of a court's next race.</summary>
public sealed record RaceBet(int Hero, int Court, int Day, int Runner, int Stake);

/// <summary>
/// 경주 내기: a hero standing at a court's seat may stake silver on one of the local runners of its next race (the field
/// is known in advance, as <see cref="RaceFieldOf"/> shows). The odds follow the field's form: a runner pays
/// <see cref="FavouriteOdds"/> percent of the stake when no runner looks better, and <see cref="LongshotStep"/> more
/// for each runner that looks better than it. On the race day the bet is paid when the runner beats every other local
/// runner and every hero's horse; otherwise the stake is lost. A bet whose race could not be run is refunded. One bet per
/// hero at a time. Nothing here draws from the world's random stream.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Least silver a bet stakes.</summary>
    public const int MinRaceBet = 5;

    /// <summary>Most silver a bet stakes.</summary>
    public const int MaxRaceBet = 200;

    /// <summary>What the favourite pays, in percent of the stake.</summary>
    public const int FavouriteOdds = 150;

    /// <summary>What each runner that looks better adds to the odds, in percent of the stake.</summary>
    public const int LongshotStep = 100;

    private readonly List<RaceBet> _raceBets = new();

    /// <summary>The bets standing, in the order placed.</summary>
    public IReadOnlyList<RaceBet> RaceBets => _raceBets;

    /// <summary>The hero's standing bet, or null.</summary>
    public RaceBet? RaceBetOf(int hero)
    {
        for (int i = 0; i < _raceBets.Count; i++)
        {
            if (_raceBets[i].Hero == hero)
            {
                return _raceBets[i];
            }
        }

        return null;
    }

    /// <summary>The first day after the given one on which the court races.</summary>
    public int NextRaceDay(int faction, int afterDay)
    {
        for (int day = afterDay + 1; day <= afterDay + RaceEvery; day++)
        {
            if (IsRaceDay(faction, day))
            {
                return day;
            }
        }

        return -1;
    }

    /// <summary>The form of a runner: its speed and half its stamina, before the day's luck.</summary>
    public static int RunnerForm((int Breed, int Speed, int Stamina) runner) => runner.Speed + (runner.Stamina / 2);

    /// <summary>What the runner of the court's race on the day pays, in percent of the stake; 0 for no such runner.</summary>
    public int RaceOdds(int faction, int day, int runner)
    {
        List<(int Breed, int Speed, int Stamina)> field = RaceFieldOf(faction, day);
        if (runner < 0 || runner >= field.Count)
        {
            return 0;
        }

        int better = 0;
        for (int i = 0; i < field.Count; i++)
        {
            if (RunnerForm(field[i]) > RunnerForm(field[runner]))
            {
                better++;
            }
        }

        return FavouriteOdds + (better * LongshotStep);
    }

    /// <summary>The court whose seat the hero stands in, or -1.</summary>
    public int SeatCourtOf(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        // A lone traveller keeps the departure region until arrival, but is not at its seat.
        if (hero.TravelTo >= 0)
        {
            return -1;
        }

        int here = LocationOf(hero);
        for (int f = 0; f < _factions.Length; f++)
        {
            if (here >= 0 && CapitalOf(f) == here)
            {
                return f;
            }
        }

        return -1;
    }

    /// <summary>Why the hero cannot stake on the runner ("dead", "place", "placed", "runner", "stake", "silver"), or null when they can.</summary>
    public string? RaceBetObstacle(Character hero, int runner, int stake)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int court = SeatCourtOf(hero);
        if (court < 0 || NextRaceDay(court, Day) < 0)
        {
            return "place";
        }

        if (RaceBetOf(hero.Id) is not null)
        {
            return "placed";
        }

        if (RaceOdds(court, NextRaceDay(court, Day), runner) == 0)
        {
            return "runner";
        }

        if (stake is < MinRaceBet or > MaxRaceBet)
        {
            return "stake";
        }

        return hero.Silver < stake ? "silver" : null;
    }

    private void BetOnRaceCommanded(BetOnRaceCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && RaceBetObstacle(hero, command.Runner, command.Stake) is null)
        {
            PlaceRaceBet(hero, command.Runner, command.Stake);
        }
    }

    /// <summary>The hero stakes on the runner of the next race at the seat where they stand (call only when <see cref="RaceBetObstacle"/> is null).</summary>
    internal RaceBet PlaceRaceBet(Character hero, int runner, int stake)
    {
        int court = SeatCourtOf(hero);
        var bet = new RaceBet(hero.Id, court, NextRaceDay(court, Day), runner, stake);
        hero.Silver -= stake;
        _raceBets.Add(bet);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RaceBetPlaced, CapitalOf(court), -1, -1, court, hero.Id, Value: runner, Amount: stake));
        return bet;
    }

    /// <summary>Settles the bets on the court's race run today: the runner must beat every other local runner and the best hero's horse.</summary>
    private void SettleRaceBets(int f, List<(int Breed, int Speed, int Stamina)> field, int bestRider)
    {
        int winner = -1;
        int best = int.MinValue;
        for (int i = 0; i < field.Count; i++)
        {
            int score = RaceScore(field[i].Speed, field[i].Stamina, Day, 1000 + i);
            if (score > best)
            {
                best = score;
                winner = i;
            }
        }

        if (best <= bestRider)
        {
            winner = -1;
        }

        for (int i = 0; i < _raceBets.Count; i++)
        {
            RaceBet bet = _raceBets[i];
            if (bet.Court != f || bet.Day != Day)
            {
                continue;
            }

            Character? hero = CharacterById(bet.Hero);
            _raceBets.RemoveAt(i);
            i--;
            if (hero is null || !hero.IsAlive)
            {
                continue;
            }

            if (bet.Runner == winner)
            {
                int paid = bet.Stake * RaceOdds(f, Day, bet.Runner) / 100;
                hero.Silver += paid;
                AddStress(hero, -2);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RaceBetWon, CapitalOf(f), -1, -1, f, hero.Id, Value: bet.Runner, Amount: paid));
            }
            else
            {
                AddStress(hero, 2);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.RaceBetLost, CapitalOf(f), -1, -1, f, hero.Id, Value: bet.Runner, Amount: bet.Stake));
            }
        }
    }

    /// <summary>A bet whose race day has passed without the race being run is handed back.</summary>
    private void RefundStaleRaceBets()
    {
        for (int i = 0; i < _raceBets.Count; i++)
        {
            RaceBet bet = _raceBets[i];
            if (bet.Day > Day)
            {
                continue;
            }

            _raceBets.RemoveAt(i);
            i--;
            if (CharacterById(bet.Hero) is { IsAlive: true } hero)
            {
                hero.Silver += bet.Stake;
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteRaceBetHash(StateHasher hasher)
    {
        hasher.Add(_raceBets.Count);
        for (int i = 0; i < _raceBets.Count; i++)
        {
            RaceBet bet = _raceBets[i];
            hasher.Add(bet.Hero);
            hasher.Add(bet.Court);
            hasher.Add(bet.Day);
            hasher.Add(bet.Runner);
            hasher.Add(bet.Stake);
        }
    }

    private void SaveRaceBets(SimWriter writer)
    {
        writer.WriteInt32(_raceBets.Count);
        for (int i = 0; i < _raceBets.Count; i++)
        {
            RaceBet bet = _raceBets[i];
            writer.WriteInt32(bet.Hero);
            writer.WriteInt32(bet.Court);
            writer.WriteInt32(bet.Day);
            writer.WriteInt32(bet.Runner);
            writer.WriteInt32(bet.Stake);
        }
    }

    private void LoadRaceBets(SimReader reader)
    {
        _raceBets.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            int court = reader.ReadInt32();
            int day = reader.ReadInt32();
            int runner = reader.ReadInt32();
            int stake = reader.ReadInt32();
            _raceBets.Add(new RaceBet(hero, court, day, runner, stake));
        }
    }
}
