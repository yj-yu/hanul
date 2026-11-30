using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>How a hand at the card table went: both hands as laid, the rounds each side took, the stake.</summary>
public sealed record CardGame(int Rival, int[] HeroCards, int[] RivalCards, int HeroRounds, int RivalRounds, int Stake)
{
    /// <summary>1 when the hero won, -1 when they lost, 0 for a draw.</summary>
    public int Outcome => Math.Sign(HeroRounds - RivalRounds);
}

/// <summary>
/// 주막 패 놀이: in any town on land one card player of the place sits at the tavern table each day. The hero may play
/// them once a day for their stake. Both are dealt five cards of one to ten and lay three, one a round, in the order
/// their tactic says (the player always by habit; the hero by choice); each card adds its player's edge (the player's
/// skill, the hero's wisdom over 25) and the higher card takes the round, so reading a habit and picking the tactic
/// that answers it is the game. The deal draws from the world's random stream only when a hero sits down.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Cards are one to this.</summary>
    public const int HighestCard = 10;

    /// <summary>Cards dealt to each side.</summary>
    public const int CardHand = 5;

    /// <summary>Rounds laid.</summary>
    public const int CardRounds = 3;

    /// <summary>Wisdom worth one point on every card the hero lays.</summary>
    public const int WisdomPerCardEdge = 25;

    private readonly List<(int Hero, int Day)> _cardDays = new();
    private CardRivalDef[]? _cardRivalDefs;

    /// <summary>The card players of the content, in id order; event Values index into this list.</summary>
    public IReadOnlyList<CardRivalDef> CardRivalDefs => _cardRivalDefs ??= Content.CardRivals.ToArray();

    /// <summary>The player at the table of the region on the day: one of those who sit in its owner's lands, by the day and the place; -1 for none.</summary>
    public int RivalAt(int region, int day)
    {
        if (region < 0 || region >= _regions.Length || IsSea(region) || CardRivalDefs.Count == 0)
        {
            return -1;
        }

        int owner = _regions[region].Owner;
        var here = new List<int>();
        for (int i = 0; i < CardRivalDefs.Count; i++)
        {
            IReadOnlyList<ContentId> cultures = CardRivalDefs[i].Cultures;
            if (cultures.Count == 0 || (owner >= 0 && cultures.Contains(_factions[owner].Culture)))
            {
                here.Add(i);
            }
        }

        return here.Count == 0 ? -1 : here[((day * 7) + (region * 3)) % here.Count];
    }

    /// <summary>The hero's edge on every card: their wisdom over <see cref="WisdomPerCardEdge"/>, bent by their fortune.</summary>
    public int CardEdgeOf(Character hero) => Math.Max(0, (EffectiveAbility(hero, Ability.Wisdom) / WisdomPerCardEdge) + OmenCardEdge(hero.Id));

    /// <summary>The day the hero last sat at a card table, or -1.</summary>
    public int LastCardDay(int hero)
    {
        for (int i = 0; i < _cardDays.Count; i++)
        {
            if (_cardDays[i].Hero == hero)
            {
                return _cardDays[i].Day;
            }
        }

        return -1;
    }

    /// <summary>Why the hero cannot play cards now ("dead", "place", "played", "silver"), or null when they can.</summary>
    public string? CardObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        if (!hero.IsAlive || hero.Post is CharacterPost.Prisoner or CharacterPost.Child)
        {
            return "dead";
        }

        int rival = RivalAt(LocationOf(hero), Day);
        if (rival < 0)
        {
            return "place";
        }

        if (LastCardDay(hero.Id) == Day)
        {
            return "played";
        }

        return hero.Silver < CardRivalDefs[rival].Stake ? "silver" : null;
    }

    /// <summary>The three cards a hand lays, in the order the tactic lays them.</summary>
    public static int[] LayOrder(IReadOnlyList<int> hand, CardTactic tactic)
    {
        ArgumentNullException.ThrowIfNull(hand);
        int[] sorted = hand.OrderBy(c => c).ToArray();
        int top = sorted.Length - 1;
        return tactic switch
        {
            CardTactic.Bold => new[] { sorted[top], sorted[top - 1], sorted[top - 2] },
            CardTactic.Sly => new[] { sorted[0], sorted[top], sorted[top - 1] },
            _ => new[] { sorted[top - 1], sorted[top - 2], sorted[top] },
        };
    }

    /// <summary>Plays the laid cards against each other with each side's edge; returns the rounds each side took.</summary>
    public static (int Hero, int Rival) Score(int[] heroCards, int heroEdge, int[] rivalCards, int rivalEdge)
    {
        ArgumentNullException.ThrowIfNull(heroCards);
        ArgumentNullException.ThrowIfNull(rivalCards);
        int hero = 0;
        int rival = 0;
        for (int round = 0; round < CardRounds; round++)
        {
            int a = heroCards[round] + heroEdge;
            int b = rivalCards[round] + rivalEdge;
            if (a > b)
            {
                hero++;
            }
            else if (b > a)
            {
                rival++;
            }
        }

        return (hero, rival);
    }

    private void PlayCardsCommanded(PlayCardsCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null)
        {
            return;
        }

        if (command.StakePiece ? CardPieceObstacle(hero) is null : CardObstacle(hero) is null)
        {
            PlayCards(hero, command.Tactic, command.StakePiece);
        }
    }

    /// <summary>The hero plays the day's player at the table where they stand (call only when <see cref="CardObstacle"/> is null).</summary>
    internal CardGame PlayCards(Character hero, CardTactic tactic, bool stakePiece = false)
    {
        int region = LocationOf(hero);
        int index = RivalAt(region, Day);
        CardRivalDef rival = CardRivalDefs[index];
        var heroHand = new int[CardHand];
        var rivalHand = new int[CardHand];
        for (int i = 0; i < CardHand; i++)
        {
            heroHand[i] = 1 + Random.NextInt(HighestCard);
            rivalHand[i] = 1 + Random.NextInt(HighestCard);
        }

        int[] heroCards = LayOrder(heroHand, tactic);
        int[] rivalCards = LayOrder(rivalHand, rival.Habit);
        (int won, int lost) = Score(heroCards, CardEdgeOf(hero), rivalCards, rival.Skill);
        var game = new CardGame(index, heroCards, rivalCards, won, lost, rival.Stake);
        MarkCardDay(hero.Id);
        if (stakePiece)
        {
            SettlePieceStake(hero, region, index, game.Outcome);
            return game;
        }

        switch (game.Outcome)
        {
            case > 0:
                hero.Silver += rival.Stake;
                hero.Fame += rival.Fame;
                AddStress(hero, -3);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CardsWon, region, -1, -1, hero.Faction, hero.Id, Value: index, Amount: rival.Stake));
                RivalThrowsInPiece(hero, region, index);
                break;
            case < 0:
                hero.Silver = Math.Max(0, hero.Silver - rival.Stake);
                AddStress(hero, 4);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CardsLost, region, -1, -1, hero.Faction, hero.Id, Value: index, Amount: rival.Stake));
                break;
            default:
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.CardsDrawn, region, -1, -1, hero.Faction, hero.Id, Value: index));
                break;
        }

        return game;
    }

    private void MarkCardDay(int hero)
    {
        for (int i = 0; i < _cardDays.Count; i++)
        {
            if (_cardDays[i].Hero == hero)
            {
                _cardDays[i] = (hero, Day);
                return;
            }
        }

        _cardDays.Add((hero, Day));
        _cardDays.Sort((a, b) => a.Hero.CompareTo(b.Hero));
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteCardHash(StateHasher hasher)
    {
        hasher.Add(_cardDays.Count);
        for (int i = 0; i < _cardDays.Count; i++)
        {
            hasher.Add(_cardDays[i].Hero);
            hasher.Add(_cardDays[i].Day);
        }
    }

    private void SaveCards(SimWriter writer)
    {
        writer.WriteInt32(_cardDays.Count);
        for (int i = 0; i < _cardDays.Count; i++)
        {
            writer.WriteInt32(_cardDays[i].Hero);
            writer.WriteInt32(_cardDays[i].Day);
        }
    }

    private void LoadCards(SimReader reader)
    {
        _cardDays.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int hero = reader.ReadInt32();
            int day = reader.ReadInt32();
            _cardDays.Add((hero, day));
        }
    }
}
