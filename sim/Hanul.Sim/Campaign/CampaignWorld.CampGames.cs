using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>The last day an army's general held a camp game.</summary>
public sealed record CampGameDay(int Army, int Day);

/// <summary>Army condition and prize silver after an eligible camp game.</summary>
public readonly record struct CampGameQuote(Fix64 Morale, Fix64 Fatigue, int Silver);

/// <summary>
/// 진중 놀이: a played hero who leads an army at rest may hold a camp game (씨름, 활쏘기, 투호 …) once every
/// <see cref="CampGameEvery"/> days. The game gives back morale (its own lift, plus a tenth of the general's ability
/// in it, plus a little for a seasoned fighting cock when the game wants one) and lifts fatigue, at the cost of the
/// prizes. Morale and fatigue carry into the army's next battle, so a good camp sends soldiers in with full hearts;
/// both stay inside their 0..100 bounds, so a game only restores what marching and defeat took and never lifts an
/// army beyond a rested one.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between camp games in one army.</summary>
    public const int CampGameEvery = 6;

    /// <summary>Most extra morale a fighting cock's wins add to a cockfight in camp.</summary>
    public const int CampRoosterBonus = 5;

    private readonly List<CampGameDay> _campGameDays = new();
    private CampGameDef[]? _campGameDefs;

    /// <summary>The camp games, in content id order.</summary>
    public IReadOnlyList<CampGameDef> CampGameDefs => _campGameDefs ??= Content.CampGames.ToArray();

    /// <summary>The last camp game of every army that has held one, by army id.</summary>
    public IReadOnlyList<CampGameDay> CampGameDays => _campGameDays;

    /// <summary>The living army the person leads as general, or null.</summary>
    public Army? ArmyLedBy(int general)
    {
        for (int i = 0; i < _armies.Count; i++)
        {
            if (_armies[i].IsAlive && _armies[i].General == general)
            {
                return _armies[i];
            }
        }

        return null;
    }

    /// <summary>The games the army's soldiers play (indices into <see cref="CampGameDefs"/>).</summary>
    public IReadOnlyList<int> CampGamesFor(Army army)
    {
        ArgumentNullException.ThrowIfNull(army);
        var games = new List<int>();
        for (int i = 0; i < CampGameDefs.Count; i++)
        {
            if (CampGameDefs[i].Cultures.Count == 0 || CampGameDefs[i].Cultures.Contains(army.Culture))
            {
                games.Add(i);
            }
        }

        return games;
    }

    /// <summary>Day the army last held a camp game, or -1.</summary>
    public int LastCampGameOf(int army)
    {
        for (int i = 0; i < _campGameDays.Count; i++)
        {
            if (_campGameDays[i].Army == army)
            {
                return _campGameDays[i].Day;
            }
        }

        return -1;
    }

    /// <summary>The morale game <paramref name="game"/> would give back to the hero's army.</summary>
    public int CampGameLift(Character hero, int game)
    {
        ArgumentNullException.ThrowIfNull(hero);
        CampGameDef def = CampGameDefs[game];
        int lift = def.Morale + (EffectiveAbility(hero, AbilityOf(def.Ability)) / 10);
        if (def.Rooster)
        {
            int wins = 0;
            foreach (Rooster bird in RoostersOf(hero.Id))
            {
                wins = Math.Max(wins, bird.Wins);
            }

            lift += Math.Min(CampRoosterBonus, wins);
        }

        return lift;
    }

    /// <summary>The capped results shown in camp use the same arithmetic as the command.</summary>
    public CampGameQuote QuoteCampGame(Character hero, Army army, int game)
    {
        CampGameDef def = CampGameDefs[game];
        return new CampGameQuote(
            Fix64.Min(Fix64.FromInt(MaxMorale), army.Morale + Fix64.FromInt(CampGameLift(hero, game))),
            Fix64.Max(Fix64.Zero, army.Fatigue - Fix64.FromInt(def.Fatigue)), def.Cost);
    }

    /// <summary>
    /// Why the hero cannot hold game <paramref name="game"/> now ("dead", "army", "march", "game", "rooster", "soon",
    /// "rested", "silver"), or null when they can.
    /// </summary>
    public string? CampGameObstacle(Character hero, int game)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        if (ArmyLedBy(hero.Id) is not { } army)
        {
            return "army";
        }

        if (army.State != ArmyState.Idle)
        {
            return "march";
        }

        if (game < 0 || game >= CampGameDefs.Count || !CampGamesFor(army).Contains(game))
        {
            return "game";
        }

        CampGameDef def = CampGameDefs[game];
        if (def.Rooster && RoostersOf(hero.Id).Count == 0)
        {
            return "rooster";
        }

        int last = LastCampGameOf(army.Id);
        if (last >= 0 && Day - last < CampGameEvery)
        {
            return "soon";
        }

        if (army.Morale >= Fix64.FromInt(MaxMorale) && army.Fatigue <= Fix64.Zero)
        {
            return "rested";
        }

        return hero.Silver < def.Cost ? "silver" : null;
    }

    private void HoldCampGameCommanded(HoldCampGameCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is not null && CampGameObstacle(hero, command.Game) is null)
        {
            HoldCampGame(hero, command.Game);
        }
    }

    /// <summary>The hero holds the game for the army they lead (call only when <see cref="CampGameObstacle"/> is null).</summary>
    internal void HoldCampGame(Character hero, int game)
    {
        Army army = ArmyLedBy(hero.Id)!;
        CampGameQuote quote = QuoteCampGame(hero, army, game);
        hero.Silver -= quote.Silver;
        Fix64 before = army.Morale;
        Fix64 tired = army.Fatigue;
        army.Morale = quote.Morale;
        army.Fatigue = quote.Fatigue;
        AddStress(hero, -2);
        bool found = false;
        for (int i = 0; i < _campGameDays.Count; i++)
        {
            if (_campGameDays[i].Army == army.Id)
            {
                _campGameDays[i] = new CampGameDay(army.Id, Day);
                found = true;
                break;
            }
        }

        if (!found)
        {
            _campGameDays.Add(new CampGameDay(army.Id, Day));
            _campGameDays.Sort((a, b) => a.Army.CompareTo(b.Army));
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CampGameHeld, army.Node, army.Id, (tired - army.Fatigue).FloorToInt(), army.Faction, hero.Id,
            Value: game, Amount: (army.Morale - before).FloorToInt()));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteCampGameHash(StateHasher hasher)
    {
        hasher.Add(_campGameDays.Count);
        for (int i = 0; i < _campGameDays.Count; i++)
        {
            hasher.Add(_campGameDays[i].Army);
            hasher.Add(_campGameDays[i].Day);
        }
    }

    private void SaveCampGames(SimWriter writer)
    {
        writer.WriteInt32(_campGameDays.Count);
        for (int i = 0; i < _campGameDays.Count; i++)
        {
            writer.WriteInt32(_campGameDays[i].Army);
            writer.WriteInt32(_campGameDays[i].Day);
        }
    }

    private void LoadCampGames(SimReader reader)
    {
        _campGameDays.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int army = reader.ReadInt32();
            int day = reader.ReadInt32();
            _campGameDays.Add(new CampGameDay(army, day));
        }
    }
}
