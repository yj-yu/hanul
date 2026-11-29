using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 무예 대회: twice a year the richest court that did not host last time calls a tournament at its seat. The best
/// fighters of every court at peace with the host, plus any played hero standing in the seat that day, meet in an
/// eight-person bracket; the champion takes the purse, renown and the host's favour, and blunt steel still scars now
/// and then.
/// </summary>
public sealed partial class CampaignWorld
{
    public const int TournamentPurse = 120;

    /// <summary>Days between the notice and the tournament, so a hero can ride to the seat.</summary>
    public const int TournamentNotice = 12;

    public const int TournamentEntrants = 8;

    /// <summary>Valour below which nobody is invited.</summary>
    public const int TournamentMinValour = 25;

    /// <summary>Percent chance the loser of a bout is wounded for good.</summary>
    public const int TournamentScarChance = 4;

    public const int ChampionFame = 12;

    public const int FirstTournamentDay = 20;

    private int _nextTournamentNotice = FirstTournamentDay;
    private int _tournamentHost = -1;
    private int _tournamentDay = -1;
    private int _lastTournamentHost = -1;

    /// <summary>Faction whose tournament is announced and not yet held, or -1.</summary>
    public int TournamentHost => _tournamentHost;

    /// <summary>Day the announced tournament is held, or -1.</summary>
    public int TournamentDay => _tournamentDay;

    /// <summary>Region the announced tournament is held in, or -1.</summary>
    public int TournamentRegion => _tournamentHost >= 0 ? CapitalOf(_tournamentHost) : -1;

    private int TournamentInterval => Math.Max(TournamentNotice * 2, DaysPerYear / 2);

    private void TournamentDaily(int day)
    {
        if (_tournamentHost >= 0)
        {
            if (day >= _tournamentDay)
            {
                HoldTournament(_tournamentHost);
            }

            return;
        }

        if (day < _nextTournamentNotice)
        {
            return;
        }

        int host = PickTournamentHost();
        if (host < 0)
        {
            _nextTournamentNotice = day + TournamentNotice;
            return;
        }

        AnnounceTournament(host, day);
    }

    /// <summary>The richest court with a ruler, a seat and the purse in hand, other than last time's host; ties to the lower index.</summary>
    private int PickTournamentHost()
    {
        int best = -1;
        for (int f = 0; f < _factions.Length; f++)
        {
            if (f == _lastTournamentHost || _factions[f].Silver < TournamentPurse * 2 || RulerOf(f) is null || CapitalOf(f) < 0)
            {
                continue;
            }

            if (best < 0 || _factions[f].Silver > _factions[best].Silver)
            {
                best = f;
            }
        }

        return best;
    }

    internal void AnnounceTournament(int host, int day, int notice = TournamentNotice)
    {
        _tournamentHost = host;
        _tournamentDay = day + notice;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TournamentAnnounced, CapitalOf(host), -1, -1, host, Value: _tournamentDay, Amount: TournamentPurse));
    }

    private void EndTournament(int host)
    {
        _lastTournamentHost = host;
        _tournamentHost = -1;
        _tournamentDay = -1;
        _nextTournamentNotice = Day + TournamentInterval;
    }

    private void HoldTournament(int host)
    {
        int seat = CapitalOf(host);
        Character? ruler = RulerOf(host);
        if (seat < 0 || ruler is null || _factions[host].Silver < TournamentPurse)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TournamentCancelled, seat, -1, -1, host));
            EndTournament(host);
            return;
        }

        List<Character> field = TournamentField(host, seat);
        if (field.Count < 2)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.TournamentCancelled, seat, -1, -1, host));
            EndTournament(host);
            return;
        }

        // Seeded bracket: the best against the worst, rounds until one stands.
        var round = new List<Character>(field);
        Character? runnerUp = null;
        while (round.Count > 1)
        {
            var next = new List<Character>((round.Count + 1) / 2);
            int pairs = round.Count / 2;
            for (int i = 0; i < pairs; i++)
            {
                Character a = round[i];
                Character b = round[round.Count - 1 - i];
                Character won = Bout(a, b) ? a : b;
                Character lost = won == a ? b : a;
                MaybeScar(lost, TournamentScarChance, seat);
                lost.ChangeRelation(won.Id, -3);
                next.Add(won);
                if (round.Count == 2)
                {
                    runnerUp = lost;
                }
            }

            if (round.Count % 2 == 1)
            {
                next.Insert(0, round[pairs]);
            }

            round = next;
        }

        Character champion = round[0];
        _factions[host].Silver -= TournamentPurse;
        champion.Silver += TournamentPurse;
        champion.Fame += ChampionFame;
        AddStress(champion, -10);
        AddPrestige(HouseOf(champion), 3);
        Record(champion, DeedKind.WonTournament, host);
        GrantMark(champion, BattleMark.Champion, seat);
        if (champion.Faction == host)
        {
            AddMerit(champion, 10);
        }

        if (runnerUp is not null)
        {
            runnerUp.Fame += ChampionFame / 3;
        }

        AddPrestige(HouseOf(ruler), 2);
        for (int i = 0; i < field.Count; i++)
        {
            if (field[i].Id != ruler.Id)
            {
                field[i].ChangeRelation(ruler.Id, 5);
                ruler.ChangeRelation(field[i].Id, field[i] == champion ? 10 : 2);
            }
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.TournamentHeld, seat, -1, -1, host, champion.Id, runnerUp?.Id ?? -1, Value: field.Count, Amount: TournamentPurse));

        // The host sometimes crowns the day with a piece from its own armoury.
        if (Random.NextInt(100) < 30)
        {
            ItemDef? def = DrawItem(_factions[host].Culture, 1, 2);
            if (def is not null)
            {
                Item prize = Forge(def, champion);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemGiven, seat, -1, -1, host, champion.Id, ruler.Id, -1, prize.Id));
            }
        }

        EndTournament(host);
    }

    /// <summary>
    /// Played heroes standing in the seat, then the strongest free adults of every court at peace with the host and of
    /// the road, by valour and then id, up to <see cref="TournamentEntrants"/>; ordered strongest first for seeding.
    /// </summary>
    public List<Character> TournamentField(int host, int seat)
    {
        var heroes = new List<Character>();
        var invited = new List<Character>();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || !person.IsAdultAt(Day, DaysPerYear) || person.Valour < TournamentMinValour)
            {
                continue;
            }

            if (person.Post is CharacterPost.Prisoner or CharacterPost.Chief or CharacterPost.Child or CharacterPost.Ruler)
            {
                continue;
            }

            if (IsHero(person.Id))
            {
                if (LocationOf(person) == seat)
                {
                    heroes.Add(person);
                }

                continue;
            }

            if (person.Faction >= 0 && person.Faction != host && AtWar(person.Faction, host))
            {
                continue;
            }

            invited.Add(person);
        }

        invited.Sort(static (a, b) => a.Valour != b.Valour ? b.Valour.CompareTo(a.Valour) : a.Id.CompareTo(b.Id));
        var field = new List<Character>(TournamentEntrants);
        for (int i = 0; i < heroes.Count && field.Count < TournamentEntrants; i++)
        {
            field.Add(heroes[i]);
        }

        for (int i = 0; i < invited.Count && field.Count < TournamentEntrants; i++)
        {
            field.Add(invited[i]);
        }

        field.Sort(static (a, b) => a.Valour != b.Valour ? b.Valour.CompareTo(a.Valour) : a.Id.CompareTo(b.Id));
        return field;
    }

    /// <summary>One bout: valour plus a roll of 0..29 each, a brave heart adds 3 and an unbeaten name 2; ties to the first.</summary>
    private bool Bout(Character a, Character b)
    {
        int sa = BoutScore(a) + Random.NextInt(30);
        int sb = BoutScore(b) + Random.NextInt(30);
        return sa >= sb;
    }

    private static int BoutScore(Character person) =>
        person.Valour + (person.HasTrait(CharacterTrait.Brave) ? 3 : 0) + (person.Has(BattleMark.Unbeaten) ? 2 : 0);

    // ---------------------------------------------------------------- hash, save, load

    private void WriteTournamentHash(StateHasher hasher)
    {
        hasher.Add(_nextTournamentNotice);
        hasher.Add(_tournamentHost);
        hasher.Add(_tournamentDay);
        hasher.Add(_lastTournamentHost);
    }

    private void SaveTournament(SimWriter writer)
    {
        writer.WriteInt32(_nextTournamentNotice);
        writer.WriteInt32(_tournamentHost);
        writer.WriteInt32(_tournamentDay);
        writer.WriteInt32(_lastTournamentHost);
    }

    private void LoadTournament(SimReader reader)
    {
        _nextTournamentNotice = reader.ReadInt32();
        _tournamentHost = reader.ReadInt32();
        _tournamentDay = reader.ReadInt32();
        _lastTournamentHost = reader.ReadInt32();
    }
}
