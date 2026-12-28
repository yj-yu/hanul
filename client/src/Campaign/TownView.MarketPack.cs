using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal enum MarketCloth { None, Empty, Fish, Meat, Barley, Rice, Salt }

public partial class TownView
{
    private const float UntiePack = .75f;

    private MarketCloth MarketDisplay
    {
        get
        {
            int good = StallCargoGood;
            if (_run == null || (uint)good >= (uint)_run.World.CommodityList.Count
                || MarketUnpack <= 0 || MarketUnpack < UntiePack && !UiFx.Still) return MarketCloth.None;
            if (StallCargoSold) return MarketCloth.Empty;
            return _run.World.CommodityList[good].Id.Name switch
            {
                "fish" => MarketCloth.Fish, "meat" => MarketCloth.Meat, "barley" => MarketCloth.Barley,
                "salt" => MarketCloth.Salt, _ => MarketCloth.Rice,
            };
        }
    }

    // The tied pack leaves the same shoulder as the walk sprite. Once it
    // opens the cloth belongs to the stall, even through a window or on return.
    private void DrawMarketPack(TownSpatialView? view, Node2D? canvas, Color tint)
    {
        if (_stall is not { } stall || StallCargoGood < 0) return;
        if (!UiFx.Still && _marketOrigin >= 0 && _vanguard is { } guide && MarketUnpack is > 0 and < UntiePack)
        {
            float t = Mathf.SmoothStep(0, UntiePack, MarketUnpack);
            bool left = _watchBearerFacing?.Left == true;
            float side = left ? 6f : -6f;
            var bundle = MarketBearerArt.Bundle;
            float scale = Mathf.Lerp(PersonScale, .32f, t);
            if (view != null)
                view.LowerMarketBundle(bundle, guide.Feet, side, t, scale, MarketBearerArt.Light(tint));
            else if (canvas != null)
            {
                Vector2 hand = guide.Feet + new Vector2(side, -13);
                Vector2 centre = hand.Lerp(stall + Vector2.Up * 9f, t) + Vector2.Up * (16f * t * (1f - t));
                Vector2 size = bundle.GetSize() * scale;
                canvas.DrawTextureRect(bundle, new Rect2((centre - size / 2f).Round(), size), false);
            }
        }
        else if (canvas != null)
        {
            MarketCloth cargo = MarketDisplay;
            if (cargo == MarketCloth.None) return;
            void Dot(int x, int y, int w, int h, Color colour) =>
                canvas.DrawRect(new Rect2(stall + new Vector2(x, y), new Vector2(w, h)), colour);
            Dot(-5, -10, 10, 10, new("#173043"));
            Dot(-4, -6, 8, 5, new("#078f91"));
            Dot(-5, -7, 10, 2, new("#46edce"));
            Dot(-1, -5, 2, 5, new("#ffce68"));
            if (cargo == MarketCloth.Empty) return;
            Dot(-4, -10, 8, 3, TownSpatialView.CargoColour(cargo));
            Dot(-2, -11, 4, 1, Colors.White);
        }
    }
}

internal sealed partial class TownSpatialView
{
    internal void LowerMarketBundle(ImageTexture pack, Vector2 feet, float side, float t, float scale, Color light)
    {
        if (_foodStall is not { } stall) return;
        Basis camera = _camera.GlobalTransform.Basis;
        Vector3 hand = SpriteOrigin(feet) + camera.X * side + camera.Y * 13f + camera.Z * .35f;
        Vector3 shelf = stall.Stand.ToGlobal(FoodBasketSeat(1) + Vector3.Up * 5f);
        Vector3 centre = hand.Lerp(shelf, t) + Vector3.Up * (16f * t * (1f - t));
        AddBillboard(pack, new Rect2(Vector2.Zero, pack.GetSize()), centre, Vector2.Zero,
            light, side > 0f, markOcclusion: false, pixelSize: scale);
    }

    internal static Color CargoColour(MarketCloth item) => item switch
    {
        MarketCloth.Fish => new("#89d3ff"), MarketCloth.Meat => new("#e44a39"),
        MarketCloth.Barley => new("#ffbe47"), MarketCloth.Salt => new("#c9faff"), _ => new("#fff6cf"),
    };

    // Batch the folded cloth, loose gold ties and the actual commodity into
    // the stand's stock mesh. The empty cloth leaves a deep hollow after sale.
    private static void UnpackOnCounter(SurfaceTool mesh, MarketCloth cargo)
    {
        Vector3 top = FoodBasketSeat(1) + Vector3.Up * 2.65f;
        void Piece(float x, float y, float z, float w, float h, float d, Color colour, float tilt = 0) =>
            RackBox(mesh, top + new Vector3(x,y,z), new(w,h,d), colour, tilt);
        Color ink = new("#133046"), jade = new("#028b96"), silk = new("#31f8cf"), gold = new("#ffca53");
        Piece(0, 0, 0, 8.8f, .4f, 6.6f, ink);
        Piece(0, -.9f, 3.45f, 8.6f, 2.6f, .8f, jade);
        Piece(0, -3.2f, 3.9f, 7.8f, 3.2f, .8f, jade);
        Piece(0, -4.7f, 4f, 7.8f, .65f, 1, silk);
        Piece(0, .2f, 3.35f, 9, .8f, 1.1f, silk);
        for (int s = -1; s <= 1; s += 2)
        {
            Piece(4 * s, .65f, 0, 1, 1.9f, 6, jade, -.26f * s);
            Piece(4 * s, 1.4f, 0, 1, .6f, 6, silk);
            Piece(s, -2.55f, 4.42f, 1, 3.7f, .5f, gold, .33f * s);
        }
        if (cargo == MarketCloth.Empty) return;
        Color crop = CargoColour(cargo);
        if (cargo == MarketCloth.Fish)
        {
            Piece(-.9f, 1.9f, 0, 5.9f, 3.6f, 3.4f, crop);
            Piece(-1, 3.6f, 0, 5, .9f, 3.4f, new("#3656a4"));
            Piece(-2.45f, 2.3f, 1.7f, .95f, .95f, .6f, ink);
            Piece(2.9f, 2, 0, 1.9f, 4, 1.35f, new("#508ce6"));
        }
        else
        {
            Piece(0, 1, 0, 7.2f, 1.7f, 4.6f, crop.Darkened(.22f));
            for (int i = -1; i <= 1; ++i)
            {
                float height = i == 0 ? 4.9f : 3.6f;
                Piece(i * 2.25f, height / 2f, 0, 2.3f, height, 4.1f, crop, -.11f * i);
                Piece(i * 2.25f, height, .8f, 1.2f, .6f, 1.45f, Colors.White);
            }
        }
    }
}
