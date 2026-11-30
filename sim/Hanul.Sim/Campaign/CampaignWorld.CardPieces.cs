using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 노름판 지도 조각 내기: at the card table a hero may stake a treasure-map piece instead of silver. A win takes the
/// player's own piece of the land's treasure, a loss gives up one piece of the hero's thinnest unfinished map (a map left
/// with none is lost). A player beaten for silver now and then throws a piece in on top, on the days the hero, the
/// player and the day agree (<see cref="PieceThrowInEvery"/>). The pieces live in the treasure maps; this adds no state
/// and draws nothing from the world's random stream beyond the deal.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>One silver win in this many brings a thrown-in map piece.</summary>
    public const int PieceThrowInEvery = 4;

    /// <summary>The hero's unfinished map with the fewest pieces (first by treasure id on a tie), or null.</summary>
    public TreasureMap? ThinnestMap(int hero)
    {
        TreasureMap? thinnest = null;
        foreach (TreasureMap map in MapsOf(hero))
        {
            if (!IsWhole(map) && (thinnest is null || map.Pieces < thinnest.Pieces))
            {
                thinnest = map;
            }
        }

        return thinnest;
    }

    /// <summary>Why the hero cannot stake a map piece at cards now (a card-table reason, or "nopiece"), or null when they can.</summary>
    public string? CardPieceObstacle(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        string? why = CardObstacle(hero);
        if (why is not null and not "silver")
        {
            return why;
        }

        return ThinnestMap(hero.Id) is null ? "nopiece" : null;
    }

    /// <summary>True when a silver win over the player brings a thrown-in piece on the day.</summary>
    public bool ThrowsInPiece(int hero, int rival, int day) => (((long)hero * 3) + ((long)rival * 5) + day) % PieceThrowInEvery == 0;

    /// <summary>Settles a hand played for a staked piece: a win takes a piece, a loss gives one up, a draw keeps both.</summary>
    private void SettlePieceStake(Character hero, int region, int rival, int outcome)
    {
        if (outcome > 0)
        {
            AddStress(hero, -3);
            if (GainMapPiece(hero, region, bought: false) is { } map)
            {
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.MapPieceWonAtCards, region, rival, 1, hero.Faction, hero.Id, Value: TreasureIndexOf(map.Treasure), Amount: map.Pieces));
            }
        }
        else if (outcome < 0)
        {
            AddStress(hero, 4);
            TreasureMap lost = ThinnestMap(hero.Id)!;
            int at = -1;
            for (int i = 0; i < _treasureMaps.Count; i++)
            {
                if (_treasureMaps[i] == lost)
                {
                    at = i;
                    break;
                }
            }

            int left = lost.Pieces - 1;
            if (left <= 0)
            {
                _treasureMaps.RemoveAt(at);
            }
            else
            {
                _treasureMaps[at] = lost with { Pieces = left };
            }

            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MapPieceLostAtCards, region, rival, -1, hero.Faction, hero.Id, Value: TreasureIndexOf(lost.Treasure), Amount: left));
        }
        else
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.CardsDrawn, region, -1, -1, hero.Faction, hero.Id, Value: rival));
        }
    }

    /// <summary>A player beaten for silver throws in a map piece on the days it falls so.</summary>
    private void RivalThrowsInPiece(Character hero, int region, int rival)
    {
        if (ThrowsInPiece(hero.Id, rival, Day) && GainMapPiece(hero, region, bought: false) is { } map)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MapPieceWonAtCards, region, rival, 0, hero.Faction, hero.Id, Value: TreasureIndexOf(map.Treasure), Amount: map.Pieces));
        }
    }
}
