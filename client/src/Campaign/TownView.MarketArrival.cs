using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The simulation owns the purchase. A walk, a second visit or a reload
    // can show the same parcel but can never transfer it again.
    private RoadLeg? StallCargo => _run is { HeroMode: true } run && _stall.HasValue
        ? run.World.RecentMarketPack(run.HeroId, _region) : null;
    private int StallCargoGood => StallCargo?.MarketGood ?? -1;
    private bool StallCargoSold => StallCargo is { } pack && (pack.MarketSold
        || _run!.World.CityAt(_region) is not { } city || city.Stock[pack.MarketGood] < 1000);
    private bool _unloadingPack;
    private float _unpack;
    private float MarketUnpack => _unloadingPack && _marketOrigin >= 0 && !StallCargoSold ? _unpack : 1f;

    private void MeetMarketBuyer(Vector2[] lane, int from)
    {
        _marketOrigin = from;
        _unpack = 0;
        _unloadingPack = StallCargo is { MarketSold: false } trade && trade.From == from
            && _run!.World.RecentRoadLegs(_run.HeroId)[0] == trade;
        if (_unloadingPack)
        {
            // The seller peels off on the last corner, leaving the front step
            // open to the hero and the opposite shoulder to the market hand.
            var turn = TileOf(lane[^2]);
            var side = TileOf(_stallStep) + Vector2I.Left;
            var steps = PathTo(turn, side, streetsOnly: false);
            if (turn == side || steps.Count > 0)
            {
                var branch = new Vector2[lane.Length - 1 + steps.Count];
                Array.Copy(lane, branch, lane.Length - 1);
                for (int i = 0; i < steps.Count; ++i)
                    branch[lane.Length - 1 + i] = TileCentre(steps[i]);
                lane = branch;
            }
        }
        _vanguard = new PatrolWalk(lane);
    }

    private void UnloadAtStall(PatrolWalk trader, float delta)
    {
        if (trader.Segment + 1 < trader.Points.Length)
        {
            trader.Step(3f * Tile * delta);
            return;
        }
        trader.Step(0);
        if (_unpack >= 1f) return;
        _unpack = UiFx.Still ? 1f : Mathf.Min(1f, _unpack + delta * 1.2f);
        if (_unpack < 1f || StallCargo is not { MarketSold: false } cargo) return;
        GameAudio.Play("cloth2", -12f, 100);
        if (_marketHand is { Indoors: false, SaidFor: <= 0 } hand && hand.Id == cargo.MarketBuyer
            && hand.Position.DistanceTo(_stallStep) < 2 * Tile)
        {
            hand.FaceAlong(trader.Feet - hand.Position);
            string from = _run!.RegionName(cargo.From);
            hand.Said = Loc.IsEnglish ? $"Fresh from {from}!" : $"{from}에서 막 왔어요!";
            hand.SaidFor = 3.6f;
        }
    }
}
